using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Engine-backed regressions; fixed search output isolates the mistake layer from search randomness.
// These cover NPCs that played too passively: a Warrior skipped turns with Armor Up and affordable plays available, and kept
// Axe in hand as a "board clear" instead of equipping it. Causes: (1) the mistake layer's softmax could choose END_TURN while
// other actions remained; (2) the board-clear hold bonus applied to weapons and minions, not only spells; (3) a hold could drop
// a free (0 mana) play; (4) mistakes were priced one ply deep, so a loss bound could still let a larger real loss through.
// 1926 is a reduced live search cap (see RoundTwoSuite.Profile).
internal static class PassivitySuite
{
    internal static Game Fixture(int mana, params string[] hand) => Fixture(mana, CardClass.MAGE, hand);
    private static Game Fixture(int mana, CardClass opponent, params string[] hand) => Fixture(mana, opponent, false, hand);
    internal static Game Fixture(int mana, CardClass opponent, bool enableCorpses, params string[] hand)
    {
        var cards = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig { Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = opponent,
            Player1Deck = cards, Player2Deck = cards.ToList(), StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            History = true, Logging = false, RandomSeed = 7, EnableCorpses = enableCorpses });
        game.StartGame();
        foreach (var player in new[] { game.Player1, game.Player2 })
            foreach (var card in player.HandZone.ToArray()) { player.HandZone.Remove(card); player.SetasideZone.Add(card); }
        game.Player1.BaseMana = mana; game.Player1.UsedMana = 0;
        foreach (string id in hand) Entity.FromCard(game.Player1, Cards.FromId(id), zone: game.Player1.HandZone);
        return game;
    }
    internal static FairBotState View(Game game) => FairBotState.Create(game, 1, 71, DeckStyle.Control,
        new FairOptions { RemoveOpponentSecrets = true, TrackOwnDeck = true, MaterializeOwnDeckTriggers = true });
    internal static DeckPlan Plan() => AutoDeckPlan.Derive(NpcDeckLibrary.Parse(Program.Data("decks-v1.json")).Find("npc-warrior-quest"));
    private static PlannedTurn Search(FairBotState view, DeckPlan plan, int cap)
    {
        var job = TurnPlanner.Job(view, NpcCatalog.All[0], plan, 71, cap);
        while (!job.IsDone) job.StepNode();
        return job.Result;
    }
    private static GoldenDecision Decision(PlannedTurn turn, bool sparse) => new GoldenDecision(turn.Line[0], turn.Value,
        turn.Nodes, turn.Line.Count, turn.Stop.ToString(), null, sparse
            ? new[] { Pair(turn.Line[0], turn.Value) } : turn.Candidates);
    private static KeyValuePair<BotAction, double> Pair(BotAction action, double value) => new KeyValuePair<BotAction, double>(action, value);
    // #596. Use the bundled base printings for the Classic decks so this runs without a client catalog.
    // At four life the Hunter dies to Leper Gnome + Hellfire whether or not it takes the free hit.
    // The bounded Warlock reply used to find that sequence only after the hit, making a pass look safer.
    private static void FreeFaceAttacks()
    {
        // A narrow own beam sees two higher-ordered spell families before the only attack.
        // Neither draw can justify leaving that point of damage on the table.
        var narrow = Fixture(3, "CS2_023", "CS2_023");
        var ready = RoundTwoSuite.Body(narrow, true, 1, 2);
        var root = View(narrow);
        var face = root.Actions.Single(a => a.Source == ready.Id && a.Target == narrow.Player2.Hero.Id);
        Program.Require(!root.OrderedActions.Take(2).Contains(face), "attack outside normal family limit");
        var beam = new TurnBeam(root, s => -s.Facts.Opponent.Hero.Health, 100, 1, false, attackAllocation: true);
        while (!beam.IsDone) beam.StepNode();
        Program.Require(TurnLine.Rank(beam.ScoredLeaves).First().Actions.FirstOrDefault()?.Equals(face) == true,
            "narrow search retains free face attacks on an empty board");

        var library = NpcDeckLibrary.Parse(Program.Data("classic-decks-v1.json").Replace("VAN_", ""));
        var deck = library.Find("npc-classic-beast-tracker");
        var plan = AutoDeckPlan.Derive(deck);
        var skill = SkillCatalog.Parse(Program.Data("skills-v1.json")).Find("skilled");
        var profile = new NpcProfile(deck.Id, 1, deck.Name, deck.Id, null, 0, NpcCatalog.All[0].Personality,
            skill.Budget, deck.EffectivePlanId, fixes: new AiFixes().ForSoftmax(skill.Temperature));
        var population = library.Decks.Where(d => d.Class == "WARLOCK")
            .Select(d => new PopulationDeck(d.Id, CardClass.WARLOCK, d.ExpandedCardIds())).ToArray();
        var previous = NpcWorldHooks.ClassicPopulation;
        NpcWorldHooks.ClassicPopulation = () => population;
        try {
            foreach (bool charge in new[] { true, false }) {
                var cards = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
                var game = new Game(new GameConfig { Player1HeroClass = CardClass.WARLOCK, Player2HeroClass = CardClass.HUNTER,
                    Player1Deck = cards, Player2Deck = cards.ToList(), StartPlayer = 2, Shuffle = false, SkipMulligan = true,
                    History = true, Logging = false, RandomSeed = 3 });
                game.StartGame();
                var hunter = game.Player2; var warlock = game.Player1;
                foreach (var card in hunter.HandZone.ToArray()) { hunter.HandZone.Remove(card); hunter.SetasideZone.Add(card); }
                game.Turn = 6; hunter.BaseMana = warlock.BaseMana = 6;
                hunter.Hero.Damage = 26; warlock.Hero.Damage = 15;
                if (charge) {
                    hunter.UsedMana = 3;
                    var spell = Entity.FromCard(hunter, Cards.FromId("NEW1_031"), zone: hunter.HandZone);
                    Program.Require(game.Process(PlayCardTask.Any(hunter, spell)), "play Animal Companion");
                    var huffer = hunter.BoardZone.Single();
                    Program.Require(huffer.Card.Id == "NEW1_034" && huffer.HasCharge && huffer.Health == 2, "seed summons Huffer");
                } else {
                    hunter.UsedMana = 6;
                    var yeti = (Minion)Entity.FromCard(hunter, Cards.FromId("CS2_182"), zone: hunter.BoardZone);
                    yeti.Damage = 3; yeti.IsExhausted = false;
                }
                var attacker = hunter.BoardZone.Single();
                var pilot = SkilledPilot.Wrap(profile, skill, 3, plan);
                const int seed = 6850;
                var view = pilot.Options.FairViewFactory(game, 2, seed, DeckStyle.Tempo);
                var hit = view.Actions.Single(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == attacker.Id && a.Target == warlock.Hero.Id);
                Program.Require(attacker.CanAttack && warlock.BoardZone.Count == 0 && view.Apply(hit).Facts.Opponent.Hero.Health == 11,
                    "free four damage in fair simulation");
                var decision = pilot.Decide(view, new GoldenContext(game.Turn, 28, seed, profile));
                var fallback = FastFinish.Fallback(view, view.Actions, "turn-nodes", () => false, out _);
                Program.Require(hit.Equals(decision.Action), attacker.Card.Id + " must attack before passing: " + decision.Action);
                Program.Require(hit.Equals(fallback), attacker.Card.Id + " must attack when turn nodes run out");
                Program.Require(game.Process(decision.Action.Resolve(hunter.Options())) && warlock.Hero.Health == 11
                    && !hunter.Options().Any(a => a.PlayerTaskType == PlayerTaskType.MINION_ATTACK), "one legal attack lands");
            }
        } finally { NpcWorldHooks.ClassicPopulation = previous; }
        Console.WriteLine("PASS #596 free face attacks: narrow beam, Animal Companion, ready minion, exhausted turn budget");
    }
    private static void RiskyFaceAttacks()
    {
        foreach (string risk in new[] { "Stealth", "Secret", "self-harm" }) {
            bool selfHarm = risk == "self-harm";
            var game = selfHarm ? Fixture(4, "EX1_591") : Fixture(0);
            if (selfHarm)
                Program.Require(game.Process(PlayCardTask.Any(game.Player1, game.Player1.HandZone.Single())), "play Auchenai Soulpriest");
            var attacker = RoundTwoSuite.Body(game, true, 3, 3);
            if (selfHarm) attacker[GameTag.LIFESTEAL] = 1;
            if (risk == "Stealth") attacker[GameTag.STEALTH] = 1;
            if (risk == "Secret") Entity.FromCard(game.Player2, Cards.FromId("EX1_287"), zone: game.Player2.SecretZone);
            var view = View(game);
            var face = view.Actions.Single(a => a.Source == attacker.Id && a.Target == game.Player2.Hero.Id);
            Program.Require(risk != "Secret" || view.Facts.OpponentSecretCount == 1, "hidden Secret in fair view");
            Program.Require(risk != "Stealth" || view.Facts.Own.Board.Single().Stealth, "Stealth in fair view");
            Program.Require(!selfHarm || view.Apply(face).Facts.Own.Hero.Health == 27, "converted Lifesteal damages own hero");
            var beam = new TurnBeam(view, s => -s.Facts.Opponent.Hero.Health, 100, 4, false, attackAllocation: true);
            while (!beam.IsDone) beam.StepNode();
            var hits = beam.ScoredLeaves.Where(n => n.Actions.Count == 1 && n.Actions[0].Equals(face)).ToArray();
            Program.Require(hits.Length > 0 && hits.All(n => n.FreeFaceParent == null),
                risk + " must keep the beam's pass option");
            var fallback = FastFinish.Fallback(view, view.Actions, "turn-nodes", () => false, out var kind);
            Program.Require(fallback.Type == PlayerTaskType.END_TURN && kind == FastFinish.None,
                risk + " must keep the budget fallback from attacking");
        }
        Console.WriteLine("PASS #596 risky face hits: Stealth, Secret, self-harm");
    }

    private static void FreeFaceCandidates()
    {
        var parent = new TurnLine { Value = 10 };
        var hit = new TurnLine { Value = 9, FreeFaceParent = parent };
        var other = new TurnLine { Value = 9.5 };
        var candidates = new[] { parent, hit, other };
        Program.Require(TurnPlannerJob.SelectBest(candidates) == parent, "early finish must compare settled endpoints");

        parent.ValueBeforeReply = 10;
        hit.ValueBeforeReply = 11;
        Program.Require(TurnPlannerJob.SelectBest(candidates) == hit,
            "a free hit with a stronger settled value and equal survival beats its parent");
        hit.Survival = 0;
        Program.Require(TurnPlannerJob.SelectBest(candidates) == parent, "a survival drop without a witness keeps the parent");
        hit.Survival = null;
        hit.UnverifiedWin = true;
        Program.Require(TurnPlannerJob.SelectBest(candidates) == parent, "an unverified hit must keep its parent in contention");
        hit.UnverifiedWin = false;
        Program.Require(TurnPlannerJob.SelectBest(new[] { parent, other }) == parent,
            "a reply excluded from the final comparison must keep its parent in contention");

        var game = Fixture(0);
        var attacker = RoundTwoSuite.Body(game, true, 4, 5);
        var view = View(game);
        var job = TurnPlanner.Job(view, NpcCatalog.All[0], Plan(), 71, 10000);
        TurnLine rejected = null;
        job.ObserveLeaf = (line, phase) => {
            if (phase != "reply" || line.Actions.FirstOrDefault()?.Source != attacker.Id) return;
            // Force an asymmetric reply loss, then let Candidates choose the unchecked safe pass.
            line.Value = -1000000;
            line.Survival = 0;
            rejected = line;
        };
        while (!job.IsDone && rejected == null) job.StepNode();
        Program.Require(rejected?.FreeFaceParent?.PublicBoardSafe == true, "fixture: losing hit with a safe pass still available");
        var stopped = job.StopSearch();
        Program.Require(stopped.Line.Single().Type == PlayerTaskType.END_TURN
            && stopped.Candidates.Single().Key.Type == PlayerTaskType.END_TURN, "reply-screened hit cannot suppress the safe pass");
        Console.WriteLine("PASS #596 final comparison: early finish, asymmetric reply, unverified and excluded hits");
    }

    private static void MortalStrikeThreshold()
    {
        const string mortalStrike = "EX1_408";
        var game = Fixture(0, CardClass.WARRIOR);
        game.Player1.Hero.Health = 5;
        game.Player2.Hero.Health = 13;
        game.Player2.BaseMana = 3;
        var attacker = RoundTwoSuite.Body(game, true, 1, 2);
        var view = View(game);
        var face = view.Actions.Single(a => a.Source == attacker.Id && a.Target == game.Player2.Hero.Id);
        Program.Require(view.Apply(face).Facts.Opponent.Hero.Health == 12, "face hit reaches Mortal Strike threshold");
        var profile = NpcCatalog.All[0].WithBudget(new Budget(10000, 10000, 0, 1, 2, 40));
        var previous = NpcWorldHooks.ClassicPopulation;
        NpcWorldHooks.ClassicPopulation = () => new[] { new PopulationDeck("mortal-strike", CardClass.WARRIOR, new[] { mortalStrike }) };
        try {
            var job = TurnPlanner.Job(view, profile, Plan(), 71);
            TurnLine hit = null, pass = null;
            job.ObserveLeaf = (line, phase) => {
                if (phase != "reply") return;
                if (line.Actions.Count == 0) pass = line;
                if (line.Actions.Count == 1 && line.Actions[0].Equals(face)) hit = line;
            };
            while (!job.IsDone) job.StepNode();
            Program.Require(pass != null && pass.Survival == null && hit?.FreeFaceParent == pass && hit.Survival == 0
                && hit.SettledValue > pass.SettledValue && !hit.HasUntestedLoss, "Mortal Strike kills only after the statically better hit");
            Program.Require(hit.LethalWitnesses.Count > 0 && hit.LethalWitnesses.All(w => w.Sample.Cards.Contains(mortalStrike)
                && w.Line.Single().Target == game.Player1.Hero.Id), "Mortal Strike lethal has a sampled face-damage witness");
            Program.Require(job.Result.Line.Single().Type == PlayerTaskType.END_TURN, "pass survives Mortal Strike at 13 HP");
            Program.Require(!hit.SurvivalOverrideVerified, "witness cannot override survival above the damage threshold");

            game.Player2.Hero.Health = 12;
            WitnessReplayBudget(View(game), profile, face);
        } finally { NpcWorldHooks.ClassicPopulation = previous; }
        Console.WriteLine("PASS free face hit respects Mortal Strike threshold");
    }

    private static void WitnessReplayBudget(FairBotState view, NpcProfile profile, BotAction face)
    {
        var plan = Plan();
        (TurnPlannerJob Job, TurnLine Hit, int Steps) ScoreReplies(int cap)
        {
            var job = TurnPlanner.Job(view, profile, plan, 71, cap, comparePass: true);
            job.ObserveLeaf = (line, phase) => {
                if (phase != "reply" || line.Actions.Count != 0) return;
                Program.Require(line.Survival == 0, "Mortal Strike also kills the parent at 12 HP");
                // Model a bounded reply search that missed the lethal on this side of the comparison.
                line.Survival = null; line.Value = line.SettledValue;
            };
            int steps = 0;
            while (!job.IsDone && job.DiagnosticFinalists < 2) { job.StepNode(); steps++; }
            var hit = job.DiagnosticReplies.Single(n => n.Actions.Count == 1 && n.Actions[0].Equals(face));
            Program.Require(!job.IsDone && !hit.SurvivalOverrideVerified && !hit.HasUntestedLoss && hit.Survival == 0
                && hit.FreeFaceParent?.Survival == null && hit.SettledValue > hit.FreeFaceParent.SettledValue
                && hit.LethalWitnesses.Count == 1 && hit.LethalWitnesses[0].Line.Count == 1,
                "fixture: scored hit needs a four-node witness replay against the parent");
            return (job, hit, steps);
        }

        var full = ScoreReplies(profile.Budget.PlanNodes);
        // Start phase, settle parent, build sample, then replay on four seeds.
        const int firstReplay = 4, completedReplay = 7;
        for (int step = 1; step <= completedReplay; step++) {
            full.Job.StepNode();
            Program.Require(full.Job.IsDone == (step == completedReplay)
                && full.Hit.SurvivalOverrideVerified == (step == completedReplay),
                "witness verification advances one charged node per planner step");
        }
        Program.Require(full.Job.Result.Nodes == full.Steps + completedReplay && full.Job.Result.Line[0].Equals(face),
            "completed witness replay is charged and allows the face extension");
        Program.Require(!full.Job.StopSearch().Interrupted, "stopping a finished replay preserves clean completion");

        var stopped = ScoreReplies(profile.Budget.PlanNodes);
        for (int i = 0; i < firstReplay; i++) stopped.Job.StepNode();
        var stop = stopped.Job.StopSearch();
        Program.Require(stop.Interrupted, "external stop marks unfinished witness replay as interrupted");
        Program.Require(!stopped.Hit.SurvivalOverrideVerified && stop.Nodes == stopped.Steps + firstReplay
            && stop.Line.Single().Type == PlayerTaskType.END_TURN, "external stop during witness replay keeps the parent");

        int cutoff = full.Steps + firstReplay;
        var capped = ScoreReplies(cutoff);
        while (!capped.Job.IsDone) capped.Job.StepNode();
        var result = capped.Job.Result;
        Program.Require(!capped.Hit.SurvivalOverrideVerified && result.Nodes == cutoff && result.Stop == SearchStop.Nodes
            && result.Line.Single().Type == PlayerTaskType.END_TURN, "node cap during witness replay keeps the parent");
        Console.WriteLine("PASS free face witness replay obeys planner steps, node cap and external stop");
    }

    private static void ArenaFreeFaceExtension()
    {
        const string raider = "CS2_168";
        var game = Fixture(1, raider);
        var attacker = RoundTwoSuite.Body(game, true, 1, 2);
        var view = View(game);
        var play = view.OrderedActions.First(a => a.Type == PlayerTaskType.PLAY_CARD);
        var arena = new ArenaPlay(ArenaStyle.Control, new[] { raider });
        var profile = NpcCatalog.All[0].WithBudget(new Budget(10000, 10000, 0, 1, 2, 40)).WithArenaPlay(arena);
        var job = TurnPlanner.Job(view, profile, Plan(), 71, firstAction: play);
        TurnLine parent = null, hit = null;
        job.ObserveLeaf = (line, phase) => {
            if (phase != "reply") return;
            // Same style bonus for both lines. Force a reply-value gap while keeping their settled values.
            if (line.Actions.Count == 1) { parent = line; line.Value = 10; }
            else if (line.Actions.Count == 2 && line.Actions[1].Source == attacker.Id) { hit = line; line.Value = 9; }
        };
        bool traced = false;
        var previous = TurnSearchTrace.Finalists;
        TurnSearchTrace.Finalists = (original, candidates, picked, comparable, facts) => {
            Program.Require(comparable && ArenaPlay.Eligible(parent) && ArenaPlay.Eligible(hit)
                && candidates.Contains(hit) && hit.FreeFaceParent == parent && hit.SettledValue > parent.SettledValue,
                "Arena compares an eligible play and its statically better face extension");
            Program.Require(original.Value - picked.Value >= 0 && original == parent && picked == parent,
                "Arena trace measures score loss before the free face extension");
            traced = true;
        };
        try { while (!job.IsDone) job.StepNode(); }
        finally { TurnSearchTrace.Finalists = previous; }
        Program.Require(traced && job.Result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == attacker.Id),
            "Arena final line keeps the free face hit");
        Console.WriteLine("PASS Arena trace precedes free face extension");
    }

    private static void FastFinishSuicidalLethal()
    {
        var game = Fixture(4, "EX1_591");
        Program.Require(game.Process(PlayCardTask.Any(game.Player1, game.Player1.HandZone.Single())), "play Auchenai Soulpriest");
        game.Player1.Hero.Health = 2;
        game.Player2.Hero.Health = 5;
        var lifesteal = RoundTwoSuite.Body(game, true, 3, 3);
        lifesteal[GameTag.LIFESTEAL] = 1;
        var vanilla = RoundTwoSuite.Body(game, true, 2, 2);
        var defender = RoundTwoSuite.Body(game, false, 1, 3);
        var view = View(game);
        var lethalToSelf = view.Actions.Single(a => a.Source == lifesteal.Id && a.Target == game.Player2.Hero.Id);
        Program.Require(view.Apply(lethalToSelf).Facts.Own.Hero.Health <= 0, "converted Lifesteal kills the two-health hero");
        var safe = view.Actions.Single(a => a.Source == vanilla.Id && a.Target == game.Player2.Hero.Id);
        var fallback = FastFinish.Fallback(view, view.Actions, "turn-nodes", () => false, out var kind);
        Program.Require(safe.Equals(fallback) && kind == FastFinish.Attack, "aggregate lethal starts with the safe two-attack minion");
        CheckTrade(view.Apply(safe), "favourable trade");

        Program.Require(game.Process(safe.Resolve(game.Player1.Options())), "play safe face swing before testing Taunt");
        defender[GameTag.TAUNT] = 1;
        CheckTrade(View(game), "Taunt chip");
        defender[GameTag.ATK] = 3;
        CheckTrade(View(game), "coordinated Taunt clear");
        Console.WriteLine("PASS FastFinish skips suicidal face, trade and Taunt swings");

        void CheckTrade(FairBotState after, string attack)
        {
            var trade = after.Actions.Single(a => a.Source == lifesteal.Id && a.Target == defender.Id);
            Program.Require(after.Apply(trade).Facts.Own.Hero.Health <= 0, "fixture: self-lethal " + attack);
            var next = FastFinish.Fallback(after, after.Actions, "turn-nodes", () => false, out var nextKind);
            Program.Require(next.Type == PlayerTaskType.END_TURN && nextKind == FastFinish.None,
                "fallback must skip self-lethal " + attack);
        }
    }

    private static void FastFinishHeroDestruction()
    {
        var game = Fixture(0);
        var opponent = game.Player2;
        foreach (var card in opponent.DeckZone.ToArray()) { opponent.DeckZone.Remove(card); opponent.SetasideZone.Add(card); }
        var mecha = (Minion)Entity.FromCard(opponent, Cards.FromId("BOT_424"), zone: opponent.BoardZone);
        mecha[GameTag.TAUNT] = 1;
        var attacker = RoundTwoSuite.Body(game, true, 10, 1);
        var view = View(game);
        var trade = view.Actions.Single(a => a.Source == attacker.Id && a.Target == mecha.Id);
        var after = view.Apply(trade).Facts;
        Program.Require(after.Own.Hero.Health > 0 && after.Own.PlayState == PlayState.LOST,
            "fixture: Mecha'thun's Deathrattle wins while the destroyed hero has positive health");
        var fallback = FastFinish.Fallback(view, view.Actions, "turn-nodes", () => false, out var kind);
        Program.Require(fallback.Type == PlayerTaskType.END_TURN && kind == FastFinish.None,
            "fallback must skip trading into Mecha'thun's winning Deathrattle");
        Console.WriteLine("PASS FastFinish skips positive-health hero destruction");
    }

    internal static void Run()
    {
        FreeFaceAttacks();
        RiskyFaceAttacks();
        FreeFaceCandidates();
        MortalStrikeThreshold();
        ArenaFreeFaceExtension();
        FastFinishSuicidalLethal();
        FastFinishHeroDestruction();
        RoundThreeSuite.Run();
        RoundTwo();
        var plan = Plan(); var skills = SkillCatalog.Parse(Program.Data("skills-v1.json"));
        Program.Require(!plan.Holds.Any(h => h.CardIds.Contains("TLC_478")), "Axe is not held as one-shot removal");
        Program.Require(NpcDeckLibrary.Parse(Program.Data("decks-v1.json")).Decks.SelectMany(d => AutoDeckPlan.Derive(d).Holds)
            .Any(h => h.Condition == HoldCondition.AoeWideBoard && h.CardIds.All(id => Cards.FromId(id).Type == CardType.SPELL)), "real AoE spells retain holds");
        foreach (string id in new[] { "TLC_478", "CS2_106" })
        {
            var view = View(Fixture(5, id)); var result = Search(view, plan, 1926);
            Program.Require(result.Line.Any(a => a.Type == PlayerTaskType.PLAY_CARD) && result.Line.Any(a => a.Type == PlayerTaskType.HERO_ATTACK), "equip and swing " + id);
            var end = view.Actions.Single(a => a.Type == PlayerTaskType.END_TURN);
            Program.Require(result.Value > view.Apply(end).Evaluate(new DeckPlanEvaluator(plan)), "weapon beats pass " + id);
        }
        // A larger equipped weapon must not be overwritten by the smaller Axe just to spend mana.
        var replacement = Fixture(10, "CS2_112", "TLC_478");
        var arcanite = replacement.Player1.HandZone.Single(c => c.Card.Id == "CS2_112");
        replacement.Process(replacement.Player1.Options().First(a => a.Source == arcanite));
        var replaceView = View(replacement); var replacePlan = Search(replaceView, plan, 1926);
        int axe = replacement.Player1.HandZone.Single(c => c.Card.Id == "TLC_478").Id;
        Program.Require(!replacePlan.Line.Any(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == axe), "retain stronger equipped weapon");
        var clear = View(Fixture(6, "CATA_581"));
        Program.Require(Search(clear, plan, 1926).Line.All(a => a.Type != PlayerTaskType.PLAY_CARD), "hold clear on empty board");
        var coin = View(Fixture(4, "GAME_005", "EDR_979"));
        var setup = Search(coin, plan, 1926);
        Program.Require(setup.Line[0].Source == coin.Facts.Own.Hand.Single(c => c.CardId == "GAME_005").EntityId
            && setup.Line.Any(a => a.Source == coin.Facts.Own.Hand.Single(c => c.CardId == "EDR_979").EntityId), "Coin funds Ancient of Yore");
        var sparse = Decision(setup, true);
        foreach (var skill in skills.Tiers)
            for (int seed = 0; seed < 256; seed++)
            {
                var pilot = Wrap(sparse, skill, plan, seed);
                var result = pilot.Decide(coin, Context(coin));
                Program.Require(result.Action.Equals(sparse.Action), "unsearched Armor Up cannot inherit Coin continuation: " + skill.Id);
                Program.Require(pilot.PerturbFailures == 0, "mistake selection must not fail open");
            }
        // Isolate the +2.2 Armor Up/pass gap: an affordable quest now correctly takes priority.
        var early = View(Fixture(2, "CS2_200", "CATA_585", "END_020", "CORE_CS2_108", "CATA_586", "CATA_581"));
        var earlyResult = Decision(Search(early, plan, 1926), false);
        Program.Require(earlyResult.Action.Type == PlayerTaskType.HERO_POWER, "early best is Armor Up");
        foreach (var skill in skills.Tiers)
            for (int seed = 0; seed < 256; seed++)
                Program.Require(Wrap(earlyResult, skill, plan, seed).Decide(early, Context(early)).Action.Type != PlayerTaskType.END_TURN,
                    "no softmax whole-turn pass: " + skill.Id);
        // Frame budget cuts use the same guarded candidate set.
        var cut = Wrap(sparse, skills.Find("novice"), plan, 7).Begin(coin, Context(coin));
        Program.Require(((INpcSearchContinuation)cut).StopSearch(SearchStop.Clock).Action.Equals(sparse.Action), "clock cut preserves setup");
        Console.WriteLine("PASS passivity: weapons, clear hold, replacement, Coin continuation, early pass, clock cut");
    }
    internal static void RoundTwo()
    {
        var failures = new List<string>();
        foreach (var check in new Action[] { FreePlay, NoSoftmaxPass, IndirectClears, RoundTwoSuite.MasterTrades, RoundTwoSuite.Holds, RoundTwoSuite.Owl, RoundTwoSuite.Width, RoundTwoSuite.BoundedKinds })
            try { check(); } catch (Exception e) { failures.Add(e.Message); Console.WriteLine(e.Message); }
        Program.Require(failures.Count == 0, "round-2 regressions: " + failures.Count);
    }
    private static void FreePlay()
    {
        var game = Fixture(0, "CORE_EX1_606"); game.Player1.HandZone[0][GameTag.COST] = 0;
        var view = View(game); var plan = Plan(); var raw = Decision(Search(view, plan, 1926), false);
        var end = view.Actions.Single(a => a.Type == PlayerTaskType.END_TURN);
        Program.Require(raw.Action.Type == PlayerTaskType.PLAY_CARD && raw.Value > view.Apply(end).Evaluate(new DeckPlanEvaluator(plan)) + 4,
            "free Shield Block has beneficial searched continuation");
        foreach (var skill in SkillCatalog.Parse(Program.Data("skills-v1.json")).Tiers)
            for (int seed = 0; seed < 2000; seed++)
                Program.Require(Wrap(raw, skill, plan, seed).Decide(view, Context(view)).Action.Type != PlayerTaskType.END_TURN,
                    "free Shield Block must not be held or softmax-passed: " + skill.Id + "/" + seed);
        Console.WriteLine("PASS free Shield Block: 14000 selectors");
    }
    private static void IndirectClears()
    {
        var library = NpcDeckLibrary.Parse(Program.Data("decks-v1.json"));
        foreach (string id in new[] { "DINO_429", "TIME_209t2", "EDR_820" })
        {
            var plans = library.Decks.Where(d => d.Cards.Any(c => c.Id == id)).Select(AutoDeckPlan.Derive).ToArray();
            Program.Require(plans.Length > 0 && plans.All(p => !p.Holds.Any(h => h.Condition == HoldCondition.AoeWideBoard && h.CardIds.Contains(id))),
                "indirect/development spell must not inherit clear hold: " + id);
        }
        foreach (string id in new[] { "CS2_032", "CATA_582", "TIME_619t2" })
            Program.Require((CardRoleClassifier.Classify(id).Auto & AutoRole.ImmediateClear) != 0,
                "immediate clear retains its role even with a secondary buff: " + id);
        var game = Fixture(4, "DINO_429"); game.Player1.Hero.HeroPower.IsExhausted = true;
        var enemy = (Minion)Entity.FromCard(game.Player2, Cards.FromId("CS2_182"), zone: game.Player2.BoardZone);
        enemy[GameTag.ATK] = 5; enemy[GameTag.HEALTH] = 4;
        var plan = AutoDeckPlan.Derive(library.Find("npc-elemental-mage"));
        var result = Search(View(game), plan, 1926);
        Program.Require(result.Line[0].Type == PlayerTaskType.PLAY_CARD, "Sheep Mask debuffs lone 5/4");
        Console.WriteLine("PASS indirect clears and lone Sheep Mask target");
    }
    private static void NoSoftmaxPass()
    {
        var game = Fixture(3, "CORE_EX1_606"); game.Player1.Hero.HeroPower.IsExhausted = true;
        var view = View(game); var plan = Plan(); var raw = Decision(Search(view, plan, 1926), false);
        var skill = new SkillProfile("noise-only", 1, 0, 1, NpcCatalog.All[0].Budget, 100, 3, 1, new MistakeRule[0], 20);
        Program.Require(raw.Action.Type == PlayerTaskType.PLAY_CARD, "paid Shield Block beats pass");
        for (int seed = 0; seed < 256; seed++)
            Program.Require(Wrap(raw, skill, plan, seed).Decide(view, Context(view)).Action.Type != PlayerTaskType.END_TURN,
                "softmax cannot end turn even when only a paid card remains");
        Console.WriteLine("PASS sole paid card: softmax cannot pass");
    }
    private static GoldenContext Context(FairBotState view) => new GoldenContext(view.Facts.Turn, 1, 71, NpcCatalog.All[0]);
    private static SkilledPilot Wrap(GoldenDecision decision, SkillProfile skill, DeckPlan plan, int seed) =>
        new SkilledPilot(skill, seed, plan, v => new FixedPilot(decision), "passivity");
    private sealed class FixedPilot : IFrameSlicedGoldenPilot
    {
        private readonly GoldenDecision decision;
        public FixedPilot(GoldenDecision decision) { this.decision = decision; }
        public GoldenDecision Decide(FairBotState view, GoldenContext context) => decision;
        public IReadOnlyList<int> Mulligan(IGoldenMulliganView view, GoldenContext context) => new int[0];
        public IGoldenDecisionJob Begin(FairBotState view, GoldenContext context) => new FixedJob(decision);
    }
    private sealed class FixedJob : IGoldenDecisionJob
    {
        public FixedJob(GoldenDecision decision) { Result = decision; }
        public bool IsDone => true;
        public GoldenDecision Result { get; }
        public string LethalResult => "none";
        public bool PlanReused => false;
        public void StepNode() { }
    }
    internal static void Distribution() => RoundTwoDistribution.Run();
}
