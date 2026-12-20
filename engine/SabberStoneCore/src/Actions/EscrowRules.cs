using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    // Hand-escrow effects (Secret Passage, Mindrender Illucia) swap the real hand for temporary
    // cards and bookkeep the swap with marker enchantments: each cast stamps the cards it escrows
    // with its own batch id (the cast's return-marker enchantment Id) and a per-card restore order.
    // The markers are registered via Mark(card) so they exist even without power history and are never
    // inherited by Generic.Copy, without adding fields to Model/Card.cs (preserving SnapshotSchema).
    public static class EscrowRules
    {
        private static readonly HashSet<string> MarkerIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Action<Game, Controller, Enchantment>> Unwinders =
            new Dictionary<string, Action<Game, Controller, Enchantment>>(StringComparer.Ordinal);

        internal static void Mark(Card card) { if (card != null) MarkerIds.Add(card.Id); }

        internal static bool RetainActor(Card card) => card != null && MarkerIds.Contains(card.Id);

        internal static void RegisterReturn(Card returnMarkerCard, Action<Game, Controller, Enchantment> unwind)
        {
            if (returnMarkerCard != null && unwind != null) Unwinders[returnMarkerCard.Id] = unwind;
        }

        /// <summary>Unwind all armed escrow batches across every registered escrow card in one shared newest-first (LIFO) order.</summary>
        internal static void UnwindNewestFirst(Game g, Controller c, Enchantment triggerMarker)
        {
            if (!StillArmed(triggerMarker, c)) return;
            using var mutation = c.HandZone.BeginCardStateMutation();
            while (true)
            {
                var newest = c.AppliedEnchantments?
                    .Where(e => Unwinders.ContainsKey(e.Card.Id))
                    .OrderByDescending(e => e.Id)
                    .FirstOrDefault();
                if (newest == null) break;
                Unwinders[newest.Card.Id](g, c, newest);
                newest.Remove();
            }
        }
        /// <summary>The batch id stamped onto the cards a single cast escrows.</summary>
        internal static int NewBatch(Controller controller, Card returnMarkerCard, IPlayable creator)
        {
            Generic.AddEnchantmentBlock(controller.Game, returnMarkerCard, creator, controller);
            return LatestMarker(controller, returnMarkerCard)?.Id ?? 0;
        }

        /// <summary>The most recently attached return marker for the given card, or null.</summary>
        internal static Enchantment LatestMarker(Controller controller, Card returnMarkerCard) =>
            controller.AppliedEnchantments?.LastOrDefault(e => e.Card == returnMarkerCard);

        /// <summary>False when the return marker is gone: the batch was already unwound, so a second
        /// queued invocation (doubled end-of-turn trigger) must do nothing.</summary>
        internal static bool StillArmed(Enchantment marker, Controller controller) =>
            marker != null && controller.AppliedEnchantments?.Contains(marker) == true;

        /// <summary>Escrow cards stamped with the given batch id, oldest first.</summary>
        internal static (IPlayable Playable, Enchantment Mark)[] Batch(Controller controller,
            Card escrowMarkerCard, int batch) => controller.SetasideZone
            .Select(p => (Playable: p, Mark: p.AppliedEnchantments?.FirstOrDefault(e =>
                e.Card == escrowMarkerCard && e[GameTag.TAG_SCRIPT_DATA_NUM_1] == batch)))
            .Where(pair => pair.Mark != null)
            .OrderBy(pair => pair.Mark[GameTag.TAG_SCRIPT_DATA_NUM_2])
            .Select(pair => (pair.Playable, pair.Mark)).ToArray();
    }
}
