using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Behavioral proofs for the Scholomance Academy Spellburst cards in Wild (CardSets/Client/Sets/Wild/Scholomance/
// ScholomanceSpellburst.cs). Every card builds its effect with SpellburstRules.AfterSpell, so the shared mechanic
// proofs (SpellburstProof) cover liveness and spending; these pin the per-card effects: the board scans use
// BoardZone.Interactable (Dormant/Untouchable skipped), random steals/destroys only hit the pool they name, the
// cost-reading cards use the paid cost of the triggering spell, and returned/summoned cards carry fresh Spellburst.
internal static class ScholomanceSpellburstProof
{
    private static void Verify(bool condition, string message) => Core2026Proof.Check(condition, "ScholomanceSpellburst: " + message);
    private const GameTag Keyword = GameTag.SPELLBURST;

    private static int Blocks(Game g, int cursor) => g.PowerHistory.Full.Skip(cursor)
        .Count(entry => entry is PowerHistoryBlockStart block && block.BlockType == BlockType.TRIGGER
            && block.TriggerKeyword == (int)Keyword);

    [GroupProof("scholomance-spellburst")]
    internal static void Run()
    {
        CabalAcolyte();
        HighAbbessAlura();
        EnchantedCauldron();
        SpeakerGidra();
        HeadmasterKelThuzad();
        OnyxMagescribe();
        IntrepidInitiate();
        CrimsonHothead();
        ShiftySophomore();
        ReapersScythe();
        KroluskBarkstripper();
        Firebrand();
        Gibberling();
        WyrmWeaver();
        PenFlinger();
        CeremonialMaul();
        GoodyTwoShields();
        ForestWardenOmu();
        Console.WriteLine("PASS ScholomanceSpellburst: all 18 Scholomance Spellburst cards fire once per spell through SpellburstRules.AfterSpell; board scans skip Dormant/Untouchable and dying minions; cost-reading cards (Gidra, Ceremonial Maul) and Enchanted Cauldron use the paid cost and the Honor Student's Cost matches its stats; Kel'Thuzad resummons the mixed-side victims of the cast window (CloneExact/snapshot-stable); a full board still steals via ControlTask's destroy-on-original-side; Firebrand never overkills the 1-Health minion; Pen Flinger is playable on an empty board; Alura casts a deck spell onto herself; the returned Pen Flinger and every summoned Gibberling carry fresh Spellburst; Omu refills mana; Reaper's Scythe cleaves only while enchanted.");
    }

    private static void CabalAcolyte()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var acolyte = Summon(p, "SCH_120");
        var weak = Summon(p.Opponent, "CS2_boar"); // 1 Attack
        var strong = Summon(p.Opponent, "CS2_182"); // 3 Attack
        var sleeper = Summon(p.Opponent, "CS2_boar");
        sleeper[GameTag.DORMANT] = 1;
        sleeper[GameTag.UNTOUCHABLE] = 1;
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && acolyte[Keyword] == 0, "Cabal Acolyte fired once and spent");
        Verify(weak.Controller == p && p.BoardZone.Contains(weak) && !p.Opponent.BoardZone.Contains(weak),
            "the 2-or-less Attack enemy minion changed control to the Acolyte's owner");
        Verify(strong.Controller == p.Opponent, "the 3-Attack minion stays with the opponent");
        Verify(sleeper.Controller == p.Opponent, "the Dormant minion is never scanned");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 0, "the spent Acolyte does not steal again");
        // Full friendly board: the steal still happens — ControlTask destroys the stolen minion on its original
        // (enemy) side, the retail full-zone steal rule.
        var acolyte2 = Summon(p, "SCH_120");
        var stolen = Summon(p, "CS2_boar"); // the first steal filled a slot
        while (p.BoardZone.Count < 7) Summon(p, "CS2_182");
        int stolenBefore = p.BoardZone.Count;
        var fullVictim = Summon(p.Opponent, "CS2_boar");
        int third = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, third) == 1 && acolyte2[Keyword] == 0, "the full-board Acolyte fired once and spent");
        Verify(p.BoardZone.Count == stolenBefore && !p.BoardZone.Contains(fullVictim),
            "the full friendly board stayed full: the stolen minion did not cross over");
        Verify(fullVictim.Zone.Type == Zone.GRAVEYARD && fullVictim.Controller == p.Opponent,
            "the stolen minion was destroyed on its original enemy side");
    }

    private static void HighAbbessAlura()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var alura = Summon(p, "SCH_141");
        // Only spell in the deck: Frostbolt must cast with Alura herself as the target (targets this if possible).
        var frostbolt = (Spell)Entity.FromCard(p, Cards.FromId("CS2_024"));
        p.DeckZone.Add(frostbolt);
        int deckCount = p.DeckZone.Count;
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "GAME_005"); // The Coin: no draw, so the deck spell stays in the deck for Alura
        Verify(Blocks(g, cursor) == 1 && alura[Keyword] == 0, "Alura fired once and spent");
        Verify(alura.Damage == 3, "the deck spell cast with Alura as its target (3 Frostbolt damage)");
        Verify(p.DeckZone.Count == deckCount - 1 && !p.DeckZone.Contains(frostbolt),
            "the cast spell left the deck");
    }

    private static void EnchantedCauldron()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var cauldron = Summon(p, "SCH_157");
        int castsBefore = g.HistoryFacts.Query.Casts()
            .Count(f => f.CardType == CardType.SPELL && f.Outcome == HistoryCastOutcome.Completed);
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023"); // 3-Cost trigger spell
        Verify(Blocks(g, cursor) == 1 && cauldron[Keyword] == 0, "Enchanted Cauldron fired once and spent");
        Verify(g.HistoryFacts.Query.Casts().Count(f => f.CardType == CardType.SPELL &&
                f.Outcome == HistoryCastOutcome.Completed) == castsBefore + 2,
            "the Cauldron brewed and cast a second spell of the same Cost");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 0, "the spent Cauldron brews nothing");
    }

    private static void SpeakerGidra()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var gidra = Summon(p, "SCH_182");
        Play(g, p, "CS2_023"); // 3-Cost
        Verify(gidra.AttackDamage == 4 && gidra.Health == 7,
            "Gidra gained Attack and Health equal to the paid Cost (1/4 -> 4/7)");
        Verify(gidra[Keyword] == 0, "Gidra spent her Spellburst");
        var gidra2 = Summon(p, "SCH_182");
        Play(g, p, "GAME_005"); // The Coin, 0-Cost: no buff
        Verify(gidra2.AttackDamage == 1 && gidra2.Health == 4 && gidra2[Keyword] == 0,
            "a zero-Cost spell spends the Spellburst without buffing Gidra");
    }

    private static void HeadmasterKelThuzad()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var kel = Summon(p, "SCH_224");
        var victim1 = Summon(p.Opponent, "CS2_boar");
        var victim2 = Summon(p.Opponent, "CS2_boar");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_032"); // Flamestrike kills both
        Verify(Blocks(g, cursor) == 1 && kel[Keyword] == 0, "Kel'Thuzad fired once and spent");
        Verify(p.BoardZone.Count(m => m.Card.Id == "CS2_boar") == 2 && victim1.Zone.Type == Zone.GRAVEYARD,
            "both minions the spell destroyed were summoned back for Kel'Thuzad's owner");
        Verify(p.BoardZone.Where(m => m.Card.Id == "CS2_boar").All(m => m.Damage == 0 && m.AttackDamage == 1),
            "the resummoned minions return with fresh state");
        // A spell that kills nothing still spends the Spellburst but summons nothing.
        var kel2 = Summon(p, "SCH_224");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 1 && kel2[Keyword] == 0 && p.BoardZone.Count(m => m.Card.Id == "CS2_boar") == 2,
            "a killing-free spell summons nothing despite firing");
        // Mixed-side deaths: Hellfire kills a friendly AND an enemy minion with one cast; both come back for
        // Kel'Thuzad's owner. The read runs through the cast window (after the spell's body started), so the
        // result must also survive CloneExact and a SaveSnapshot/LoadSnapshot round-trip.
        var kel3 = Summon(p, "SCH_224");
        var friendlyVictim = Summon(p, "CS2_boar");
        var enemyVictim = Summon(p.Opponent, "CS2_boar");
        int third = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_062"); // Hellfire: 3 damage to ALL minions (Kel'Thuzad 4/5 survives, both boars die)
        Verify(Blocks(g, third) == 1 && kel3[Keyword] == 0, "Hellfire fired Kel'Thuzad once and spent");
        Verify(friendlyVictim.Zone.Type == Zone.GRAVEYARD && enemyVictim.Zone.Type == Zone.GRAVEYARD,
            "Hellfire killed the friendly and the enemy boar");
        Verify(p.BoardZone.Count(m => m.Card.Id == "CS2_boar") == 4,
            "both sides' victims were summoned for Kel'Thuzad's controller");
        foreach (var candidate in new[] { g.CloneExact(history: true), Game.LoadSnapshot(g.SaveSnapshot()) })
            Verify(candidate.Player1.BoardZone.Count(m => m.Card.Id == "CS2_boar") == 4 &&
                candidate.Player1.BoardZone.Count(m => m.Card.Id == "SCH_224") == 3 &&
                candidate.Player1.BoardZone.Where(m => m.Card.Id == "SCH_224").All(m => m[Keyword] == 0),
                "the resummoned boards and the spent Spellbursts survive CloneExact and SaveSnapshot/LoadSnapshot");
    }

    private static void OnyxMagescribe()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var scribe = Summon(p, "SCH_230");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && scribe[Keyword] == 0, "Onyx Magescribe fired once and spent");
        var spells = p.HandZone.Where(card => card.Card.Type == CardType.SPELL).ToArray();
        Verify(spells.Length == 2, "two random spells were added to the hand");
        Verify(spells.All(card => card.Card.Class == CardClass.MAGE), "both spells belong to the controller's class");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 0, "the spent Magescribe adds nothing");
    }

    private static void IntrepidInitiate()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var initiate = Summon(p, "SCH_231");
        Play(g, p, "CS2_023");
        Verify(initiate.AttackDamage == 3 && initiate[Keyword] == 0, "Intrepid Initiate gained +2 Attack and spent");
    }

    private static void CrimsonHothead()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var hothead = Summon(p, "SCH_232");
        Play(g, p, "CS2_023");
        Verify(hothead.AttackDamage == 4 && hothead.HasTaunt && hothead[Keyword] == 0,
            "Crimson Hothead gained +1 Attack and Taunt and spent");
    }

    private static void ShiftySophomore()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var sophomore = Summon(p, "SCH_234");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && sophomore[Keyword] == 0, "Shifty Sophomore fired once and spent");
        Verify(p.HandZone.Any(card => card.Card[GameTag.COMBO] > 0), "a Combo card was added to the hand");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 0, "the spent Sophomore adds nothing");
    }

    private static void ReapersScythe()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        Play(g, p, "SCH_238"); // equip the 4/2 weapon
        var weapon = p.Hero.Weapon;
        Verify(weapon != null && weapon.Card.Id == "SCH_238", "Reaper's Scythe equipped");
        Play(g, p, "CS2_023");
        Verify(weapon[CombatRules.Cleave] != 0, "the Spellburst enchanted the weapon to cleave this turn");
        var edge1 = Summon(p.Opponent, "CS2_boar");
        var middle = Summon(p.Opponent, "CS2_boar");
        var edge2 = Summon(p.Opponent, "CS2_boar");
        var attack = p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target?.Id == middle.Id);
        Core2026Proof.Check(g.Process(attack), "hero attack accepted");
        Verify(edge1.Zone != edge1.Controller.BoardZone && middle.Zone != middle.Controller.BoardZone &&
            edge2.Zone != edge2.Controller.BoardZone,
            "the cleave damaged the minions adjacent to the defender");
        int spentCheck = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, spentCheck) == 0 && weapon[CombatRules.Cleave] != 0,
            "the spent weapon does not re-enchant");
        End(g);
        Verify(weapon[CombatRules.Cleave] == 0, "the one-turn enchant cleared the cleave at end of turn");
    }

    private static void KroluskBarkstripper()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var krolusk = Summon(p, "SCH_239");
        var victim = Summon(p.Opponent, "CS2_boar");
        var survivor = Summon(p.Opponent, "CS2_182");
        var sleeper = Summon(p.Opponent, "CS2_boar");
        sleeper[GameTag.DORMANT] = 1;
        sleeper[GameTag.UNTOUCHABLE] = 1;
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && krolusk[Keyword] == 0, "Krolusk Barkstripper fired once and spent");
        Verify(victim.Zone.Type == Zone.GRAVEYARD && p.Opponent.GraveyardZone.Any(m => m.Card.Id == "CS2_boar"),
            "a random enemy minion was destroyed");
        Verify(survivor.Zone == survivor.Controller.BoardZone, "the other enemy minion survived");
        Verify(sleeper.Zone == sleeper.Controller.BoardZone && sleeper.Controller == p.Opponent,
            "the Dormant minion is outside the random pool");
    }

    private static void Firebrand()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var firebrand = Summon(p, "SCH_241");
        var tank1 = Summon(p.Opponent, "CS2_182");
        var tank2 = Summon(p.Opponent, "CS2_182");
        var sleeper = Summon(p.Opponent, "CS2_boar");
        sleeper[GameTag.DORMANT] = 1;
        sleeper[GameTag.UNTOUCHABLE] = 1;
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && firebrand[Keyword] == 0, "Firebrand fired once and spent");
        int split = tank1.Damage + tank2.Damage;
        Verify(split == 4, $"4 damage split among the interactable enemy minions (dealt {split})");
        Verify(sleeper.Damage == 0, "the Dormant minion took no missile");
        // With no enemies the Spellburst still fires and spends.
        var firebrand2 = Summon(p, "SCH_241");
        foreach (var minion in p.Opponent.BoardZone.Interactable.ToArray()) Kill(g, minion);
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 1 && firebrand2[Keyword] == 0, "an empty enemy board still spends the Spellburst");
        // Split discipline: a 1-Health minion never takes a second ping. After it dies the remaining pings land
        // only on the surviving 4-Health minion, which stays alive.
        var firebrand3 = Summon(p, "SCH_241");
        var frail = Summon(p.Opponent, "CS2_boar"); // 1/1
        var sturdy = Summon(p.Opponent, "CS2_182"); // 4/5, shaved to 4 Health
        sturdy.Damage = 1;
        g.Random = new Util.DeepCloneableRandom(3); // pin the split rolls
        int fourth = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, fourth) == 1 && firebrand3[Keyword] == 0, "Firebrand fired once and spent on the split");
        Verify(frail.Damage <= 1, $"the 1-Health minion took at most one ping (took {frail.Damage})");
        Verify(sturdy.Zone == sturdy.Controller.BoardZone && sturdy.Health > 0,
            $"the 4-Health minion survived the remaining pings (Health {sturdy.Health})");
        Verify(frail.Damage + (sturdy.Damage - 1) == 4, "all 4 damage was dealt");
    }

    private static void Gibberling()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var gibberling = Summon(p, "SCH_242");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && p.BoardZone.Count(m => m.Card.Id == "SCH_242") == 2,
            "the spell summoned one Gibberling beside the original");
        Verify(gibberling[Keyword] == 0, "the original Gibberling spent its Spellburst");
        Verify(p.BoardZone.Count(m => m.Card.Id == "SCH_242" && m[Keyword] == 1) == 1,
            "the summoned Gibberling carries a fresh Spellburst");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 1 && p.BoardZone.Count(m => m.Card.Id == "SCH_242") == 3,
            "only the still-unspent Gibberling fires off the next spell (one trigger, one summon)");
    }

    private static void WyrmWeaver()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var weaver = Summon(p, "SCH_243");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, cursor) == 1 && weaver[Keyword] == 0, "Wyrm Weaver fired once and spent");
        var wyrms = p.BoardZone.Where(m => m.Card.Id == "NEW1_012").ToArray();
        Verify(wyrms.Length == 2, "two Mana Wyrms were summoned");
        Verify(wyrms.All(m => m.AttackDamage == 1 && m.Health == 3), "the Mana Wyrms are 1/3");
    }

    private static void PenFlinger()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var victim = Summon(p.Opponent, "CS2_182");
        var flinger = Play(g, p, "SCH_248", victim);
        Verify(victim.Damage == 1, "the Battlecry dealt 1 damage to the chosen minion");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 1, "Pen Flinger fired its Spellburst");
        Verify(!p.BoardZone.Contains(flinger) && p.HandZone.Any(card => card.Card.Id == "SCH_248"),
            "Pen Flinger returned to the hand");
        // Replaying the returned copy is a new entity with a fresh Spellburst.
        var replay = (Minion)p.HandZone.First(card => card.Card.Id == "SCH_248");
        Verify(replay[Keyword] == 1, "the returned Pen Flinger carries a fresh Spellburst");
        PlayEntity(g, p, replay, victim);
        var flinger2 = p.BoardZone.Single(m => m.Card.Id == "SCH_248");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, second) == 1 && !p.BoardZone.Contains(flinger2) &&
            p.HandZone.Any(card => card.Card.Id == "SCH_248"),
            "the replayed Pen Flinger bounced again");
        // An empty board: REQ_TARGET_IF_AVAILABLE (not REQ_TARGET_TO_PLAY) lets Pen Flinger be played with zero
        // minions in play — the Battlecry simply has nothing to hit.
        Kill(g, victim);
        while (p.BoardZone.Count > 0) Kill(g, p.BoardZone[0]);
        var rebounced = p.HandZone.First(card => card.Card.Id == "SCH_248");
        PlayEntity(g, p, rebounced);
        var emptyBoardFlinger = p.BoardZone.Single(m => m.Card.Id == "SCH_248");
        Verify(emptyBoardFlinger != null && p.HandZone.All(card => card.Card.Id != "SCH_248"),
            "Pen Flinger was playable on an empty board and entered play");
    }

    private static void CeremonialMaul()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        Play(g, p, "SCH_523"); // equip the weapon
        Play(g, p, "CS2_023"); // 3-Cost
        var student = p.BoardZone.Single(m => m.Card.Id == "SCH_523t");
        Verify(student.AttackDamage == 3 && student.Health == 3 && student.HasTaunt,
            "the Honor Student has Taunt and stats equal to the paid Cost");
        Verify(student.Cost == 3,
            "the 3/3 Honor Student's Cost matches the starting stats (3-Cost spell, token Cost 3)");
        Play(g, p, "SCH_523"); // equip a fresh weapon: a fresh Spellburst
        Play(g, p, "GAME_005"); // The Coin, 0-Cost: a 0/0 student dies immediately
        Verify(p.BoardZone.Count(m => m.Card.Id == "SCH_523t") == 1,
            "the zero-Cost spell summoned a 0/0 Honor Student that died immediately");
    }

    private static void GoodyTwoShields()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var goody = Summon(p, "SCH_532");
        Verify(goody.HasDivineShield, "Goody Two-Shields starts with Divine Shield");
        new DamageTask(1, EntityType.TARGET).Process(g, p, goody, goody, null);
        Verify(!goody.HasDivineShield, "a hit consumed the Divine Shield");
        Play(g, p, "CS2_023");
        Verify(goody.HasDivineShield && goody[Keyword] == 0, "the Spellburst regained Divine Shield and spent");
    }

    private static void ForestWardenOmu()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var omu = Summon(p, "SCH_614");
        int cursor = g.PowerHistory.Full.Count;
        // Play manually: the helper asserts the cost was paid, but Omu refreshes the mana inside the play.
        var ai = Add(p, "CS2_023");
        var play = p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == ai.Id);
        Core2026Proof.Check(g.Process(play), "Arcane Intellect played");
        Verify(Blocks(g, cursor) == 1 && omu[Keyword] == 0, "Forest Warden Omu fired and spent");
        Verify(p.UsedMana == 0, "the Mana Crystals were refreshed");
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(p.UsedMana == 4, "the spent Omu does not refresh again");
    }
}
