using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Warrior cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Bladestorm pulses 1 damage into every minion and stops the moment one dies,
    /// Warmaul Challenger rides the shared CORE reprint configuration, Imprisoned Gan'arg wakes with a
    /// Fiery War Axe, Corsair Cache draws a random deck Weapon and buffs it in hand, Bloodboil Brute
    /// discounts per damaged minion on either board, Bonechewer Raider buffs itself only when a damaged
    /// minion is around, Sword and Board pairs its 2 damage with 2 Armor, and Scrap Golem arms its owner
    /// with its own Attack on death. Rush (Bloodboil Brute) and Taunt (Scrap Golem) come from the card data.
    /// </summary>
    internal static class BtWarriorCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card => {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Bladestorm — deal 1 damage to all minions, repeating until one dies.
            Register(56504, "BT_117", card => card.Power = new Power { PowerTask = new CustomTask(Bladestorm) });

            // Warmaul Challenger — the shared CORE reprint configuration (battle the chosen enemy to the death).
            Register(56507, "BT_120", WarmaulChallenger.Configure);

            // Imprisoned Gan'arg — Dormant for 2 turns; when this awakens, equip a 3/2 Fiery War Axe.
            Register(56508, "BT_121", card => card.Dormant = new DormantDefinition(2, null,
                onAwaken: new WeaponTask("CS2_106")));

            // Corsair Cache — draw a weapon from your deck and give it +1/+1.
            Register(56512, "BT_124", card => card.Power = new Power { PowerTask = new CustomTask(DrawWeaponAndBuff) });
            Register(57943, "BT_124e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));

            // Bloodboil Brute — Rush (card data). Costs (1) less for each damaged minion on either board.
            Register(56732, "BT_138", card => card.Power = new Power {
                Aura = new AdaptiveCostEffect(p => p.Controller.BoardZone.CountInteractable(m => !m.IsDead && m.Damage > 0)
                    + p.Controller.Opponent.BoardZone.CountInteractable(m => !m.IsDead && m.Damage > 0))
            });

            // Bonechewer Raider — Battlecry: if there is a damaged minion, gain +1/+1 and Rush.
            Register(56734, "BT_140", card => {
                card.PoweredUpWhen(AnyDamagedMinion);
                card.Power = new Power { PowerTask = new CustomTask(BonechewerBattlecry) };
            });
            Register(56748, "BT_140e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(1), Effects.Rush));

            // Sword and Board — deal 2 damage to a minion and gain 2 Armor.
            Register(57718, "BT_233", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new DamageTask(2, EntityType.TARGET, spellDmg: true),
                    new ArmorTask(2)) };
            });

            // Scrap Golem — Taunt (card data). Deathrattle: gain Armor equal to this minion's Attack.
            Register(57165, "BT_249", card => card.Power = new Power {
                DeathrattleTask = new CustomTask(ScrapGolemArmor)
            });
        }

        // Bladestorm's pulses: 1 damage into every minion, stopping the moment one dies. The safety cap
        // keeps an Immune or otherwise deathless board from looping forever; Spell Damage, Mo'arg Artificer
        // and Divine Shield ride the shared damage pipeline, and Untouchable minions are invisible to both
        // the pulse and the loop gate.
        private static void Bladestorm(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            const int maxPulses = 30;
            var damage = new DamageTask(1, EntityType.ALLMINIONS, true);
            for (int pulse = 0; pulse < maxPulses && game.State == State.RUNNING; pulse++)
            {
                if (!controller.BoardZone.AnyInteractable(m => !m.IsDead) &&
                    !controller.Opponent.BoardZone.AnyInteractable(m => !m.IsDead)) break;
                int deaths = game.HistoryFacts.Query.Deaths().Count();
                // Each wave owns a separate native effect and its damage tasks.
                using (game.History ? game.PowerHistory.CardSubSpell("BT_117", controller.Hero.Id) : null)
                    damage.Process(game, controller, source, target, stack);
                game.DeathProcessingAndAuraUpdate();
                if (game.HistoryFacts.Query.Deaths().Count() > deaths) break;
            }
        }

        // Corsair Cache: a random deck Weapon is drawn, and once it lands in hand it takes the +1/+1.
        private static void DrawWeaponAndBuff(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var weapons = c.DeckZone.OfType<Weapon>().ToArray();
            if (weapons.Length == 0) return;
            var chosen = weapons.Length == 1 ? weapons[0] : weapons[game.Random.Next(weapons.Length)];
            if (weapons.Length > 1) game.OnRandomHappened(true);
            var drawn = Generic.Draw(c, chosen);
            if (drawn is Weapon w && w.Zone == c.HandZone)
                Generic.AddEnchantmentBlock(game, Cards.FromId("BT_124e"), (IPlayable)source, w);
        }

        // Bonechewer Raider's Battlecry: the +1/+1 and Rush land on this body only when a damaged minion
        // is on either board.
        private static void BonechewerBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!AnyDamagedMinion((IPlayable)source)) return;
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_140e"), (IPlayable)source, (IPlayable)source);
        }

        // Scrap Golem's Deathrattle: its owner gains Armor equal to the golem's (possibly buffed) Attack.
        private static void ScrapGolemArmor(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Minion m && m.AttackDamage > 0)
                new ArmorTask(m.AttackDamage).Process(game, c, source, target, stack);
        }

        // Bonechewer Raider's powered-up glow and Battlecry gate: at least one damaged minion on either
        // board (named recipe — lambdas throw at startup).
        private static bool AnyDamagedMinion(IPlayable source) =>
            source.Controller.BoardZone.AnyInteractable(m => !m.IsDead && m.Damage > 0) ||
            source.Controller.Opponent.BoardZone.AnyInteractable(m => !m.IsDead && m.Damage > 0);
    }
}