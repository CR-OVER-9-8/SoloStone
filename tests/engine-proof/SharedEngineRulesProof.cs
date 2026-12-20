using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class SharedEngineRulesProof
{
    [GroupProof("shared-engine-rules")]
    internal static void Run()
    {
        var failures = new List<string>();
        void Case(string name, Action test)
        {
            try { test(); }
            catch (Exception e) { failures.Add(name + ": " + e); }
        }

        Case("Fatigue", Fatigue);
        Case("Blade of the Black Empire", Blade);
        Case("Storm Chaser", StormChaser);
        Case("Crystology", Crystology);
        Case("Juicy Psychmelon", Psychmelon);
        foreach (var id in new[] { "EX1_258", "DAL_049", "OG_310", "TRL_131", "TRL_360",
                     "BOT_411", "BOT_531", "LOOT_517", "ICC_827", "UNG_916" })
            Case(id, () => FriendlyTriggers(id));
        foreach (var (id, damage) in new[] {
                     ("LOOT_051", 2), ("LOOT_051t1", 4), ("LOOT_051t2", 6),
                     ("LOOT_043", 3), ("LOOT_043t2", 5), ("LOOT_043t3", 7),
                     ("LOOT_060", 8), ("LOOT_285t2", 5), ("DAL_371", 4), ("DAL_716", 4),
                     ("TRL_313", 4), ("EX1_624", 5), ("BOT_246", 1) })
            Case(id, () => SpellDamage(id, damage));
        foreach (var id in new[] { "LOOT_130", "DAL_372", "GIL_607", "UNG_920" })
            Case(id, () => PaidCost(id));
        Case("Chef Nomi", ChefNomi);
        Case("Grim Rally", GrimRally);
        Core2026Proof.Check(failures.Count == 0, string.Join("\n", failures));
        Console.WriteLine("PASS #555 Fatigue and weapon Lifesteal, #579 all 28 cards including both Spellstone upgrade chains");
    }

    private static Controller Player() => WildSetsProof.CreateGame(1, GenerationFormat.Wild).Player1;

    private static void Deck(Controller player, params string[] ids)
    {
        foreach (var card in player.DeckZone.ToArray()) player.SetasideZone.Add(player.DeckZone.Remove(card));
        foreach (string id in ids) Entity.FromCard(player, Cards.FromId(id), zone: player.DeckZone);
    }

    private static void Fatigue()
    {
        foreach (bool history in new[] { false, true })
        {
            var g = HeroDivineShieldProof.NewGame(history);
            var p = g.Player1;
            Deck(p);
            Play(g, p, "CORE_BT_921"); // Aldrachi Warblades
            p.Hero.Damage = 10;
            var amethyst = Add(p, "LOOT_043");
            p.Hero.Armor = 1;
            Generic.Draw(p);
            Generic.Draw(p);
            Core2026Proof.Check(p.Hero.Fatigue == 2 && p.Hero.Armor == 0 && p.Hero.Damage == 12,
                "armor and health fatigue hits never heal");
            Core2026Proof.Check(amethyst.Card.Id == "LOOT_043", "fatigue is not damage dealt by your cards");
            var bolf = Summon(p, "AT_124");
            Generic.Draw(p);
            Core2026Proof.Check(bolf.Damage == 3 && p.Hero.Damage == 12 && p.Hero.Weapon.Durability == 2,
                "redirected fatigue still does not belong to weapon");
            Core2026Proof.Check(g.HistoryFacts.Query.Damage().Where(d => d.Cause == HistoryDamageCause.Fatigue)
                .Select(d => d.Amount).SequenceEqual(new[] { 1, 2, 3 }), "fatigue attribution");
            Core2026Proof.Check(!history || !g.PowerHistory.Full.OfType<PowerHistoryBlockStart>()
                .Any(b => b.TriggerKeyword == (int)GameTag.LIFESTEAL), "no fatigue Lifesteal history");
            Core2026Proof.Check(g.Process(HeroAttackTask.Any(p, p.Opponent.Hero)) && p.Hero.Damage == 10
                && p.Hero.Weapon.Durability == 1, "actual attack still heals");
        }
    }

    private static void Blade()
    {
        var p = Player();
        Play(p.Game, p, "BE_227");
        p.Hero.Weapon.HasLifeSteal = true;
        p.Hero.Damage = 5;
        End(p.Game);
        Core2026Proof.Check(p.Hero.Fatigue == 1 && p.Hero.Damage == 6 &&
            p.Game.HistoryFacts.Query.Damage().Last().Cause == HistoryDamageCause.Fatigue,
            "forced fatigue uses the same damage rules");
    }

    private static void StormChaser()
    {
        var p = Player();
        Deck(p, "CS2_200", "CS2_112", "CS2_029");
        Play(p.Game, p, "BOT_291");
        Core2026Proof.Check(p.HandZone.IsEmpty, "expensive minion and weapon, cheap spell all excluded");
        Entity.FromCard(p, Cards.FromId("CS1_112"), zone: p.DeckZone);
        Play(p.Game, p, "BOT_291");
        Core2026Proof.Check(p.HandZone.Single().Card.Id == "CS1_112", "draw 5-Cost spell");
    }

    private static void Crystology()
    {
        var p = Player();
        Deck(p, "CS2_091", "CS2_231", "CS2_168");
        Play(p.Game, p, "BOT_909");
        Core2026Proof.Check(p.HandZone.Single().Card.Id == "CS2_231", "exclude 1-Attack weapon and 2-Attack minion");
        Deck(p, "CS1_042", "CS2_171");
        Play(p.Game, p, "BOT_909");
        Core2026Proof.Check(p.HandZone.Count == 3 && p.DeckZone.IsEmpty, "draw both matches");
    }

    private static void Psychmelon()
    {
        var p = Player();
        Deck(p, "EX1_279", "CS2_032", "CS2_232", "EX1_411", "NEW1_030");
        Play(p.Game, p, "BOT_404");
        Core2026Proof.Check(p.HandZone.Select(c => c.Card.Id).SequenceEqual(new[] { "CS2_232", "NEW1_030" }),
            "skip missing minion costs, ignore spells and weapons");
        Deck(p, "CS2_186", "CS2_201", "CS2_232", "EX1_572", "NEW1_030");
        Play(p.Game, p, "BOT_404");
        Core2026Proof.Check(p.HandZone.Skip(2).Select(c => c.Card.Cost).SequenceEqual(new[] { 7, 8, 9, 10 })
            && p.DeckZone.Single().Cost == 7, "one minion per cost");
    }

    // Exercise both controllers inside the same turn so next-play enchantments are still active.
    private static IPlayable OpposingPlay(Controller p, string id, ICharacter target = null)
    {
        var card = Add(p.Opponent, id);
        Core2026Proof.Check(Generic.PlayCard(p.Opponent, card, target, skipPrePhase: true), "opposing play " + id);
        return card;
    }

    private static void FriendlyTriggers(string id)
    {
        var p = Player();
        var g = p.Game;
        var source = Play(g, p, id);
        switch (id)
        {
            case "EX1_258": // Unbound Elemental
                int attack = ((Minion)source).AttackDamage;
                OpposingPlay(p, "EX1_238", p.Hero);
                Core2026Proof.Check(((Minion)source).AttackDamage == attack, "enemy Overload");
                Play(g, p, "EX1_238", p.Opponent.Hero);
                Core2026Proof.Check(((Minion)source).AttackDamage == attack + 1, "friendly Overload");
                break;
            case "DAL_049": // Underbelly Angler
            case "UNG_916": // Stampede
                string tribe = id == "DAL_049" ? "CS2_168" : "CS2_120";
                OpposingPlay(p, tribe);
                Core2026Proof.Check(p.HandZone.IsEmpty, "enemy play generated a card");
                Play(g, p, tribe);
                Core2026Proof.Check(p.HandZone.Single().Card.IsRace(id == "DAL_049" ? Race.MURLOC : Race.BEAST), "friendly tribe");
                break;
            case "OG_310": // Steward of Darkshire
                Core2026Proof.Check(!Summon(p.Opponent, "CS2_231").HasDivineShield, "enemy Wisp");
                Core2026Proof.Check(Summon(p, "CS2_231").HasDivineShield, "friendly Wisp");
                break;
            case "TRL_131": // Sand Drudge
                OpposingPlay(p, "CS2_075");
                Core2026Proof.Check(p.BoardZone.Count == 1, "enemy spell summoned Zombie");
                Play(g, p, "CS2_075");
                Core2026Proof.Check(p.BoardZone.AnyInteractable(m => m.Card.Id == "TRL_131t"), "friendly spell summons Zombie");
                break;
            case "TRL_360": // Overlord's Whip
                Core2026Proof.Check(((Minion)OpposingPlay(p, "CS2_182")).Damage == 0, "enemy Yeti");
                Core2026Proof.Check(((Minion)Play(g, p, "CS2_182")).Damage == 1, "friendly Yeti");
                break;
            case "BOT_411": // Electra Stormsurge
            case "BOT_531": // Celestial Emissary
                OpposingPlay(p, "CS2_075");
                Core2026Proof.Check(p.Hero.Damage == 3 && p.Opponent.Hero.Damage == 0, "enemy spell resolves once");
                Play(g, p, "CS2_075");
                int expected = id == "BOT_411" ? 6 : 5;
                Core2026Proof.Check(p.Opponent.Hero.Damage == expected, "friendly spell gets bonus");
                Play(g, p, "CS2_075");
                Core2026Proof.Check(p.Opponent.Hero.Damage == expected + 3, "bonus consumed once");
                break;
            case "LOOT_517": // Murmuring Elemental
                OpposingPlay(p, "CS2_189", p.Hero);
                Core2026Proof.Check(p.ExtraBattlecry && p.Hero.Damage == 1, "enemy Battlecry leaves bonus intact");
                Play(g, p, "CS2_189", p.Opponent.Hero);
                Core2026Proof.Check(!p.ExtraBattlecry && p.Opponent.Hero.Damage == 2, "friendly Battlecry doubles once");
                break;
            case "ICC_827": // Valeera the Hollow
                OpposingPlay(p, "CS2_182");
                Core2026Proof.Check(p.HandZone.Single().Card.Id == "ICC_827t", "Shadow Reflection ignored enemy");
                Play(g, p, "CS2_120");
                Core2026Proof.Check(p.HandZone.Single().Card.Id == "CS2_120", "Shadow Reflection copied friendly card");
                break;
        }
    }

    private static void SpellDamage(string id, int damage)
    {
        var p = Player();
        var magi = Summon(p, "CS2_197");
        var victim = Summon(p.Opponent, "EX1_572");
        p.Hero.Damage = 15;
        Play(p.Game, p, id, id == "BOT_246" ? null : victim);
        Core2026Proof.Check(victim.Damage == damage + 1, $"{id} expected {damage + 1}, got {victim.Damage}");
        if (id.StartsWith("LOOT_043")) Core2026Proof.Check(p.Hero.Damage == 15 - damage - 1, "Amethyst heals boosted damage");
        if (id == "LOOT_285t2") Core2026Proof.Check(p.Hero.Armor == 5, "Serrated Shield armor unchanged");
        if (id == "EX1_624") Core2026Proof.Check(p.Hero.Damage == 10, "Holy Fire healing unchanged");
        if (id == "BOT_246") Core2026Proof.Check(magi.Damage == 2, "Beakered Lightning also scales on friendly side");
    }

    private static void PaidCost(string id)
    {
        foreach (bool qualifies in new[] { true, false })
        {
            var p = Player();
            if (id == "LOOT_130") // Arcane Tyrant
            {
                var tyrant = Add(p, id);
                CostRules.AddNextCardRule(p, cardType: CardType.SPELL, setCost: qualifies ? 5 : 4);
                Play(p.Game, p, qualifies ? "CS2_075" : "CS1_112");
                Core2026Proof.Check(tyrant.Cost == (qualifies ? 0 : 5), "spell paid " + p.UsedMana);
                continue;
            }

            Deck(p, "CS2_075");
            var listener = Play(p.Game, p, id);
            CostRules.AddNextCardRule(p, cardType: CardType.MINION, setCost: qualifies ? 1 : 2);
            var minion = (Minion)Play(p.Game, p, qualifies ? "CS2_120" : "CS2_168");
            Core2026Proof.Check(p.UsedMana == (qualifies ? 1 : 2), "minion payment");
            if (id == "DAL_372") Core2026Proof.Check(p.HandZone.Count == (qualifies ? 1 : 0), "Arcane Fletcher draw");
            if (id == "GIL_607") Core2026Proof.Check(minion.Poisonous == qualifies, "Toxmonger Poisonous");
            if (id == "UNG_920") Core2026Proof.Check(((Spell)listener).QuestProgress == (qualifies ? 1 : 0), "Marsh Queen progress");
        }
    }

    private static void ChefNomi()
    {
        var p = Player();
        Play(p.Game, p, "DAL_554");
        Core2026Proof.Check(p.BoardZone.Count == 1, "empty hand alone does not qualify");
        p = Player();
        Deck(p);
        Add(p, "CS2_231");
        Play(p.Game, p, "DAL_554");
        Core2026Proof.Check(p.BoardZone.CountInteractable(m => m.Card.Id == "DAL_554t") == 6, "empty deck with card in hand");
    }

    private static void GrimRally()
    {
        var p = Player();
        var victim = Summon(p, "CS2_231");
        var ally = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        Play(p.Game, p, "TRL_249", victim);
        Core2026Proof.Check(victim.Zone == p.GraveyardZone && ally.AttackDamage == 5 && ally.Health == 6
            && enemy.AttackDamage == 4 && enemy.Health == 5, "destroy target and buff only friendly survivors");
    }
}
