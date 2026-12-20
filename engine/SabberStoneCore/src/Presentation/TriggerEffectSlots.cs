using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SabberStoneCore.Presentation
{
    // Retail trigger-effect slots: the BlockStart.EffectIndex a card's own TRIGGER block carries so the client plays
    // that slot of the card's CardDef trigger effects. Pinned from retail 2024-2026 XML traces (effect_index_slots;
    // one row per observed (card, effect index, trigger keyword) with an empty slot 0, the silent-by-default case).
    // Cards absent here keep the plain 0, and StartOfGame (968) blocks stay out: StartOfGameRevealHistory owns those.
    internal static class TriggerEffectSlots
    {
        // TRIGGER_VISUAL (32) is a presentation flag the native side can attach after the block's slot is chosen, so a
        // card whose only retail slot row is its TRIGGER_VISUAL trigger is looked up under that keyword too.
        internal const int TriggerVisualKeyword = 32;

        private const string Resource = "SabberStoneCore.Resources.TriggerEffectSlots.tsv";

        private static readonly Dictionary<(string CardId, int TriggerKeyword), int> Slots = Load();

        private static Dictionary<(string, int), int> Load()
        {
            var best = new Dictionary<(string, int), (int Slot, int Count)>();
            using (var stream = typeof(TriggerEffectSlots).Assembly.GetManifestResourceStream(Resource)
                ?? throw new InvalidDataException("Missing embedded TriggerEffectSlots table."))
            using (var reader = new StreamReader(stream))
            {
                int line = 0;
                string row;
                while ((row = reader.ReadLine()) != null)
                {
                    line++;
                    if (row.Length == 0 || row[0] == '#') continue;
                    // card effect_index trigger_keyword prefab count
                    string[] f = row.Split('\t');
                    TableFormat.Check(f.Length == 5, "TriggerEffectSlots.tsv", line, $"expected 5 columns, got {f.Length}");
                    TableFormat.Prefab("TriggerEffectSlots.tsv", line, f[3]);
                    int slot = TableFormat.Integer("TriggerEffectSlots.tsv", line, f[1], "effect index");
                    var key = (f[0], TableFormat.Integer("TriggerEffectSlots.tsv", line, f[2], "trigger keyword"));
                    int count = TableFormat.Integer("TriggerEffectSlots.tsv", line, f[4], "count");
                    // A card can open its trigger with either of two retail slots (both observed); the busier one is the default.
                    if (!best.TryGetValue(key, out var current) || count > current.Count)
                        best[key] = (slot, count);
                }
            }
            var slots = new Dictionary<(string, int), int>(best.Count);
            foreach (var pair in best) slots[pair.Key] = pair.Value.Slot;
            return slots;
        }

        /// <summary>The retail trigger-effect slot of a TRIGGER block the card opens with the keyword, or null for the plain 0.
        /// A plain keyword-0 trigger of a card that only pinned a TRIGGER_VISUAL (32) slot opens that slot.</summary>
        internal static int? Find(string cardId, int triggerKeyword)
        {
            if (cardId == null) return null;
            if (Slots.TryGetValue((cardId, triggerKeyword), out int slot)) return slot;
            return triggerKeyword == 0 && Slots.TryGetValue((cardId, TriggerVisualKeyword), out int visual)
                ? visual : (int?)null;
        }
    }
}
