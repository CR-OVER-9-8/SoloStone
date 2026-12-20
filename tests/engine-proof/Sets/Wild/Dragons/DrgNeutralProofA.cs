using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class DrgNeutralProofA
{
    internal static void Run()
    {
        // DRG_049 Tasty Flyfish
        DragonsProof.Case("DRG_049", CardClass.WARRIOR, (game, p, card) =>
        {
            var dragon = (Minion)DragonsProof.AddToHand(p, "DRG_054");
            DragonsProof.Play(game, card);
            Core2026Proof.Kill(game, p.BoardZone.First(m => m.Card.Id == "DRG_049"));
            DragonsProof.Check(dragon.AttackDamage == 7 && dragon.Health == 7, "Tasty Flyfish buffs hand Dragon +2/+2");
        });

        // DRG_050 Devoted Maniac
        DragonsProof.Case("DRG_050", CardClass.WARRIOR, (game, p, card) =>
        {
            Entity.FromCard(p, Cards.FromId("DRG_650"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1 && p.Hero.AttackDamage == 3, "Devoted Maniac Invokes");
        });

        // DRG_055 Hoard Pillager
        DragonsProof.Case("DRG_055", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_106"));
            p.Hero.Weapon.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "CS2_106", "Hoard Pillager equips destroyed weapon");
        });

        DragonsProof.Case("DRG_055", CardClass.WARRIOR, (game, p, card) =>
        {
            Generic.DiscardBlock(p, DragonsProof.AddToHand(p, "CS2_106"));
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Weapon == null, "Hoard Pillager ignores a discarded weapon");
        });

        // DRG_056 Parachute Brigand
        DragonsProof.Case("DRG_056", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_146"));
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_056") && !p.HandZone.Contains(card),
                "Parachute Brigand summons itself from hand after Pirate played");
        });

        // DRG_057 Hot Air Balloon
        DragonsProof.Case("DRG_057", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var balloon = p.BoardZone.First(m => m.Card.Id == "DRG_057");
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(balloon.Health == 3, "Hot Air Balloon gains +1 Health at start of turn");
        });

        // DRG_058 Wing Commander
        DragonsProof.Case("DRG_058", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_054");
            DragonsProof.AddToHand(p, "DRG_073");
            DragonsProof.Play(game, card);
            var wc = p.BoardZone.First(m => m.Card.Id == "DRG_058");
            DragonsProof.Check(wc.AttackDamage == 6, "Wing Commander gets +4 Attack for 2 Dragons in hand");
        });

        // DRG_059 Goboglide Tech
        DragonsProof.Case("DRG_059", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Summon(p, "DRG_057");
            DragonsProof.Play(game, card);
            var m = p.BoardZone.First(x => x.Card.Id == "DRG_059");
            DragonsProof.Check(m.AttackDamage == 4 && m.Health == 4 && m.IsRush, "Goboglide Tech gains +1/+1 and Rush with Mech");
        });

        // DRG_060 Fire Hawk
        DragonsProof.Case("DRG_060", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.AddToHand(p.Opponent, "CS2_182");
            DragonsProof.AddToHand(p.Opponent, "CS2_182");
            DragonsProof.AddToHand(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            var fh = p.BoardZone.First(x => x.Card.Id == "DRG_060");
            DragonsProof.Check(fh.AttackDamage == 4, "Fire Hawk gains +3 Attack for 3 opponent cards");
        });

        // DRG_061 Gyrocopter
        DragonsProof.Case("DRG_061", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var g = p.BoardZone.First(x => x.Card.Id == "DRG_061");
            DragonsProof.Check(g.IsRush && g.HasWindfury, "Gyrocopter has Rush and Windfury");
        });

        // DRG_062 Wyrmrest Purifier
        DragonsProof.Case("DRG_062", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var pool = Cards.RandomPool(game, PoolDestination.Deck, card, p);
            DragonsProof.Check(p.DeckZone.All(e => e.Card.Id != "CS2_182" && pool.InClass(e.Card, CardClass.MAGE)),
                "Wyrmrest Purifier converts Neutral deck cards to Mage");
        });

        // DRG_063 Dragonmaw Poacher
        DragonsProof.Case("DRG_063", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Summon(p.Opponent, "DRG_073");
            DragonsProof.Play(game, card);
            var poacher = p.BoardZone.First(x => x.Card.Id == "DRG_063");
            DragonsProof.Check(poacher.AttackDamage == 8 && poacher.Health == 8 && poacher.IsRush,
                "Dragonmaw Poacher gains +4/+4 and Rush vs enemy Dragon");
        });

        // DRG_064 Zul'Drak Ritualist
        DragonsProof.Case("DRG_064", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Opponent.BoardZone.Count == 3 && p.Opponent.BoardZone.All(m => m.Card.Cost == 1),
                "Zul'Drak Ritualist summons three 1-Cost minions for opponent");
        });

        // DRG_065 Hippogryph, DRG_066 Evasive Chimaera, DRG_073 Evasive Feywing
        DragonsProof.Case("DRG_065", CardClass.MAGE, (game, p, card) => { DragonsProof.Play(game, card); });
        DragonsProof.Case("DRG_066", CardClass.MAGE, (game, p, card) => { DragonsProof.Play(game, card); });
        DragonsProof.Case("DRG_073", CardClass.MAGE, (game, p, card) => { DragonsProof.Play(game, card); });

        // DRG_067 Troll Batrider
        DragonsProof.Case("DRG_067", CardClass.MAGE, (game, p, card) =>
        {
            var e = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(e.Damage == 3, "Troll Batrider deals 3 to random enemy minion");
        });

        // DRG_068 Living Dragonbreath
        DragonsProof.Case("DRG_068", CardClass.MAGE, (game, p, card) =>
        {
            var yeti = DragonsProof.Summon(p, "CS2_182");
            yeti.IsFrozen = true;
            DragonsProof.Play(game, card);
            DragonsProof.Check(!yeti.IsFrozen, "Living Dragonbreath unfreezes friendly minions on entry");
            yeti.IsFrozen = true;
            DragonsProof.Check(!yeti.IsFrozen, "Living Dragonbreath prevents friendly minions from being Frozen");
            Core2026Proof.End(game);
            DragonsProof.Play(game, DragonsProof.AddToHand(p.Opponent, "CS2_026"));
            DragonsProof.Check(!yeti.IsFrozen && !((Minion)card).IsFrozen, "Dragonbreath blocks Frost Nova");
            ((Minion)card).Silence();
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Play(game, DragonsProof.AddToHand(p.Opponent, "CS2_026"));
            DragonsProof.Check(yeti.IsFrozen, "Frost Nova freezes again after Silence");
        });

        // DRG_070 Dragon Breeder
        DragonsProof.Case("DRG_070", CardClass.MAGE, (game, p, card) =>
        {
            var dragon = DragonsProof.Summon(p, "DRG_073");
            DragonsProof.Play(game, card, dragon);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "DRG_073"), "Dragon Breeder copies friendly Dragon to hand");
        });

        // DRG_071 Bad Luck Albatross
        DragonsProof.Case("DRG_071", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            Core2026Proof.Kill(game, p.BoardZone.First(m => m.Card.Id == "DRG_071"));
            DragonsProof.Check(p.Opponent.DeckZone.Count(e => e.Card.Id == "DRG_071t") == 2,
                "Bad Luck Albatross shuffles two 1/1 Albatrosses into opponent deck");
        });

        // DRG_072 Skyfin
        DragonsProof.Case("DRG_072", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_073");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.IsRace(Race.MURLOC)) == 3, "Skyfin summons 2 random Murlocs");
        });

        // DRG_074 Camouflaged Dirigible
        DragonsProof.Case("DRG_074", CardClass.MAGE, (game, p, card) =>
        {
            var mech = DragonsProof.Summon(p, "DRG_057");
            DragonsProof.Play(game, card);
            DragonsProof.Check(mech.HasStealth, "Camouflaged Dirigible gives other Mech Stealth");
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Check(!mech.HasStealth, "Camouflaged Dirigible Stealth expires next turn");
        });

        // DRG_075 Cobalt Spellkin
        DragonsProof.Case("DRG_075", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 2 && p.HandZone.All(e => e is Spell && e.Card.Cost == 1 && SabberStoneCore.Actions.CardClassRules.IsClassCard(e.Card, CardClass.MAGE)),
                "Cobalt Spellkin adds two 1-Cost Mage spells");
        });

        Console.WriteLine("PASS DRG Neutral A proofs (22 cards)");
    }
}
