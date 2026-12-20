using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Behavioral proofs for the reusable Spellburst mechanic (Actions/SpellburstRules) and its two Scholomance pilot
// cards, SCH_236 Diligent Notetaker and SCH_313 Wretched Tutor. Retail rules pinned here: the Spellburst fires once
// after the owner's controller casts a spell, spends the keyword (SPELLBURST=0, TAG_CHANGE inside a TRIGGER block
// keyed by 1427), never fires on the opponent's spell, on the spell that killed the owner, or on the spell that
// summoned the listener, and Silence, Untouchable minions and copies of a spent minion carry no live Spellburst.
internal static class SpellburstProof
{
    private static void Verify(bool condition, string message) => Core2026Proof.Check(condition, "Spellburst: " + message);
    private const GameTag Keyword = GameTag.SPELLBURST;

    private static int Blocks(Game g, int cursor) => g.PowerHistory.Full.Skip(cursor)
        .Count(entry => entry is PowerHistoryBlockStart block && block.BlockType == BlockType.TRIGGER
            && block.TriggerKeyword == (int)Keyword);

    [GroupProof("spellburst")]
    internal static void Run()
    {
        FiresOnceThenSpent();
        TwoNotetakers();
        IgnoresOpponentSpell();
        SpellThatKillsOwner();
        UntouchableListenerNeverFires();
        SummonedByItsSpell();
        SilenceClearsAndBlocks();
        CopyOfSpentMinion();
        CloneExactPreservesState();
        CloneAndSnapshotDuringChoice();
        NotetakerFullHand();
        WretchedTutorGameplay();
        WeaponSpellburst();
        Console.WriteLine("PASS Spellburst: one-shot fire on friendly spell with 1427 TRIGGER block and spend TAG_CHANGE; enemy spell (on its own turn), killing spell, summoning spell, Silence and Untouchable never fire; spent copies and CloneExact state; SCH_236 generates a fresh copy of the spell into hand (two Notetakers, two copies); SCH_313 damages all other interactable minions; weapon listeners.");
    }

