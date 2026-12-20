using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PegasusShared;

internal sealed class NativeRecipeTemplates
{
    private readonly Dictionary<string, CollectionManager.TemplateDeck> templates = new Dictionary<string, CollectionManager.TemplateDeck>(StringComparer.Ordinal);
    private readonly DeckRecipe[] recipes;

    internal NativeRecipeTemplates(IEnumerable<DeckRecipe> source)
    {
        recipes = source.OrderBy(recipe => recipe.Id, StringComparer.Ordinal).ToArray();
        foreach (var recipe in recipes) templates.Add(recipe.Id, Map(recipe));
        if (templates.Values.GroupBy(template => template.m_id).Any(group => group.Count() != 1))
            throw new InvalidOperationException("Recipe template ID collision.");
    }

    // maxSlots is the native picker's button budget. The owned list is capped at it in the shop's display order
    // (#488): the shipped catalogue sells more recipes per class than the picker has slots, and an uncapped list
    // fails ButtonVisibility's capacity check, which recovers the whole picker to the Custom Deck button.
    internal List<CollectionManager.TemplateDeck> ForClass(IEnumerable<string> owned, FormatType format, TAG_CLASS heroClass, int maxSlots = 3)
    {
        if (format != FormatType.FT_WILD && format != FormatType.FT_STANDARD && format != FormatType.FT_CLASSIC)
            return new List<CollectionManager.TemplateDeck>();
        string deckFormat = format == FormatType.FT_CLASSIC ? LocalProfile.ClassicFormat
            : format == FormatType.FT_WILD ? LocalProfile.WildFormat : LocalProfile.StandardFormat;
        var entitlements = new HashSet<string>(owned, StringComparer.Ordinal);
        var ordered = RecipeLibrary.ShopOrder(recipes.Where(recipe => FitsFormat(recipe, deckFormat)
            && entitlements.Contains(recipe.Id) && recipe.Class == heroClass.ToString()));
        // Fill Wild slots from the Wild shop tab first, then Standard. Keep shop order within each tab.
        if (format == FormatType.FT_WILD) ordered = ordered.OrderByDescending(recipe => recipe.IsWild);
        return ordered.Take(Math.Max(0, maxSlots))
            .Select(recipe => templates[recipe.Id]).ToList();
    }

    private static bool FitsFormat(DeckRecipe recipe, string format) =>
        format == LocalProfile.ClassicFormat ? recipe.IsClassic
        : format == LocalProfile.WildFormat ? !recipe.IsClassic
        : format == LocalProfile.StandardFormat && !recipe.IsClassic && !recipe.IsWild;

    internal static List<CollectionManager.TemplateDeck> MergeClassicTemplates(
        IReadOnlyList<CollectionManager.TemplateDeck> ownedShop,
        IReadOnlyList<CollectionManager.TemplateDeck> vanilla,
        int maxSlots = 3) =>
        (ownedShop ?? Enumerable.Empty<CollectionManager.TemplateDeck>())
            .Concat(vanilla ?? Enumerable.Empty<CollectionManager.TemplateDeck>())
            .Take(Math.Max(0, maxSlots))
            .ToList();

    internal DeckRecipe Recipe(CollectionManager.TemplateDeck template) => template == null ? null
        : recipes.FirstOrDefault(recipe => ReferenceEquals(templates[recipe.Id], template));

    internal static bool[] ButtonVisibility(int recipes, int slots)
    {
        if (recipes < 0 || recipes > slots) throw new InvalidOperationException("Too many local recipes for the native picker.");
        return Enumerable.Range(0, slots).Select(index => index < recipes).ToArray();
    }

    internal static CollectionManager.TemplateDeck Map(DeckRecipe recipe)
    {
        // Negative IDs cannot resolve bundled DBF records; hash stays stable as library grows.
        uint hash = 2166136261;
        foreach (char character in recipe.Id) hash = unchecked((hash ^ character) * 16777619);
        int id = -1 - (int)(hash & 0x3fffffff);
        string[] cards = recipe.Cards.SelectMany(row => Enumerable.Repeat(row.Id, row.Count)).ToArray();
        RuneType[] runes = NativeDeckRunes.Order(recipe.Hero, cards);
        var result = new CollectionManager.TemplateDeck {
            m_id = id, m_deckTemplateId = id, m_class = (TAG_CLASS)Enum.Parse(typeof(TAG_CLASS), recipe.Class),
            m_title = recipe.Name, m_description = recipe.Preview,
            m_formatType = recipe.IsClassic ? FormatType.FT_CLASSIC : recipe.IsWild ? FormatType.FT_WILD : FormatType.FT_STANDARD,
            m_isStarterDeck = false, m_rune1 = runes[0], m_rune2 = runes[1], m_rune3 = runes[2]
        };
        foreach (var row in recipe.Cards) result.m_cardIds.Add(row.Id, row.Count);
        foreach (var board in recipe.Sideboards)
            result.m_sideboardCardIds.Add(board.Owner, board.Cards.SelectMany(row => Enumerable.Repeat(row.Id, row.Count)).ToList());
        return result;
    }

