using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class JumpscareProof
{
    internal static void Run() => StandardSetsProof.Case("EDR_882", (g, p, id) => {
        var replay = GiftedDiscoverProof.New(g.Seed, CardClass.WARRIOR);
        var owner = replay.Player1;
        int deck = owner.DeckZone.Count;
        // Tess must finish the replayed Discover, not consume its choice and strand the recipe.
        owner.PlayHistory.Add(new PlayHistoryEntry(Cards.FromId(id)));
        PoolPilotProof.Resume(replay, next => {
            Core2026Proof.Play(next, next.Player1, "GIL_598");
            Core2026Proof.Check(next.Player1.Choice == null && !next.Resolution.HasSuspendedEffect && next.SpellCompletion == null,
                id + " Tess replay completes Discover synchronously");
            Core2026Proof.Check(next.Player1.GraveyardZone.Count(c => c.Card.Id == id) == 1,
                id + " Tess replay completes cast once");
            Core2026Proof.Check(next.Player1.HandZone.Concat(next.Player1.DeckZone).Count(DarkGifts.Has) == 3
                && next.Player1.HandZone.Count + next.Player1.DeckZone.Count == deck + 3,
                "Tess Jumpscare grants one gifted Demon and shuffles unchosen offers with their gifts");
            Core2026Proof.End(next);
        });

        var filter = OfflinePoolFilter.Discover(type: CardType.MINION, minCost: 5, race: Race.DEMON);
        // #471 (reverses D9 / dg10-jumpscare-shuffled-offers): unchosen shuffled Demons keep their gifts.
        GiftedDiscoverProof.Exercise(g.Seed, id, new[] { CardClass.DEMONHUNTER }, filter, shuffle: true);
        foreach (int free in new[] { 0, 1 })
        {
            var game = GiftedDiscoverProof.New(g.Seed, CardClass.DEMONHUNTER);
            GiftedDiscoverProof.Open(game, id);
            var offers = GiftedDiscoverProof.Offers(game, id, filter);
            GiftedDiscoverProof.Pair(game, offers[0], "EDR_100t5");
            while (!game.Player1.DeckZone.IsFull) Entity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.DeckZone);
            for (int i = 0; i < free; i++) game.Player1.SetasideZone.Add(game.Player1.DeckZone.Remove(game.Player1.DeckZone.TopCard));
            int before = game.Player1.DeckZone.Count;
            PoolPilotProof.Resume(game, next => {
                GiftedDiscoverProof.Choose(next, offers, unchosenKeepGifts: null);
                Core2026Proof.Check(next.Player1.DeckZone.Count == before + free, "full/one-free deck slot respected");
                Core2026Proof.Check(offers.Skip(1).Count(x => next.IdEntityDic[x.Id].Zone == next.Player1.DeckZone) == free,
                    "shuffle only offers that fit");
                // #471: only the offers that actually shuffled into the deck keep their displayed gifts.
                Core2026Proof.Check(offers.Skip(1).All(x => DarkGifts.Has(next.IdEntityDic[x.Id])
                    == (next.IdEntityDic[x.Id].Zone == next.Player1.DeckZone)), "gift kept exactly on shuffled offers");
            });
        }
        WallowCannotClaimLastSlot(g.Seed, id, filter);
    });

    private static void WallowCannotClaimLastSlot(long seed, string id, OfflinePoolFilter filter)
    {
        var game = GiftedDiscoverProof.New(seed, CardClass.DEMONHUNTER);
        var owner = game.Player1;
        var wallow = Add(owner, "EDR_487");
        GiftedDiscoverProof.Open(game, id);
        var offers = GiftedDiscoverProof.Offers(game, id, filter);
        GiftedDiscoverProof.Pair(game, offers[0], "EDR_100t2");
        GiftedDiscoverProof.Pair(game, offers[1], "EDR_100t8");
        while (owner.DeckZone.FreeSpace > 1)
            Entity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.DeckZone);

        GiftedDiscoverProof.Choose(game, offers, unchosenKeepGifts: null);
        Core2026Proof.Check(owner.DeckZone.IsFull && offers[1].Zone == owner.DeckZone
            && DarkGifts.GiftsOf(offers[1]).Single().Card.Id == "EDR_100t8e1",
            "Jumpscare admits the Sweet Dreams Demon into the last slot with its gift");
        Core2026Proof.Check(wallow.Zone == owner.HandZone
            && DarkGifts.GiftsOf(wallow).Count(gift => gift.Card.Id == "EDR_100t8e1") == 1,
            "Wallow mirrors Sweet Dreams once after admission and stays in hand");
        Core2026Proof.Check(offers[2].Zone == owner.SetasideZone && !DarkGifts.Has(offers[2]),
            "overflow offer stays in set-aside without a gift");
    }
}
