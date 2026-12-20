using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgRogueProof
{
    internal static void Run()
    {
        DragonsProof.Case("DRG_027", CardClass.ROGUE, (game, p, card) =>
        {
            p[GameTag.INVOKE_COUNTER] = 1;
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_027"));
            DragonsProof.Check(p.HandZone.Count == 1, "Skulker gives no Coins after one Invoke");
            p[GameTag.INVOKE_COUNTER] = 2;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 3 && p.HandZone.All(e => e.Card.Id == "GAME_005"), "Skulker gives three Coins after two Invokes");
        });

        DragonsProof.Case("DRG_028", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Choice?.Choices.Count == 3, "Dragon's Hoard offers three cards");
            var pool = Cards.RandomPool(game, PoolDestination.Hand, card, p);
            DragonsProof.Check(p.Choice.Choices.Select(id => game.IdEntityDic[id].Card).All(definition =>
                definition.Type == CardType.MINION && definition.Rarity == Rarity.LEGENDARY &&
                definition.Class != CardClass.NEUTRAL && !pool.InClass(definition, CardClass.ROGUE)),
                "Dragon's Hoard offers only Legendary minions from other classes");
            DragonsProof.VerifyCloneAndSnapshot(game, "Dragon's Hoard pending choice");
            DragonsProof.Choose(game, p);
            DragonsProof.Check(p.HandZone.Count == 1, "Dragon's Hoard adds the selected minion to hand");
        });

        DragonsProof.Case("DRG_030", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_610");
            var target = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, target);
            DragonsProof.Check(target.AttackDamage == 5 && p[GameTag.INVOKE_COUNTER] == 1, "Praise Galakrond buffs its target and Invokes");
        });

        DragonsProof.Case("DRG_031", CardClass.ROGUE, Apothecary);

        DragonsProof.Case("DRG_033", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Check(card.Cost == 6, "Candle Breath costs six without a Dragon");
            var dragon = DragonsProof.AddToHand(p, "DRG_036");
            game.AuraUpdate();
            DragonsProof.Check(card.Cost == 3, "Candle Breath costs three while holding a Dragon");
            p.SetasideZone.Add(p.HandZone.Remove(dragon));
            game.AuraUpdate();
            DragonsProof.Check(card.Cost == 6, "Candle Breath loses its discount when the Dragon leaves hand");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 3, "Candle Breath draws three");
        });

        DragonsProof.Case("DRG_034", CardClass.ROGUE, (game, p, card) =>
        {
            var first = Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
            var second = Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 2 && first.Zone == p.HandZone && second.Zone == p.HandZone,
                "Stowaway draws both added entities while leaving their original-deck copies alone");
        });

        DragonsProof.Case("DRG_035", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 2 && p.HandZone.All(e => e is Minion m &&
                m.Card.Id == "DRG_035t" && m.IsRace(Race.PIRATE) && m.AttackDamage == 1 && m.Health == 1),
                "Bloodsail Flybooter adds two 1/1 Sky Pirates");
        });

        DragonsProof.Case("DRG_036", CardClass.ROGUE, Waxadred);
        DragonsProof.Case("DRG_037", CardClass.ROGUE, Flik);

        DragonsProof.Case("DRG_247", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_610");
            DragonsProof.Summon(p, "CS2_142");
            var damaged = DragonsProof.Summon(p.Opponent, "CS2_182");
            damaged.Damage = 1;
            DragonsProof.Check(!p.Options().Any(t => t.Source?.Id == card.Id && t.Target?.Id == damaged.Id),
                "Seal Fate cannot target a damaged character");
            DragonsProof.Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 4 && p[GameTag.INVOKE_COUNTER] == 1,
                "Seal Fate applies Spell Damage and Invokes");
        });

        Console.WriteLine("PASS Descent of Dragons Rogue proofs");
    }

    private static void Apothecary(Game game, Controller p, IPlayable card)
    {
        var donor = Entity.FromCard(p, Cards.FromId("CORE_EX1_096"), zone: p.DeckZone);
        DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_031"));
        DragonsProof.Check(donor.Zone == p.DeckZone, "Apothecary without Combo leaves the Deathrattle in the deck");
        DragonsProof.Play(game, card);
        DragonsProof.Check(donor.Zone == p.HandZone && card.HasDeathrattle, "Apothecary draws the minion and gains its Deathrattle");

        DragonsProof.VerifyCloneAndSnapshot(game, "Apothecary with captured Deathrattle");
        foreach (var branch in new[] { game, game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools) })
        {
            var apothecary = (Minion)branch.IdEntityDic[card.Id];
            int handBefore = branch.Player1.HandZone.Count;
            apothecary.ToBeDestroyed = true;
            branch.DeathProcessingAndAuraUpdate();
            DragonsProof.Check(branch.Player1.HandZone.Count == handBefore + 1, "Apothecary's copied Loot Hoarder Deathrattle draws a card");
            DragonsProof.SameState(game, branch, "Apothecary Deathrattle resolution");
        }
    }

    private static void Waxadred(Game game, Controller p, IPlayable card)
    {
        DragonsProof.Play(game, card);
        ((Minion)card).ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        var candle = p.DeckZone.Single(e => e.Card.Id == "DRG_036t");
        DragonsProof.VerifyCloneAndSnapshot(game, "Waxadred with a shuffled Candle");
        int deckBefore = p.DeckZone.Count;
        Generic.Draw(p, candle);
        game.DeathProcessingAndAuraUpdate();
        DragonsProof.Check(p.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_036" && m.Id != card.Id && m.Health == 5),
            "Drawing the Candle summons a fresh Waxadred");
        DragonsProof.Check(candle.Zone == p.GraveyardZone && p.HandZone.Count == 1 && p.DeckZone.Count == deckBefore - 2,
            "The Candle is cast and draws one replacement card");
    }

    private static void Flik(Game game, Controller p, IPlayable card)
    {
        const string victim = "CS2_182";
        var target = DragonsProof.Summon(p.Opponent, victim);
        var victims = new List<IPlayable> { target, DragonsProof.Summon(p, victim), DragonsProof.Summon(p.Opponent, victim) };
        foreach (var owner in new[] { p, p.Opponent })
        {
            victims.Add(DragonsProof.AddToHand(owner, victim));
            victims.Add(owner.DeckZone.First());
        }
        var bystander = DragonsProof.Summon(p.Opponent, "CS2_231");
        var survivingHandCard = DragonsProof.AddToHand(p, "CS2_231");
        DragonsProof.Play(game, card, target);
        DragonsProof.Check(victims.All(e => e.Zone == e.Controller.GraveyardZone), "Flik destroys copies on both boards, in both hands and in both decks");
        DragonsProof.Check(new[] { p, p.Opponent }.All(owner => owner.DeckZone.All(e => e.Card.Id != victim)),
            "Flik removes every deck copy");
        DragonsProof.Check(bystander.Zone == p.Opponent.BoardZone && survivingHandCard.Zone == p.HandZone, "Flik leaves other cards alone");
    }
}