    internal static LocalCustomDeck PrepareChoice(RecipeLibrary library, DeckRecipe recipe, LocalCustomDeck draft,
        IEnumerable<string> owned, Func<string, int> ownedCount, Func<string, int, int> ownedVersion = null)
    {
        if (recipe == null || !library.Recipes.Contains(recipe) || !owned.Contains(recipe.Id, StringComparer.Ordinal))
            throw new InvalidOperationException("Recipe is not owned or no longer available.");
        if (draft == null || draft.Hero != recipe.Hero || !FitsFormat(recipe, draft.Format ?? LocalProfile.StandardFormat))
            throw new InvalidOperationException("Recipe does not match the current draft.");
        var built = library.BuildDeck(recipe, ownedCount).Deck;
        var result = new LocalCustomDeck {
            Id = draft.Id, SortOrder = draft.SortOrder, Name = built.Name, Hero = built.Hero,
            Format = draft.Format, Cards = built.CardIds, SourceRecipeId = recipe.Id,
            Sideboards = built.Sideboards.Select(board => new LocalSideboard { Source = board.Key, Cards = board.Value.ToList() }).ToList()
        };
        LocalCrafting.AssignOwnedPremiums(result, ownedVersion ?? ((id, premium) => premium == 0 ? ownedCount(id) : 0), true);
        return result;
    }
}

internal sealed class NativeRecipePickerCommit
{
    private readonly ConditionalWeakTable<object, StrongBox<long>> savedDrafts =
        new ConditionalWeakTable<object, StrongBox<long>>();

    internal bool IsSaved(object picker) => picker != null && savedDrafts.TryGetValue(picker, out _);

    internal void MarkSaved(object picker, long draftId) =>
        savedDrafts.Add(picker, new StrongBox<long>(draftId));

    internal void OpenDraft(object picker, LocalCustomDeck draft)
    {
        if (draft != null && draft.SourceRecipeId == null && draft.Cards.Count == 0 && draft.Sideboards.Count == 0
            && savedDrafts.TryGetValue(picker, out var saved) && saved.Value != draft.Id)
            savedDrafts.Remove(picker);
    }
}

internal static class NativeRecipeSafety
{
    internal static T OrDefault<T>(Func<T> action, T fallback, Action<Exception> log)
    {
        try { return action(); }
        catch (Exception error) { log(error); return fallback; }
    }

    internal static void ResetPreview(CollectionDeck deck) => deck.ClearSideboards();

    internal static void AssertContents(LocalCustomDeck saved, string name, string hero,
        IEnumerable<string> cards, IEnumerable<LocalSideboard> sideboards)
    {
        var actualCards = cards.ToArray();
        var actualBoards = sideboards.ToArray();
        if (saved.Name != name || saved.Hero != hero
            || !saved.Cards.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(actualCards.OrderBy(id => id, StringComparer.Ordinal))
            || Signature(saved.Sideboards) != Signature(actualBoards))
            throw new InvalidOperationException("Native recipe projection differs from committed contents: name=" + name
                + " hero=" + hero + " missing=" + string.Join(",", saved.Cards.Except(actualCards))
                + " extra=" + string.Join(",", actualCards.Except(saved.Cards))
                + " counts=" + actualCards.Length + "/" + saved.Cards.Count
                + " sideboards=" + Signature(actualBoards) + " expected=" + Signature(saved.Sideboards));
    }

    private static string Signature(IEnumerable<LocalSideboard> boards) => string.Join(";", boards
        .OrderBy(board => board.Source, StringComparer.Ordinal)
        .Select(board => board.Source + ":" + string.Join(",", board.Cards.OrderBy(id => id, StringComparer.Ordinal))));
}
