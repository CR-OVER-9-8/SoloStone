using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    /// <summary>
    /// Descent of Dragons (DRG) Neutral cards A (22 cards: DRG_049 through DRG_075).
    /// </summary>
    internal static class DrgNeutralCardsA
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // Tasty Flyfish — Deathrattle: Give a Dragon in your hand +2/+2.
            Register(55208, "DRG_049", card => card.Power = new Power { DeathrattleTask = new CustomTask(BuffHandDragon) });
            Register(55209, "DRG_049e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(2)));

            // Devoted Maniac — Rush. Battlecry: Invoke Galakrond.
            Register(55210, "DRG_050", card => card.Power = new Power { PowerTask = new CustomTask(InvokeOnce) });

            // Hoard Pillager — Battlecry: Equip one of your destroyed weapons.
            Register(55400, "DRG_055", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power { PowerTask = new CustomTask(EquipDestroyedWeapon) };
            });

            // Parachute Brigand — After you play a Pirate, summon this minion from your hand.
            Register(55401, "DRG_056", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    TriggerActivation = TriggerActivation.HAND,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.PIRATE)),
                    SingleTask = new CustomTask(SummonSelfFromHand)
                }
            });

            // Hot Air Balloon — At the start of your turn, gain +1 Health.
            Register(55402, "DRG_057", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddEnchantmentTask("DRG_057e", EntityType.SOURCE)
                }
            });
            Register(55410, "DRG_057e", card => DragonsModules.ConfigureEnchant(card, Effects.Health_N(1)));

            // Wing Commander — Has +2 Attack for each Dragon in your hand.
            Register(55403, "DRG_058", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                    p => p.Controller.HandZone.Count(e => e.Card.IsRace(Race.DRAGON)) * 2)
            });
            Register(55411, "DRG_058e", card => DragonsModules.ConfigureEnchant(card, Effects.Attack_N(2)));

            // Goboglide Tech — Battlecry: If you control a Mech, gain +1/+1 and Rush.
            Register(55404, "DRG_059", card =>
            {
                card.PoweredUpWhen(DragonsModules.ControlsMech);
                card.Power = new Power { PowerTask = new CustomTask(GoboglideBattlecry) };
            });
            Register(57215, "DRG_059e", card => DragonsModules.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(1), Effects.Rush));

            // Fire Hawk — Battlecry: Gain +1 Attack for each card in your opponent's hand.
            Register(55405, "DRG_060", card => card.Power = new Power { PowerTask = new CustomTask(FireHawkBattlecry) });
            Register(55412, "DRG_060e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true }
            });

            // Gyrocopter — Rush, Windfury (card data).
            Register(55406, "DRG_061");

            // Wyrmrest Purifier — Battlecry: Transform all Neutral cards in your deck into random cards from your class.
            Register(55407, "DRG_062", card => card.Power = new Power { PowerTask = new CustomTask(WyrmrestPurifier) });

            // Dragonmaw Poacher — Battlecry: If your opponent controls a Dragon, gain +4/+4 and Rush.
            Register(55408, "DRG_063", card =>
            {
                card.PoweredUpWhen(DragonsModules.OpponentControlsDragon);
                card.Power = new Power { PowerTask = new CustomTask(DragonmawPoacher) };
            });
            Register(55413, "DRG_063e", card => DragonsModules.ConfigureEnchant(card, false,
                Effects.Attack_N(4), Effects.Health_N(4), Effects.Rush));

            // Zul'Drak Ritualist — Taunt. Battlecry: Summon three random 1-Cost minions for your opponent.
            Register(55414, "DRG_064", card => card.Power = new Power { PowerTask = new CustomTask(ZulDrakRitualist) });

            // Hippogryph — Rush, Taunt (card data).
            Register(55415, "DRG_065");

            // Evasive Chimaera — Poisonous, Elusive (card data).
            Register(55416, "DRG_066");

            // Troll Batrider — Battlecry: Deal 3 damage to a random enemy minion.
            Register(55417, "DRG_067", card => card.Power = new Power { PowerTask = new CustomTask(TrollBatrider) });

            // Living Dragonbreath — Your minions can't be Frozen.
            Register(55418, "DRG_068", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, "DRG_068e"),
                PowerTask = new CustomTask(UnfreezeFriendlyMinions),
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask(UnfreezeFriendlyMinions)
                }
            });
            Register(59238, "DRG_068e", card => DragonsModules.ConfigureEnchant(card,
                new Effect(GameTag.CANT_BE_FROZEN, EffectOperator.SET, 1)));

            // Dragon Breeder — Battlecry: Choose a friendly Dragon. Add a copy of it to your hand.
            Register(55420, "DRG_070", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
                    { PlayReq.REQ_FRIENDLY_TARGET, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.DRAGON }
                });
                card.Power = new Power { PowerTask = new CustomTask(CopyTargetToHand) };
            });

            // Bad Luck Albatross — Deathrattle: Shuffle two 1/1 Albatross into your opponent's deck.
            Register(55421, "DRG_071", card => card.Power = new Power
            {
                DeathrattleTask = new AddCardTo("DRG_071t", EntityType.OP_DECK, 2)
            });
            Register(55437, "DRG_071t");

            // Skyfin — Battlecry: If you're holding a Dragon, summon 2 random Murlocs.
            Register(55422, "DRG_072", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(SkyfinBattlecry) };
            });

            // Evasive Feywing — Elusive (card data).
            Register(55423, "DRG_073");

            // Camouflaged Dirigible — Battlecry: Give your other Mechs Stealth until your next turn.
            Register(55424, "DRG_074", card => card.Power = new Power { PowerTask = new CustomTask(CamouflagedDirigible) });
            Register(55344, "DRG_074e", card => card.Power = Power.OneTurnStealthEnchantmentPower);

            // Cobalt Spellkin — Battlecry: Add two 1-Cost spells from your class to your hand.
            Register(55425, "DRG_075", card => card.Power = new Power { PowerTask = new CustomTask(CobaltSpellkin) });
        }

        private static void InvokeOnce(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 1);

        private static void BuffHandDragon(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var dragons = c.HandZone.OfType<Minion>().Where(m => m.IsRace(Race.DRAGON)).ToArray();
            if (dragons.Length == 0) return;
            var pick = dragons.Length == 1 ? dragons[0] : dragons[game.Random.Next(dragons.Length)];
            if (dragons.Length > 1) game.OnRandomHappened(true);
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_049e"), (IPlayable)source, pick);
        }

        private static void EquipDestroyedWeapon(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var weapons = c.GraveyardZone.OfType<Weapon>().Where(w => w.ToBeDestroyed).ToArray();
            if (weapons.Length == 0) return;
            var pick = weapons.Length == 1 ? weapons[0] : weapons[game.Random.Next(weapons.Length)];
            if (weapons.Length > 1) game.OnRandomHappened(true);
            new WeaponTask(pick.Card.Id).Process(game, c, source, target, stack);
        }

        private static void SummonSelfFromHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is Minion brigand) || brigand.Zone != c.HandZone || c.BoardZone.IsFull) return;
            c.HandZone.Remove(brigand);
            Generic.SummonBlock(game, brigand, -1, brigand);
        }

        private static void GoboglideBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Minion m && DragonsModules.ControlsMech(m))
                Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_059e"), m, m);
        }

        private static void FireHawkBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            int count = c.Opponent.HandZone.Count;
            if (source is Minion m && count > 0)
                Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_060e"), m, m, count);
        }

        private static void WyrmrestPurifier(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Deck, source, c).ClassOnly(c.HeroClass);
            if (pool.Count == 0) return;
            foreach (var card in c.DeckZone.ToArray())
            {
                if (card.Card.Class != CardClass.NEUTRAL) continue;
                var pick = pool.Count == 1 ? pool[0] : pool[game.Random.Next(pool.Count)];
                if (pool.Count > 1) game.OnRandomHappened(true);
                Generic.ChangeEntityBlock(c, card, pick, true);
            }
        }

        private static void TrollBatrider(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.ToBeDestroyed).ToArray();
            if (enemies.Length == 0) return;
            var pick = enemies.Length == 1 ? enemies[0] : enemies[game.Random.Next(enemies.Length)];
            if (enemies.Length > 1) game.OnRandomHappened(true);
            Generic.DamageCharFunc((IPlayable)source, pick, 3, false);
        }

        private static void DragonmawPoacher(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Minion m && DragonsModules.OpponentControlsDragon(m))
                Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_063e"), m, m);
        }

        private static void ZulDrakRitualist(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Summon, source, c).All
                .Where(card => card.Type == CardType.MINION && card.Cost == 1)
                .ToArray();
            for (int i = 0; i < 3 && !c.Opponent.BoardZone.IsFull && pool.Length > 0; i++)
            {
                var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
                if (pool.Length > 1) game.OnRandomHappened(true);
                var minion = (Minion)Entity.FromCard(c.Opponent, pick);
                Generic.SummonBlock(game, minion, -1, source);
            }
        }

        private static void UnfreezeFriendlyMinions(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            foreach (var m in c.BoardZone.Interactable)
                if (m.IsFrozen) m.IsFrozen = false;
        }

        private static void CopyTargetToHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is Minion m)
                DragonsModules.AddCardToHand(c, source, m.Card);
        }

        private static void SkyfinBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!LegacyPoweredUpRules.HoldingDragon((IPlayable)source)) return;
            var pool = Cards.RandomPool(game, PoolDestination.Summon, source, c).All
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.MURLOC))
                .ToArray();
            for (int i = 0; i < 2 && !c.BoardZone.IsFull && pool.Length > 0; i++)
            {
                var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
                if (pool.Length > 1) game.OnRandomHappened(true);
                var minion = (Minion)Entity.FromCard(c, pick);
                Generic.SummonBlock(game, minion, -1, source);
            }
        }

        private static void CamouflagedDirigible(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var buff = Cards.FromId("DRG_074e");
            foreach (var m in c.BoardZone.Interactable)
            {
                if (m != source && !m.IsDead && m.IsRace(Race.MECHANICAL))
                    Generic.AddEnchantmentBlock(game, buff, (IPlayable)source, m);
            }
        }

        private static void CobaltSpellkin(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, c)
                .ClassOnly(c.HeroClass)
                .Where(card => card.Type == CardType.SPELL && card.Cost == 1)
                .ToArray();
            for (int i = 0; i < 2 && !c.HandZone.IsFull && pool.Length > 0; i++)
            {
                var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
                if (pool.Length > 1) game.OnRandomHappened(true);
                DragonsModules.AddCardToHand(c, source, pick);
            }
        }
    }
}
