using SabberStoneCore.CardSets.Client.Sets.Wild.Dragons;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgPriestProof
{
    internal static void Run()
    {
        MurozondReplaysOpponentLastTurn();
        TimeRipDestroysAndInvokes();
        FateWeaverDiscountsHand();
        WhispersOfEvilAddsLackey();
        GraveRuneResurrectsTwoCopies();
        DiscipleInvokes();
        ChronobreakerDragonDeathrattle();
        EnvoyOfLazulGuessing();
        BreathOfTheInfiniteDamage();
        MindflayerKaahrjCopiesChosen();
        Console.WriteLine("PASS DRG Priest proofs (10 cards)");
    }

    // DRG_090 Murozond the Infinite — replay the opponent's previous-turn plays, not your own.
    private static void MurozondReplaysOpponentLastTurn()
    {
        // Case stages Murozond in hand; the scenario spends two turns so the opponent's last-turn
        // plays (a Yeti and Arcane Intellect) are the only things Murozond can replay.
        DragonsProof.Case("DRG_090", CardClass.PRIEST, (game, p, card) =>
        {
            var opp = p.Opponent;
            p.BaseMana = 10; p.UsedMana = 0;
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_182"));
            Core2026Proof.End(game);
            opp.BaseMana = 10; opp.UsedMana = 0;
            DragonsProof.Play(game, DragonsProof.AddToHand(opp, "CS2_182"));
            DragonsProof.Play(game, DragonsProof.AddToHand(opp, "CS2_023"));
            Core2026Proof.End(game);
            int handBeforePlay = p.HandZone.Count;
            p.BaseMana = 10; p.UsedMana = 0;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 2,
                "Murozond summons a copy of the opponent's Yeti");
            DragonsProof.Check(p.HandZone.Count == handBeforePlay + 1,
                "Murozond's replayed Arcane Intellect draws 2 for its controller");
            DragonsProof.Check(opp.BoardZone.Count(m => m.Card.Id == "CS2_182") == 1,
                "the opponent keeps its own Yeti and is not replayed twice");
        });

        // Turn 1: there is no previous opponent turn, so nothing is replayed.
        DragonsProof.Case("DRG_090", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_090") && p.HandZone.Count == 0,
                "Murozond on turn 1 replays nothing");
        });
    }

    // DRG_246 Time Rip — destroy a minion, then Invoke.
    private static void TimeRipDestroysAndInvokes()
    {
        DragonsProof.Case("DRG_246", CardClass.PRIEST, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_660"), zone: p.DeckZone);
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, enemy);
            DragonsProof.Check(enemy.Zone.Type == Zone.GRAVEYARD, "Time Rip destroys the target minion");
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1, "Time Rip invokes Galakrond");
        });
    }

    // DRG_300 Fate Weaver — hand discount only after two Invokes.
    private static void FateWeaverDiscountsHand()
    {
        DragonsProof.Case("DRG_300", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "CS2_182" && e.Cost == 4),
                "Fate Weaver without 2 Invokes leaves hand costs unchanged");
        });
        DragonsProof.Case("DRG_300", CardClass.PRIEST, (game, p, card) =>
        {
            p[GameTag.INVOKE_COUNTER] = 2;
            DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "CS2_182" && e.Cost == 3),
                "Fate Weaver after 2 Invokes reduces hand costs by (1)");
        });
    }

    // DRG_301 Whispers of EVIL — add a Lackey.
    private static void WhispersOfEvilAddsLackey()
    {
        DragonsProof.Case("DRG_301", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 1 && DragonsModules.IsLackey(p.HandZone[0].Card),
                "Whispers of EVIL adds a Lackey");
        });
    }

    // DRG_302 Grave Rune — granted Deathrattle summons 2 copies.
    private static void GraveRuneResurrectsTwoCopies()
    {
        DragonsProof.Case("DRG_302", CardClass.PRIEST, (game, p, card) =>
        {
            var yeti = DragonsProof.Summon(p, "CS2_182");
            DragonsProof.Play(game, card, yeti);
            DragonsProof.Check(yeti.HasDeathrattle, "Grave Rune grants the Deathrattle");
            Core2026Proof.Kill(game, yeti);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 2,
                "Grave Rune summons 2 copies when the enchanted minion dies");
        });
    }

    // DRG_303 Disciple of Galakrond — Invoke.
    private static void DiscipleInvokes()
    {
        DragonsProof.Case("DRG_303", CardClass.PRIEST, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_660"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_303"), "Disciple of Galakrond lands");
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1, "Disciple of Galakrond invokes Galakrond");
        });
    }

    // DRG_304 Chronobreaker — Dragon-gated enemy-wide 3 damage on death.
    private static void ChronobreakerDragonDeathrattle()
    {
        DragonsProof.Case("DRG_304", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var chrono = p.BoardZone.First(m => m.Id == card.Id);
            var e1 = DragonsProof.Summon(p.Opponent, "CS2_120");
            var e2 = DragonsProof.Summon(p.Opponent, "CS2_120");
            Core2026Proof.Kill(game, chrono);
            DragonsProof.Check(e1.Damage == 0 && e2.Damage == 0 && e1.Health == 3 && e2.Health == 3,
                "Chronobreaker without a Dragon deals no damage");
        });
        DragonsProof.Case("DRG_304", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_054");
            DragonsProof.Play(game, card);
            var chrono = p.BoardZone.First(m => m.Id == card.Id);
            var e1 = DragonsProof.Summon(p.Opponent, "CS2_120");
            var e2 = DragonsProof.Summon(p.Opponent, "CS2_120");
            var friend = DragonsProof.Summon(p, "CS2_182");
            Core2026Proof.Kill(game, chrono);
            DragonsProof.Check(e1.Zone.Type == Zone.GRAVEYARD && e2.Zone.Type == Zone.GRAVEYARD,
                "Chronobreaker with a Dragon deals 3 to all enemy minions");
            DragonsProof.Check(friend.Damage == 0, "Chronobreaker spares friendly minions");
        });
    }

    // DRG_306 Envoy of Lazul — guess a card in the opponent's hand to copy it.
    private static void EnvoyOfLazulGuessing()
    {
        // Empty opponent hand: no offers and no copy.
        DragonsProof.Case("DRG_306", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Choice == null, "Envoy of Lazul offers nothing when the opponent hand is empty");
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_306"), "Envoy of Lazul is still played");
        });

        // Correct guess: copy the card that is in the opponent's hand.
        DragonsProof.Case("DRG_306", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.AddToHand(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Choice != null && p.Choice.Choices.Count == 3, "Envoy of Lazul offers 3 cards");
            var offers = p.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
            int realIdx = Array.FindIndex(offers, e => p.Opponent.HandZone.Any(h => h.Card.IsSameCardAs(e.Card)));
            DragonsProof.Check(realIdx >= 0, "one offer matches the card in the opponent's hand");
            DragonsProof.Choose(game, p, realIdx);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "CS2_182"),
                "correct guess copies the card to hand");
        });

        // Wrong guess: a decoy copies nothing.
        DragonsProof.Case("DRG_306", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.AddToHand(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            var offers = p.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
            int wrongIdx = Array.FindIndex(offers, e => !p.Opponent.HandZone.Any(h => h.Card.IsSameCardAs(e.Card)));
            DragonsProof.Check(wrongIdx >= 0, "a decoy offer exists");
            DragonsProof.Choose(game, p, wrongIdx);
            DragonsProof.Check(!p.HandZone.Any(e => e.Card.Id == "CS2_182"), "wrong guess copies nothing");
        });
    }

    // DRG_307 Breath of the Infinite — Dragon gates the damage to enemies only.
    private static void BreathOfTheInfiniteDamage()
    {
        DragonsProof.Case("DRG_307", CardClass.PRIEST, (game, p, card) =>
        {
            var friend = DragonsProof.Summon(p, "CS2_182");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_120");
            DragonsProof.Play(game, card);
            DragonsProof.Check(friend.Damage == 2 && friend.Health == 3,
                "without a Dragon, Breath of the Infinite hits friendly minions too");
            DragonsProof.Check(enemy.Damage == 2 && enemy.Health == 1,
                "without a Dragon, Breath of the Infinite hits enemy minions");
        });
        DragonsProof.Case("DRG_307", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_054");
            var friend = DragonsProof.Summon(p, "CS2_182");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_120");
            DragonsProof.Play(game, card);
            DragonsProof.Check(friend.Damage == 0 && friend.Health == 5,
                "holding a Dragon spares friendly minions");
            DragonsProof.Check(enemy.Damage == 2 && enemy.Health == 1,
                "holding a Dragon still hits enemy minions");
        });
    }

    // DRG_308 Mindflayer Kaahrj — Deathrattle summons a new copy of the chosen enemy minion.
    private static void MindflayerKaahrjCopiesChosen()
    {
        DragonsProof.Case("DRG_308", CardClass.PRIEST, (game, p, card) =>
        {
            var beast = Card.CreateZombeastCard(Cards.FromId("TRL_348"), Cards.FromId("LOOT_125"));
            var enemy = (Minion)Entity.FromCard(p.Opponent, beast, zone: p.Opponent.BoardZone);
            DragonsProof.Play(game, card, enemy);
            p.UsedMana = 0;
            var rock = (Minion)DragonsProof.AddToHand(p, "BE_731");
            DragonsProof.Play(game, rock);
            Core2026Proof.Kill(game, rock);
            Core2026Proof.Kill(game, (Minion)card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == beast.Id && m.HasDivineShield && m.IsRush) == 2,
                "Rockfang and Kaahrj summon the composed Zombeast");
        });
        DragonsProof.Case("DRG_308", CardClass.PRIEST, (game, p, card) =>
        {
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, enemy);
            var kaahrj = p.BoardZone.First(m => m.Card.Id == "DRG_308");
            DragonsProof.Check(kaahrj.HasDeathrattle, "Kaahrj gains the chosen minion's Deathrattle");
            Core2026Proof.Kill(game, kaahrj);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 1,
                "Kaahrj summons a new copy of the chosen minion");
            DragonsProof.Check(enemy.Zone.Type == Zone.PLAY, "the chosen minion itself stays on the board");
        });
        DragonsProof.Case("DRG_308", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var kaahrj = p.BoardZone.First(m => m.Card.Id == "DRG_308");
            DragonsProof.Check(kaahrj.AppliedEnchantments == null || !kaahrj.AppliedEnchantments.Any(e => e.Card.Id == "DRG_308e"),
                "Kaahrj without a target has no Shadowborn enchantment");
            Core2026Proof.Kill(game, kaahrj);
            DragonsProof.Check(p.BoardZone.Count == 0, "Kaahrj without a target summons nothing");
        });
    }
}