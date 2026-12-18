using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) standalone Class Legendaries for Wild Wave 7, batch 1 (seven class prints).
    /// Evocation fills the hand with Temporary Mage spells from the match Wild pool through the shared
    /// temporary-card helper. Ysiel Windsinger's Battlecry binds a one-turn hand enchantment that sets every
    /// spell — including spells that arrive later this turn — to Cost (1) until turn end. Beastmaster Leoroxx
    /// summons up to three random Beasts out of the hand through the summon block, so their Battlecries stay
    /// silent. Lady Liadrin returns one copy of every spell cast on a friendly character this game, reading the
    /// shared play history and stopping at the hand cap. Shadowjeweler Hanar follows a played Secret with a
    /// Discover of a different class's Secrets, excluding the ones already in the SecretZone. The Lurker Below
    /// deals 3 to an enemy minion and, when that kills it, keeps the 3-damage pulse rolling in the same
    /// direction along the enemy board until a neighbour survives or the row runs out. Bulwark of Azzinoth
    /// reuses the CORE weapon configuration verbatim (hero damage replaced by one Durability per hit).
    /// </summary>
    internal static class BtLegendariesA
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

            // Evocation — Fill your hand with random Mage spells. They are Temporary.
            Register(56389, "BT_006", card => card.Power = new Power { PowerTask = new CustomTask(EvocationFillHand) });

            // Ysiel Windsinger — Battlecry: Your spells cost (1) this turn. The one-turn hand enchantment owns
            // the (1) set-cost so spells drawn or generated later this turn are covered too.
            Register(56682, "BT_131", card => card.Power = new Power { PowerTask = new CustomTask(YsielWindsinger) });
            Register(56683, "BT_131e", card => card.Power = new Power {
                Aura = new Aura(AuraType.HAND, Effects.SetCost(1)) {
                    Condition = SelfCondition.IsSpell
                }
            });

            // Beastmaster Leoroxx — Battlecry: summon up to three random Beasts from your hand.
            Register(56758, "BT_214", card => card.Power = new Power { PowerTask = new CustomTask(LeoroxxSummonBeasts) });

            // Lady Liadrin — Battlecry: add a copy of each spell you cast on friendly characters this game.
            Register(57476, "BT_334", card => {
                card.ConsumesHistory = true;
                card.Power = new Power { PowerTask = new CustomTask(LadyLiadrinCopySpells) };
            });

            // Shadowjeweler Hanar — After you play a Secret, Discover a Secret from a different class.
            Register(57979, "BT_188", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                TriggerSource = TriggerSource.FRIENDLY,
                Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventSource is Spell sp && sp.IsSecret),
                SingleTask = new CustomTask(HanarDiscoverSecret)
            } });

            // The Lurker Below — Battlecry: deal 3 damage to an enemy minion; if it dies, repeat on one of its
            // neighbours, continuing in the same direction until a neighbour survives or the row runs out.
            Register(57619, "BT_230", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(LurkerBelowBattlecry) };
            });

            // Bulwark of Azzinoth — whenever your hero would take damage, this loses 1 Durability instead.
            // The CORE weapon configuration (the hero-damage replacement tag) is reused verbatim.
            Register(57721, "BT_781", BulwarkOfAzzinoth.Configure);
        }

        // Evocation fills the empty hand slots one Temporary spell at a time: each generated spell is rolled from
        // the match Wild pool (never its own source), marked Temporary through the shared helper before it enters
        // hand, and the loop stops at the ten-card cap so nothing is burnt.
        private static void EvocationFillHand(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var spells = RandomCardTask.GetCardList(source, CardType.SPELL, CardClass.MAGE, controller: c)
                .Where(card => card.Implemented && !card.HideStat).ToArray();
            if (spells.Length == 0) return;
            while (c.HandZone.Count < 10)
            {
                var card = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
                if (spells.Length > 1) game.OnRandomHappened(true);
                var spell = (Spell)Entity.FromCard(c, card, new EntityData {
                    [GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id });
                TemporaryRules.Make(spell);
                Generic.AddHandPhase.Invoke(c, spell);
            }
        }

        // Ysiel Windsinger's Battlecry: a controller-bound one-turn enchantment carries a hand aura that sets every
        // spell to Cost (1). The aura applies to the spells already in hand and, through the hand zone's entry
        // notifications, to spells that arrive later this turn; ExpireAtEndOfTurn lifts the whole effect cleanly at
        // turn end so the next turn starts at normal costs.
        private static void YsielWindsinger(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var enchantment = Enchantment.GetInstance(c, (IPlayable)source, c, Cards.FromId("BT_131e"));
            enchantment.ExpireAtEndOfTurn();
            Cards.FromId("BT_131e").Power.Aura.Activate(enchantment);
            game.DeathProcessingAndAuraUpdate();
        }

        // Beastmaster Leoroxx summons up to three distinct random Beasts that are already in the hand: each pick
        // leaves the hand and lands through the summon block (so a summoned Beast's Battlecry never fires), and
        // the loop stops early when the board fills or the hand runs of Beasts.
        private static void LeoroxxSummonBeasts(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var beasts = c.HandZone.OfType<Minion>().Where(m => m.IsRace(Race.BEAST)).ToList();
            var arrivals = game.History ? new List<int>(3) : null;
            using var impact = game.History ? game.PowerHistory.HandSummonImpact("BT_214", source.Id, arrivals) : null;
            for (int i = 0; i < 3 && !c.BoardZone.IsFull && beasts.Count > 0; i++)
            {
                int pick = beasts.Count == 1 ? 0 : game.Random.Next(beasts.Count);
                if (beasts.Count > 1) game.OnRandomHappened(true);
                var beast = beasts[pick];
                beasts.RemoveAt(pick);
                if (beast.Zone != c.HandZone) continue;
                arrivals?.Add(beast.Id);
                Generic.RemoveFromZone.Invoke(c, beast);
                Generic.SummonBlock(game, beast, -1, source);
            }
        }

        // Lady Liadrin replays her owner's history: every spell she cast on a friendly character this game (her own
        // controller on both the source and the target side) returns as a fresh copy, in cast order, stopping at the
        // ten-card hand cap so overflow is neither burnt nor crashing.
        private static void LadyLiadrinCopySpells(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            // PlayHistory captures the target before Counterspell resolves. Match each play to
            // its terminal cast outcome, including repeated plays of the same entity.
            var outcomes = game.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                    && f.Outcome != HistoryCastOutcome.Started)
                .GroupBy(f => f.EntityId).ToDictionary(g => g.Key, g => new Queue<SpellCastFact>(g));
            foreach (var entry in c.PlayHistory.ToArray())
            {
                if (c.HandZone.Count >= 10) break;
                if (entry.SourceController != c.PlayerId || entry.SourceCard?.Type != CardType.SPELL) continue;
                if (!outcomes.TryGetValue(entry.SourceId, out var casts) || casts.Count == 0
                    || casts.Dequeue().Outcome != HistoryCastOutcome.Completed) continue;
                if (entry.TargetController != c.PlayerId || entry.TargetCard?.Type is not (CardType.MINION or CardType.HERO)) continue;
                var copy = Entity.FromCard(c, entry.SourceCard, new EntityData {
                    [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.AddHandPhase.Invoke(c, copy);
            }
        }

        // Shadowjeweler Hanar reads the Secret that was just played (the trigger event's source, captured as the
        // task target) and Discover its class's rivals: every Secret from a different class in the match Wild pool,
        // minus the ones already sitting in the SecretZone, offered as three distinct choices.
        private static void HanarDiscoverSecret(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var played = target as Spell ?? game.CurrentEventData?.EventSource as Spell;
            if (played == null || !played.IsSecret) return;
            CardClass playedClass = played.Card.Class;

            var secrets = RandomCardTask.GetCardList(source, CardType.SPELL, CardClass.INVALID, controller: c)
                .Where(p => p.IsSecret && p.Class != playedClass && !p.HideStat && !c.SecretZone.HasSameCard(p))
                .ToArray();
            if (secrets.Length == 0) return;

            var choices = CardIdentity.Distinct(secrets).ChooseNElements(3, game.Random);
            if (choices.Length == 0) return;
            Generic.CreateChoiceCards.Invoke(c, source, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices, null);
            game.Facts.MarkDiscover(c);
        }

        // The Lurker Below's Battlecry deals 3 to the chosen enemy minion. The
        // target's left/right neighbours are captured before any death; when the target dies, one living
        // neighbour is picked (randomly when both sides qualify) and the 3-damage pulse keeps rolling in that same
        // direction — one death phase per neighbour — until a neighbour survives or the direction runs out.
        private static void LurkerBelowBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is not Minion victim || victim.Controller != c.Opponent
                || victim.Zone != c.Opponent.BoardZone || victim.IsDead)
                return;

            // The installed stream has separate start, retarget and stop effects.
            void Stream(int index)
            {
                if (game.History) game.PowerHistory.CardSubSpell("BT_230", source.Id, effectIndex: index)?.Dispose();
            }
            Stream(0);
            int direction = 0;
            while (OnEnemyBoard(c.Opponent, victim))
            {
                int position = victim.ZonePosition;
                var neighbours = victim.GetAdjacentMinions()
                    .Where(m => direction == 0 || m.ZonePosition == position + direction)
                    .Select(m => (Minion: m, Direction: m.ZonePosition - position)).ToArray();
                using (game.History ? game.PowerHistory.CardSubSpell("BT_230", source.Id, new[] { victim.Id }, 1) : null)
                    Generic.DamageCharFunc((IPlayable)source, victim, 3, false);
                if (OnEnemyBoard(c.Opponent, victim)) break;
                var candidates = neighbours.Where(n => OnEnemyBoard(c.Opponent, n.Minion)).ToArray();
                if (candidates.Length == 0) break;
                var next = candidates.Length == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Length)];
                if (candidates.Length > 1) game.OnRandomHappened(true);
                victim = next.Minion;
                direction = next.Direction;
            }
            Stream(2);
            // Lethal hits leave the victims in their slots until the stream stops.
            // Resolve their deaths and Deathrattles together, after the last hit.
            game.DeathProcessingAndAuraUpdate();
        }

        // A minion is still a living board presence on the enemy side only while it is on the opponent's board and not dead.
        private static bool OnEnemyBoard(Controller opponent, Minion minion) =>
            minion != null && !minion.IsDead && !minion.Untouchable && minion.Zone == opponent.BoardZone;
    }
}
