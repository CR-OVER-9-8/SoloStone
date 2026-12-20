using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    internal static readonly Dictionary<string,string> Results = new();
    private static readonly Card[] NeutralPairs = Cards.All.Where(c => Cards.IsFormatLegal(c, FormatType.FT_CLASSIC) &&
        c.Class == CardClass.NEUTRAL && c.Type == CardType.MINION && c.Rarity != Rarity.LEGENDARY)
        .OrderBy(c => c.Id, StringComparer.Ordinal).Take(15).SelectMany(c => new[] { c,c }).ToArray();

    private static Game Match(CardClass hero = CardClass.DRUID, int seed = 42, bool history = true)
    {
        var g = new Game(new GameConfig { FormatType = FormatType.FT_CLASSIC, StartPlayer = 1, RandomSeed = seed,
            Shuffle = false, SkipMulligan = true, History = history, Player1HeroClass = hero, Player2HeroClass = CardClass.MAGE,
            Player1Deck = NeutralPairs.ToList(), Player2Deck = NeutralPairs.ToList() });
        g.StartGame();
        foreach (var p in new[] { g.Player1,g.Player2 }) {
            foreach (var c in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(c));
            p.BaseMana = 10;
        }
        return g;
    }

    private static Minion Summon(Controller p,string id) =>
        (Minion)Entity.FromCard(p, Cards.FromId("VAN_" + id), zone:p.BoardZone);

    private static IPlayable Play(Controller p, string id, ICharacter target = null, int choice = 0)
    {
        p.UsedMana = 0;
        var card = Generic.DrawCard(p, Cards.FromId("VAN_" + id));
        Check(p.Game.Process(PlayCardTask.Any(p,card,target,chooseOne:choice)), "play rejected " + id);
        return card;
    }

    private static void End(Game g) => Check(g.Process(EndTurnTask.Any(g.CurrentPlayer)), "turn rejected");
    private static void Check(bool ok,string message) { if (!ok) throw new InvalidOperationException(message); }
    private static void Case(string name, Action proof)
    {
        try { proof(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { Results[name] = error.ToString(); Console.WriteLine("FAIL " + name + " " + error.Message); }
    }

    internal static void PlayCollectible(Card definition)
    {
        var g = Match(definition.Class == CardClass.NEUTRAL ? CardClass.DRUID : definition.Class);
        var p = g.Player1;
        p.Hero.Damage = 22;
        Play(p, "CS2_106");
        Summon(p, "CS2_171").Damage = 1;
        Summon(p, "EX1_301");
        Summon(p.Opponent, "CS2_171").Damage = 1;
        Summon(p.Opponent, "CS2_200");
        for (int i = 0; i < 6; i++) Generic.DrawCard(p, Cards.FromId("VAN_CS2_120"));
        p.UsedMana = 0;
        var card = Generic.DrawCard(p, definition);
        var action = p.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source.Id == card.Id);
        Check(action != null && g.Process(action) && !p.HandZone.Contains(card), "no successful legal play " + definition.Id);
        if (g.State != State.COMPLETE && p.Choice == null) End(g);
    }

    internal static void Run()
    {
        SpellOutcomes();
        MinionOutcomes();
        ResourceAndZoneOutcomes();
        TargetOutcomes();
        TimingOutcomes();
        ChoiceAndTriggerOutcomes();
        GeneratedCardsAndAuras();
        InactiveTriggers();
        ResourceBoundaries();
        ChoiceAndAuraBoundaries();
        PlainSummons();
        ZoneAndTimingBoundaries();
        EligibleMinionTargets();
        FacelessCopies();
        ClassicWindfuryAttacks();
        Case("VAN_EX1_080-secret-play-and-trigger", () => {
            var g = Match();
            var p = g.Player1;
            var keeper = (Minion)Play(p, "EX1_080");
            int attack = keeper.AttackDamage, health = keeper.Health;
            Play(p, "EX1_289"); // Ice Barrier
            Check(keeper.AttackDamage == attack + 1 && keeper.Health == health + 1, "own secret played");
            End(g);
            Play(p.Opponent, "EX1_287"); // Counterspell
            Check(keeper.AttackDamage == attack + 2 && keeper.Health == health + 2, "opposing secret played");
            End(g);
            Play(p, "CS2_029", p.Opponent.Hero);
            Check(p.Opponent.SecretZone.Count == 0 && p.Opponent.Hero.Damage == 0, "counterspell triggered");
            Check(keeper.AttackDamage == attack + 2 && keeper.Health == health + 2, "secret activation buffed keeper");
        });
        foreach (string brewerId in new[] { "VAN_EX1_049", "VAN_EX1_057" })
        Case(brewerId + "-bounce", () => {
            var p = Match().Player1;
            var target = Summon(p, "CS2_120");
            var bystander = Summon(p, "CS2_182");
            var enemy = Summon(p.Opponent, "CS2_120");
            Play(p, "CS2_046"); // Bloodlust
            Check(target.AttackDamage > target.Card.ATK, "temporary attack buff missing");
            var brewer = Generic.DrawCard(p, Cards.FromId(brewerId));
            var options = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD &&
                t.Source.Id == brewer.Id).ToArray();
            Check(options.All(t => t.Target != null && t.Target.Id != enemy.Id), "enemy bounce offered");
            Check(options.Any(t => t.Target.Id == bystander.Id), "other friendly target missing");
            Check(p.Game.Process(options.First(t => t.Target.Id == target.Id)), "selected bounce rejected");
            var returned = (Minion)p.HandZone.Single();
            Check(returned.Card.Id == target.Card.Id && returned.AttackDamage == target.Card.ATK &&
                p.BoardZone.Contains(bystander) && p.Opponent.BoardZone.Contains(enemy), "returned card or board wrong");
        });
        Case("VAN_EX1_298-end-turn-and-silence", () => {
            var g = Match();
            var p = g.Player1;
            var rag = (Minion)Play(p, "EX1_298");
            rag.IsExhausted = false;
            bool CanAttack() => p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source.Id == rag.Id);
            Check(!CanAttack(), "Ragnaros offered an attack");
            End(g);
            Check(p.Opponent.Hero.Damage == 8, "sole enemy should take eight");
            End(g);
            rag.Silence();
            Check(CanAttack() && g.Process(MinionAttackTask.Any(p, rag, p.Opponent.Hero)), "silenced attack rejected");
            End(g);
            Check(p.Opponent.Hero.Damage == 16, "end-turn trigger survived silence");
        });
        Case("starting-powers", () => {
            var classes = new[] { CardClass.WARRIOR, CardClass.SHAMAN, CardClass.ROGUE, CardClass.PALADIN,
                CardClass.HUNTER, CardClass.DRUID, CardClass.WARLOCK, CardClass.MAGE, CardClass.PRIEST };
            for (int i = 0; i < classes.Length; i++) {
                var p = Match(classes[i]).Player1;
                Check(p.Hero.HeroPower.Card.Id == $"VAN_HERO_0{i+1}bp", "starting power for " + classes[i]);
                Check(p.Game.Process(p.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER)), "use " + classes[i]);
            }
        });
        Case("leeroy", () => {
            var p = Match().Player1; Play(p, "EX1_116");
            Check(p.Opponent.BoardZone.Count == 2 && p.Opponent.BoardZone.All(m => m.Card.Id == "EX1_116t"), "two shared whelps");
        });
        Case("totemic-call", () => {
            var g = Match(CardClass.SHAMAN); var p = g.Player1;
            for (int i = 0; i < 4; i++) {
                Check(g.Process(p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER)), "totem summon");
                End(g); End(g);
            }
            Check(p.BoardZone.Select(m => m.Card.Id).Distinct().Count() == 4 &&
                !p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER), "four distinct totems exhaust power");
        });
        Case("parrot", () => {
            var p = Match().Player1;
            foreach (var prior in p.DeckZone.ToArray()) p.SetasideZone.Add(p.DeckZone.Remove(prior));
            var pirate = Entity.FromCard(p, Cards.FromId("VAN_NEW1_027"), zone:p.DeckZone);
            Play(p, "NEW1_016"); Check(p.HandZone.Contains(pirate), "draw the pirate");
        });
        Case("rock-songs", () => {
            var songs = new HashSet<string>();
            for (int seed = 0; seed < 80 && songs.Count < 3; seed++) {
                var p = Match(seed:seed).Player1; Play(p, "PRO_001");
                Check(p.Opponent.HandZone.Count == 1, "opponent receives a song");
                var song = p.HandZone.Single();
                if (!songs.Add(song.Card.Id)) continue;
                string songId = song.Card.Id;
                p = Game.LoadSnapshot(p.Game.SaveSnapshot()).Player1;
                song = p.HandZone.Single();
                Check(song.Card.Id == songId, "generated song survived snapshot");
                p.UsedMana = 0;
                var action = p.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source == song);
                Check(p.Game.Process(action), "legal song play");
                if (song.Card.Id == "PRO_001b") Check(p.HandZone.Count == 1, "draw a card");
                else if (song.Card.Id == "PRO_001a") Check(p.BoardZone.Count >= 4 && p.BoardZone.Count <= 6, "3-5 summons");
                else Check(song.Card.Id == "VAN_PRO_001c" && p.BoardZone.Count == 2, "one Horde summon");
            }
            Check(songs.Count == 3, "all three songs generated and played");
        });
        Case("charge", () => {
            var g=Match(); var p=g.Player1; var m=Summon(p,"CS2_182"); int atk=m.AttackDamage;
            Play(p,"CS2_103",m);
            Check(m.HasCharge && m.AttackDamage==atk+2 && g.Process(MinionAttackTask.Any(p,m,p.Opponent.Hero)), "charge or hero attack");
        });
        Case("blade-flurry", () => {
            var p=Match().Player1; Play(p,"CS2_106"); var enemy=Summon(p.Opponent,"CS2_182");
            int hp=p.Opponent.Hero.Health, atk=p.Hero.Weapon.AttackDamage;
            Play(p,"CS2_233"); Check(p.Hero.Weapon==null && p.Opponent.Hero.Health==hp-atk && enemy.Damage==atk,"weapon damage");
        });
        Case("arcane-golem", () => {
            var p=Match().Player1; p.Opponent.BaseMana=3; var m=(Minion)Play(p,"EX1_089");
            Check(m.HasCharge && m.AttackDamage==4 && m.Health==2 && p.Opponent.BaseMana==4,"classic stat line and battlecry");
        });
        Case("warsong", () => {
            var p=Match().Player1; Play(p,"EX1_084"); var small=(Minion)Play(p,"CS2_120"); var big=(Minion)Play(p,"CS2_182");
            Check(small.HasCharge && !big.HasCharge,"charge threshold");
        });
        Case("murloc-seer", () => {
            var p=Match().Player1; var ally=Summon(p,"EX1_509"); var enemy=Summon(p.Opponent,"EX1_509"); int hp=enemy.Health;
            var seer=(Minion)Play(p,"EX1_103"); Check(enemy.Health==hp+2 && ally.Health==hp+2 && seer.Health==seer.Card.Health,"both boards");
        });
        Case("preparation", () => {
            var p=Match().Player1; var spell=Generic.DrawCard(p,Cards.FromId("VAN_CS2_029")); int cost=spell.Cost;
            Play(p,"EX1_145"); Check(spell.Cost==cost-3,"discount");
            Check(p.Game.Process(PlayCardTask.Any(p,spell,p.Opponent.Hero)),"discounted spell");
            Check(Generic.DrawCard(p,Cards.FromId("VAN_CS2_029")).Cost==cost,"discount consumed");
        });
        Case("innervate", () => {
            var p=Match().Player1; p.BaseMana=3; Play(p,"EX1_169"); Check(p.RemainingMana==5,"two temporary mana");
        });
        Case("bane", () => {
            var definition = Cards.FromId("VAN_EX1_320");
            var roster = new HashSet<string>("VAN_CS2_059 VAN_CS2_065 VAN_EX1_319 VAN_CS2_064 VAN_EX1_306 VAN_EX1_301".Split(' '));
            Check(roster.SetEquals(definition.Entourage) && definition.Text.Contains("$2"), "historical damage and six-demon pool");
            var p=Match().Player1; var enemy=Summon(p.Opponent,"CS2_120"); Play(p,"EX1_320",enemy);
            Check(p.BoardZone.Count==0 && enemy.Damage==2,"survivor");
            Play(p,"EX1_320",enemy); Check(roster.Contains(p.BoardZone.Single().Card.Id),"classic demon");
        });
        foreach (var (id,atk,hp) in new[] { ("EX1_507",2,1), ("EX1_508",1,0) })
            Case(id, () => {
                var p=Match().Player1; var ally=Summon(p,"EX1_506"); var enemy=Summon(p.Opponent,"EX1_506");
                int a=enemy.AttackDamage,h=enemy.Health; var source=(Minion)Play(p,id);
                Check(enemy.AttackDamage==a+atk && enemy.Health==h+hp && ally.Health==enemy.Health &&
                      source.AttackDamage==source.Card.ATK,"symmetric aura");
                Play(p,"CS2_203",source); Check(enemy.AttackDamage==a && ally.Health==h,"aura removal");
            });
        Case("tidecaller", () => {
            var g=Match(); var p=g.Player1; var m=(Minion)Play(p,"EX1_509"); int a=m.AttackDamage;
            End(g); Play(p.Opponent,"EX1_506"); Check(m.AttackDamage==a+2,"enemy murloc and generated scout");
        });
        Case("bow", () => {
            var g=Match(); var p=g.Player1; var w=(Weapon)Play(p,"EX1_536"); int d=w.Durability;
            End(g); Play(p.Opponent,"EX1_289"); End(g);
            Check(g.Process(HeroAttackTask.Any(p,p.Opponent.Hero)) && w.Durability==d,"enemy secret restores spent durability");
        });
        Case("wrath", () => {
            var p=Match().Player1; var beast=Summon(p.Opponent,"CS2_125"); int a=beast.AttackDamage;
            Play(p,"EX1_549",beast); Check(beast.IsImmune && beast.AttackDamage==a+2,"enemy beast");
        });
        Case("ancient-lore", () => {
            var p=Match().Player1; Play(p,"NEW1_008",choice:1); Check(p.HandZone.Count==2,"draw two");
            p.Hero.Damage=8; Play(p,"NEW1_008",p.Hero,2); Check(p.Hero.Damage==3,"heal five");
        });
        Case("disguise", () => {
            var g=Match(); var p=g.Player1; var m=Summon(p,"CS2_182"); Play(p,"NEW1_014",m); End(g); End(g);
            Check(m.HasStealth,"stealth survived turn cycle");
        });
        Case("force", () => {
            var g=Match(); var p=g.Player1; Play(p,"EX1_571");
            Check(p.UsedMana==6 && p.BoardZone.Count==3 && p.BoardZone.All(m=>m.Card.Id=="VAN_EX1_tk9b" && m.HasCharge),"temporary treants");
            End(g); Check(p.BoardZone.Count==0,"treants expired");
        });
        Case("ysera", () => {
            var g=Match(); var p=g.Player1; Play(p,"EX1_572"); End(g);
            Check(p.HandZone.Single().Card.Id.StartsWith("VAN_DREAM_"),"Classic dream identity");
        });
        Case("jaraxxus", () => {
            var p=Match(CardClass.WARLOCK).Player1; p.Hero.Damage=12; Play(p,"EX1_323");
            Check(p.Hero.Health==15 && p.Hero.HeroPower.Card.Id=="VAN_EX1_tk33" && p.Hero.Weapon.AttackDamage==3,"hero replacement");
        });
        Case("beast", () => {
            var p=Match().Player1; var beast=(Minion)Play(p,"EX1_577"); Play(p,"EX1_622",beast);
            Check(p.Opponent.BoardZone.Single().Card.Id=="VAN_EX1_finkle","opposing deathrattle token");
        });
        Case("illidan", () => {
            var p=Match().Player1; Play(p,"EX1_614"); Play(p,"CS2_120");
            Check(p.BoardZone.Any(m=>m.Card.Id=="EX1_614t"),"shared native token");
        });
        Case("mirror", () => {
            var g=Match(); var p=g.Player1; Play(p,"EX1_294"); End(g); Play(p.Opponent,"CS2_182");
            Check(p.BoardZone.Single().Card.Id=="VAN_CS2_182","copy retains printing");
        });
        Case("claw", () => {
            var p=Match().Player1; Play(p,"EX1_165",choice:1); Play(p,"EX1_165",choice:2);
            Check(p.BoardZone[0].Card.Id=="VAN_EX1_165t1" && p.BoardZone[0].HasCharge &&
                p.BoardZone[1].Card.Id=="VAN_EX1_165t2" && p.BoardZone[1].HasTaunt,"two forms");
        });
        foreach (var id in new[] { "EX1_170","EX1_522" })
            Case(id, () => {
                var g=Match(); var p=g.Player1; var m=(Minion)Play(p,id); var enemy=Summon(p.Opponent,"CS2_182");
                End(g); End(g); Check(g.Process(MinionAttackTask.Any(p,m,enemy)) && !p.Opponent.BoardZone.Contains(enemy),"destroy damaged minion");
            });
    }
}
