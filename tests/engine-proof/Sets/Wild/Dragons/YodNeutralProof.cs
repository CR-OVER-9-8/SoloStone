using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class YodNeutralProof
{
    internal static void Run()
    {
        // YOD_006 Escaped Manasaber
        DragonsProof.Case("YOD_006", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var saber = p.BoardZone.First(m => m.Card.Id == "YOD_006");
            p.BaseMana = 10; p.UsedMana = 0;
            Core2026Proof.Attack(game, saber, p.Opponent.Hero);
            DragonsProof.Check(p.RemainingMana == 11, "Escaped Manasaber gains 1 temporary Mana on attack");
        });

        // YOD_028 Skydiving Instructor
        DragonsProof.Case("YOD_028", CardClass.MAGE, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("CS2_189"), zone: p.DeckZone); // 1-cost Elven Archer
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "CS2_189"), "Skydiving Instructor summons 1-Cost minion from deck");
        });

        // YOD_029 Hailbringer
        DragonsProof.Case("YOD_029", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "YOD_029t") == 2, "Hailbringer summons two 1/1 Ice Shards");
        });

        // YOD_030 Licensed Adventurer
        DragonsProof.Case("YOD_030", CardClass.PALADIN, (game, p, card) =>
        {
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_008"));
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "GAME_005"), "Licensed Adventurer adds Coin while controlling Sidequest");
        });

        // YOD_032 Frenzied Felwing
        DragonsProof.Case("YOD_032", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Check(card.Cost == 4, "Frenzied Felwing starts at 4");
            Generic.DamageCharFunc(p.Hero, p.Opponent.Hero, 3, false);
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Check(card.Cost == 1, "Frenzied Felwing discounts by 3 after 3 damage to enemy hero this turn");
            DragonsProof.Play(game, card);
        });

        // YOD_033 Boompistol Bully
        DragonsProof.Case("YOD_033", CardClass.MAGE, (game, p, card) =>
        {
            var oppBc = DragonsProof.AddToHand(p.Opponent, "CS2_189"); // 1-cost Battlecry
            var oppVanilla = DragonsProof.AddToHand(p.Opponent, "CS2_182"); // 4-cost no Battlecry
            DragonsProof.Play(game, card);
            DragonsProof.Check(oppBc.Cost == 6 && oppVanilla.Cost == 4, "Boompistol Bully increases enemy Battlecry cost by 5");
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(oppBc.Cost == 1, "Boompistol Bully aura expires after opponent turn");
        });

        // YOD_035 Grand Lackey Erkh
        DragonsProof.Case("YOD_035", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DAL_613"));
            DragonsProof.Check(p.HandZone.Count == 1, "Grand Lackey Erkh adds a Lackey after playing a Lackey");
        });

        // YOD_038 Sky Gen'ral Kragg
        DragonsProof.Case("YOD_038", CardClass.PALADIN, (game, p, card) =>
        {
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_008"));
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "YOD_038t" && m.AttackDamage == 4 && m.Health == 2 && m.IsRush),
                "Sky Gen'ral Kragg summons 4/2 Rush Sharkbait after playing a Sidequest");
        });

        Console.WriteLine("PASS YOD Neutral proofs (8 cards)");
    }
}
