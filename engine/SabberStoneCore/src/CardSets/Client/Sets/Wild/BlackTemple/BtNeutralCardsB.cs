using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Neutral cards for Wild Wave 7, phase B (the non-legendary prints; the
    /// legendaries land with a later phase). Blistering Rot leaves a stat-copying Rot behind at the end
    /// of the turn, the three Augmerchants pair their 1 damage with a blessing that only lands on a
    /// survivor, Dragonmaw Sky Stalker and Disguised Wanderer leave their tokens behind with
    /// Deathrattle summons, Soulbound Ashtongue mirrors its wounds onto its owner's hero, Waste Warden
    /// splashes 3 damage through every minion that shares the target's printed type, Overconfident Orc
    /// swings +2 Attack only while undamaged, Infectious Sporeling transforms its living victims into
    /// more Sporelings, Scavenging Shivarra splits 6 damage across the other minions, Mo'arg Artificer
    /// rides the shared spell-damage pipeline (SpellDamageRules.CountMoargArtificers, called from
    /// Character.TakeDamage), and Supreme Abyssal cannot attack heroes. Taunt (Overconfident Orc) comes
    /// from the card data.
    /// </summary>
    internal static class BtNeutralCardsB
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

            // Blistering Rot — At the end of your turn, summon a Rot with stats equal to this minion's.
            Register(57181, "BT_721", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                SingleTask = new CustomTask(BlisteringRot)
            } });
            Register(59650, "BT_721t"); // 1/1 Living Rot; the trigger copies the stats onto it.

            // Guardian Augmerchant — Battlecry: deal 1 damage to a minion and give it Divine Shield.
            Register(57182, "BT_722", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(GuardianAugmerchant) };
            });

            // Rocket Augmerchant — Battlecry: deal 1 damage to a minion and give it Rush.
            Register(57183, "BT_723", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(RocketAugmerchant) };
            });

            // Ethereal Augmerchant — Battlecry: deal 1 damage to a minion and give it Spell Damage +1.
            Register(57184, "BT_724", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(EtherealAugmerchant) };
            });
            Register(59718, "BT_724e", card => BlackTempleCards.ConfigureEnchant(card,
                new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1)));

            // Dragonmaw Sky Stalker — Deathrattle: summon a 3/4 Dragonrider.
            Register(57186, "BT_726", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_726t", SummonSide.DEATHRATTLE)
            });
            Register(57200, "BT_726t"); // 3/4 Dragonrider from the card data.

            // Soulbound Ashtongue — Whenever this minion takes damage, also deal that amount to your hero.
            Register(57187, "BT_727", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TAKE_DAMAGE) {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new CustomTask(SoulboundMirror)
            } });

            // Disguised Wanderer — Deathrattle: summon a 9/1 Rustsworn Inquisitor.
            Register(57188, "BT_728", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_728t", SummonSide.DEATHRATTLE)
            });
            Register(57903, "BT_728t"); // 9/1 Rustsworn Inquisitor from the card data.

            // Waste Warden — Battlecry: deal 3 damage to a minion and all others of the same minion type.
            Register(57189, "BT_729", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(WasteWarden) };
            });

            // Overconfident Orc — Taunt (card data). While at full Health, this has +2 Attack; the
            // Restless self-aura drops the bonus the moment the Orc takes a wound and lifts it again on a heal.
            Register(57190, "BT_730", card => card.Power = new Power {
                Aura = new Aura(AuraType.SELF, Effects.Attack_N(2)) {
                    Condition = new SelfCondition(p => p is Minion m && m.Damage == 0), Restless = true
                }
            });

            // Infectious Sporeling — After this damages a minion, turn it into an Infectious Sporeling.
            Register(57191, "BT_731", card => card.Power = new Power { Trigger = new Trigger(TriggerType.DEAL_DAMAGE) {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new CustomTask(InfectiousSporeling)
            } });

            // Scavenging Shivarra — Battlecry: deal 6 damage randomly split among all other minions.
            Register(57192, "BT_732", card => card.Power = new Power {
                PowerTask = ComplexTask.Repeat(ComplexTask.DamageRandomTargets(1, EntityType.ALLMINIONS_NOSOURCE, 1), 6)
            });

            // Mo'arg Artificer — All minions take double damage from spells. The doubling rides the
            // shared spell-damage pipeline: SpellDamageRules.CountMoargArtificers is called from
            // Character.TakeDamage, one doubling per interactable Mo'arg Artificer on either board,
            // after the Spell Damage bonus and before Lifesteal; heroes keep the printed amount.
            Register(57193, "BT_733", card => card.Tags[SpellDamageRules.DoubleSpellDamageToMinions] = 1);

            // Supreme Abyssal — Can't attack heroes (sets CANNOT_ATTACK_HEROES on zone entry, matching Icehowl).
            Register(57194, "BT_734", card => {
                card.Tags[GameTag.CANNOT_ATTACK_HEROES] = 1;
                card.Power = new Power { Trigger = new Trigger(TriggerType.ZONE) {
                    RemoveAfterTriggered = true,
                    SingleTask = new SetGameTagTask(GameTag.CANNOT_ATTACK_HEROES, 1, EntityType.SOURCE)
                } };
            });
        }

        // Blistering Rot: the end-of-turn Rot copies the source's current Attack and current Health onto
        // the fresh token before it enters the board — the same stat-copy recipe as Bronze Redeemer
        // (CATA_478), so the summon history carries the final stats in one piece.
        private static void BlisteringRot(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion rot || rot.IsDead || rot.Zone != c.BoardZone) return;
            if (c.BoardZone.IsFull) return;
            var token = (Minion)Entity.FromCard(c, Cards.FromId("BT_721t"));
            token.AttackDamage = rot.AttackDamage;
            token.BaseHealth = rot.Health;
            Generic.SummonBlock(game, token, -1, rot);
        }

        // The three Augmerchants share one recipe: 1 damage to the target minion, then a blessing that
        // only lands if the target survived the hit.
        private static void Augmerchant(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack,
            Action<Game, Controller, IEntity, IPlayable, TaskStack> bless)
        {
            if (source is not Minion aug || aug.IsDead || aug.Zone != c.BoardZone) return;
            if (target == null) return;
            new DamageTask(1, EntityType.TARGET).Process(game, c, source, target, stack);
            if (target is Minion m && !m.IsDead && m.Health > 0)
                bless(game, c, source, target, stack);
        }

        private static void GuardianAugmerchant(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            Augmerchant(game, c, source, target, stack,
                (g, cc, s, t, st) => ComplexTask.DivineShield(EntityType.TARGET).Process(g, cc, s, t, st));

        private static void RocketAugmerchant(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            Augmerchant(game, c, source, target, stack,
                (g, cc, s, t, st) =>
                {
                    new SetGameTagTask(GameTag.RUSH, 1, EntityType.TARGET).Process(g, cc, s, t, st);
                    ((Minion)t).UpdateAttackReadinessAfterKeywordGain();
                });

        private static void EtherealAugmerchant(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            Augmerchant(game, c, source, target, stack,
                (g, cc, s, t, st) => new AddEnchantmentTask("BT_724e", EntityType.TARGET).Process(g, cc, s, t, st));

        // Soulbound Ashtongue: the wounds it takes ride along to its owner's hero. The trigger task runs
        // inside the damage event window, so CurrentEventData still carries the amount taken.
        private static void SoulboundMirror(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion ashtongue || ashtongue.Zone != c.BoardZone) return;
            int damage = game.CurrentEventData?.EventNumber ?? 0;
            if (damage > 0)
                new DamageTask(damage, EntityType.HERO).Process(game, c, source, null, stack);
        }

        // Waste Warden: 3 damage to the target and to every other interactable minion on either board
        // that shares at least one printed type with it (the shared type check keeps dual-type and ALL
        // prints consistent); a typeless target hits only itself.
        private static void WasteWarden(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion warden || warden.IsDead || warden.Zone != c.BoardZone) return;
            if (target is not Minion victim) return;
            var targets = new List<int> { victim.Id };
            targets.AddRange(c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != victim && !m.IsDead && victim.Card.SharesRaceWith(m.Card))
                .Select(m => m.Id));
            new EffectContext(game, c.Id, source.Id, stack: stack).DamageBatch(targets, 3);
        }

        // Infectious Sporeling: a minion that survives the Sporeling's hit becomes a plain Sporeling;
        // a dead, dormant or off-board victim is left alone.
        private static void InfectiousSporeling(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion sporeling || sporeling.Zone != c.BoardZone) return;
            if (game.CurrentEventData?.EventTarget is not Minion victim) return;
            if (victim.IsDead || victim.Health <= 0 || victim.Zone != victim.Controller.BoardZone || victim.Untouchable) return;
            using (game.History ? game.PowerHistory.CardSubSpell("BT_731", source.Id, new[] { victim.Id }) : null)
                Generic.TransformBlock(victim.Controller, Cards.FromId("BT_731"), victim);
        }
    }
}
