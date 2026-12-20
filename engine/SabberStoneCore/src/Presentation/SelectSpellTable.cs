using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SabberStoneCore.Enums;

namespace SabberStoneCore.Presentation
{
    // Retail select-spell effects: the EFFECT_SELECTION MetaData (type 15, Data = branch) a POWER/TRIGGER block of the
    // card closes with, naming which branch of the card's own SelectSpell FX played. Pinned from retail 2024-2026 XML
    // traces (select_spell_catalog; a card with a single observed selection closes with it by default). Rows observed
    // with several branches ('0;1') carry no default: the branch depends on the resolution, so only an explicit
    // PowerHistory.SelectEffect may emit one. Cards absent here close without one.
    internal static class SelectSpellTable
    {
        private const string Resource = "SabberStoneCore.Resources.SelectSpells.tsv";

        private static readonly Dictionary<(string CardId, BlockType Block, int EffectIndex), int> Selections = Load();

        private static Dictionary<(string, BlockType, int), int> Load()
        {
            var table = new Dictionary<(string, BlockType, int), int>();
            using (var stream = typeof(SelectSpellTable).Assembly.GetManifestResourceStream(Resource)
                ?? throw new InvalidDataException("Missing embedded SelectSpells table."))
            using (var reader = new StreamReader(stream))
            {
                int line = 0;
                string row;
                while ((row = reader.ReadLine()) != null)
                {
                    line++;
                    if (row.Length == 0 || row[0] == '#') continue;
                    // card block effect_index observed_selections count
                    string[] f = row.Split('\t');
                    TableFormat.Check(f.Length == 5, "SelectSpells.tsv", line, $"expected 5 columns, got {f.Length}");
                    TableFormat.Check(f[1] == "POWER" || f[1] == "TRIGGER", "SelectSpells.tsv", line,
                        $"block must be POWER or TRIGGER, got '{f[1]}'");
                    var key = (f[0], ParseBlock(f[1]), TableFormat.Integer("SelectSpells.tsv", line, f[2], "effect index"));
                    int count = TableFormat.Integer("SelectSpells.tsv", line, f[4], "count");
                    TableFormat.Check(count > 0, "SelectSpells.tsv", line, "count must be positive");
                    string[] branches = f[3].Split(';');
                    foreach (string branch in branches)
                        TableFormat.Integer("SelectSpells.tsv", line, branch, "observed selection");
                    // A single unambiguous observed selection is the retail default; a multi-branch row stays out and
                    // only an explicit SelectEffect emits for it.
                    if (branches.Length == 1) table[key] = int.Parse(branches[0], CultureInfo.InvariantCulture);
                }
            }
            return table;
        }

        private static BlockType ParseBlock(string value) =>
            value == "TRIGGER" ? BlockType.TRIGGER : BlockType.POWER;

        /// <summary>The retail default EFFECT_SELECTION of a POWER/TRIGGER block of the card, or null for none.</summary>
        internal static int? DefaultSelection(string cardId, BlockType block, int effectIndex) =>
            cardId != null && Selections.TryGetValue((cardId, block, effectIndex), out int selection) ? selection : (int?)null;
    }
}
