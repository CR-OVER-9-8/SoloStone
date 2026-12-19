using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static DragonsProof;

internal static class DrgHunterProof
{
    internal static void Run()
    {
        Case("DRG_006", CardClass.HUNTER, (game, p, card) =>
        {
            Summon(p, "CS2_142");
            var first = Summon(p.Opponent, "CS2_182");
            Play(game, card, first);
            DragonsProof.Check(first.Damage == 4 && p.Opponent.Hero.Damage == 0,
                "Corrosive Breath uses Spell Damage and needs a held Dragon to hit the hero");
            AddToHand(p, "DRG_254");
            var second = Summon(p.Opponent, "CS2_182");
            Play(game, AddToHand(p, "DRG_006"), second);
            DragonsProof.Check(second.Damage == 4 && p.Opponent.Hero.Damage == 4,
                "Corrosive Breath applies Spell Damage to both hits");
        });

        Case("DRG_007", CardClass.HUNTER, (game, p, card) =>
        {
            Play(game, card);
            var dragon = Summon(p, "DRG_254");
            game.AuraUpdate();
            Attack(game, p);
            DragonsProof.Check(p.Hero.Weapon.Durability == 2, "Stormhammer keeps durability while a friendly Dragon is present");
            VerifyCloneAndSnapshot(game, "Stormhammer protected by a Dragon");
            dragon.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Summon(p.Opponent, "DRG_254");
            NextTurn(game, p);
            Attack(game, p);
            DragonsProof.Check(p.Hero.Weapon.Durability == 1, "Stormhammer loses durability with only an enemy Dragon present");
        });

        Case("DRG_010", CardClass.HUNTER, (game, p, card) =>
        {
            var rush = Entity.FromCard(p, Cards.FromId("DRG_251t"), zone: p.DeckZone);
            Play(game, card);
            DragonsProof.Check(((Minion)card).IsRush && p.HandZone.Single() == rush, "Diving Gryphon has Rush and tutors a Rush minion");
        });

        Case("DRG_095", CardClass.HUNTER, (game, p, card) =>
        {
            var friendly = Summon(p, "CS2_182");
            var enemy = Summon(p.Opponent, "CS2_182");
            var damaged = Summon(p.Opponent, "CS2_182");
            damaged.Damage = 2;
            Play(game, card);
            DragonsProof.Check(friendly.Health == 5 && enemy.Health == 1 && damaged.Health == 1,
                "Veranus sets all enemy minions to one Health");
        });

        Case("DRG_251", CardClass.HUNTER, (game, p, card) =>
        {
            Play(game, card);
            Play(game, AddToHand(p, "CS2_146"));
            DragonsProof.Check(((Spell)card).QuestProgress == 0, "Clear the Way ignores a non-Rush summon");
            for (int i = 1; i <= 2; i++)
            {
                Play(game, AddToHand(p, "DRG_010"));
                DragonsProof.Check(card.Zone == p.SecretZone && ((Spell)card).QuestProgress == i, "Clear the Way counts Rush summons");
            }
            VerifyCloneAndSnapshot(game, "Clear the Way in progress");
            NextTurn(game, p);
            Play(game, AddToHand(p, "DRG_010"));
            DragonsProof.Check(card.Zone == p.GraveyardZone && p.BoardZone.AnyInteractable(m =>
                m.Card.Id == "DRG_251t" && m.IsRush && m.AttackDamage == 4 && m.Health == 4),
                "Clear the Way summons its 4/4 Rush Gryphon");
        });

        Case("DRG_252", CardClass.HUNTER, (game, p, card) =>
        {
            var duplicate = Entity.FromCard(p, Cards.FromId("EX1_610"), zone: p.DeckZone);
            var secret = Entity.FromCard(p, Cards.FromId("EX1_611"), zone: p.DeckZone);
            Play(game, AddToHand(p, "EX1_610"));
            Play(game, card);
            UsePower(game, p);
            DragonsProof.Check(secret.Zone == p.SecretZone && duplicate.Zone == p.DeckZone,
                "Phase Stalker casts an eligible Secret and skips the one already active");
        });

        Case("DRG_253", CardClass.HUNTER, (game, p, card) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            DragonsProof.Check(!p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target == enemy),
                "Steady Shot starts without a minion target");
            Play(game, card);
            UsePower(game, p, enemy);
            DragonsProof.Check(enemy.Damage == 2 && p.Opponent.Hero.Damage == 0, "Sharpshooter redirects Steady Shot to a minion");
            VerifyCloneAndSnapshot(game, "Sharpshooter active");
            ((Minion)card).ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            NextTurn(game, p);
            UsePower(game, p);
            DragonsProof.Check(enemy.Damage == 2 && p.Opponent.Hero.Damage == 2, "Steady Shot targets the enemy hero after Sharpshooter dies");
        });

        foreach (var id in new[] { "DS1h_292", "AT_132_HUNTER" })
        {
            Case("DRG_253", CardClass.HUNTER, (game, p, card) =>
            {
                p.Hero.HeroPower = (HeroPower)Entity.FromCard(p, Cards.FromId(id));
                Summon(p, "TIME_064");
                var victim = Summon(p.Opponent, "CS2_231");
                Play(game, card);
                UsePower(game, p, victim);
                DragonsProof.Check(victim.Zone.Type == Zone.GRAVEYARD && p.Opponent.Hero.Damage == 0,
                    id + " loses its repeat target without hitting face");
            });
            Case("EDR_519", CardClass.WARRIOR, (game, p, card) =>
            {
                p.Hero.HeroPower = (HeroPower)Entity.FromCard(p, Cards.FromId(id));
                Play(game, card);
                DragonsProof.Check(p.Opponent.Hero.Damage == (id == "DS1h_292" ? 2 : 3), "Wisprider triggers " + id);
            });
        }

        Case("DRG_254", CardClass.HUNTER, (game, p, card) =>
        {
            Play(game, card);
            Choose(game, p);
            DragonsProof.Check(card[GameTag.POISONOUS] != 0 && p.HandZone.Single().Card.IsRace(Race.DRAGON),
                "Primordial Explorer has Poisonous and discovers a Dragon");
        });

        Case("DRG_255", CardClass.HUNTER, (game, p, card) =>
        {
            Play(game, card);
            for (int i = 1; i <= 2; i++)
            {
                UsePower(game, p);
                DragonsProof.Check(card.Zone == p.SecretZone && ((Spell)card).QuestProgress == i,
                    "Toxic Reinforcements counts a friendly hero power use");
                NextTurn(game, p);
            }
            VerifyCloneAndSnapshot(game, "Toxic Reinforcements in progress");
            UsePower(game, p);
            var gnomes = p.BoardZone.Interactable.Where(m => m.Card.Id == "DRG_255t2").ToArray();
            DragonsProof.Check(card.Zone == p.GraveyardZone && gnomes.Length == 3 && gnomes.All(m => m.AttackDamage == 1 && m.Health == 1),
                "Toxic Reinforcements summons three 1/1 Leper Gnomes");
            gnomes[0].ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Check(p.Opponent.Hero.Damage == 8, "Leper Gnome deals two damage to the enemy hero");
        });

        Case("DRG_256", CardClass.HUNTER, (game, p, card) =>
        {
            Play(game, card);
            UsePower(game, p);
            DragonsProof.Check(p.Opponent.Hero.Damage == 7, "Dragonbane deals five damage after Steady Shot");
        });

        Console.WriteLine("PASS DRG Hunter proofs (10 cards)");
    }

    private static void Attack(Game game, Controller p) => DragonsProof.Check(game.Process(p.Options().First(t =>
        t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target == p.Opponent.Hero)), "Hunter hero attacks");

    private static void UsePower(Game game, Controller p, ICharacter target = null) =>
        DragonsProof.Check(game.Process(p.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target == target)),
            "Hunter uses Steady Shot");

    private static void NextTurn(Game game, Controller p) =>
        DragonsProof.Check(game.Process(EndTurnTask.Any(p)) && game.Process(EndTurnTask.Any(p.Opponent)), "advance to next Hunter turn");
}
