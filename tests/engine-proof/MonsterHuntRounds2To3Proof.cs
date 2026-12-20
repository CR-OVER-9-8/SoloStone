using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class MonsterHuntRounds2To3Proof
{
    [GroupProof("monster-hunt-rounds-two-to-three")]
    internal static void Run()
    {
        Mechanics();
        MonsterHuntRound1Proof.VerifyBossPairings(2, 3, 48);
    }

    [GroupProof("monster-hunt-rounds-two-to-three-mechanics")]
    internal static void Mechanics()
    {
        PoisonedDrink();
        TargetedPowers();
        BoardPowers();
        DrawPowers();
        VerifyOgres();
    }

    private static void PoisonedDrink()
    {
        var game = Fight("45h");
        var human = game.Player1;
        var cultist = game.Player2;
        Check(cultist.Hero.HeroPower.IsPassiveHeroPower, "Poisoned Drink is passive");
        // #557: opening hand deals and mulligan replacements happen before Turn 1 and must not fire DRAW triggers.
        // Fight("45h") skips mulligan and starts Turn 1 for the boss (StartPlayer = 2), so only the boss's single
        // Turn 1 draw triggers Poisoned Drink (human damage = 0, boss damage = 1, not 4+5).
        Check(human.Hero.Damage == 0 && cultist.Hero.Damage == 1,
            $"Poisoned Drink ignores the opening hand being dealt (humanDmg={human.Hero.Damage}, bossDmg={cultist.Hero.Damage})");
        foreach (bool skipMulligan in new[] { false, true })
        {
            var opening = new Game(new GameConfig {
                Player1HeroCard = Cards.FromId("GILA_600h"), Player2HeroCard = Cards.FromId("GILA_BOSS_45h"),
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
                Player1Loadout = new[] { "LOOTA_804" },
                StartPlayer = 1, SkipCoin = false, SkipMulligan = skipMulligan, Shuffle = false, History = true,
            });
            opening.StartGame();
            if (!skipMulligan)
            {
                foreach (var player in new[] { opening.Player1, opening.Player2 })
                {
                    var dealt = player.HandZone.Where(c => c.Card.Id != "GAME_005").Select(c => c.Id).ToHashSet();
                    Check(opening.Process(ChooseTask.Mulligan(player, new List<int>())), "replace all mulligan cards");
                    var replacement = player.HandZone.Where(c => c.Card.Id != "GAME_005").Select(c => c.Id).ToArray();
                    Check(replacement.Length == dealt.Count && !replacement.Any(dealt.Contains),
                        "mulligan replaces every dealt card with a different entity");
                }
                Check(opening.Step == Step.BEGIN_MULLIGAN &&
                      opening.Player1.MulliganState == Mulligan.DONE && opening.Player2.MulliganState == Mulligan.DONE,
                    "both players finish mulligan before MainBegin");
                Check(opening.Player1.Hero.Damage == 0 && opening.Player2.Hero.Damage == 0,
                    "Poisoned Drink ignores opening deals and mulligan replacements");
                opening.MainBegin();
            }
            Check(opening.Player1.HandZone.Count == 6 && opening.Player1.Hero.Damage == 3 && opening.Player2.Hero.Damage == 0,
                $"Poisoned Drink hits the two Small Backpacks draws and the Turn 1 draw (skip mulligan: {skipMulligan})");
        }
        int humanHealth = human.Hero.Health, bossHealth = cultist.Hero.Health;
        Generic.DrawCard(human, Cards.FromId("CS2_182"));
        Check(human.Hero.Health == humanHealth, "adding a generated card to hand does not poison the recipient");
        Generic.Draw(human);
        Generic.Draw(cultist);
        Check(human.Hero.Health == humanHealth - 1 && cultist.Hero.Health == bossHealth - 1,
            "Poisoned Drink damages the actual drawer on either side");
    }

    private static void TargetedPowers()
    {
        var willie = Fight("22h", humanBoard: new[] { "CS2_182" });
        var yeti = willie.Player1.BoardZone.Single();
        int hand = willie.Player2.HandZone.Count;
        Use(willie, yeti);
        Check(yeti.Damage == 1 && willie.Player2.HandZone.Count == hand + 1, "Shank hits a minion and draws");

        var doctor = Fight("44h", humanBoard: new[] { "CS2_231" });
        doctor.Player2.Hero.Damage = 5;
        Use(doctor, doctor.Player1.BoardZone.Single());
        Check(doctor.Player1.BoardZone.IsEmpty && doctor.Player2.Hero.Damage == 2, "Hollow Needle heals after killing its target");
        doctor = Fight("44h", humanBoard: new[] { "EX1_008" });
        doctor.Player2.Hero.Damage = 5;
        Use(doctor, doctor.Player1.BoardZone.Single());
        Check(!doctor.Player1.BoardZone.Single().HasDivineShield && doctor.Player2.Hero.Damage == 5,
            "Hollow Needle pops Divine Shield without healing");

        var mute = Fight("66h", humanBoard: new[] { "CS2_179" });
        Use(mute, mute.Player1.BoardZone.Single());
        Check(mute.Player1.BoardZone.Single().IsSilenced && !mute.Player1.BoardZone.Single().HasTaunt,
            "The Mute can silence a minion and remove Taunt");

        var grubb = Fight("23h", humanBoard: new[] { "CS2_182" }, bossBoard: new[] { "GVG_065" });
        var brute = grubb.Player2.BoardZone.Single();
        brute[GameTag.ATK] = 7;
        int health = grubb.Player1.Hero.Health;
        Use(grubb, brute);
        Check(grubb.Player2.BoardZone.IsEmpty && grubb.Player1.Hero.Health == health - 7,
            "Chuck only targets a friendly minion and deals its current Attack to the enemy hero");
    }

    private static void BoardPowers()
    {
        var gnarlroot = Fight("31h");
        int health = gnarlroot.Player2.Hero.Health;
        Use(gnarlroot);
        var tree = gnarlroot.Player2.BoardZone.Single();
        Check(gnarlroot.Player2.Hero.Health == health - 2 && tree.Card.Id == "EX1_158t" && tree.AttackDamage == 2 && tree.Health == 2,
            "Splinter takes two health and summons a 2/2 Treant");

        var griselda = Fight("36h", humanBoard: new[] { "CS2_182", "GILA_601" });
        Use(griselda);
        var frog = griselda.Player1.BoardZone.Single(minion => minion.Card.Id == "hexfrog");
        Check(frog.AttackDamage == 0 && frog.Health == 1 && frog.HasTaunt
            && griselda.Player1.BoardZone.Any(minion => minion.Card.Id == "GILA_601"),
            "Witch's Kiss transforms a minion without targeting the Cannon");

        var niira = Fight("32h", humanBoard: new[] { "CS2_182", "GILA_601" }, bossBoard: new[] { "CS2_231" });
        Use(niira);
        Check(niira.Player1.BoardZone[0].AttackDamage == 5 && niira.Player1.BoardZone[0].Health == 6
            && niira.Player1.BoardZone[1].AttackDamage == 0 && niira.Player1.BoardZone[1].Health == 3
            && niira.Player2.BoardZone.Single().AttackDamage == 2 && niira.Player2.BoardZone.Single().Health == 2
            && new[] { niira.Player1.BoardZone[0], niira.Player2.BoardZone.Single() }.All(m =>
                m.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_32e")),
            "Unstable Growth buffs both boards and excludes the Cannon");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_32e: Growing Strong attaches on both sides while excluding Cannon");

        var damph = Fight("43h", humanBoard: new[] { "FP1_007" }, bossBoard: new[] { "FP1_007" });
        Use(damph);
        Check(new[] { damph.Player1, damph.Player2 }.All(player => player.BoardZone.Count == 3
            && player.BoardZone.Any(minion => minion.Card.Id == "FP1_007")
            && player.BoardZone.Count(minion => minion.Card.Id == "FP1_007t") == 2),
            "Grave Mistake triggers both Nerubian Eggs twice without destroying them");

        var sazzmi = Fight("29h", humanBoard: new[] { "CS2_231", "CS2_059", "CS2_182", "GILA_601" },
            bossBoard: Enumerable.Repeat("CS2_182", 6).ToArray());
        Use(sazzmi);
        Check(sazzmi.Player2.BoardZone.Last().Card.Id == "CS2_231" && sazzmi.Player1.BoardZone.Count == 3
            && sazzmi.Player1.BoardZone.Any(minion => minion.Card.Id == "CS2_059"),
            "Infatuation steals eligible enemies in board order and respects open slots");
    }

    private static void DrawPowers()
    {
        var raven = Fight("38h");
        int deck = raven.Player2.DeckZone.Count;
        var previousHand = raven.Player2.HandZone.Select(card => card.Id).ToHashSet();
        Use(raven);
        var generated = raven.Player2.HandZone.Single(card => !previousHand.Contains(card.Id));
        Check(generated is Minion && generated.Card.Cost == 1 && generated.Card.Collectible && raven.Player2.DeckZone.Count == deck,
            "Call of the Raven generates an eligible one-drop");

        var wharrgarbl = Fight("37h", bossDeck: Enumerable.Repeat("CS2_182", 10).ToArray());
        var owner = wharrgarbl.Player2;
        var murlocs = new[] { "EX1_509", "EX1_506" }.Select(id => Entity.FromCard(owner, Cards.FromId(id))).ToArray();
        foreach (var murloc in murlocs) owner.DeckZone.Add(murloc);
        deck = owner.DeckZone.Count;
        Use(wharrgarbl);
        Check(murlocs.All(card => card.Zone == owner.HandZone) && owner.DeckZone.Count == deck - 2 && owner.Hero.Fatigue == 0,
            "It's Raining Fin tutors the remaining Murlocs without drawing a non-Murloc or taking fatigue");
    }

    private static void VerifyOgres()
    {
        var cases = new (string Id, Action<Game, Controller, string> Proof)[] {
            ("GVG_054", WildY0bM2CProof.OgreWarmaul), ("GVG_065", WildY0bM2CProof.OgreBrute),
            ("GVG_088", WildY0bM2DProof.OgreNinja), ("GVG_112", WildY0bM2EProof.MogorTheOgre)
        };
        foreach (var (id, proof) in cases)
        {
            Check(Cards.FromId(id).Implemented, id + " is implemented");
            var game = WildSetsProof.CreateGame(1, GenerationFormat.Wild);
            proof(game, game.Player1, id);
            Console.WriteLine($"PASS M7 mechanic {id}: exact Wild printing and redirected attacks through the existing Ogre proof");
        }
    }

    internal static Game Fight(string boss, string[] humanBoard = null, string[] bossBoard = null, string[] bossDeck = null,
        string weapon = null, bool humanFirst = false, long seed = 1)
    {
        var game = new Game(new GameConfig {
            Player1HeroCard = Cards.FromId("GILA_600h"), Player2HeroCard = Cards.FromId("GILA_BOSS_" + boss),
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = (bossDeck ?? Enumerable.Repeat("CS2_182", 15)).Select(Cards.FromId).ToList(),
            Player1StartingBoard = humanBoard, Player2StartingBoard = bossBoard,
            Player2StartingWeapon = weapon, StartPlayer = humanFirst ? 1 : 2,
            SkipCoin = true, SkipMulligan = true, Shuffle = false, History = true, RandomSeed = seed,
        });
        game.StartGame();
        return game;
    }

    internal static void Use(Game game, Minion target = null)
    {
        game.Player2.BaseMana = 10;
        var powers = game.Player2.Options().Where(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER).ToArray();
        if (target != null) Check(powers.All(option => option.Target is Minion && option.Target.Card.Id != "GILA_601"),
            "only interactable minions are valid targets");
        if (game.Player2.Hero.HeroPower.Card.Id == "GILA_BOSS_23p")
            Check(powers.All(option => option.Target.Controller == game.Player2), "Chuck cannot target enemy minions");
        var power = powers.Single(option => option.Target?.Id == target?.Id);
        Check(game.Process(power), game.Player2.Hero.HeroPower.Card.Id + " accepted");
    }

    private static void Check(bool value, string message) => Core2026Proof.Check(value, "Monster Hunt Rounds 2â€“3: " + message);
}
