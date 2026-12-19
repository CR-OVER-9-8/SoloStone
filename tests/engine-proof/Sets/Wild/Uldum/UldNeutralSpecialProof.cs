using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldNeutralSpecialProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_209", (g, p, id) =>
        {
            Play(g, p, id);
            var choice = p.Choice.Choices.Single(i => g.IdEntityDic[i].Card.Id == "ULD_209t");
            Expect(p.Choice.Choices.Count == 4, "four options");
            CoreCostProof.Answer(g, choice);
            Expect(p.HandZone.Single() is Spell && p.HandZone.Single().Card.Id != "ULD_209t", "mystery spell");
        });
        UldumProof.Case("ULD_209", (g, p, id) =>
        {
            var quest = (Spell)Play(g, p, "TLC_460");
            Play(g, p, "ULD_309");
            Play(g, p, id);
            int choice = p.Choice.Choices.First(i => g.IdEntityDic[i].Card.Id != "ULD_209t");
            CoreCostProof.Answer(g, choice);
            var spell = p.HandZone.Single();
            Expect(spell.Id == choice && spell.Cost == Math.Max(0, spell.Card.Cost - 1), "discount Vulpera's chosen spell");
            Expect(quest.QuestProgress == 1 && g.HistoryFacts.Query.Discoveries().Count() == 1, "Vulpera discovers once");
        });
        UldumProof.Case("ULD_229", (g, p, id) =>
        {
            var a = p.DeckZone.Last();
            while (!p.Opponent.BoardZone.IsFull) Summon(p.Opponent, "CS2_120");
            var b = Entity.FromCard(p.Opponent, Cards.FromId("ULD_135"));
            p.Opponent.DeckZone.Add(b);
            Play(g, p, id);
            Expect(p.DeckZone.Last() == b && p.Opponent.DeckZone.Last() == a &&
                a.Controller == p.Opponent && b.Controller == p, "swap top entities");
            Generic.Draw(p, b);
            p.UsedMana = 0;
            foreach (var game in new[] { g, Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools) })
            {
                var oasis = game.IdEntityDic[b.Id];
                Expect(oasis.ChooseOnePlayables.All(x => x.Controller == game.Player1)
                    && game.Player1.Options().OfType<PlayCardTask>().Any(x => x.Source == oasis && x.ChooseOne == 1),
                    "Hidden Oasis uses recipient board");
            }
        });
        UldumProof.Case("ULD_304", (g, p, id) =>
        {
            Add(p, "CS2_023"); Add(p, "CS2_029");
            Play(g, p, id);
            Expect(p.BoardZone.Count == 3 && p.BoardZone.Any(m => m.Card.Cost == 3) &&
                p.BoardZone.Any(m => m.Card.Cost == 4), "spell cost buckets");
        });
        UldumProof.Case("ULD_309", (g, p, id) =>
        {
            Play(g, p, id);
            foreach (var source in new[] { "DED_002", "TIME_432", "TIME_701" })
            {
                var game = g.CloneExact(history: true);
                var owner = game.Player1;
                foreach (var player in new[] { owner, owner.Opponent })
                    while (!player.DeckZone.IsEmpty) player.SetasideZone.Add(player.DeckZone.Draw());
                var own = Entity.FromCard(owner, Cards.FromId(source == "TIME_701" ? "MEND_044" : "CS2_182"));
                var enemy = Entity.FromCard(owner.Opponent, Cards.FromId("CS2_120"));
                owner.DeckZone.Add(own);
                owner.Opponent.DeckZone.Add(enemy);
                Play(game, owner, source);
                CoreCostProof.Answer(game, owner.Choice.Choices.Single());
                if (source == "TIME_432") CoreCostProof.Answer(game, owner.Choice.Choices.Single());
                Expect(owner.HandZone.Count == (source == "TIME_432" ? 2 : 1)
                    && owner.HandZone.All(x => x.Cost == x.Card.Cost - 1), source + " discounts deliveries once");
                Expect(enemy.Cost == enemy.Card.Cost && (source == "TIME_701"
                    ? own.Zone == owner.HandZone : own.Zone == owner.DeckZone && own.Cost == own.Card.Cost),
                    source + " preserves originals on copy");
            }
            Play(g, p, "ULD_188");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
            var picked = p.HandZone.Single();
            var baseline = Add(p, picked.Card.Id);
            Expect(picked.AppliedEnchantments?.Any(e => e.Card.Id == "ULD_309e") == true
                && picked.Cost == Math.Max(0, baseline.Cost - 1), "discount after Discover");
        });
        UldumProof.Case("ULD_309", (g, p, id) =>
        {
            Play(g, p, id);
            Play(g, p, "TLC_483");
            var quest = (Spell)Play(g, p, "TLC_460");
            QuestRules.Advance(quest, quest.QuestTotalProgress - 1);
            while (p.HandZone.Count < 8) Add(p, "CS2_182"); // Also keeps the Shatter halves apart.
            foreach (string source in new[] { "TIME_701", "TIME_432" })
            {
                var game = g.CloneExact(history: true);
                var owner = game.Player1;
                var circle = DiscoverRealProof.Deck(owner, "CATA_134").Single();
                Play(game, owner, source);
                Expect(owner.HandZone.Count == 8, "eight cards before the Discover answer");
                CoreCostProof.Answer(game, owner.Choice.Choices.Single());
                var halves = owner.HandZone.Where(card => card.Card.Id is "CATA_134t" or "CATA_134t2").ToArray();
                Expect(halves.Length == 2 && halves.All(half => half.Cost == half.Card.Cost - 2),
                    source + " applies both Discover discounts before Shatter");
                Expect(owner.PendingQuestRewards.Single().CardId == "TLC_460t" && owner.HandZone.IsFull,
                    source + " finishes the Discover Quest with its reward waiting for a slot");
                if (owner.Choice != null) CoreCostProof.Answer(game, owner.Choice.Choices.First());
                Expect(source == "TIME_701" ? circle[GameTag.ZONE] == (int)Zone.REMOVEDFROMGAME
                    : circle.Zone == owner.DeckZone && circle.Cost == circle.Card.Cost,
                    source + " retires only the delivered Shatter parent");
            }
        });
        UldumProof.Case("ULD_309", (g, p, id) =>
        {
            Play(g, p, id);
            var location = DiscoverRealProof.Deck(p, "JAIL_877").Single();
            Play(g, p, "CORE_DS1_184");
            CoreCostProof.Answer(g, p.Choice.Choices.Single());
            Expect(location.Zone == p.HandZone && location.Cost == location.Card.Cost - 1,
                "Tracking discounts the Location before drawing it");

            var original = DiscoverRealProof.Deck(p.Opponent, "JAIL_877").Single();
            Add(p, "EX1_284");
            Play(g, p, "CFM_605");
            int offer = p.Choice.Choices.Single();
            CoreCostProof.Answer(g, offer);
            var copy = g.IdEntityDic[offer];
            Expect(copy.Zone == p.HandZone && copy.Cost == original.Card.Cost - 1 && original.Cost == original.Card.Cost,
                "Drakonid Operative discounts the Location offer on setaside");
        });
        UldumProof.Case("ULD_705", (g, p, id) =>
        {
            Play(g, p, id);
            for (int i = 0; i < 5; i++) Summon(p, id);
            Play(g, p, id);
            Expect(p.BoardZone.Single().Card.Id == "ULD_705t", "sacrifice seven");
            End(g);
            Expect(p.Opponent.Hero.Damage == 20, "Ra");
        });
        UldumProof.Case("ULD_727", (g, p, id) =>
        {
            var quest = (Spell)Play(g, p, "TLC_460");
            Expect(Cards.FromId(id).ConsumesHistory, "enrolls history consumer");
            Kill(g, Summon(p, "CS2_120"));
            Play(g, p, id);
            if (p.Choice != null) CoreCostProof.Answer(g, p.Choice.Choices.First());
            Expect(quest.QuestProgress == 1 && g.HistoryFacts.Query.Discoveries().Count() == 1, "Body Wrapper discovers once");
            Expect(p.DeckZone.Count(x => x.Card.Id == "CS2_120") == 1 && p.HandZone.Count == 0, "return to deck");
        });
    }
}
