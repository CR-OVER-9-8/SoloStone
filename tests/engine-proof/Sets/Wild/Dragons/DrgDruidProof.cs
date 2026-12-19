using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static DragonsProof;

internal static class DrgDruidProof
{
    internal static void Run()
    {
        Case("DRG_051", CardClass.DRUID, (game, p, card) =>
        {
            Play(game, card);
            var quest = (Spell)card;
            var discounted = AddToHand(p, "CS2_232");
            discounted.Cost = 6;
            Play(game, discounted);
            DragonsProof.Check(quest.Zone == p.SecretZone && quest.QuestProgress == 6, "Strength in Numbers counts actual mana paid");
            VerifyCloneAndSnapshot(game, "Strength in Numbers in progress");
            NextTurn(game, p);
            Play(game, AddToHand(p, "CS2_182"));
            DragonsProof.Check(quest.Zone == p.GraveyardZone && p.BoardZone.CountInteractable(m => m.Card.Id == "CS2_182") == 2,
                "Strength in Numbers recruits a minion at ten mana");
        });

        Case("DRG_311", CardClass.DRUID, (game, p, card) =>
        {
            var minion = Summon(p, "CS2_182");
            Play(game, card, minion, 1);
            DragonsProof.Check(minion.Health == 7 && minion.HasTaunt, "Small Repairs gives +2 Health and Taunt");
            Play(game, AddToHand(p, "DRG_311"), chooseOneIndex: 2);
            DragonsProof.Check(p.BoardZone.AnyInteractable(IsTreant), "Spin 'em Up summons a Treant");
            p.ChooseBoth = true;
            Play(game, AddToHand(p, "DRG_311"), minion);
            DragonsProof.Check(minion.Health == 9 && p.BoardZone.CountInteractable(IsTreant) == 2, "Treenforcements combines both choices");
        });

        Case("DRG_312", CardClass.DRUID, (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.BoardZone.AnyInteractable(m => IsTreant(m) && m.AttackDamage == 2 && m.Health == 2),
                "Shrubadier summons a 2/2 Treant");
        });

        Case("DRG_313", CardClass.DRUID, (game, p, card) =>
        {
            Play(game, card);
            Choose(game, p);
            DragonsProof.Check(((Minion)card).HasTaunt && p.HandZone.Single().Card.IsRace(Race.DRAGON),
                "Emerald Explorer has Taunt and discovers a Dragon");
        });

        Case("DRG_314", CardClass.DRUID, (game, p, card) =>
        {
            Summon(p, "DRG_311t");
            Summon(p, "DRG_311t");
            game.AuraUpdate();
            DragonsProof.Check(card.Cost == 1, "Aeroponics discounts each Treant by two");
            Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 2, "Aeroponics draws two cards");
        });

        Case("DRG_315", CardClass.DRUID, (game, p, card) =>
        {
            var nine = (Minion)Entity.FromCard(p, Cards.FromId("DRG_320"), zone: p.DeckZone);
            var ten = (Minion)Entity.FromCard(p, Cards.FromId("DRG_320"), zone: p.DeckZone);
            ten.Cost = 10;
            var spell = Entity.FromCard(p, Cards.FromId("CS2_005"), zone: p.DeckZone);
            var hand = AddToHand(p, "CS2_182");
            Play(game, card);
            DragonsProof.Check(nine.Cost == 10 && ten.Cost == 10 && nine.AttackDamage == 6 && ten.Health == 14,
                "Embiggen buffs minions and caps the cost increase at ten");
            DragonsProof.Check(spell.Cost == 1 && hand.Cost == 4, "Embiggen affects only minions in the deck");
        });

        Case("DRG_317", CardClass.DRUID, (game, p, card) =>
        {
            Play(game, card);
            Play(game, AddToHand(p, "CS2_005"));
            Attack(game, p);
            DragonsProof.Check(card.Zone == p.SecretZone && ((Spell)card).QuestProgress == 1, "Secure the Deck counts one hero attack");
            VerifyCloneAndSnapshot(game, "Secure the Deck in progress");
            NextTurn(game, p);
            Play(game, AddToHand(p, "CS2_005"));
            Attack(game, p);
            DragonsProof.Check(card.Zone == p.GraveyardZone && p.HandZone.Count(e => e.Card.Id == "CS2_005") == 3,
                "Secure the Deck gives three Claws after two hero attacks");
        });

        Case("DRG_319", CardClass.DRUID, (game, p, card) =>
        {
            var existing = Summon(p, "DRG_311t");
            var enemy = Summon(p.Opponent, "DRG_311t");
            Play(game, card);
            ((Minion)card).ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Play(game, AddToHand(p, "DRG_312"));
            DragonsProof.Check(p.BoardZone.CountInteractable(m => IsTreant(m) && m.AttackDamage == 3 && m.Health == 3) == 2
                && existing.Health == 3 && enemy.Health == 2, "Goru permanently buffs existing and future friendly Treants");
        });

        Case("DRG_320", CardClass.DRUID, (game, p, card) =>
        {
            Play(game, card);
            var portals = p.DeckZone.Where(e => e.Card.Id == "DRG_320t").ToArray();
            DragonsProof.Check(portals.Length == 7, "Ysera shuffles seven Dream Portals");
            // Give the portal draw a deterministic replacement at the top of the deck.
            var replacement = p.DeckZone.First(e => e.Card.Id == "CS2_182");
            p.DeckZone.PutOnTop(replacement);
            Generic.Draw(p, portals[0]);
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Check(p.BoardZone.AnyInteractable(m => m.Id != card.Id && m.IsRace(Race.DRAGON))
                && replacement.Zone == p.HandZone && portals[0].Zone == p.GraveyardZone,
                "A drawn Dream Portal casts, summons a Dragon, and draws a replacement");
        });

        Console.WriteLine("PASS DRG Druid proofs (9 cards)");
    }

    private static bool IsTreant(Minion minion) => minion.Card.Id == "DRG_311t";

    private static void Attack(Game game, Controller p) => DragonsProof.Check(game.Process(p.Options().First(t =>
        t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target == p.Opponent.Hero)), "hero attacks");

    private static void NextTurn(Game game, Controller p) =>
        DragonsProof.Check(game.Process(EndTurnTask.Any(p)) && game.Process(EndTurnTask.Any(p.Opponent)), "advance to next Druid turn");
}
