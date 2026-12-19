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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) standalone Legendaries for Wild Wave 7, batch 2 (seven prints plus their
    /// tokens and enchantments). Soul Mirror snapshots the enemy board, summons an exact gameplay copy of
    /// every interactable enemy minion through the summon-copy task (stats, buffs, damage and enchantments
    /// included, stopping at the board cap) and then forces each surviving copy to swing at its own original,
    /// resolving deaths between swings. Keli'dan the Breaker reads the shared hand-entry history: when he was
    /// drawn this turn a source targeting predicate empties the optional-target list so he lands untargeted
    /// and his Battlecry destroys every interactable minion on both boards except himself, otherwise he
    /// destroys one chosen minion. Teron Gorefiend records each friendly minion his Battlecry destroys as a
    /// Shadowy Construct enchantment carrying the victim's definition — silence wipes the records with it — and
    /// his Deathrattle resummons a fresh copy of each recorded minion with a Vengeful Spirit +1/+1. Kael'thas
    /// Sunstrider rides a restless hand aura that sets every spell to Cost (1) exactly while the controller
    /// has cast two spells modulo three this turn, so the third, sixth, … spell costs (1) and the cost
    /// restores right after. Al'ar's Deathrattle summons Ashes of Al'ar, whose start-of-turn trigger
    /// transforms it back into a fresh Al'ar. Maiev Shadowsong puts a chosen minion Dormant for two of its
    /// controller's turns through the shared dormant timer, awakening with its buffs intact. Magtheridon
    /// enters awake when summoned (its Dormant definition has zero turns), but its Battlecry summons three
    /// enemy Hellfire Warders and sleeps it behind an Imprisoned helper whose Death trigger counts the
    /// warders: when the third dies Magtheridon awakens and destroys every other interactable minion.
    /// </summary>
    internal static class BtLegendariesB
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

            // Soul Mirror — Summon copies of enemy minions. They attack their copies.
            Register(57160, "BT_198", card => card.Power = new Power { PowerTask = new CustomTask(SoulMirror) });

            // Keli'dan the Breaker — Battlecry: Destroy a minion. If drawn this turn, instead destroy all
            // minions except this one. The hand-entry history drives both the glow (PoweredUpWhen) and the
            // conditional targeting: drawn this turn the source predicate empties the optional target list,
            // so REQ_TARGET_IF_AVAILABLE lets him land untargeted and the Battlecry clears both boards.
            Register(57326, "BT_196", card => {
                card.ConsumesHistory = true;
                card.PoweredUpWhen(IsKelidanDrawnThisTurn);
                card.SourceTargetingPredicate = (source, target) => !IsKelidanDrawnThisTurn(source);
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(KelidanBattlecry) };
            });
            Register(57459, "BT_196e", card => card.Power = new Power());   // Come Closer — Drawn this turn.

            // Teron Gorefiend — Battlecry: Destroy all other friendly minions. Deathrattle: Resummon them
            // with +1/+1. Each destroyed minion is recorded as a Shadowy Construct enchantment on Teron
            // carrying its own DeathrattleTask (mirroring Carnivorous Cube's LOOT_161e), so silence
            // strips the enchantments and resummons nothing, and Deathrattle timing sees each record.
            Register(56660, "BT_126", card => card.Power = new Power {
                PowerTask = new CustomTask(TeronBattlecry)
            });
            Register(57798, "BT_126e", card => card.Power = new Power {
                DeathrattleTask = new CustomTask(TeronRecordDeathrattle)
            });                                                             // Shadowy Construct — Destroyed {0}.
            Register(58532, "BT_126e2", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(1)));                 // Vengeful Spirit — +1/+1.

            // Kael'thas Sunstrider — Every third spell you cast each turn costs (1). A restless hand aura
            // re-checks the controller's completed spell casts this turn on every aura update, so the
            // discount lands on the third, sixth, … spell and restores immediately after each.
            Register(56622, "BT_255", card => {
                card.ConsumesHistory = true;
                card.Power = new Power {
                    Aura = new Aura(AuraType.HAND, Effects.SetCost(1)) {
                        Condition = new SelfCondition(IsThirdSpellDiscounted),
                        Restless = true
                    }
                };
            });
            Register(62061, "BT_255e", card => card.Power = new Power());   // Sunstrider — Costs (1).

            // Al'ar — Deathrattle: Summon a 0/3 Ashes of Al'ar that resurrects this minion on your next turn.
            Register(57195, "BT_735", card => card.Power = new Power {
                DeathrattleTask = new SummonTask("BT_735t", SummonSide.DEATHRATTLE)
            });
            // Ashes of Al'ar — At the start of your turn, transform this into Al'ar.
            Register(57982, "BT_735t", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.TURN_START) {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(AshesTransform)
                }
            });

            // Maiev Shadowsong — Battlecry: Choose a minion. It goes Dormant for 2 turns.
            Register(57197, "BT_737", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(MaievBattlecry) };
            });
            Register(60595, "BT_737e", card => card.Power = new Power());   // Imprisoned — Dormant. Awaken in @ turns.

            // Magtheridon — Dormant. Battlecry: Summon three 1/3 enemy Warders. When they die, destroy all
            // minions and awaken. The zero-turn Dormant definition keeps a summoned (untargeted-by-Battlecry)
            // Magtheridon awake; the Battlecry sleeps him behind the Imprisoned helper whose Death trigger
            // counts the Hellfire Warders and wakes him (destroying everything else) on the third death.
            Register(58549, "BT_850", card => {
                card.Dormant = new DormantDefinition(0, null);
                card.Power = new Power { PowerTask = new CustomTask(MagtheridonBattlecry) };
            });
            Register(60947, "BT_850e", card => card.Power = new Power {
                Trigger = new Trigger(TriggerType.DEATH) {
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new CustomTask(MagtheridonWarderDeath)
                }
            });                                                              // Imprisoned — Awaken after @ Warders die.
            Register(58550, "BT_850t");                                     // Hellfire Warder, 1/3.
        }

        // Soul Mirror: snapshot the enemy board in board order, summon one exact gameplay copy per enemy
        // through the summon-copy task (which preserves stats, buffs, damage, keywords and enchantments and
        // stops at the board cap), then force each surviving copy to attack its own original. Deaths resolve
        // between swings so Deathrattles and board changes stay clean; a copy or original that left the
        // board, died, fell dormant or has no Attack never swings.
        private static void SoulMirror(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var enemies = c.Opponent.BoardZone.Interactable;
            var pairs = new List<(Minion copy, Minion enemy)>();
            if (game.History) game.PowerHistory.CardSubSpell("BT_198", c.Hero.Id, effectIndex: 1)?.Dispose();
            using (game.History ? game.PowerHistory.CopySummonEffect("BT_198", c.Hero.Id, pairs.Select(p => p.copy.Id)) : null)
            {
                foreach (var enemy in enemies)
                {
                    if (c.BoardZone.IsFull) break;
                    var copyStack = new TaskStack();
                    new SummonCopyTask(EntityType.TARGET, addToStack: true).Process(game, c, source, enemy, copyStack);
                    if (copyStack.Playables != null && copyStack.Playables.Count == 1
                        && copyStack.Playables[0] is Minion copy)
                        pairs.Add((copy, enemy));
                }
            }
            foreach (var (copy, enemy) in pairs)
            {
                // untouchable-ok: post-summon guard for forced Soul Mirror attack
                if (copy.IsDead || enemy.IsDead || copy.IsDormant || enemy.IsDormant) continue;
                if (copy.Zone != c.BoardZone || enemy.Zone != c.Opponent.BoardZone) continue;
                if (copy.AttackDamage <= 0) continue;
                BlackTempleCards.ForceAttack(game, copy, enemy);
                game.DeathProcessingAndAuraUpdate();
            }
        }

        // Keli'dan's "drawn this turn" gate: the latest successful hand entry for this exact card entity,
        // landed this global turn via a draw (or the turn-start draw). Named recipe — PoweredUpWhen rejects
        // lambdas at startup.
        private static bool IsKelidanDrawnThisTurn(IPlayable playable)
        {
            var entry = playable.Game.HistoryFacts.Query.LatestHandEntry(playable.Id);
            return entry != null && entry.Turn == playable.Game.Turn
                && (entry.EntryKind == HistoryHandEntryKind.Draw
                    || entry.EntryKind == HistoryHandEntryKind.TurnStartDraw);
        }

        // Drawn this turn: destroy every interactable minion on both boards except Keli'dan himself.
        // Otherwise: destroy the chosen minion (the optional target simply fizzles when none was given).
        private static void KelidanBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var victims = IsKelidanDrawnThisTurn((IPlayable)source)
                ? c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                    .Where(m => m.Id != source.Id && !m.IsDead).ToArray()
                : target is Minion victim && !victim.IsDead ? new[] { victim } : Array.Empty<Minion>();
            if (victims.Length == 0) return;

            // The death override needs all victims together, before the DEATHS block removes their actors.
            using (game.History ? game.PowerHistory.CardSubSpell("BT_196", source.Id, victims.Select(m => m.Id)) : null)
            {
                foreach (var minion in victims)
                    minion.Destroy();
            }
            game.DeathProcessingAndAuraUpdate();
        }

        // Teron's Battlecry records every other friendly minion as a Shadowy Construct enchantment on
        // himself (carrying the victim's definition and realized Soldier tier) before destroying them. The records
        // ride the enchantment list, so a silenced Teron — whose enchantments are stripped — resummons
        // nothing, and the records survive clone/snapshot cleanly with zero new types.
        private static void TeronBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var victims = c.BoardZone.Interactable.Where(m => m.Id != source.Id).ToArray();
            foreach (var victim in victims)
            {
                var record = Enchantment.GetInstance(c, (IPlayable)source, (IPlayable)source, Cards.FromId("BT_126e"));
                record[GameTag.TAG_SCRIPT_DATA_NUM_1] = victim.Card.AssetId;
                record.CapturedCard = victim.Card;
                HeraldRules.CaptureFrom(record, victim);
            }
            foreach (var victim in victims)
                victim.Destroy();
            game.DeathProcessingAndAuraUpdate();
        }

        // Each Shadowy Construct enchantment attached to Teron owns the Deathrattle for its recorded
        // minion (same pattern as Carnivorous Cube's LOOT_161e): resummon a fresh plain copy with
        // Vengeful Spirit +1/+1 unless the board is already full.
        private static void TeronRecordDeathrattle(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target == null || c.BoardZone.IsFull) return;
            int dbfId = target[GameTag.TAG_SCRIPT_DATA_NUM_1];
            if (dbfId == 0) return;
            var card = (target as Enchantment)?.CapturedCard ?? Cards.FromAssetId(dbfId);
            if (card == null) return;
            var minion = (Minion)Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            HeraldRules.ApplyCapturedTier(target, minion);
            Generic.SummonBlock(game, minion, -1, source);
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_126e2"), minion, minion);
        }

        // Kael'thas's hand discount: active only for spells in the controller's hand while the controller
        // has cast exactly two-spells-modulo-three this turn (the third, sixth, … spell costs (1)). The
        // restless aura re-evaluates on every aura update, so the cost restores right after the cast and
        // re-arms for the next third spell.
        private static bool IsThirdSpellDiscounted(IPlayable card) =>
            card is Spell && card.Game.HistoryFacts.Query.PlayerCastsThisTurn(card.Controller.Id).Count() % 3 == 2;

        // Ashes of Al'ar transforms itself into a fresh Al'ar at the start of its controller's turn.
        private static void AshesTransform(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion ashes || ashes.Zone != c.BoardZone || ashes.IsDead) return;
            using (game.History ? game.PowerHistory.CardSubSpell("BT_735", ashes.Id, new[] { ashes.Id }, 1) : null)
                new TransformTask(Cards.FromId("BT_735"), EntityType.SOURCE).Process(game, c, source, null);
            if (game.History) game.PowerHistory.CardSubSpell("BT_735", ashes.Id)?.Dispose();
        }

        // Maiev puts the chosen minion (either side) Dormant for two of its controller's turns through the
        // shared timed-dormant timer; it awakens with its buffs intact.
        private static void MaievBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            // untouchable-ok: Maiev rejects already-Dormant target
            if (target is not Minion victim || victim.IsDead || victim.IsDormant) return;
            DormantRules.Make(victim, 2, "BT_737e", source);
        }

        // Magtheridon's Battlecry summons up to three enemy Hellfire Warders, then sleeps Magtheridon behind
        // the Imprisoned helper (external dormancy, never ticked by turns). The helper counter starts at 3 —
        // matching the client display the dormant definition publishes — and the Death trigger on the helper
        // counts warder deaths.
        private static void MagtheridonBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion mag) return;
            for (int i = 0; i < 3 && !c.Opponent.BoardZone.IsFull; i++)
            {
                var warder = (Minion)Entity.FromCard(c.Opponent, Cards.FromId("BT_850t"),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.SummonBlock(game, warder, -1, source);
            }
            DormantRules.Make(mag, null, "BT_850e", source);
            var helper = mag.AppliedEnchantments?.FirstOrDefault(e => e.Card.Id == "BT_850e");
            if (helper != null)
            {
                helper[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
                helper[GameTag.SCORE_VALUE_1] = 3;
                helper[GameTag.SCORE_VALUE_2] = 0;
                mag[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
            }
        }

        // The helper's Death trigger: only a Hellfire Warder dying decrements the counter (on both the helper
        // and Magtheridon for the client display). When the counter runs out, Magtheridon awakens.
        private static void MagtheridonWarderDeath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Enchantment helper) return;
            if (target is not Minion dead || dead.Card.Id != "BT_850t") return;
            // untouchable-ok: Magtheridon Warder listener only ticks while sleeping
            if (helper.Target is not Minion mag || !mag.IsDormant) return;
            int remaining = helper[GameTag.TAG_SCRIPT_DATA_NUM_1] - 1;
            helper[GameTag.TAG_SCRIPT_DATA_NUM_1] = remaining;
            helper[GameTag.SCORE_VALUE_2] = 3 - remaining;
            mag[GameTag.TAG_SCRIPT_DATA_NUM_1] = remaining;
            if (remaining <= 0)
            {
                DormantRules.Awaken(mag);
                DestroyOthers(game, mag);
            }
        }

        // Magtheridon's awakening: destroy every other interactable minion on both boards, then resolve deaths.
        private static void DestroyOthers(Game game, Minion mag)
        {
            var c = mag.Controller;
            if (mag.Zone != c.BoardZone || mag.IsDead) return;
            var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m.Id != mag.Id).ToArray();
            using (game.History ? game.PowerHistory.CardSubSpell("BT_850e", mag.Id, minions.Select(m => m.Id)) : null)
                foreach (var m in minions)
                    m.Destroy();
            game.DeathProcessingAndAuraUpdate();
        }
    }
}
