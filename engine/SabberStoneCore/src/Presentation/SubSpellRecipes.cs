using System.Collections.Generic;
using System.IO;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;

namespace SabberStoneCore.Presentation
{
    internal enum VisualPhase { Damage, DamageGroup, Heal, BoardBuff, Draw, Create, Summon, Armor }
    // Dying: the Deathrattle's own minion while its card is still on the board (in play, or in the graveyard because of this death),
    // else the owner's public hero. The default of every Deathrattle recipe: retail sources the cue at the dying minion.
    // None: the cue starts at the world (SubSpellStart Source 0), as retail sends it for board-wide summon cues.
    internal enum VisualSource { Hero, Effect, Inherit, Dying, None }
    internal enum VisualTargets { Resolved, None }

    // Pinned 37.0.0.254477 census + retail 2024-2026 XML traces. Data lives in the embedded
    // resources/Data/SubSpellRecipes.tsv (one row per (card, block, effect index, sub-option, keyword, phase) key);
    // admission/provenance: data/fx/subspell-recipes.tsv.
    // shortcut: these substitutes have packet tests, coordinator must accept native completion before rollout.
    internal sealed class SubSpellRecipe
    {
        internal readonly string Prefab;
        internal readonly VisualSource Source;
        internal readonly VisualTargets Targets;
        internal readonly bool Pulse, Group;
        internal SubSpellRecipe(string prefab, VisualSource source, VisualTargets targets, bool pulse = false, bool group = false)
        { Prefab = prefab; Source = source; Targets = targets; Pulse = pulse; Group = group; }
    }

    internal static class SubSpellRecipes
    {
        private const string Resource = "SabberStoneCore.Resources.SubSpellRecipes.tsv";

        private static readonly Dictionary<(string, BlockType, int, int, int, VisualPhase), SubSpellRecipe> Recipes = Build();

        private static Dictionary<(string, BlockType, int, int, int, VisualPhase), SubSpellRecipe> Build()
        {
            var result = new Dictionary<(string, BlockType, int, int, int, VisualPhase), SubSpellRecipe>();
            using (var stream = typeof(SubSpellRecipes).Assembly.GetManifestResourceStream(Resource)
                ?? throw new InvalidDataException("Missing embedded SubSpellRecipes table."))
            using (var reader = new StreamReader(stream))
            {
                int line = 0;
                string row;
                while ((row = reader.ReadLine()) != null)
                {
                    line++;
                    if (row.Length == 0 || row[0] == '#') continue;
                    // card block phase prefab targets pulse group keyword sub_option source effect_index
                    string[] f = row.Split('\t');
                    TableFormat.Check(f.Length == 11, "SubSpellRecipes.tsv", line, $"expected 11 columns, got {f.Length}");
                    TableFormat.Check(f[5] is "0" or "1" && f[6] is "0" or "1", "SubSpellRecipes.tsv", line,
                        $"pulse/group flags must be 0 or 1, got '{f[5]}'/'{f[6]}'");
                    TableFormat.Prefab("SubSpellRecipes.tsv", line, f[3]);
                    var recipe = new SubSpellRecipe(f[3], ParseVisualSource(f[9], line), ParseVisualTargets(f[4], line),
                        f[5] == "1", f[6] == "1");
                    var key = (f[0], ParseBlockType(f[1], line),
                        TableFormat.Integer("SubSpellRecipes.tsv", line, f[10], "effect index"),
                        TableFormat.Integer("SubSpellRecipes.tsv", line, f[8], "sub option"),
                        TableFormat.Integer("SubSpellRecipes.tsv", line, f[7], "keyword"),
                        ParseVisualPhase(f[2], line));
                    TableFormat.Check(result.TryAdd(key, recipe), "SubSpellRecipes.tsv", line,
                        $"duplicate recipe key for {f[0]}");
                }
            }
            return result;
        }

        private static BlockType ParseBlockType(string value, int line)
        {
            TableFormat.Check(value == "TRIGGER" || value == "POWER", "SubSpellRecipes.tsv", line,
                $"block must be TRIGGER or POWER, got '{value}'");
            return value == "TRIGGER" ? BlockType.TRIGGER : BlockType.POWER;
        }

        private static VisualPhase ParseVisualPhase(string value, int line)
        {
            switch (value)
            {
                case "Damage": return VisualPhase.Damage;
                case "DamageGroup": return VisualPhase.DamageGroup;
                case "Heal": return VisualPhase.Heal;
                case "BoardBuff": return VisualPhase.BoardBuff;
                case "Draw": return VisualPhase.Draw;
                case "Create": return VisualPhase.Create;
                case "Summon": return VisualPhase.Summon;
                case "Armor": return VisualPhase.Armor;
                default:
                    throw TableFormat.Error("SubSpellRecipes.tsv", line, $"unknown phase '{value}'");
            }
        }

        private static VisualSource ParseVisualSource(string value, int line) => value switch
        {
            "Hero" => VisualSource.Hero,
            "Effect" => VisualSource.Effect,
            "Inherit" => VisualSource.Inherit,
            "Dying" => VisualSource.Dying,
            "None" => VisualSource.None,
            _ => throw TableFormat.Error("SubSpellRecipes.tsv", line, $"unknown source '{value}'")
        };

        private static VisualTargets ParseVisualTargets(string value, int line) => value switch
        {
            "Resolved" => VisualTargets.Resolved,
            "None" => VisualTargets.None,
            _ => throw TableFormat.Error("SubSpellRecipes.tsv", line, $"unknown targets '{value}'")
        };

        /// <summary>The recipe a power has when it resolves in its own POWER block.</summary>
        internal static SubSpellRecipe FindOwnPower(string sourceCard, VisualPhase phase) =>
            Recipes.TryGetValue((sourceCard, BlockType.POWER, 0, -1, 0, phase), out var recipe) ? recipe : null;

        internal static SubSpellRecipe Find(PowerHistoryBlockStart block, string sourceCard, VisualPhase phase)
        {
            if (block == null) return null;
            string identity = string.IsNullOrEmpty(block.EffectCardId) ? sourceCard : block.EffectCardId;
            return Recipes.TryGetValue((identity, block.BlockType, block.EffectIndex.GetValueOrDefault(),
                block.Index, block.TriggerKeyword.GetValueOrDefault(), phase), out var recipe) ? recipe : null;
        }
    }
}
