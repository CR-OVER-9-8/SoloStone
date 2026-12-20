using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class WildReplayProof
{
    [GroupProof("wild-replay")]
    internal static void Run()
    {
        ReplayTracking();
        CultistMapAfterAutomaticDiscover();
        foreach (bool stormFirst in new[] { false, true })
        foreach (bool finishBoth in new[] { false, true })
            StormAndFoodChain(stormFirst, finishBoth);
        Highlander();
        Stormbrewer();
        Console.WriteLine("PASS Zul'jin, Storm and Food Chain, Highlander glows and Kindred attack readiness");
    }

    private static void CultistMapAfterAutomaticDiscover()
    {
        var g = DragonsProof.NewGame(CardClass.ROGUE, 2);
        var p = g.Player1;
        var originals = DiscoverRealProof.Deck(p, "UNG_088", "CS2_182", "CS2_200");
        Play(g, p, "TLC_515");
        DiscoverRealProof.Answer(g, DiscoverRealProof.Offers(g).Single(o => o.Card.Id == "UNG_088").Id);
        PlayEntity(g, p, originals[0]);
        // Pin Stolen Steel in Tortollan Primalist's offers independently of the current Wild pool.
        var spell = Generic.ChangeEntityBlock(p, DiscoverRealProof.Offers(g)[0], Cards.FromId("TRL_156"), true);
        DiscoverRealProof.Answer(g, spell.Id);
        var retained = DiscoverRealProof.Offers(g);
        Core2026Proof.Check(p.HandZone.Single() is Weapon && retained.Select(DiscoverRealProof.Bound)
            .SequenceEqual(originals.Skip(1).Select(c => c.Id)), "only Stolen Steel's weapon is chosen automatically");
        int selected = DiscoverRealProof.Bound(retained[1]);
        DiscoverRealProof.Answer(g, retained[1].Id);
        Core2026Proof.Check(p.Choice == null && p.HandZone.Any(c => c.Id == selected), "player picks Cultist Map's second card");
    }

    private static void ReplayTracking()
    {
        var g = GiftedDiscoverProof.New(43, CardClass.HUNTER);
        var p = g.Player1;
        Summon(p.Opponent, "CS2_182");
        foreach (string id in new[] { "DS1_184", "CORE_DS1_184", "DS1_184" })
        {
            var spell = Play(g, p, id);
            Core2026Proof.Check(p.Choice?.SourceId == spell.Id, "hand Tracking waits for owner");
            PlayerDecisionProof.Answer(g, p.Choice.Choices[0]);
            Play(g, p, "EX1_538");
        }
        int deck = p.DeckZone.Count, cursor = g.PowerHistory.Full.Count;
        Play(g, p, "TRL_065");
        Core2026Proof.Check(p.Choice == null && !g.Resolution.HasSuspendedEffect && g.PowerHistory.CurrentBlock == null,
            "Zul'jin leaves no prompt, frame or open block");
        Core2026Proof.Check(p.DeckZone.Count == deck - 3 && p.BoardZone.Count == 6, "each replay draws or summons once");
        var plays = g.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryEffectPlayStart>().ToArray();
        Core2026Proof.Check(plays.Length == 6 && plays.All(b => g.IdEntityDic[b.Source].Zone == p.GraveyardZone),
            "all six replayed spells presented and retired");
        End(g);

        var nested = GiftedDiscoverProof.New(53, CardClass.HUNTER);
        var owner = nested.Player1;
        Generic.CreateChoiceCards(owner, owner.Hero, null, ChoiceType.GENERAL, ChoiceAction.CAST,
            new[] { Cards.FromId("CORE_DS1_184") }, null);
        Generic.CreateChoiceCards(owner, owner.Hero, null, ChoiceType.GENERAL, ChoiceAction.HAND,
            new[] { Cards.FromId("CS2_182") }, null);
        var next = owner.Choice.NextChoice;
        int before = owner.DeckZone.Count;
        PlayerDecisionProof.Answer(nested, owner.Choice.Choices.Single());
        Core2026Proof.Check(owner.Choice == next && owner.DeckZone.Count == before - 1,
            "automatic Tracking inside a choice preserves the queued prompt");
        PlayerDecisionProof.Answer(nested, next.Choices.Single());
        Core2026Proof.Check(owner.Choice == null, "outer choice remains answerable");
    }

    private static void StormAndFoodChain(bool stormFirst, bool finishBoth)
    {
        var g = GiftedDiscoverProof.New(19, CardClass.HUNTER);
        var p = g.Player1;
        B15PoolTest.WithMembers(g, new[] { "EDR_849", "CORE_EX1_028", "CORE_UNG_912" }, () =>
        {
            if (stormFirst) Play(g, p, "TLC_EVENT_400");
            var food = (Spell)Play(g, p, "TLC_830");
            if (finishBoth) QuestRules.Advance(food);
            if (!stormFirst) Play(g, p, "TLC_EVENT_400");
            var storm = p.SecretZone.ModernQuests.Single(q => q != food);
            Play(g, p, "CS2_171");
            Play(g, p, "CS2_172");
            Play(g, p, "EX1_028");
            Core2026Proof.Check(food.QuestProgress == (finishBoth ? 4 : 3) && storm.Zone == p.GraveyardZone,
                "same Beast progresses both quests");
            Core2026Proof.Check(p.Choice?.SourceId == storm.Id && p.Choice.NextChoice?.SourceId == storm.Id
                && p.Choice.NextChoice.NextChoice == null, "exactly two craft choices");
            foreach (var branch in new[] { g, g.CloneExact(history: true), Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools) })
            {
                var owner = branch.Player1;
                for (int i = 0; i < 2; i++) PlayerDecisionProof.Answer(branch, owner.Choice.Choices[0]);
                Core2026Proof.Check(owner.Choice == null && owner.HandZone.Count(c => c.Card.Id == "ICC_828t") == 1
                    && owner.HandZone.Count(c => c.Card.Id == "TLC_830t") == (finishBoth ? 1 : 0)
                    && owner.SecretZone.ModernQuests.Count == (finishBoth ? 0 : 1), "craft and quest settle independently");
                End(branch);
            }
        });
    }

    private static void Highlander()
    {
        var g = GiftedDiscoverProof.New(37, CardClass.MAGE);
        var p = g.Player1;
        foreach (var entity in p.DeckZone.ToArray()) p.SetasideZone.Add(p.DeckZone.Remove(entity));
        foreach (var card in Cards.All.Where(c => c.Collectible && c.Text != null && c.Text.Replace("\n", " ").Contains("no duplicates")))
        {
            var held = Add(p, card.Id);
            bool live = !card.Text.Contains("started");
            Core2026Proof.Check(PoweredUp.HasCondition(card) && PoweredUp.IsMet(held) == live, "empty deck vs duplicate start " + card.Id);
            var first = Entity.FromCard(p, Cards.FromId("EX1_028"), zone: p.DeckZone);
            var second = Entity.FromCard(p, Cards.FromId("CORE_EX1_028"), zone: p.DeckZone);
            Core2026Proof.Check(!PoweredUp.IsMet(held), "reprint duplicate " + card.Id);
            p.SetasideZone.Add(p.DeckZone.Remove(second));
            Core2026Proof.Check(PoweredUp.IsMet(held) == live, "last duplicate removed " + card.Id);
            p.DeckCards.Clear();
            Core2026Proof.Check(PoweredUp.IsMet(held), "singleton start " + card.Id);
            p.DeckCards.AddRange(new[] { first.Card, second.Card });
            p.SetasideZone.Add(p.DeckZone.Remove(first));
            p.SetasideZone.Add(p.HandZone.Remove(held));
        }
    }

    private static void Stormbrewer()
    {
        var g = GiftedDiscoverProof.New(18, CardClass.MAGE);
        var p = g.Player1;
        Play(g, p, "CS2_033");
        End(g); End(g);
        var target = Summon(p.Opponent, "CS2_182");
        var brewer = (Minion)Add(p, "TLC_107");
        Core2026Proof.Check(PoweredUp.IsMet(brewer), "Elemental enables Kindred");
        PlayEntity(g, p, brewer);
        var attack = p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source == brewer);
        Core2026Proof.Check(attack.Target == target && g.Process(attack) && target.Zone == p.Opponent.GraveyardZone,
            "Rush attacks only minion, combining pre-hit with combat damage");
    }
}
