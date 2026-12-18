using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    /// Ashes of Outland (BT) Neutral cards for Wild Wave 7, phase A (the non-legendary prints; the
    /// legendaries land with a later phase). Rustsworn Initiate and Scrapyard Colossus leave their
    /// tokens behind with Deathrattle summons, Felfin Navigator and Rustsworn Cultist hand their
    /// enchantments to the other friendly minions through the shared enchantment block, Imprisoned
    /// Vilefiend rides the shared dormant recipe, Terrorguard Escapee feeds three Huntresses to the
    /// opponent through the opponent-side summon task (which stops at a full board), Replicat-o-tron
    /// copies itself into one random adjacent neighbor at the end of the turn through the shared
    /// transform-copy, Frozen Shadoweaver freezes an enemy, the two Bonechewers stack +2 Attack on
    /// every hit they take, Burrowing Scorpid slips into Stealth only when its 2 damage is lethal, and
    /// Ruststeed Raider arms itself with a one-turn +4 Attack. Taunt and Rush ride the card data.
    /// </summary>
    internal static class BtNeutralCardsA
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

            // Rustsworn Initiate — Deathrattle: summon a 1/1 Impcaster with Spell Damage +1.
            Register(56391, "BT_008", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_008t", SummonSide.DEATHRATTLE)
            });
            Register(57906, "BT_008t"); // 1/1 Impcaster, Spell Damage +1 from the card data.

            // Felfin Navigator — Battlecry: give your other Murlocs +1/+1.
            Register(56393, "BT_010", card => card.Power = new Power { PowerTask = new CustomTask(FelfinNavigator) });
            Register(59713, "BT_010e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(1)));

            // Scrapyard Colossus — Taunt (card data). Deathrattle: summon a 7/7 Felcracked Colossus with Taunt.
            Register(56819, "BT_155", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_155t", SummonSide.DEATHRATTLE)
            });
            Register(59820, "BT_155t"); // 7/7 Felcracked Colossus, Taunt from the card data.

            // Imprisoned Vilefiend — Dormant for 2 turns; the Rush rides the card data.
            Register(56820, "BT_156", card => card.Dormant = new DormantDefinition(2, null));

            // Terrorguard Escapee — Battlecry: summon three 1/1 Huntresses for your opponent. The
            // opponent-side summon task stops the moment the enemy board fills.
            Register(56823, "BT_159", card => card.Power = new Power {
                PowerTask = new SummonOpTask("BT_159t", 3)
            });
            Register(57960, "BT_159t"); // 1/1 Huntress.

            // Rustsworn Cultist — Battlecry: give your other minions "Deathrattle: Summon a 1/1 Demon."
            Register(56824, "BT_160", card => card.Power = new Power { PowerTask = new CustomTask(RustswornCultist) });
            Register(59672, "BT_160e", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_160t", SummonSide.DEATHRATTLE)
            });
            Register(56851, "BT_160t"); // 1/1 Rusted Devil.

            // Replicat-o-tron — At the end of your turn, transform a neighbor into a copy of this.
            Register(57907, "BT_190", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TURN_END) {
                SingleTask = new CustomTask(ReplicateANeighbor)
            } });

            // Frozen Shadoweaver — Battlecry: Freeze an enemy. The target is optional; without one the
            // freeze resolves to nothing.
            Register(57174, "BT_714", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Freeze(EntityType.TARGET) };
            });

            // Bonechewer Brawler — Taunt (card data). Whenever this minion takes damage, gain +2 Attack.
            Register(57175, "BT_715", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TAKE_DAMAGE) {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new AddEnchantmentTask("BT_715e", EntityType.SOURCE)
            } });
            Register(57198, "BT_715e", card => BlackTempleCards.ConfigureEnchant(card, Effects.Attack_N(2)));

            // Bonechewer Vanguard — Taunt (card data). Whenever this minion takes damage, gain +2 Attack.
            Register(57176, "BT_716", card => card.Power = new Power { Trigger = new Trigger(TriggerType.TAKE_DAMAGE) {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new AddEnchantmentTask("BT_716e", EntityType.SOURCE)
            } });
            Register(57199, "BT_716e", card => BlackTempleCards.ConfigureEnchant(card, Effects.Attack_N(2)));

            // Burrowing Scorpid — Battlecry: deal 2 damage. If that kills the target, gain Stealth.
            Register(57177, "BT_717", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(BurrowingScorpid) };
            });

            // Ruststeed Raider — Taunt, Rush (card data). Battlecry: gain +4 Attack this turn.
            Register(57180, "BT_720", card => card.Power = new Power {
                PowerTask = new AddEnchantmentTask("BT_720e", EntityType.SOURCE)
            });
            Register(57202, "BT_720e", card => BlackTempleCards.ConfigureEnchant(card, Effects.Attack_N(4), oneTurn: true));
        }

        // Felfin Navigator: every other friendly interactable Murloc takes the +1/+1. Interactable
        // already skips Dormant (Untouchable) minions, and the Navigator itself is excluded.
        private static void FelfinNavigator(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion navigator || navigator.IsDead || navigator.Zone != c.BoardZone) return;
            var enchant = Cards.FromId("BT_010e");
            foreach (var murloc in c.BoardZone.Interactable
                         .Where(m => !m.IsDead && m != navigator && m.IsRace(Race.MURLOC)).ToArray())
                Generic.AddEnchantmentBlock(game, enchant, navigator, murloc);
        }

        // Rustsworn Cultist: every other friendly interactable minion takes the Demon Deathrattle.
        private static void RustswornCultist(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion cultist || cultist.IsDead || cultist.Zone != c.BoardZone) return;
            var enchant = Cards.FromId("BT_160e");
            foreach (var minion in c.BoardZone.Interactable.Where(m => !m.IsDead && m != cultist).ToArray())
                Generic.AddEnchantmentBlock(game, enchant, cultist, minion);
        }

        // Replicat-o-tron: one random adjacent neighbor becomes an exact copy of the Replicat-o-tron —
        // stats, damage and enchantments all ride the shared transform-copy. The engine's turn-end
        // trigger snapshot keeps the fresh copy from transforming again on the same turn end.
        private static void ReplicateANeighbor(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion tron || tron.IsDead || tron.Zone != c.BoardZone) return;
            var neighbors = tron.GetAdjacentMinions().Where(m => !m.Untouchable && !m.IsDead).ToArray();
            if (neighbors.Length == 0) return;
            var chosen = neighbors.Length == 1 ? neighbors[0] : neighbors[game.Random.Next(neighbors.Length)];
            if (neighbors.Length > 1) game.OnRandomHappened(true);
            new TransformCopyTask().Process(game, c, chosen, tron);
        }

        // Burrowing Scorpid: 2 damage to the target; a hit that kills the target leaves the Scorpid
        // Stealthed, a hit the target survives leaves it visible.
        private static void BurrowingScorpid(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion scorpid || scorpid.IsDead || scorpid.Zone != c.BoardZone) return;
            if (target == null) return;
            new DamageTask(2, EntityType.TARGET).Process(game, c, source, target, stack);
            if (target is ICharacter ch && (ch.IsDead || ch.Health <= 0))
                ComplexTask.Stealth(EntityType.SOURCE).Process(game, c, source, target, stack);
        }
    }
}