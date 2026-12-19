using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgShamanProof
{
    internal static void Run()
    {
        // DRG_096 Bandersmosh — shifts into a 5-mana 5/5 Legendary at start of turn in hand.
        DragonsProof.Case("DRG_096", CardClass.SHAMAN, (game, p, card) =>
        {
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            var shifted = (Minion)p.HandZone.Single(e => e.Id == card.Id);
            CheckBandersmoshForm(shifted);
            int recurrenceId = AttachmentId(shifted, "DRG_096e");
            foreach (var next in new[] { game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools), game })
            {
                for (int turn = 0; turn < 3; turn++)
                {
                    int statsId = AttachmentId(next.IdEntityDic[card.Id], "DRG_096e2");
                    Core2026Proof.End(next);
                    Core2026Proof.End(next);
                    var again = (Minion)next.Player1.HandZone.Single(e => e.Id == card.Id);
                    CheckBandersmoshForm(again);
                    DragonsProof.Check(AttachmentId(again, "DRG_096e") == recurrenceId
                        && AttachmentId(again, "DRG_096e2") != statsId, "Bandersmosh rerolls with the same recurrence after clone or restore");
                    DragonsProof.Check(RecurrenceSubscriptions(next, nameof(TriggerManager.PlayCardTrigger)) == 0
                        && RecurrenceSubscriptions(next, nameof(TriggerManager.TurnStartTrigger)) == 1,
                        "Bandersmosh rerolls keep trigger subscription counts stable");
                }
                var held = next.IdEntityDic[card.Id];
                next.Player1.SetasideZone.Add(next.Player1.HandZone.Remove(held));
                DragonsProof.Check(held.AppliedEnchantments.All(e => e.Card.Id != "DRG_096e")
                    && RecurrenceSubscriptions(next, nameof(TriggerManager.TurnStartTrigger)) == 0,
                    "Bandersmosh recurrence and subscription expire on hand exit");
            }
        });
        BandersmoshCopy();
        BandersmoshMirrex();

        // DRG_211 Squallhunter
        DragonsProof.Case("DRG_211", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_211") && p.OverloadOwed == 2,
                "Squallhunter lands with Overload (2)");
        });

        // DRG_215 Storm's Wrath
        DragonsProof.Case("DRG_215", CardClass.SHAMAN, (game, p, card) =>
        {
            var m = DragonsProof.Summon(p, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(m.AttackDamage == 5 && m.Health == 6 && p.OverloadOwed == 1,
                "Storm's Wrath gives friendly minions +1/+1 and Overloads (1)");
        });

        // DRG_216 Surging Tempest
        DragonsProof.Case("DRG_216", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var st = p.BoardZone.First(m => m.Card.Id == "DRG_216");
            DragonsProof.Check(st.AttackDamage == 1, "Surging Tempest is 1/3 without Overload");
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_215"));
            DragonsProof.Check(st.AttackDamage == 3, "Surging Tempest gains +1 aura while Overloaded (+1 from Storm's Wrath too)");
        });

        // DRG_217 Dragon's Pack (invoked twice vs not)
        DragonsProof.Case("DRG_217", CardClass.SHAMAN, (game, p, card) =>
        {
            p[GameTag.INVOKE_COUNTER] = 2;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_217t" && m.AttackDamage == 5 && m.Health == 6 && m.HasTaunt) == 2,
                "Dragon's Pack after 2 Invokes summons two 5/6 Taunt wolves");
        });

        // DRG_218 Corrupt Elementalist
        DragonsProof.Case("DRG_218", CardClass.SHAMAN, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_620"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 2 && p.BoardZone.Count(m => m.Card.Id == "DRG_238t14t3") == 2,
                "Corrupt Elementalist Invokes twice and summons two 2/1 Rush Elementals");
        });

        // DRG_223 Cumulo-Maximus (unoverloaded vs overloaded)
        DragonsProof.Case("DRG_223", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Opponent.Hero.Damage == 0, "Cumulo-Maximus without Overload deals no damage");
        });
        DragonsProof.Case("DRG_223", CardClass.SHAMAN, (game, p, card) =>
        {
            p.OverloadOwed = 1;
            DragonsProof.Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 5, "Cumulo-Maximus while Overloaded deals 5 damage");
        });

        // DRG_224 Nithogg
        DragonsProof.Case("DRG_224", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_224t") == 2, "Nithogg summons two 0/3 Eggs");
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_224t2" && m.AttackDamage == 4 && m.Health == 4 && m.IsRush) == 2,
                "Storm Eggs hatch into 4/4 Rush Storm Drakes next turn");
        });

        // DRG_248 Invocation of Frost
        DragonsProof.Case("DRG_248", CardClass.SHAMAN, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_620"), zone: p.DeckZone);
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, enemy);
            DragonsProof.Check(enemy.IsFrozen && p[GameTag.INVOKE_COUNTER] == 1 && p.BoardZone.Any(m => m.Card.Id == "DRG_238t14t3"),
                "Invocation of Frost freezes enemy and Invokes Galakrond");
        });

        Console.WriteLine("PASS DRG Shaman proofs (9 cards)");
    }

    private static int AttachmentId(IPlayable card, string id) => card.AppliedEnchantments.Single(e => e.Card.Id == id).Id;

    private static int RecurrenceSubscriptions(Game game, string channel) => game.TriggerManager.Events.GetSubscriptions(channel)
        .Count(e => e.EntityOwner?.Card.Id == "DRG_096e");

    private static void CheckBandersmoshForm(Minion form) =>
        DragonsProof.Check(form.Card.Id != "DRG_096" && form.Card.Rarity == Rarity.LEGENDARY
            && form.Cost == 5 && form.AttackDamage == 5 && form.Health == 5,
            "Bandersmosh shifts into a 5-mana 5/5 Legendary minion in hand");

    private static void BandersmoshCopy()
    {
        var game = DragonsProof.NewGame(CardClass.SHAMAN);
        var p = game.Player1;
        var held = DragonsProof.AddToHand(p, "DRG_096");
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        foreach (var other in p.HandZone.Where(e => e.Id != held.Id).ToArray())
            p.SetasideZone.Add(p.HandZone.Remove(other));
        Core2026Proof.End(game);
        var opponent = p.Opponent;
        var before = opponent.HandZone.ToArray();
        DragonsProof.Play(game, DragonsProof.AddToHand(opponent, "EDR_521"));
        var copy = (Minion)opponent.HandZone.Single(e => !before.Contains(e));
        int copyRecurrence = AttachmentId(copy, "DRG_096e");
        DragonsProof.Check(copyRecurrence != AttachmentId(held, "DRG_096e") && copy.Card.Id == held.Card.Id,
            "Tricky Satyr copies shifted Bandersmosh with its own recurrence");
        int statsId = AttachmentId(copy, "DRG_096e2");
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        copy = (Minion)game.IdEntityDic[copy.Id];
        CheckBandersmoshForm(copy);
        DragonsProof.Check(AttachmentId(copy, "DRG_096e") == copyRecurrence && AttachmentId(copy, "DRG_096e2") != statsId,
            "Copied Bandersmosh rerolls on its new owner's turn");
    }

    private static void BandersmoshMirrex()
    {
        var game = DragonsProof.NewGame(CardClass.SHAMAN);
        var p = game.Player1;
        var held = DragonsProof.AddToHand(p, "DRG_096");
        var pool = Cards.RandomPool(game, PoolDestination.Hand, held, p).All
            .Where(c => c.Type == CardType.MINION && c.Rarity == Rarity.LEGENDARY && c.Id != "DRG_096").ToArray();
        int mirrex = Array.FindIndex(pool, c => c.Id == "DINO_407");
        DragonsProof.Check(mirrex >= 0, "Mirrex is eligible for Bandersmosh");
        var rng = game.Random.Clone();
        int seed = Enumerable.Range(1, 10000).First(seed =>
        {
            rng.SetSeed(seed);
            return rng.Next(pool.Length) == mirrex;
        });
        game.SetRandomSeed(seed);
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        DragonsProof.Check(held.Card.Id == "DINO_407", "Bandersmosh rolls Mirrex");
        int bandersmoshRecurrence = AttachmentId(held, "DRG_096e");
        int mirrexRecurrence = AttachmentId(held, "DINO_407e");
        foreach (var next in new[] { game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools), game })
        {
            Core2026Proof.End(next);
            DragonsProof.Play(next, DragonsProof.AddToHand(next.Player2, "CS2_200"));
            var form = (Minion)next.IdEntityDic[held.Id];
            DragonsProof.Check(form.Card.Id == "CS2_200" && form.Cost == 3 && form.AttackDamage == 3 && form.Health == 4
                && AttachmentId(form, "DRG_096e") == bandersmoshRecurrence,
                "Mirrex copies an enemy play and keeps Bandersmosh's recurrence");
            Core2026Proof.End(next);
            form = (Minion)next.IdEntityDic[held.Id];
            CheckBandersmoshForm(form);
            DragonsProof.Check(AttachmentId(form, "DRG_096e") == bandersmoshRecurrence
                && AttachmentId(form, "DINO_407e") == mirrexRecurrence, "Bandersmosh rerolls while retaining both recurrences");
        }
    }
}
