using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class DrgWarriorProof
{
    internal static void Run()
    {
        // DRG_019 Scion of Ruin (not invoked vs invoked twice)
        DragonsProof.Case("DRG_019", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_019") == 1, "Scion without 2 Invokes summons no copies");
        });
        DragonsProof.Case("DRG_019", CardClass.WARRIOR, (game, p, card) =>
        {
            p[GameTag.INVOKE_COUNTER] = 2;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_019") == 3, "Scion after 2 Invokes summons 2 copies");
        });

        // DRG_020 EVIL Quartermaster
        DragonsProof.Case("DRG_020", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Armor == 3 && p.HandZone.Count == 1, "EVIL Quartermaster adds Lackey and 3 Armor");
        });

        // DRG_021 Ritual Chopper
        DragonsProof.Case("DRG_021", CardClass.WARRIOR, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_650"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_021" && p[GameTag.INVOKE_COUNTER] == 1 && p.Hero.AttackDamage == 4,
                "Ritual Chopper equips 1/2 weapon and Invokes (+3 hero attack)");
        });

        // DRG_022 Ramming Speed
        DragonsProof.Case("DRG_022", CardClass.WARRIOR, (game, p, card) =>
        {
            var left = DragonsProof.Summon(p.Opponent, "CS2_182");
            var right = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, left);
            DragonsProof.Check(left.Damage == 4 && right.Damage == 4, "Ramming Speed forces minion to attack neighbor");
        });

        // DRG_023 Skybarge
        DragonsProof.Case("DRG_023", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_146"));
            DragonsProof.Check(p.Opponent.Hero.Damage == 2, "Skybarge deals 2 damage after Pirate summoned");
        });

        // DRG_024 Sky Raider
        DragonsProof.Case("DRG_024", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 1 && p.HandZone[0] is Minion m && m.IsRace(Race.PIRATE), "Sky Raider adds Pirate");
        });

        // DRG_025 Ancharrr
        DragonsProof.Case("DRG_025", CardClass.WARRIOR, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("CS2_146"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            var atk = p.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target == p.Opponent.Hero);
            DragonsProof.Check(game.Process(atk) && p.HandZone.Any(e => e.Card.Id == "CS2_146"), "Ancharrr draws Pirate after hero attacks");
        });

        // DRG_026 Deathwing, Mad Aspect
        DragonsProof.Case("DRG_026", CardClass.WARRIOR, (game, p, card) =>
        {
            var f = DragonsProof.Summon(p, "CS2_182");
            var e1 = DragonsProof.Summon(p.Opponent, "CS2_182");
            var e2 = DragonsProof.Summon(p.Opponent, "CS2_120");
            DragonsProof.Play(game, card);
            DragonsProof.Check(f.Zone.Type == Zone.GRAVEYARD && e1.Zone.Type == Zone.GRAVEYARD && e2.Zone.Type == Zone.GRAVEYARD,
                "Deathwing, Mad Aspect attacks and kills all other minions");
            var dw = p.BoardZone.First(m => m.Card.Id == "DRG_026");
            DragonsProof.Check(dw.Damage == 10, "Deathwing took combined retaliation damage (4+4+2=10)");
        });
        DragonsProof.Case("DRG_026", CardClass.WARRIOR, (game, p, card) =>
        {
            var egg = DragonsProof.Summon(p.Opponent, "FP1_007");
            DragonsProof.Play(game, card);
            DragonsProof.Check(egg.Zone == p.Opponent.GraveyardZone && p.Opponent.BoardZone.Single().Card.Id == "FP1_007t"
                && ((Minion)card).Damage == 0, "Deathwing leaves the newly hatched Nerubian alive");
        });

        // DRG_249 Awaken!
        DragonsProof.Case("DRG_249", CardClass.WARRIOR, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_650"), zone: p.DeckZone);
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1 && p.Hero.AttackDamage == 3 && enemy.Damage == 1,
                "Awaken! Invokes and deals 1 to all minions");
        });

        // DRG_500 Molten Breath
        DragonsProof.Case("DRG_500", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "EX1_116"); // non-dragon? use Dragon: CS2_189? use DRG_054
            DragonsProof.AddToHand(p, "DRG_054");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card, enemy);
            DragonsProof.Check(enemy.Zone.Type == Zone.GRAVEYARD && p.Hero.Armor == 5,
                "Molten Breath deals 5 and gains 5 Armor while holding a Dragon");
        });

        Console.WriteLine("PASS DRG Warrior proofs (10 cards)");
    }
}
