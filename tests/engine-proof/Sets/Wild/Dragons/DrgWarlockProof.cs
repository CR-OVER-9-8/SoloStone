using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgWarlockProof
{
    private const string Imp = "DRG_238t12t2";

    internal static void Run()
    {
        DragonsProof.Case("DRG_201", CardClass.WARLOCK, (game, p, card) =>
        {
            var friend = DragonsProof.Summon(p, "CS2_182");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            var inactive = DragonsProof.AddToHand(p, "DRG_201");
            p.SetasideZone.Add(p.HandZone.Remove(card));
            DragonsProof.Play(game, inactive);
            DragonsProof.Check(friend.Damage == 0 && enemy.Damage == 0 && p.Hero.Damage == 0,
                "Crazed Netherwing cannot enable its own Battlecry");
            p.HandZone.Add(p.SetasideZone.Remove(card));
            DragonsProof.AddToHand(p, "DRG_201");
            DragonsProof.Play(game, card);
            DragonsProof.Check(friend.Damage == 3 && enemy.Damage == 3 && p.Hero.Damage == 3 && p.Opponent.Hero.Damage == 3 &&
                ((Minion)inactive).Damage == 3 && ((Minion)card).Damage == 0,
                "Crazed Netherwing hits all other characters while holding a Dragon");
        });

        DragonsProof.Case("DRG_202", CardClass.WARLOCK, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_600");
            DragonsProof.Summon(p, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1 && p.BoardZone.CountInteractable(m => m.Card.Id == Imp) == 2 &&
                ((Minion)card).AttackDamage == 4, "Dragonblight Cultist invokes before counting its other friendly minions");
        });

        DragonsProof.Case("DRG_203", CardClass.WARLOCK, (game, p, card) =>
        {
            p[GameTag.INVOKE_COUNTER] = 1;
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_203"));
            DragonsProof.Check(p.HandZone.Count == 1, "Veiled Worshipper draws nothing after one Invoke");
            p[GameTag.INVOKE_COUNTER] = 2;
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 3, "Veiled Worshipper draws three after two Invokes");
        });

        DragonsProof.Case("DRG_204", CardClass.WARLOCK, (game, p, card) =>
        {
            var spellPower = DragonsProof.Summon(p, "CS2_142");
            var victim = DragonsProof.Summon(p.Opponent, "CS2_182");
            var fragile = DragonsProof.Summon(p.Opponent, "CS2_231");
            spellPower.BaseHealth = 20;
            DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.Play(game, card);
            int damage = spellPower.Damage + victim.Damage + fragile.Damage;
            DragonsProof.Check(damage == 10 && victim.Damage <= 6 && fragile.Damage <= 2,
                "Dark Skies fires five Spell Damage-scaled hits and skips dead minions");
        });

        DragonsProof.Case("DRG_205", CardClass.WARLOCK, (game, p, card) =>
        {
            p.Hero.Damage = 10;
            DragonsProof.Summon(p, "CS2_142");
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_205"), p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 3 && p.Hero.Damage == 10, "Nether Breath deals two plus Spell Damage without a Dragon");
            DragonsProof.AddToHand(p, "DRG_201");
            DragonsProof.Play(game, card, p.Opponent.Hero);
            DragonsProof.Check(p.Opponent.Hero.Damage == 8 && p.Hero.Damage == 5, "Nether Breath deals four plus Spell Damage with Lifesteal");
        });

        DragonsProof.Case("DRG_206", CardClass.WARLOCK, (game, p, card) =>
        {
            var friend = DragonsProof.Summon(p, "CS2_182");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Summon(p, "CS2_142");
            DragonsProof.Play(game, card);
            DragonsProof.Check(friend.Damage == 2 && enemy.Damage == 2 && p.Hero.Damage == 2 && p.Opponent.Hero.Damage == 2,
                "Rain of Fire hits both sides and both heroes with Spell Damage");
        });

        DragonsProof.Case("DRG_207", CardClass.WARLOCK, (game, p, card) =>
        {
            for (int i = 0; i < 3; i++) DragonsProof.AddToHand(p, "CS2_182");
            DragonsProof.Play(game, card);
            var demon = p.BoardZone.Interactable.Single(m => m.Card.Id == "DRG_207t");
            DragonsProof.Check(demon.HasTaunt && demon.IsRace(Race.DEMON) && demon.AttackDamage == 3 && demon.Health == 3,
                "Abyssal Summoner makes a 3/3 Taunt Demon with three cards left in hand");
        });
        DragonsProof.Case("DRG_207", CardClass.WARLOCK, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(!p.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_207t") &&
                p.GraveyardZone.Any(e => e is Minion m && m.Card.Id == "DRG_207t" && m.AttackDamage == 0 && m.BaseHealth == 0),
                "Abyssal Summoner's 0/0 Demon dies with an empty hand");
        });

        DragonsProof.Case("DRG_208", CardClass.WARLOCK, Valdris);

        DragonsProof.Case("DRG_209", CardClass.WARLOCK, (game, p, card) =>
        {
            var friend = DragonsProof.Summon(p, "CS2_182");
            DragonsProof.Play(game, card);
            Generic.DamageCharFunc(p.Opponent.Hero, friend, 1, false);
            Generic.DamageCharFunc(p.Hero, p.Opponent.Hero, 1, false);
            DragonsProof.Check(!p.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_209t"), "Zzeraku ignores minion damage and enemy hero damage");
            Generic.DamageCharFunc(p.Opponent.Hero, p.Hero, 1, false);
            Generic.DamageCharFunc(p.Hero, p.Hero, 1, false);
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Check(p.BoardZone.CountInteractable(m => m.Card.Id == "DRG_209t" && m.AttackDamage == 6 && m.Health == 6 &&
                m.IsRace(Race.DRAGON)) == 2, "Zzeraku summons a 6/6 Dragon for each instance of damage to its hero");
        });

        DragonsProof.Case("DRG_250", CardClass.WARLOCK, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_600");
            var friend = DragonsProof.Summon(p, "CS2_182");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1 && p.BoardZone.CountInteractable(m => m.Card.Id == Imp && m.AttackDamage == 2) == 2 &&
                friend.AttackDamage == 5 && enemy.AttackDamage == 4, "Fiendish Rites invokes first and buffs the new Imps");
        });

        Console.WriteLine("PASS Descent of Dragons Warlock proofs");
    }

    private static void Valdris(Game game, Controller p, IPlayable card)
    {
        for (int i = 0; i < 8; i++) DragonsProof.AddToHand(p, "CS2_182");
        int deckBefore = p.DeckZone.Count;
        DragonsProof.Play(game, card);
        DragonsProof.Check(p.HandZone.Count == 12 && p.HandZone.IsFull && p.DeckZone.Count == deckBefore - 4,
            "Valdris increases the cap before drawing four cards");
        foreach (var branch in new[] { game.CloneExact(history: true), Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools), game })
        {
            var owner = branch.Player1;
            DragonsProof.Check(owner.HandZone.Capacity == 12, "Valdris hand capacity survives cloning and restoration");
            var burned = Generic.Draw(owner);
            DragonsProof.Check(owner.HandZone.Count == 12 && burned.Zone == owner.GraveyardZone, "The thirteenth card is burned");
        }
    }
}
