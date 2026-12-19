using System;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

public static class ConcessionTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static Game Dead(int turn = 12, CardClass botClass = CardClass.WARRIOR)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig { Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = botClass,
            Player1Deck = deck, Player2Deck = deck.ToList(), StartPlayer = 2, Shuffle = false,
            SkipMulligan = true, History = true, Logging = false, RandomSeed = 8 });
        game.StartGame(); game.Turn = turn;
        game.Player2.Hero.Damage = 26;
        Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.BoardZone);
        return game;
    }
    private static string Willing(NpcProfile profile) => Enumerable.Range(0, 1000).Select(i => "concede-" + i)
        .First(id => MatchRecorder.PersonalityRoll(profile.Version, id, 17, "concede") < profile.Personality.ConcessionWillingness);

    private static Game Blowout()
    {
        var game = Dead();
        SetHealth(game.Player2.Hero, 14);
        SetHealth(game.Player1.Hero, 23);
        // A public Deathrattle does not make the human's board less threatening.
        OnBoard(game.Player1, "EX1_383");
        foreach (var card in game.Player2.HandZone.Skip(2).ToArray())
            game.Player2.SetasideZone.Add(game.Player2.HandZone.Remove(card));
        return game;
    }

    public static void TestTiltChanceRequiresThreatenMockAndWillingness()
    {
        foreach (var profile in NpcCatalog.All)
            Check(NpcConcession.TiltConcessionChance(profile.Personality) == (profile.DisplayName == "ZeeCashh" ? .06 : 0),
                "wrong tilt chance for " + profile.DisplayName);
        var gambler = NpcCatalog.All[2].Personality;
        Check(NpcConcession.TiltConcessionChance(new Personality(0, 0, 0, 0, gambler.Emotes, 0, 0, 12)) == 0,
            "zero willingness still tilted");
        Check(NpcConcession.TiltConcessionChance(null) == 0
            && NpcConcession.TiltConcessionChance(new Personality(0, 0, 0, 0, null, 0, 1, 12)) == 0,
            "missing personality or emote rules enabled tilt");
    }

    public static void TestTiltDecisionRequiresIndependentRollAndCompletedTurn()
    {
        const int index = 17;
        var profile = NpcCatalog.All[2];
        var game = Blowout();
        var ids = Enumerable.Range(0, 1000).Select(i => "tilt-" + i);
        string willing = ids.First(id => MatchRecorder.PersonalityRoll(profile.Version, id, index, "tilt-concede") < .06
            && MatchRecorder.PersonalityRoll(profile.Version, id, index, "concede") >= profile.Personality.ConcessionWillingness);
        string unwilling = ids.First(id => MatchRecorder.PersonalityRoll(profile.Version, id, index, "tilt-concede") >= .06
            && MatchRecorder.PersonalityRoll(profile.Version, id, index, "concede") < profile.Personality.ConcessionWillingness);
        Check(!NpcConcession.IsClearLoss(game, 2) && NpcConcession.IsTiltBlowout(game, 2, 2), "nonlethal blowout fixture");
        Check(NpcConcession.ShouldTiltConcede(game, 2, profile, willing, index, true, true, false)
            && NpcConcession.ShouldTiltConcede(game, 2, profile, willing, index, true, true, false), "qualifying roll was not stable");
        Check(!NpcConcession.ShouldTiltConcede(game, 2, profile, unwilling, index, true, true, false), "tilt roll ignored");
        Check(!NpcConcession.ShouldTiltConcede(game, 2, profile, willing, index, true, false, false), "tilted without a human swing");
        Check(!NpcConcession.ShouldTiltConcede(game, 2, profile, willing, index, true, true, true), "tilted with lethal found");
        Check(!NpcConcession.ShouldTiltConcede(game, 2, profile, willing, index, false, true, false), "tilted before useful sequence ended");
        Check(!NpcConcession.ShouldTiltConcede(game, 2, profile, willing, index, true, true, false, 0)
            && !NpcConcession.IsTiltBlowout(game, 2, 1), "tilt exceeded node budget");
        game.Turn = 11;
        var p = profile.Personality;
        var early = new NpcProfile(profile.Id, profile.Version, profile.DisplayName, profile.DeckId, profile.HeroSkin,
            profile.CardBack, new Personality(0, 0, 0, 0, p.Emotes, 0, p.ConcessionWillingness, 8), profile.Budget, profile.PlanId);
        Check(!NpcConcession.ShouldTiltConcede(game, 2, early, willing, index, true, true, false), "tilted before turn 12");
    }

    public static void TestTiltBlowoutNeedsPublicPressureAndNoDefenses()
    {
        var cases = new (string Name, Action<Game> Change)[]
        {
            ("third bot card", g => Entity.FromCard(g.Player2, Cards.FromId("CS2_182"), zone: g.Player2.HandZone)),
            ("bot minion", g => OnBoard(g.Player2, "CS2_182")),
            ("bot location", g => Entity.FromCard(g.Player2, Cards.FromId("JAIL_877"), zone: g.Player2.BoardZone)),
            ("bot weapon", g => Equip(g.Player2)),
            ("bot secret", g => Entity.FromCard(g.Player2, Cards.FromId("EX1_287"), zone: g.Player2.SecretZone)),
            ("bot immunity", g => g.Player2.Hero.IsImmune = true),
            ("bot stealth", g => g.Player2.Hero.HasStealth = true),
            ("bot Divine Shield", g => g.Player2.Hero.HasDivineShield = true),
            ("unattackable bot hero", g => g.Player2.Hero[GameTag.CANT_BE_ATTACKED] = 1),
            ("bot health floor", g => g.Player2.Hero[GameTag.HEALTH_MINIMUM] = 1),
            ("bot damage modifier", g => g.Player2.Hero[GameTag.INCOMING_DAMAGE_CAP] = 1),
            ("low human health", g => SetHealth(g.Player1.Hero, 14)),
            ("one big minion", g =>
            {
                var human = g.Player1;
                human.SetasideZone.Add(human.BoardZone.Remove(human.BoardZone[1]));
                human.BoardZone[0].AttackDamage = 12;
            }),
            ("nine attack", g => g.Player1.BoardZone[0].AttackDamage = 3),
            ("frozen attacker", g => g.Player1.BoardZone[0].IsFrozen = true),
            ("face blocked", g => g.Player1.BoardZone[0].CantAttackHeroes = true),
            ("outgoing combat modifier", g => g.Player1.BoardZone[0][GameTag.OUTGOING_DAMAGE_ADJUSTMENT] = -1),
            ("insufficient deficit", g => g.Player2.Hero.Armor = 1),
            ("fatigue danger", g => { EmptyDeck(g.Player1); g.Player1.Hero.Fatigue = 5; }),
            ("public shuffle", g => g.Player1.DeckZone.AddGenerated(Cards.FromId("BOT_511t"), g.Player2.Hero, shuffle: true))
        };
        foreach (var scenario in cases)
        {
            var game = Blowout();
            scenario.Change(game);
            Check(!NpcConcession.IsTiltBlowout(game, 2), "tilt accepted " + scenario.Name);
        }

        var dormant = Blowout();
        foreach (string id in new[] { "CS2_182", "EX1_556" })
        {
            var bot = dormant.Player2;
            var minion = OnBoard(bot, id);
            minion[GameTag.DORMANT] = 1;
            Check(bot.BoardZone.Count == 1 && bot.BoardZone.CountInteractable() == 0
                && !NpcConcession.IsTiltBlowout(dormant, 2), "tilt accepted Dormant " + id);
            bot.SetasideZone.Add(bot.BoardZone.Remove(minion));
        }

        var lead = Blowout();
        SetHealth(lead.Player1.Hero, 28);
        SetHealth(lead.Player2.Hero, 18);
        lead.Player1.BoardZone[0].AttackDamage = 6;
        EmptyDeck(lead.Player1);
        Check(NpcConcession.IsTiltBlowout(lead, 2), "twelve attack with ten health lead and safe fatigue rejected");
        lead.Player1.BoardZone[0].AttackDamage--;
        Check(!NpcConcession.IsTiltBlowout(lead, 2), "health lead accepted with eleven attack");
    }

    public static void TestTiltChecksHumanTurnBoundaryEffects()
    {
        foreach (string id in new[] { "NEW1_021", "Mekka1" })
        {
            var game = Blowout();
            var human = game.Player1;
            if (id == "Mekka1")
            {
                EmptyDeck(human);
                human.Hero.Fatigue = 4;
            }
            Check(NpcConcession.IsTiltBlowout(game, 2), "turn-trigger fixture did not qualify: " + id);
            OnBoard(human, id);
            Check(!NpcConcession.IsTiltBlowout(game, 2), "tilt ignored human turn trigger: " + id);
        }

        var buffed = Blowout();
        var player = buffed.Player1;
        var archer = OnBoard(player, "CS2_189");
        OnBoard(player, "CS2_179");
        Generic.AddEnchantmentBlock(buffed, Cards.FromId("CS2_087e"), archer, archer);
        Check(NpcConcession.IsTiltBlowout(buffed, 2), "tilt rejected Battlecry, keyword, permanent buff or Deathrattle");
        new Effect(GameTag.ATK, EffectOperator.ADD, 1).ApplyTo(archer, oneTurnEffect: true);
        Check(!NpcConcession.IsTiltBlowout(buffed, 2), "tilt counted a board with an expiring buff");

        var armed = Blowout();
        Equip(armed.Player1, "LOOT_108");
        Check(!NpcConcession.IsTiltBlowout(armed, 2), "tilt ignored human weapon turn trigger");

        var located = Blowout();
        var location = Cards.FromId("JAIL_877").Clone();
        location.Power = Cards.FromId("NEW1_021").Power;
        Entity.FromCard(located.Player1, location, zone: located.Player1.BoardZone);
        Check(!NpcConcession.IsTiltBlowout(located, 2), "tilt ignored human location turn trigger");
    }

    public static void TestTiltIgnoresHiddenIdentitiesAndLeavesCachesCold()
    {
        var game = Blowout();
        var human = game.Player1;
        var characters = human.BoardZone.Cast<Character>().Concat(new[] { human.Hero, game.Player2.Hero }).ToArray();
        var caches = new[] { "_modifiedATK", "_modifiedHealth", "_modifiedStealth" }
            .Select(name => typeof(Character).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)).ToArray();
        foreach (var character in characters)
            foreach (var cache in caches)
                cache.SetValue(character, null);
        Check(NpcConcession.IsTiltBlowout(game, 2), "cold caches changed tilt result");
        Check(human.HandZone.Count > 0 && human.DeckZone.Count > 0, "missing hidden cards");
        foreach (var card in human.HandZone) card.Card = Cards.FromId("CS2_029");
        foreach (var card in human.DeckZone) card.Card = Cards.FromId("BOT_511t");
        Check(NpcConcession.IsTiltBlowout(game, 2), "tilt read hidden hand or deck identities");
        foreach (var character in characters)
            foreach (var cache in caches)
                Check(cache.GetValue(character) == null, "tilt initialized " + cache.Name);
    }

    public static void TestAllPersonalityFloorsWillingnessAndUsefulSequence()
    {
        foreach (var profile in NpcCatalog.All)
        {
            string id = Willing(profile);
            var game = Dead(profile.Personality.ConcedeFromTurn - 1);
            Check(!NpcConcession.ShouldConcede(game, 2, profile, id, 17, true), profile.Id + " conceded early");
            game.Turn++;
            Check(NpcConcession.ShouldConcede(game, 2, profile, id, 17, true), profile.Id + " failed dead proof");
            Check(!NpcConcession.ShouldConcede(game, 2, profile, id, 17, false), "conceded before useful sequence");
            Check(!NpcConcession.ShouldConcede(game, 2, profile, id, 17, true, 0), "incomplete proof conceded");
            Check(NpcConcession.ShouldConcede(game, 2, profile, id, 17, true), "polling rerolled willingness");
            if (profile.Personality.ConcessionWillingness < 1)
            {
                string unwilling = Enumerable.Range(0, 1000).Select(i => "stay-" + i).First(key =>
                    MatchRecorder.PersonalityRoll(profile.Version, key, 17, "concede") >= profile.Personality.ConcessionWillingness);
                Check(!NpcConcession.ShouldConcede(game, 2, profile, unwilling, 17, true), "willingness ignored");
            }
        }
    }
    public static void TestProofRejectsNearMissHiddenLethalSecretsAndDefenses()
    {
        var game = Dead();
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "plain public board lethal rejected");
        string before = MatchRecorder.Fingerprint(game);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2) && before == MatchRecorder.Fingerprint(game), "proof mutated live state");
        game.Player1.BoardZone[0][GameTag.OUTGOING_DAMAGE_ADJUSTMENT] = -4;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "unmodelled signed outgoing modifier accepted");
        game.Player1.BoardZone[0][GameTag.OUTGOING_DAMAGE_ADJUSTMENT] = 0;
        game.Player2.Hero.Armor = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "armor near miss accepted");
        game.Player2.Hero.Armor = 0;
        game.Player1.BoardZone[0].IsFrozen = true;
        Entity.FromCard(game.Player1, Cards.FromId("CS2_029"), zone: game.Player1.HandZone);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "hidden hand lethal accepted");
        game.Player1.BoardZone[0].IsFrozen = false;
        var secret = Entity.FromCard(game.Player1, Cards.FromId("EX1_287"), zone: game.Player1.SecretZone);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "human secret accepted");
        game.Player1.SecretZone.Remove((Spell)secret);
        var defender = Entity.FromCard(game.Player2, Cards.FromId("CS2_179"), zone: game.Player2.BoardZone);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "unmodelled taunt accepted");
        game.Player2.BoardZone.Remove((Minion)defender);
        game.Player2.Hero.IsImmune = true;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "immune hero accepted");
        game.Player2.Hero.IsImmune = false;
        game.Player2.Hero[GameTag.HEALTH_MINIMUM] = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "health floor accepted");
        game.Player2.Hero[GameTag.HEALTH_MINIMUM] = 0;
        Entity.FromCard(game.Player1, Cards.FromId("EX1_095"), zone: game.Player1.BoardZone);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "unmodelled attack trigger accepted");
    }
    public static void TestProofRejectsHumanFatigueBeforeBoardLethal()
    {
        var game = Dead();
        foreach (var card in game.Player1.DeckZone.ToArray())
        { game.Player1.DeckZone.Remove(card); game.Player1.SetasideZone.Add(card); }
        game.Player1.Hero.Damage = game.Player1.Hero.BaseHealth - 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "conceded a win before human fatigue");
    }

    public static void TestBuiltEngineCarriesSourceIdentity()
    {
        var stamp = typeof(Game).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().SingleOrDefault(a => a.Key == "EngineSourceIdentity")?.Value;
        Check(stamp != null && stamp.Length == 64 && stamp == PlaytestRecord.EngineSourceIdentity,
            "real engine output has no matching source identity stamp");
        string otherTarget = Environment.GetEnvironmentVariable("NPC_ENGINE_NETSTANDARD_OUTPUT");
        if (otherTarget != null)
        {
            var assembly = System.Reflection.Assembly.LoadFile(System.IO.Path.GetFullPath(otherTarget));
            var other = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(a => a.Key == "EngineSourceIdentity").Value;
            Check(other == stamp, "net10.0/netstandard2.1 real build source stamps differ");
        }
    }
    public static void TestEngineConcessionOutcomeAndLegacyResults()
    {
        foreach (var profile in NpcCatalog.All)
        {
            var game = Dead(profile.Personality.ConcedeFromTurn);
            Check(game.Process(ConcedeTask.Any(game.Player2)), "engine rejected bot concession");
            var outcome = MatchOutcome.From(game, false);
            Check(game.State == State.COMPLETE && outcome.Result == "Won" && !outcome.Conceded
                && outcome.Turns == game.Turn, profile.Id + " bot concession became human loss/concession");
        }
        var legacy = Dead();
        foreach (var state in new[] { PlayState.WON, PlayState.LOST, PlayState.TIED, PlayState.PLAYING })
        {
            legacy.Player1.PlayState = state;
            string expected = state == PlayState.WON ? "Won" : state == PlayState.LOST ? "Lost" : state == PlayState.TIED ? "Tied" : null;
            foreach (bool conceded in new[] { false, true })
            {
                var outcome = MatchOutcome.From(legacy, conceded);
                Check(outcome.Result == expected && outcome.Conceded == conceded && outcome.Turns == legacy.Turn,
                    "legacy outcome changed");
            }
        }
        legacy = Dead(); legacy.Process(ConcedeTask.Any(legacy.Player1));
        Check(MatchOutcome.From(legacy, true).Result == "Lost" && MatchOutcome.From(legacy, true).Conceded, "human concession changed");
    }

    private static Minion OnBoard(Controller player, string id) =>
        (Minion)Entity.FromCard(player, Cards.FromId(id), zone: player.BoardZone);

    private static Weapon Equip(Controller player, string id = "CS2_106")
    {
        var weapon = (Weapon)Entity.FromCard(player, Cards.FromId(id));
        player.Hero.AddWeapon(weapon);
        return weapon;
    }

    private static void SetHealth(Hero hero, int health) => hero.Damage = hero.BaseHealth - health;

    private static void EmptyDeck(Controller player)
    {
        foreach (var card in player.DeckZone.ToArray())
            player.SetasideZone.Add(player.DeckZone.Remove(card));
    }

    private static Game Exhausted(int health = 1, int fatigue = 0, CardClass botClass = CardClass.WARRIOR)
    {
        var game = Dead(botClass: botClass);
        var bot = game.Player2;
        var human = game.Player1;
        foreach (var minion in human.BoardZone.ToArray())
            human.SetasideZone.Add(human.BoardZone.Remove(minion));
        foreach (var card in bot.HandZone.ToArray())
            bot.SetasideZone.Add(bot.HandZone.Remove(card));
        EmptyDeck(bot);
        SetHealth(bot.Hero, health);
        bot.Hero.Fatigue = fatigue;
        return game;
    }

    public static void TestRealCardTextBuffsAndPlainNonTaunt()
    {
        var game = Dead();
        var human = game.Player1;
        var archer = OnBoard(human, "CS2_189");
        var taunt = OnBoard(human, "CS2_179");
        var harpy = OnBoard(human, "EX1_033");
        OnBoard(game.Player2, "CS2_182");
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(game, Cards.FromId("CS2_087e"), archer, archer);
        Check(new[] { archer, taunt, harpy }.All(m => !string.IsNullOrWhiteSpace(m.Card.Text))
            && archer.AttackDamage == 4 && archer.AppliedEnchantments.Count == 1, "real buff/text fixture broken");
        SetHealth(game.Player2.Hero, 19);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "buffed Battlecry, keyword and Windfury lethal rejected");
        game.Player2.Hero.Armor = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "Windfury/buff near miss accepted");
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2, 2), "human board scan exceeded budget");
    }

    public static void TestTauntTradesUseShieldPoisonRebornAndTradeOnlyHelpers()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        var shieldmasta = OnBoard(bot, "CS2_179");
        var helper = OnBoard(human, "CS2_189");
        helper.CantAttackHeroes = true;
        helper.Poisonous = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "poison trade-only helper could not clear Taunt");

        shieldmasta.HasDivineShield = true;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "poison bypassed Divine Shield");
        var shieldBreaker = OnBoard(human, "CS2_179");
        shieldBreaker.CantAttackHeroes = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "solver missed shield breaker before poison");
        shieldmasta[GameTag.REBORN] = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "reborn Taunt ignored");
        shieldBreaker.HasWindfury = true;
        shieldBreaker.HasDivineShield = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "surviving shield breaker could not clear reborn Taunt");
        shieldBreaker.HasDivineShield = false;
        shieldmasta.Poisonous = true;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "poisonous retaliation left a dead helper's swing");
        shieldBreaker[GameTag.IMMUNE_WHILE_ATTACKING] = 1;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "immune helper lost its second swing");
    }

    public static void TestWindfuryTradeMustSurviveAndSearchHasBudget()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        human.SetasideZone.Add(human.BoardZone.Remove(human.BoardZone[0]));
        var harpy = OnBoard(human, "EX1_033");
        var taunt = OnBoard(bot, "CS2_179");
        taunt.Damage = 1;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "surviving Harpy could not trade and go face");
        taunt.AttackDamage = harpy.Health;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "dead Harpy attacked again");
        harpy[GameTag.MEGA_WINDFURY] = 1;
        harpy[GameTag.IMMUNE_WHILE_ATTACKING] = 1;
        taunt.HasDivineShield = true;
        taunt[GameTag.REBORN] = 1;
        taunt.Damage = 0;
        SetHealth(bot.Hero, 3);
        Equip(human);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "four swings could not open face for weapon");
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2, 1), "combat proof exceeded state budget");
    }

    public static void TestIllusionCannotTradeAndThenAttackAfterTakingDamage()
    {
        var game = Exhausted(4);
        var harpy = OnBoard(game.Player1, "EX1_033");
        OnBoard(game.Player2, "CS2_179").Damage = 1;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "ordinary Harpy should survive the trade");

        Enchantment.GetInstance(game.Player1, harpy, harpy, Cards.FromId("EDR_780e1"));
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "possible Illusion survived positive retaliation");
        harpy.HasDivineShield = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "shielded Illusion should survive the trade");
    }

    public static void TestTauntRetaliationCanFreezeOrHeal()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        human.SetasideZone.Add(human.BoardZone.Remove(human.BoardZone[0]));
        var harpy = OnBoard(human, "EX1_033");
        var elemental = OnBoard(bot, "CS2_033");
        elemental.HasTaunt = true;
        elemental.Damage = 2;
        Check(elemental.Freeze && !NpcConcession.ProvesPublicBoardLethal(game, 2), "freezing Taunt let Harpy attack again");
        harpy.HasDivineShield = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "shielded Harpy wrongly frozen");
        elemental.HasLifeSteal = true;
        harpy.HasDivineShield = false;
        harpy.AttackDamage = 8;
        var yeti = OnBoard(human, "CS2_182");
        yeti.CantAttackHeroes = true;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "unmodelled lifesteal Taunt accepted");
    }

    public static void TestWeaponsAndDefensiveBoardEffects()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        var axe = Equip(human);
        var sheathed = Equip(bot);
        SetHealth(bot.Hero, 7);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "plain weapon lethal with sheathed bot weapon rejected");
        human.Hero.IsFrozen = true;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "frozen hero swung weapon");
        human.Hero.IsFrozen = false;
        axe.IsWindfury = true;
        SetHealth(bot.Hero, 10);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "two weapon swings rejected");
        axe.Damage = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "weapon attacked beyond its durability");
        SetHealth(bot.Hero, 7);
        foreach (var tag in new[] { (GameTag)31370, (GameTag)31367 })
        {
            sheathed[tag] = 1;
            Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "defensive weapon tag accepted: " + tag);
            sheathed[tag] = 0;
        }
        foreach (string id in new[] { "EX1_402", "EX1_162", "EX1_556", "LOE_119", "AT_124" })
        {
            var defender = OnBoard(bot, id);
            Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "defensive card accepted: " + id);
            bot.SetasideZone.Add(bot.BoardZone.Remove(defender));
        }
    }

    public static void TestHumanFatigueSurvivalAndIncomingModifiers()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        EmptyDeck(human);
        human.Hero.Fatigue = 1;
        SetHealth(human.Hero, 20);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "safe empty human deck prevented lethal proof");
        SetHealth(human.Hero, 1);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "human died to fatigue before lethal");
        SetHealth(human.Hero, 20);
        human.Hero.NativeTags[GameTag.INCOMING_DAMAGE_ADJUSTMENT] = 30;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "signed fatigue modifier ignored");
        human.Hero.NativeTags.Remove(GameTag.INCOMING_DAMAGE_ADJUSTMENT);
        bot.Hero.NativeTags[GameTag.INCOMING_COMBAT_DAMAGE_MULTIPLIER] = 2;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "combat damage multiplier ignored");
    }

    public static void TestPublicCurseOfRafaamBlocksLethalWithoutReadingHand()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        foreach (var card in human.HandZone.ToArray())
            human.SetasideZone.Add(human.HandZone.Remove(card));
        SetHealth(human.Hero, 2);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "low-health control should have lethal");

        bot.BaseMana = 10;
        var spell = Entity.FromCard(bot, Cards.FromId("LOE_007"), zone: bot.HandZone);
        Check(game.Process(PlayCardTask.Spell(bot, spell)), "Curse of Rafaam cast failed");
        var cursed = human.HandZone.Last();
        Check(cursed.Card.Id == "LOE_007t" && human.HandZone.Count == 1 && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "Cursed! damage should kill the human before attacking");
        var fair = game.CloneExact();
        fair.ProjectHistoryForFairView(2);
        Check(!NpcConcession.ProvesPublicBoardLethal(fair, 2), "fair history lost the public curse cast");
        cursed.Card = Cards.FromId("CS2_182");
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "proof read the hidden replacement identity");
        cursed.Card = Cards.FromId("LOE_007t");

        SetHealth(human.Hero, 3);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "human with 1 card in hand survives 2 curse damage at 3 HP");
        Entity.FromCard(human, Cards.FromId("CS2_182"), zone: human.HandZone);
        Check(human.HandZone.Count == 2 && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "2 cards in hand after Rafaam conservatively threaten 4 curse damage (Chameleos/Shadow/Azalina/Finley/copies)");
        SetHealth(human.Hero, 5);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "5 HP survives 2 * 2 curse damage");
        EmptyDeck(human);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "4 curse damage plus 1 fatigue kills at 5 HP");
        foreach (var card in human.HandZone.ToArray())
            human.SetasideZone.Add(human.HandZone.Remove(card));
        SetHealth(human.Hero, 2);
        Check(human.HandZone.Count == 0 && NpcConcession.ProvesPublicBoardLethal(game, 2),
            "empty human hand cannot take Cursed! damage even after Rafaam");

        // Human casting Curse of Rafaam / bot holding Cursed! / Azalina+Finley shuffling bot's hand away:
        // once LOE_007 appears in public history, 2 * handCount holds across both live and fair-projected history.
        var exposed = Dead();
        SetHealth(exposed.Player1.Hero, 3);
        exposed.CurrentPlayer = exposed.Player1;
        exposed.Player1.BaseMana = 10;
        var humanRafaam = Entity.FromCard(exposed.Player1, Cards.FromId("LOE_007"), zone: exposed.Player1.HandZone);
        Check(exposed.Process(PlayCardTask.Spell(exposed.Player1, humanRafaam)), "human Rafaam cast failed");
        exposed.CurrentPlayer = exposed.Player2;
        foreach (var card in exposed.Player2.HandZone.ToArray())
            exposed.Player2.DeckZone.Add(exposed.Player2.HandZone.Remove(card));
        Check(exposed.Player2.HandZone.Count == 0 && exposed.Player1.HandZone.Count >= 2
            && !NpcConcession.ProvesPublicBoardLethal(exposed, 2),
            "prior curse exposure must remain bounded by 2 * handCount even after bot hand is shuffled away");
        var fairExposed = exposed.CloneExact();
        fairExposed.ProjectHistoryForFairView(2);
        Check(!NpcConcession.ProvesPublicBoardLethal(fairExposed, 2),
            "fair-projected history must preserve conservative 2 * handCount curse bound");

        // Private CardTransferredFact to the human (e.g. Chronogor) must not leak hidden card identities.
        var profile = NpcCatalog.All[0];
        string willing = Willing(profile);
        foreach (string transferredId in new[] { "LOE_007", "EX1_058" })
        {
            var transferGame = Dead();
            var transferHuman = transferGame.Player1;
            var transferBot = transferGame.Player2;
            foreach (var card in transferHuman.HandZone.ToArray())
                transferHuman.SetasideZone.Add(transferHuman.HandZone.Remove(card));
            EmptyDeck(transferBot);
            Entity.FromCard(transferBot, Cards.FromId("CS2_200"), zone: transferBot.DeckZone);
            Entity.FromCard(transferBot, Cards.FromId("CS2_200"), zone: transferBot.DeckZone);
            Entity.FromCard(transferBot, Cards.FromId(transferredId), zone: transferBot.DeckZone);
            Entity.FromCard(transferBot, Cards.FromId("CS2_172"), zone: transferBot.DeckZone);
            SetHealth(transferHuman.Hero, 2);
            transferBot.BaseMana = 10;
            var chronogor = Entity.FromCard(transferBot, Cards.FromId("TIME_032"), zone: transferBot.HandZone);
            Check(transferGame.Process(PlayCardTask.Minion(transferBot, chronogor, 0)), "Chronogor play failed");
            Check(transferGame.HistoryFacts.Records.OfType<CardTransferredFact>()
                .Any(f => f.ControllerId == transferHuman.Id && f.DefinitionKnown && f.DbfId == Cards.FromId(transferredId).AssetId),
                "expected hidden CardTransferredFact for " + transferredId);
            var fairTransfer = transferGame.CloneExact();
            fairTransfer.ProjectHistoryForFairView(2);
            Check(NpcConcession.ProvesPublicBoardLethal(transferGame, 2)
                && NpcConcession.ProvesPublicBoardLethal(fairTransfer, 2)
                && NpcConcession.ShouldConcede(transferGame, 2, profile, willing, 17, true)
                && NpcConcession.ShouldConcede(fairTransfer, 2, profile, willing, 17, true),
                "hidden transfer parity broken for " + transferredId);
        }
    }

    public static void TestFullBoardTauntRejectsPendingDeferredSummon()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        OnBoard(human, "CS2_182");
        OnBoard(human, "CS2_182");
        var taunt = OnBoard(bot, "CS2_179");
        taunt.Damage = 1; // 3/4 Taunt cleared by one 4/5 Yeti, leaving 8 face damage >= 4 HP.
        for (int i = 0; i < 6; i++) OnBoard(bot, "CS2_182");
        Check(bot.BoardZone.IsFull && bot.DeckZone.Count > 0 && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "full bot board with non-empty bot deck must conservatively block Taunt trades without inspecting deck");
        EmptyDeck(bot);
        Check(bot.BoardZone.IsFull && NpcConcession.ProvesPublicBoardLethal(game, 2),
            "full bot board with empty deck and no deferred hand summons should prove lethal");
        var deferred = Entity.FromCard(bot, Cards.FromId("CS2_179"), zone: bot.HandZone);
        deferred[SwapRules.PendingSummon] = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2),
            "full-board Taunt trade releasing a PendingSummon minion in bot hand must block lethal");
    }

    public static void TestFullHumanHandOverdrawAndPendingBotHandDiscards()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        while (!human.HandZone.IsFull)
            Entity.FromCard(human, Cards.FromId("CS2_182"), zone: human.HandZone);
        Check(human.HandZone.IsFull && human.DeckZone.Count > 0 && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "full human hand overdraw could burn IMPFERNAL! and must block lethal");
        EmptyDeck(human);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "full human hand with empty deck cannot overdraw");

        foreach (bool burning in new[] { false, true })
        {
            var lethal = Dead();
            var tilt = Blowout();
            foreach (var g in new[] { lethal, tilt })
            {
                while (g.Player2.HandZone.Count > 1)
                    g.Player2.SetasideZone.Add(g.Player2.HandZone.Remove(0));
                var card = Entity.FromCard(g.Player2, Cards.FromId("JAIL_398"), zone: g.Player2.HandZone);
                Check(g == lethal ? NpcConcession.ProvesPublicBoardLethal(g, 2) : NpcConcession.IsTiltBlowout(g, 2),
                    "unmarked bot hand card within hand cap should still qualify before marking");
                if (burning) HandTimelineRules.Ignite(g.Player2.Hero, card);
                else TemporaryRules.Make(card);
            }
            Check(!NpcConcession.ProvesPublicBoardLethal(lethal, 2) && !NpcConcession.IsTiltBlowout(tilt, 2),
                (burning ? "burning" : "temporary") + " bot hand card must block concession before turn-end discard");
        }
    }

    public static void TestControllerResurrectionGrantBlocksAllProofs()
    {
        var lethal = Dead();
        var exhausted = Exhausted();
        var tilt = Blowout();
        Check(NpcConcession.ProvesPublicBoardLethal(lethal, 2) && NpcConcession.ProvesExhaustedLoss(exhausted, 2)
            && NpcConcession.IsTiltBlowout(tilt, 2), "resurrection control fixtures should qualify");
        foreach (var g in new[] { lethal, exhausted, tilt })
        {
            var grant = Enchantment.GetInstance(g.Player2, g.Player2.Hero, g.Player2, Cards.FromId("TIME_618e"));
            Check(g.Player2.AppliedEnchantments.Contains(grant), "Husk resurrection grant missing");
        }
        Check(!NpcConcession.ProvesPublicBoardLethal(lethal, 2) && !NpcConcession.ProvesExhaustedLoss(exhausted, 2)
            && !NpcConcession.IsTiltBlowout(tilt, 2), "Husk TIME_618e resurrection grant must block all three proofs");
    }

    public static void TestRebornTauntRejectsKhadgarColossalAndEntrySetters()
    {
        var game = Dead();
        var human = game.Player1;
        var bot = game.Player2;
        var helper1 = OnBoard(human, "CS2_182");
        var helper2 = OnBoard(human, "CS2_182");
        var taunt = OnBoard(bot, "CS2_179");
        taunt[GameTag.REBORN] = 1;
        taunt.Damage = 4; // 3/1 Reborn Taunt: 2 hits clear it, leaving 4 face damage = lethal.
        Check(helper1 != null && helper2 != null && NpcConcession.ProvesPublicBoardLethal(game, 2),
            "plain Reborn Taunt control should prove lethal");

        var khadgar = OnBoard(bot, "DAL_575");
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "Khadgar doubling Reborn should block lethal");
        bot.SetasideZone.Add(bot.BoardZone.Remove(khadgar));
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "removing Khadgar should restore lethal");

        var entryBuff = Enchantment.GetInstance(bot, bot.Hero, bot, Cards.FromId("CS2_087e"));
        Check(bot.AppliedEnchantments.Contains(entryBuff) && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "controller enchantment alongside Reborn Taunt should block lethal");
        bot.AppliedEnchantments.Remove(entryBuff);

        bot.SetasideZone.Add(bot.BoardZone.Remove(taunt));
        var colossal = OnBoard(bot, "CATA_153");
        colossal.HasTaunt = true;
        colossal[GameTag.REBORN] = 1;
        colossal.Damage = colossal.BaseHealth - 1;
        Check(colossal.Card.ColossalAppendageIds?.Count > 0 && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "Reborn Colossal summoning appendages should block lethal");
    }

    public static void TestDamageReplacementHumanWeaponAndTemporusFlag()
    {
        var game = Dead();
        SetHealth(game.Player2.Hero, 5);
        var weapon = Equip(game.Player1);
        weapon.AttackDamage = 1;
        weapon.Durability = 1;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "plain human weapon should supply 5th lethal damage");
        weapon[CombatRules.ReplaceHeroDamage] = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "damage-replacement human weapon should not project face attack");
        weapon[CombatRules.ReplaceHeroDamage] = 0;
        weapon[CombatRules.HalveHeroDamage] = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "damage-halving human weapon should not project face attack");

        foreach (bool botSeat in new[] { true, false })
        {
            var exhausted = Exhausted();
            var lethal = Dead();
            var tilt = Blowout();
            foreach (var g in new[] { exhausted, lethal, tilt })
                (botSeat ? g.Player2 : g.Player1).TemporusFlag = true;
            Check(!NpcConcession.ProvesExhaustedLoss(exhausted, 2) && !NpcConcession.ProvesPublicBoardLethal(lethal, 2)
                && !NpcConcession.IsTiltBlowout(tilt, 2), "pending TemporusFlag must block all concession proofs");
        }
    }

    public static void TestOldGodAndLivingPlagueFaceDamage()
    {
        var game = Dead();
        SetHealth(game.Player2.Hero, 12);
        var cthun = OnBoard(game.Player1, "BE_013");
        Check(OldGodRules.BlocksAttack(cthun) && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "C'Thun attacked with unused abilities");
        cthun[(GameTag)32700] = 15;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "C'Thun with all abilities spent could not attack");
        game.Player1.SetasideZone.Add(game.Player1.BoardZone.Remove(cthun));

        var plague = OnBoard(game.Player1, "JAIL_443");
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "Living Plague's Blights counted as face damage");
        plague.IsSilenced = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "silenced Living Plague could not deal face damage");
    }

    public static void TestLightcallerContributesNoLethalDamage()
    {
        var game = Dead();
        SetHealth(game.Player2.Hero, 8);
        var weapon = Equip(game.Player1, "BE_000");
        Check(weapon.AttackDamage == 4 && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "Lightcaller dealt lethal despite healing the defender");
        SetHealth(game.Player2.Hero, 4);
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "minion could not go face without Lightcaller");
    }

    public static void TestBoardDamageProvidersAndUnattackableTaunt()
    {
        var game = Exhausted(4);
        var harpy = OnBoard(game.Player1, "EX1_033");
        harpy.Damage = 2;
        var taunt = OnBoard(game.Player2, "UNG_208t");
        taunt.HasTaunt = true;
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2), "Harpy should survive a plain Rock Elemental");
        foreach (var owner in new[] { game.Player2, game.Player1 })
        {
            var bralma = OnBoard(owner, "TLC_228");
            Check(!bralma.HasTaunt && !NpcConcession.ProvesPublicBoardLethal(game, 2),
                "non-Taunt Bralma's board-wide damage modifier ignored");
            owner.SetasideZone.Add(owner.BoardZone.Remove(bralma));
        }
        taunt[GameTag.CANT_BE_ATTACKED] = 1;
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2), "unattackable Taunt let Harpy go face");
    }

    public static void TestImminentFatigueStillChecksPublicEffectsAndBudget()
    {
        var game = Exhausted();
        var human = game.Player1;
        foreach (string id in new[] { "NEW1_021", "CFM_120", "Mekka1" })
        {
            var minion = OnBoard(human, id);
            Check(!NpcConcession.ProvesExhaustedLoss(game, 2), id + " skipped before fatigue shortcut");
            human.SetasideZone.Add(human.BoardZone.Remove(minion));
        }
        var secret = (Spell)Entity.FromCard(human, Cards.FromId("EX1_287"), zone: human.SecretZone);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "secret skipped before fatigue shortcut");
        human.SetasideZone.Add(human.SecretZone.Remove(secret));

        var location = Cards.FromId("JAIL_877").Clone();
        location.Power = Cards.FromId("NEW1_021").Power;
        var actor = (BoardObject)Entity.FromCard(human, location, zone: human.BoardZone);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "location trigger skipped before fatigue shortcut");
        human.SetasideZone.Add(human.BoardZone.Remove(actor));

        OnBoard(human, "CS2_182");
        OnBoard(human, "CS2_182");
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2, 1)
            && NpcConcession.ProvesExhaustedLoss(game, 2, 2), "fatigue shortcut ignored scan budget or safe board");
        Equip(human, "EX1_536");
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "weapon trigger skipped before fatigue shortcut");
    }

    public static void TestEmptyDeckFatigueRaceModelsTurnOrderAndArmor()
    {
        var game = Exhausted(30);
        EmptyDeck(game.Player1);
        game.Player1.Hero.Fatigue = 7;
        OnBoard(game.Player1, "CS2_182").AttackDamage = 6;
        Check(!NpcConcession.IsClearLoss(game, 2), "board pressure conceded a winning fatigue race");

        game = Exhausted(4);
        EmptyDeck(game.Player1);
        SetHealth(game.Player1.Hero, 10);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "future Armor Up! or human-first draw ignored");
        SetHealth(game.Player2.Hero, 2);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2, 2)
            && NpcConcession.ProvesExhaustedLoss(game, 2, 3), "bounded race failed to prove bot dies on third draw");
    }

    public static void TestShortHumanDeckCanLoseFatigueRaceAgainstFireblast()
    {
        var game = Exhausted(15, botClass: CardClass.MAGE);
        var human = game.Player1;
        while (human.DeckZone.Count > 1)
            human.SetasideZone.Add(human.DeckZone.Remove(0));
        human.Hero.Fatigue = 4;
        SetHealth(human.Hero, 10);
        var yeti = OnBoard(human, "CS2_182");
        yeti.AttackDamage = 6;
        yeti.Damage = 4;
        Check(!NpcConcession.IsClearLoss(game, 2), "one safe draw concealed a losing fatigue race");

        game.Player2.Hero.Fatigue = 6;
        Check(NpcConcession.ProvesExhaustedLoss(game, 2), "one safe draw should buy time for the bot to fatigue first");

        human.SetasideZone.Add(human.BoardZone.Remove(yeti));
        SetHealth(human.Hero, 20);
        human.Hero.Fatigue = 15;
        SetHealth(game.Player2.Hero, 12);
        game.Player2.Hero.Fatigue = 4;
        Check(human.HandZone.Count >= 3 && !NpcConcession.ProvesExhaustedLoss(game, 2),
            "card lead should not conceal a losing fatigue race");
    }

    public static void TestPublicShuffleDefersConcessionWithoutReadingDeckIdentities()
    {
        foreach (string id in new[] { "BOT_511t", "GVG_056t", "JAIL_443t" })
        {
            var game = Exhausted();
            var human = game.Player1;
            SetHealth(game.Player2.Hero, 4);
            game.Player2.Hero.Fatigue = 3;
            OnBoard(human, "CS2_182");
            Check(NpcConcession.ProvesPublicBoardLethal(game, 2) && NpcConcession.ProvesExhaustedLoss(game, 2),
                "control loss rejected before public shuffle");
            var shuffled = human.DeckZone.AddGenerated(Cards.FromId(id), game.Player2.Hero, shuffle: true);
            Check(shuffled != null && !NpcConcession.ProvesPublicBoardLethal(game, 2)
                && !NpcConcession.ProvesExhaustedLoss(game, 2), "public shuffle failed to block proof for " + id);
            shuffled.Card = Cards.FromId("CS2_182");
            Check(!NpcConcession.IsClearLoss(game, 2), "shuffle guard read the hidden replacement identity");
            EmptyDeck(human);
            Check(NpcConcession.ProvesPublicBoardLethal(game, 2) && NpcConcession.ProvesExhaustedLoss(game, 2),
                "old shuffle prevented proof with no deck remaining");
        }
    }

    public static void TestPublicFixedDeckInsertionDefersConcession()
    {
        var game = Exhausted(4, 3);
        var human = game.Player1;
        OnBoard(human, "CS2_182");
        Check(NpcConcession.ProvesPublicBoardLethal(game, 2) && NpcConcession.ProvesExhaustedLoss(game, 2),
            "control loss rejected before insertion");
        var inserted = human.DeckZone.AddGenerated(Cards.FromId("BOT_511t"), game.Player2.Hero);
        Check(inserted != null && !game.HistoryFacts.Records.OfType<ShuffleOperationFact>().Any(),
            "fixed insertion fixture unexpectedly shuffled");
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2) && !NpcConcession.ProvesExhaustedLoss(game, 2),
            "deck entry without a shuffle should block both proofs");
        inserted.Card = Cards.FromId("CS2_182");
        Check(!NpcConcession.IsClearLoss(game, 2), "deck entry guard read the hidden replacement identity");
    }

    public static void TestAurasAndQuestsOccupySecretSlotsForAllProofs()
    {
        foreach (string id in new[] { "TIME_700", "UNG_116" })
        foreach (int seat in new[] { 1, 2 })
        {
            var lethal = Dead();
            var exhausted = Exhausted();
            var tilt = Blowout();
            Check(NpcConcession.ProvesPublicBoardLethal(lethal, 2) && NpcConcession.ProvesExhaustedLoss(exhausted, 2)
                && NpcConcession.IsTiltBlowout(tilt, 2), "secret-slot control fixtures should qualify");
            foreach (var game in new[] { lethal, exhausted, tilt })
            {
                var owner = seat == 1 ? game.Player1 : game.Player2;
                Entity.FromCard(owner, Cards.FromId(id), zone: owner.SecretZone);
                Check(owner.SecretZone.Count == 0 && owner.SecretZone.OccupiedSecretSlots == 1,
                    id + " should occupy a slot outside the ordinary secret count");
            }
            Check(!NpcConcession.ProvesPublicBoardLethal(lethal, 2) && !NpcConcession.ProvesExhaustedLoss(exhausted, 2)
                && !NpcConcession.IsTiltBlowout(tilt, 2), id + " should block proofs for seat " + seat);
        }
    }

    public static void TestScheduledHandReturnsBlockExhaustedAndTiltConcessions()
    {
        foreach (bool runi in new[] { true, false })
        foreach (var game in new[] { Exhausted(), Blowout() })
        {
            var bot = game.Player2;
            bool exhausted = bot.DeckZone.Count == 0;
            Check(exhausted ? NpcConcession.ProvesExhaustedLoss(game, 2) : NpcConcession.IsTiltBlowout(game, 2),
                "scheduled return control should qualify");
            Entity.FromCard(bot, Cards.FromId("CS2_182"), zone: bot.HandZone);
            var source = Entity.FromCard(bot, Cards.FromId(runi ? "TIME_EVENT_998" : "TIME_706"));
            if (runi) HandTimelineRules.SendMinions(source);
            else TemporaryRules.SwapStartingHand(source);
            foreach (var card in bot.HandZone.ToArray())
                bot.SetasideZone.Add(bot.HandZone.Remove(card));
            string marker = runi ? "TIME_EVENT_998e1" : "TIME_706e3";
            Check(bot.HandZone.Count == 0 && bot.AppliedEnchantments.Any(e => e.Card.Id == marker),
                marker + " schedule fixture should have an empty hand");
            Check(exhausted ? !NpcConcession.ProvesExhaustedLoss(game, 2) : !NpcConcession.IsTiltBlowout(game, 2),
                marker + " scheduled return should block concession");
        }
    }

    public static void TestPendingDrawBacklogBlocksExhaustedAndTiltConcessions()
    {
        foreach (var game in new[] { Exhausted(), Blowout() })
        {
            var bot = game.Player2;
            var source = Entity.FromCard(bot, Cards.FromId("JAIL_509"));
            var backlog = Enchantment.GetInstance(bot, source, bot, Cards.FromId("JAIL_509e"));
            bool exhausted = bot.DeckZone.Count == 0;
            Check(exhausted ? NpcConcession.ProvesExhaustedLoss(game, 2) : NpcConcession.IsTiltBlowout(game, 2),
                "empty draw backlog should allow concession");
            backlog[GameTag.TAG_SCRIPT_DATA_NUM_2] = 1;
            Check(exhausted ? !NpcConcession.ProvesExhaustedLoss(game, 2) : !NpcConcession.IsTiltBlowout(game, 2),
                "retained card should block concession");
        }
    }

    public static void TestOnlyBaseHeroPowerAndNoPartner()
    {
        var game = Exhausted();
        var bot = game.Player2;
        bot.Hero.HeroPower.Card = Cards.FromId("HERO_01bp");
        Check(NpcConcession.ProvesExhaustedLoss(game, 2), "exact base hero power rejected");
        var upgraded = Cards.FromId("AT_132_WARRIOR").Clone();
        typeof(Card).GetProperty(nameof(Card.Id)).SetValue(upgraded, "HERO_01bp2");
        bot.Hero.HeroPower.Card = upgraded;
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "upgraded HERO_ power passed as base power");
        bot.Hero.HeroPower.Card = Cards.FromId("HERO_01bp");
        var extra = BasicHeroPowerRules.InstallSecondary(bot, bot.Hero, "CS2_034");
        Check(extra != null && bot.SecondaryHeroPower == extra && !NpcConcession.ProvesExhaustedLoss(game, 2),
            "second hero power ignored");

        game = Dead();
        game.Player2.Hero.Card = Cards.FromId("LOOTA_BOSS_15h");
        Check(BossRules.CanSwapPartner(game.Player2) && !NpcConcession.ProvesPublicBoardLethal(game, 2),
            "standalone proof ignored a boss partner");
    }

    public static void TestProofsDoNotFillLiveCharacterCaches()
    {
        var lethal = Dead();
        OnBoard(lethal.Player1, "EX1_033");
        OnBoard(lethal.Player2, "CS2_179");
        var exhausted = Exhausted(4, 3);
        OnBoard(exhausted.Player1, "CS2_189");
        var tilt = Blowout();
        var caches = new[] { "_modifiedATK", "_modifiedHealth", "_modifiedStealth" }
            .Select(name => typeof(Character).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)).ToArray();
        var opponentCache = typeof(Controller).GetField("_opponent", BindingFlags.Instance | BindingFlags.NonPublic);
        var enchantmentTarget = typeof(Enchantment).GetField("_target", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var game in new[] { lethal, exhausted, tilt })
        {
            var dummy = Entity.FromCard(game.Player1, Cards.FromId("CS2_231"), zone: game.Player1.SetasideZone);
            var coldEnchant = Enchantment.GetInstance(game.Player1, dummy, dummy, Cards.FromId("CS2_087e"));
            game.OneTurnEffectEnchantments.Add(coldEnchant);
            enchantmentTarget.SetValue(coldEnchant, null);
            var characters = game.Player1.BoardZone.Concat(game.Player2.BoardZone).Cast<Character>()
                .Concat(new[] { game.Player1.Hero, game.Player2.Hero }).ToArray();
            foreach (var character in characters)
                foreach (var cache in caches)
                    cache.SetValue(character, null);
            opponentCache.SetValue(game.Player1, null);
            opponentCache.SetValue(game.Player2, null);
            Check(NpcConcession.ProvesPublicBoardLethal(game, 2) == (game == lethal)
                && NpcConcession.ProvesExhaustedLoss(game, 2) == (game == exhausted)
                && NpcConcession.IsClearLoss(game, 2) == (game != tilt)
                && NpcConcession.IsTiltBlowout(game, 2) == (game == tilt), "cold caches changed proof outcome");
            Check(opponentCache.GetValue(game.Player1) == null && opponentCache.GetValue(game.Player2) == null,
                "proof initialized opponent cache");
            Check(enchantmentTarget.GetValue(coldEnchant) == null, "proof initialized enchantment target cache");
            foreach (var character in characters)
                foreach (var cache in caches)
                    Check(cache.GetValue(character) == null, "proof initialized " + cache.Name);
        }

        // Also verify a matching one-turn enchantment blocks lethal without hydrating _target.
        var oneTurn = Dead();
        var attacker = oneTurn.Player1.BoardZone[0];
        var activeEnchant = Enchantment.GetInstance(oneTurn.Player1, attacker, attacker, Cards.FromId("CS2_087e"));
        oneTurn.OneTurnEffectEnchantments.Add(activeEnchant);
        enchantmentTarget.SetValue(activeEnchant, null);
        Check(!NpcConcession.ProvesPublicBoardLethal(oneTurn, 2), "matching cold one-turn enchantment did not block lethal");
        Check(enchantmentTarget.GetValue(activeEnchant) == null, "matching one-turn check hydrated enchantment target cache");
    }

    public static void TestExhaustedLossFatigueBoardPressureAndCardLead()
    {
        var game = Exhausted(4, 3);
        Check(!NpcConcession.ProvesPublicBoardLethal(game, 2) && NpcConcession.IsClearLoss(game, 2)
            && NpcConcession.ProvesExhaustedLoss(game, 2), "imminent fatigue loss rejected");
        game.Player2.Hero.Armor = 1;
        SetHealth(game.Player1.Hero, 10);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "armor and small health lead still yielded exhausted loss");

        game = Exhausted(15);
        var harpy = OnBoard(game.Player1, "EX1_033");
        Check(NpcConcession.ProvesExhaustedLoss(game, 2), "public Windfury pressure rejected");
        harpy.IsFrozen = true;
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "frozen minion counted as pressure");
        harpy.IsFrozen = false;
        var archer = OnBoard(game.Player1, "CS2_189");
        archer.CantAttackHeroes = true;
        SetHealth(game.Player2.Hero, 16);
        SetHealth(game.Player1.Hero, 15);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "pressure accepted without a health margin");
        SetHealth(game.Player1.Hero, 16);
        Check(NpcConcession.ProvesExhaustedLoss(game, 2), "equal health exhausted under pressure rejected");
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2, 1), "exhausted proof exceeded scan budget");

        game = Exhausted(8, 2);
        SetHealth(game.Player1.Hero, 16);
        Check(NpcConcession.ProvesExhaustedLoss(game, 2), "card and fatigue lead rejected");
        SetHealth(game.Player1.Hero, 15);
        Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "card lead with insufficient health margin accepted");
    }

    public static void TestExhaustedLossRequiresNoBotResourcesAndSafeHuman()
    {
        foreach (string resource in new[] { "hand", "deck", "minion", "weapon", "secret" })
        {
            var game = Exhausted();
            var bot = game.Player2;
            switch (resource)
            {
                case "hand": Entity.FromCard(bot, Cards.FromId("CS2_182"), zone: bot.HandZone); break;
                case "deck": Entity.FromCard(bot, Cards.FromId("CS2_182"), zone: bot.DeckZone); break;
                case "minion": OnBoard(bot, "CS2_182"); break;
                case "weapon": Equip(bot); break;
                case "secret": Entity.FromCard(bot, Cards.FromId("EX1_287"), zone: bot.SecretZone); break;
            }
            Check(!NpcConcession.ProvesExhaustedLoss(game, 2), "bot still had resource: " + resource);
        }

        var mirror = Exhausted(10, 9);
        EmptyDeck(mirror.Player1);
        mirror.Player1.Hero.Fatigue = 9;
        SetHealth(mirror.Player1.Hero, 10);
        Check(!NpcConcession.ProvesExhaustedLoss(mirror, 2), "close fatigue mirror conceded");
        SetHealth(mirror.Player1.Hero, 30);
        Check(!NpcConcession.ProvesExhaustedLoss(mirror, 2), "human fatigue danger ignored");

        var low = Exhausted();
        SetHealth(low.Player1.Hero, 9);
        Check(!NpcConcession.ProvesExhaustedLoss(low, 2), "low human health ignored");
        SetHealth(low.Player1.Hero, 10);
        low.Player2.Hero[GameTag.DIVINE_SHIELD] = 1;
        Check(!NpcConcession.ProvesExhaustedLoss(low, 2), "bot fatigue shield ignored");
        low.Player2.Hero[GameTag.DIVINE_SHIELD] = 0;
        Check(!NpcConcession.IsClearLoss(low, 2, 0), "zero budget accepted");
        var original = low.Player2.Hero.Card;
        low.Player2.Hero.HeroPower.Card = Cards.FromId("EX1_tk33");
        Check(!NpcConcession.ProvesExhaustedLoss(low, 2), "transformed hero power accepted");
        low.Player2.Hero.HeroPower.Card = Cards.FromId("HERO_01bp");
        low.Player2.Hero.Card = Cards.FromId("EX1_323h");
        Check(original.Id == "HERO_01" && !NpcConcession.ProvesExhaustedLoss(low, 2), "Jaraxxus conceded from fatigue");
    }

    public static void TestProofsIgnoreHiddenIdentitiesAndDoNotMutate()
    {
        var nearMiss = Dead();
        nearMiss.Player2.Hero.Armor = 1;
        foreach (var game in new[] { Dead(), Exhausted(), nearMiss })
        {
            var human = game.Player1;
            Check(human.HandZone.Count > 0 && human.DeckZone.Count > 0, "missing hidden cards");
            var expected = ReadProofs(game);
            foreach (var card in human.HandZone) card.Card = Cards.FromId("CS2_029");
            foreach (var card in human.DeckZone) card.Card = Cards.FromId("EX1_287");
            Check(ReadProofs(game) == expected, "proof inferred hidden hand or deck identities");
        }
    }

    private static (bool clear, bool lethal, bool exhausted) ReadProofs(Game game)
    {
        string fingerprint = MatchRecorder.Fingerprint(game);
        var result = (NpcConcession.IsClearLoss(game, 2), NpcConcession.ProvesPublicBoardLethal(game, 2),
            NpcConcession.ProvesExhaustedLoss(game, 2));
        Check(fingerprint == MatchRecorder.Fingerprint(game), "proof mutated game");
        return result;
    }

}