    private static void FiresOnceThenSpent()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var notetaker = Summon(p, "SCH_236");
        Verify(notetaker[Keyword] == 1, "played Notetaker carries the Spellburst keyword");
        int cursor = g.PowerHistory.Full.Count;
        IPlayable fireball = Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 1, "exactly one SPELLBURST trigger block for the first spell");
        int startIndex = -1;
        for (int i = cursor; i < g.PowerHistory.Full.Count; i++)
        {
            if (g.PowerHistory.Full[i] is PowerHistoryBlockStart b && b.BlockType == BlockType.TRIGGER && b.TriggerKeyword == (int)Keyword)
            {
                startIndex = i;
                break;
            }
        }
        Verify(startIndex >= 0, "found SPELLBURST trigger block start");
        var block = (PowerHistoryBlockStart)g.PowerHistory.Full[startIndex];
        Verify(block.Source == notetaker.Id && block.Target == fireball.Id,
            $"block names the listener as source and the cast spell as target (listener={notetaker.Id}, spell={fireball.Id}, source={block.Source}, target={block.Target})");
        Verify(block.TriggerKeyword == (int)Keyword, "the block carries the Spellburst keyword");
        Verify(block.EffectIndex == 0, "BlockStart defaults the trigger effect index to 0");
        int depth = 1, endIndex = -1;
        for (int i = startIndex + 1; i < g.PowerHistory.Full.Count; i++)
        {
            if (g.PowerHistory.Full[i] is PowerHistoryBlockStart) depth++;
            else if (g.PowerHistory.Full[i] is PowerHistoryBlockEnd && --depth == 0) { endIndex = i; break; }
        }
        Verify(endIndex > startIndex, "SPELLBURST trigger block has a matching BLOCK_END");
        var inner = g.PowerHistory.Full.Skip(startIndex + 1).Take(endIndex - startIndex - 1).ToArray();
        Verify(inner.OfType<PowerHistoryTagChange>().Any(tag =>
                tag.EntityId == notetaker.Id && tag.Tag == Keyword && tag.Value == 0),
            "TAG_CHANGE inside the SPELLBURST TRIGGER block spends SPELLBURST to 0");
        Verify(inner.OfType<PowerHistoryFullEntity>().Any(fe => fe.Entity?.Name == "CS2_029"),
            "Notetaker's generated spell copy FULL_ENTITY occurs inside the SPELLBURST TRIGGER block");
        Verify(notetaker[Keyword] == 0, "keyword is spent");
        Verify(p.HandZone.Count == 1 && p.HandZone.Any(card => card.Card.Id == "CS2_029"),
            "Diligent Notetaker generated a copy of the spell into hand");
        Verify(p.GraveyardZone.Any(card => card.Card.Id == "CS2_029"),
            "the original cast spell retired to the graveyard");
        int second = g.PowerHistory.Full.Count;
        PlayEntity(g, p, p.HandZone.First(card => card.Card.Id == "CS2_029"), p.Opponent.Hero);
        Verify(Blocks(g, second) == 0, "the spent listener does not fire on a second spell");
        Verify(notetaker[Keyword] == 0 && p.HandZone.Count == 0, "spell not returned again");
    }

    private static void TwoNotetakers()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        Summon(p, "SCH_236");
        Summon(p, "SCH_236");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 2, "each Notetaker fires exactly once for the cast");
        Verify(p.HandZone.Count(card => card.Card.Id == "CS2_029") == 2,
            "two Notetakers yield two copies of the cast spell");
        Verify(p.GraveyardZone.Count(card => card.Card.Id == "CS2_029") == 1,
            "the original cast spell retired to the graveyard exactly once");
    }

    private static void IgnoresOpponentSpell()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var notetaker = Summon(p, "SCH_236");
        End(g);
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p.Opponent, "CS2_029", p.Hero);
        Verify(Blocks(g, cursor) == 0 && notetaker[Keyword] == 1 &&
            !p.HandZone.Any(card => card.Card.Id == "CS2_029"),
            "a spell played on the opponent's own turn neither fires nor spends the keyword");
        End(g);
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 1 && notetaker[Keyword] == 0 &&
            p.HandZone.Count(card => card.Card.Id == "CS2_029") == 1,
            "the owner's own spell fires it and is returned");
    }

    private static void SpellThatKillsOwner()
    {
        var g = HistoryFactsProof.Fixture(); var enemy = g.Player2;
        var notetaker = Summon(enemy, "SCH_236");
        End(g);
        int cursor = g.PowerHistory.Full.Count;
        Play(g, enemy, "CS2_029", notetaker);
        Verify(notetaker.Zone.Type == Zone.GRAVEYARD, "the spell killed the listener");
        Verify(Blocks(g, cursor) == 0, "a Spellburst killed by the spell does not fire");
        Verify(!enemy.HandZone.Any(card => card.Card.Id == "CS2_029"),
            "no spell returned to the dead listener's controller");
    }

    private static void UntouchableListenerNeverFires()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var spirit = Summon(p, "DAL_357t");
        Verify(spirit.Untouchable && !spirit.IsDormant, "the summoned spirit is Untouchable without being Dormant");
        spirit[Keyword] = 1;
        SpellburstRules.AfterSpell(new CustomTask((taskGame, c, s, t, stack) => { })).Activate(spirit, asAncillary: true);
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 0 && spirit[Keyword] == 1,
            "an Untouchable, non-Dormant Spellburst listener neither fires nor spends");
    }

    private static void SummonedByItsSpell()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var notetaker = Summon(p, "SCH_236");
        Kill(g, notetaker);
        Verify(p.GraveyardZone.Any(card => card.Card.Id == "SCH_236"), "Notetaker died, alone in the death pool");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "BRM_017");
        var risen = p.BoardZone.Single(minion => minion.Card.Id == "SCH_236");
        Verify(Blocks(g, cursor) == 0, "a Spellburst minion summoned by the spell does not fire off that spell");
        Verify(risen[Keyword] == 1, "the risen minion keeps its fresh Spellburst");
        int next = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, next) == 1 && risen[Keyword] == 0, "it fires on the next spell and spends");
    }

    private static void SilenceClearsAndBlocks()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var notetaker = Summon(p, "SCH_236");
        notetaker.Silence();
        Verify(notetaker[Keyword] == 0, "Silence clears the SPELLBURST tag");
        Verify(notetaker.ActivatedTrigger == null, "Silence removes the listener");
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 0 && p.HandZone.Count == 0, "a silenced minion never fires");
    }

    private static void CopyOfSpentMinion()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var spent = Summon(p, "SCH_236");
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(spent[Keyword] == 0, "the cast spent the Notetaker");
        // Copies summoned after the spend (Mirage Caller paths): a board copy of a spent minion stays spent.
        var copy = (Minion)Generic.Copy(p, spent, spent, Zone.PLAY, preserveBoardMinionState: true);
        Verify(copy.Zone == p.BoardZone && copy.Id != spent.Id, "the copy was summoned to the board");
        Verify(copy[Keyword] == 0, "a copy of a spent Spellburst minion has SPELLBURST=0");
        var plain = (Minion)Generic.Copy(p, spent, spent, Zone.PLAY);
        Verify(plain.Zone == p.BoardZone && plain.Id != spent.Id, "a plain board copy (Mirage Caller path) was summoned");
        Verify(plain[Keyword] == 0, "a plain board copy of a spent Spellburst minion stays spent");
        var fresh = Summon(p, "SCH_236");
        Verify(fresh[Keyword] == 1, "a newly summoned Notetaker keeps its fresh Spellburst");
        var freshCopy = (Minion)Generic.Copy(p, fresh, fresh, Zone.PLAY);
        Verify(freshCopy[Keyword] == 1, "a plain board copy of an unspent Spellburst minion keeps the keyword");
        Kill(g, freshCopy);
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 1 && fresh[Keyword] == 0 && copy[Keyword] == 0 && plain[Keyword] == 0,
            "only the fresh Notetaker fired; the spent copies stayed silent and spent");
    }

    private static void CloneExactPreservesState()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var spent = Summon(p, "SCH_236");
        Play(g, p, "CS2_029", p.Opponent.Hero);
        var fresh = Summon(p, "SCH_313");
        var clone = g.CloneExact(history: true);
        var cloneSpent = clone.Player1.BoardZone.First(minion => minion.Card.Id == "SCH_236");
        var cloneFresh = clone.Player1.BoardZone.First(minion => minion.Card.Id == "SCH_313");
        Verify(cloneSpent[Keyword] == 0, "CloneExact preserves the spent state");
        Verify(cloneFresh[Keyword] == 1, "CloneExact preserves the unspent state");
        int cursor = clone.PowerHistory.Full.Count;
        PlayEntity(clone, clone.Player1, Add(clone.Player1, "CS2_029"), clone.Player2.Hero);
        Verify(Blocks(clone, cursor) == 1 && cloneFresh[Keyword] == 0,
            "the cloned unspent listener fires in the cloned game");
    }

    private static void CloneAndSnapshotDuringChoice()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        Summon(p, "SCH_236");
        // CORE_DS1_184 (Tracking) pauses for a Discover choice from deck; Spellburst must still fire after
        // cloning or save/loading the game while the choice is pending.
        Play(g, p, "CORE_DS1_184");
        Verify(p.Choice != null && p.Choice.Choices.Count > 0, "Tracking paused for a Discover choice");
        Verify(p.BoardZone.Single(m => m.Card.Id == "SCH_236")[Keyword] == 1, "Spellburst stays unspent while choice is pending");

        var clone = g.CloneExact(history: true);
        var restored = Game.LoadSnapshot(g.SaveSnapshot());
        foreach (var (label, branch) in new[] { ("original", g), ("clone", clone), ("snapshot", restored) })
        {
            int cursor = branch.PowerHistory.Full.Count;
            Verify(branch.Player1.Choice != null, label + " still has pending choice");
            PlayerDecisionProof.Answer(branch, branch.Player1.Choice.Choices[0]);
            var nt = branch.Player1.BoardZone.Single(m => m.Card.Id == "SCH_236");
            Verify(nt[Keyword] == 0, label + ": Spellburst spent after choice resume");
            Verify(branch.Player1.HandZone.Any(c => c.Card.Id == "CORE_DS1_184"),
                label + ": Notetaker returned a copy of Tracking after choice resume");
            if (label != "snapshot")
                Verify(Blocks(branch, cursor) == 1, label + ": emitted SPELLBURST trigger block after choice resume");
        }
    }

    private static void NotetakerFullHand()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        Summon(p, "SCH_236");
        // Arcane Intellect rides the hand, so casting it refills the hand back to 10 before the Spellburst fires.
        Add(p, "CS2_023");
        while (!p.HandZone.IsFull) Generic.DrawCard(p, Cards.FromId("CS2_182"));
        int cursor = g.PowerHistory.Full.Count;
        PlayEntity(g, p, p.HandZone.First(card => card.Card.Id == "CS2_023"));
        Verify(Blocks(g, cursor) == 1 && g.Player1.BoardZone.First(m => m.Card.Id == "SCH_236")[Keyword] == 0,
            "the Spellburst still fires and spends into a genuinely full hand");
        Verify(p.HandZone.Count == p.HandZone.MaxSize && !p.HandZone.Any(card => card.Card.Id == "CS2_023"),
            "a full hand keeps the spell dead");
        Verify(p.GraveyardZone.Any(card => card.Card.Id == "CS2_023"), "the spell stays in the graveyard");
    }

    private static void WretchedTutorGameplay()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        var tutor = Summon(p, "SCH_313");
        var ally = Summon(p, "CS2_182");
        var ownSleeper = Summon(p, "CS2_182");
        ownSleeper[GameTag.DORMANT] = 1;
        ownSleeper[GameTag.UNTOUCHABLE] = 1;
        var enemy = Summon(p.Opponent, "CS2_182");
        var enemySleeper = Summon(p.Opponent, "CS2_182");
        enemySleeper[GameTag.DORMANT] = 1;
        enemySleeper[GameTag.UNTOUCHABLE] = 1;
        int face1 = p.Hero.Damage, face2 = p.Opponent.Hero.Damage;
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(tutor.Damage == 0, "Wretched Tutor never damages itself");
        Verify(ally.Damage == 2 && enemy.Damage == 2, "all other interactable minions take 2");
        Verify(ownSleeper.Damage == 0 && enemySleeper.Damage == 0, "Dormant/Untouchable minions are skipped");
        Verify(p.Hero.Damage == face1 && p.Opponent.Hero.Damage == face2, "heroes untouched");
        Verify(tutor[Keyword] == 0 && Blocks(g, cursor) == 1, "one SPELLBURST trigger for the tutor");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, second) == 0 && ally.Damage == 2, "no second wave after the keyword is spent");
    }

    private static void WeaponSpellburst()
    {
        var g = HistoryFactsProof.Fixture(); var p = g.Player1;
        Verify(new WeaponTask("CS2_091").Process(g, p, p.Hero, null) == TaskState.COMPLETE, "weapon equipped");
        Weapon weapon = p.Hero.Weapon;
        weapon[Keyword] = 1;
        SpellburstRules.AfterSpell(new CustomTask((taskGame, c, s, t, stack) => { })).Activate(weapon);
        int cursor = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_029", p.Opponent.Hero);
        Verify(Blocks(g, cursor) == 1 && weapon[Keyword] == 0,
            "an equipped weapon's Spellburst fires and spends");
        Verify(p.Hero.Weapon == weapon, "the weapon stays equipped after its Spellburst");
        int second = g.PowerHistory.Full.Count;
        Play(g, p, "CS2_023");
        Verify(Blocks(g, second) == 0, "the spent weapon listener is gone");
    }
}
