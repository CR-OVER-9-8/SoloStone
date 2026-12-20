using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Hearthstone.DataModels;
using Hearthstone.Store;

// Hearthstone 37.2 added premium variant IDs. Offline profiles have a single
// variant per premium, so every new variant input is zero.
internal static class NativeClientApi
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static MethodInfo ResolveVariant(Type owner, string name, Type result, int variantIndex, params Type[] legacy)
    {
        var updated = legacy.Take(variantIndex).Concat(new[] { typeof(int) }).Concat(legacy.Skip(variantIndex)).ToArray();
        return Find(owner, name, result, updated) ?? Require(owner, name, result, legacy);
    }

    private static MethodInfo Find(Type owner, string name, Type result, Type[] parameters)
    {
        var method = owner.GetMethod(name, Declared, null, parameters, null);
        return method != null && method.GetMethodBody() != null && (result == null || method.ReturnType == result)
            && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters) ? method : null;
    }

    private static MethodInfo Require(Type owner, string name, Type result, Type[] parameters) =>
        Find(owner, name, result, parameters) ?? throw new MissingMethodException(owner.FullName, name);

    private static bool Updated(MethodInfo method, int legacyCount) => method.GetParameters().Length != legacyCount;

    private static readonly Type Premium = typeof(TAG_PREMIUM);
    private static readonly Type Text = typeof(string);
    private static readonly Type Number = typeof(int);
    private static readonly Type Flag = typeof(bool);

    private static readonly Lazy<MethodInfo> slotCount = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionDeckSlot), "GetCount", Number, 1, Premium));
    private static readonly Lazy<MethodInfo> setSlotCount = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionDeckSlot), "SetCount", typeof(void), 2, Number, Premium));
    private static readonly Lazy<Func<CollectionDeckSlot, TAG_PREMIUM, int>> count = new Lazy<Func<CollectionDeckSlot, TAG_PREMIUM, int>>(() =>
    {
        if (!Updated(slotCount.Value, 1)) return (Func<CollectionDeckSlot, TAG_PREMIUM, int>)slotCount.Value.CreateDelegate(typeof(Func<CollectionDeckSlot, TAG_PREMIUM, int>));
        var read = (Func<CollectionDeckSlot, TAG_PREMIUM, int, int>)slotCount.Value.CreateDelegate(typeof(Func<CollectionDeckSlot, TAG_PREMIUM, int, int>));
        return (slot, premium) => read(slot, premium, 0);
    });

    internal static int SlotCount(this CollectionDeckSlot slot, TAG_PREMIUM premium) => count.Value(slot, premium);

    internal static void SetSlotCount(this CollectionDeckSlot slot, int value, TAG_PREMIUM premium) =>
        setSlotCount.Value.Invoke(slot, Updated(setSlotCount.Value, 2) ? new object[] { value, premium, 0 } : new object[] { value, premium });

    private static readonly Lazy<MethodInfo> add = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionDeck), "AddCard", Flag, 2, Text, Premium, Flag, typeof(EntityDef), typeof(DeckRule.RuleType[])));
    private static readonly Lazy<MethodInfo> insert = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionDeck), "InsertSlotWithCard", typeof(CollectionDeckSlot), 2, Text, Premium, Flag, Number));
    private static readonly Lazy<MethodInfo> addAsOwned = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionDeck), "CanCardBeAddedAsOwned", Flag, 2, Text, Premium));
    private static readonly Lazy<MethodInfo> canAddCard = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionDeck), "CanAddCard", Flag, 2, typeof(EntityDef), Premium, typeof(DeckRule.RuleType[])));
    internal static MethodInfo CanAddCardMethod => canAddCard.Value;
    private static readonly Lazy<MethodInfo> copies = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionManager), "GetNumCopiesInCollection", Number, 2, Text, Premium));
    private static readonly Lazy<MethodInfo> trials = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionManager), "GetTrialCardCount", Number, 2, Text, Premium));
    private static readonly Lazy<MethodInfo> contains = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionManager), "IsCardInCollection", Flag, 2, Text, Premium));
    private static readonly Lazy<MethodInfo> card = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CollectionManager), "GetCard", typeof(CollectibleCard), 2, Text, Premium));

    internal static bool AddDeckCard(this CollectionDeck deck, string id, TAG_PREMIUM premium, bool allowInvalid = false, EntityDef entity = null) =>
        (bool)add.Value.Invoke(deck, Updated(add.Value, 5)
            ? new object[] { id, premium, 0, allowInvalid, entity, Array.Empty<DeckRule.RuleType>() }
            : new object[] { id, premium, allowInvalid, entity, Array.Empty<DeckRule.RuleType>() });

    internal static CollectionDeckSlot InsertDeckSlot(this CollectionDeck deck, string id, TAG_PREMIUM premium, bool owned, int count) =>
        (CollectionDeckSlot)insert.Value.Invoke(deck, Updated(insert.Value, 4)
            ? new object[] { id, premium, 0, owned, count } : new object[] { id, premium, owned, count });

    internal static bool CanAddOwnedCard(this CollectionDeck deck, string id, TAG_PREMIUM premium) =>
        (bool)addAsOwned.Value.Invoke(deck, CardArgs(addAsOwned.Value, id, premium));
    internal static int CollectionCopies(this CollectionManager manager, string id, TAG_PREMIUM premium) =>
        (int)copies.Value.Invoke(manager, CardArgs(copies.Value, id, premium));
    internal static int TrialCopies(this CollectionManager manager, string id, TAG_PREMIUM premium) =>
        (int)trials.Value.Invoke(manager, CardArgs(trials.Value, id, premium));
    internal static bool InCollection(this CollectionManager manager, string id, TAG_PREMIUM premium) =>
        (bool)contains.Value.Invoke(manager, CardArgs(contains.Value, id, premium));
    internal static CollectibleCard CollectionCard(this CollectionManager manager, string id, TAG_PREMIUM premium) =>
        (CollectibleCard)card.Value.Invoke(manager, CardArgs(card.Value, id, premium));

    private static object[] CardArgs(MethodInfo method, string id, TAG_PREMIUM premium) =>
        Updated(method, 2) ? new object[] { id, premium, 0 } : new object[] { id, premium };

    private static readonly Lazy<MethodInfo> shown = new Lazy<MethodInfo>(() =>
    {
        var entity = typeof(EntityDef).MakeByRefType();
        var premium = Premium.MakeByRefType();
        return Find(typeof(CraftingManager), "GetShownCardInfo", Flag, new[] { entity, premium, Number.MakeByRefType() })
            ?? Require(typeof(CraftingManager), "GetShownCardInfo", Flag, new[] { entity, premium });
    });
    private static readonly Lazy<MethodInfo> price = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CraftingManager), "GetCardValue", typeof(NetCache.CardValue), 2,
        Text, Premium, typeof(CardValueDbfRecord).MakeByRefType()));
    private static readonly Lazy<MethodInfo> craft = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CraftingManager), "CanCraftCardRightNow", typeof(CraftingManager.CanCraftCardResult),
        2, typeof(EntityDef), Premium));
    private static readonly Lazy<MethodInfo> upgrade = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CraftingManager), "CanUpgradeCardToGolden", typeof(CraftingManager.CanCraftCardResult),
        2, Text, Premium, typeof(EntityDef)));
    private static readonly Lazy<MethodInfo> craftEvent = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CraftingUI), "IsCraftingEventForCardActive", Flag, 2, Text, Premium, Flag.MakeByRefType()));

    internal static MethodInfo CraftPriceMethod => price.Value;
    internal static MethodInfo CanCraftMethod => craft.Value;
    internal static MethodInfo CraftEventMethod => craftEvent.Value;

    internal static bool ShownCard(this CraftingManager manager, out EntityDef entity, out TAG_PREMIUM premium)
    {
        var args = new object[shown.Value.GetParameters().Length];
        bool found = (bool)shown.Value.Invoke(manager, args);
        entity = (EntityDef)args[0];
        premium = args[1] is TAG_PREMIUM value ? value : default;
        return found;
    }

    internal static NetCache.CardValue CraftPrice(string id, TAG_PREMIUM premium) =>
        (NetCache.CardValue)price.Value.Invoke(null, Updated(price.Value, 3) ? new object[] { id, premium, 0, null } : new object[] { id, premium, null });

    internal static CraftingManager.CanCraftCardResult CanCraftCard(this CraftingManager manager, EntityDef entity, TAG_PREMIUM premium) =>
        (CraftingManager.CanCraftCardResult)craft.Value.Invoke(manager, Updated(craft.Value, 2)
            ? new object[] { entity, premium, 0 } : new object[] { entity, premium });

    internal static CraftingManager.CanCraftCardResult CanUpgradeCard(this CraftingManager manager, string id, TAG_PREMIUM premium, EntityDef entity) =>
        (CraftingManager.CanCraftCardResult)upgrade.Value.Invoke(manager, Updated(upgrade.Value, 3)
            ? new object[] { id, premium, 0, entity } : new object[] { id, premium, entity });

    private static readonly Lazy<MethodInfo> reward = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(RewardUtils), "InitializeRewardItemDataModel", Flag, 3,
        typeof(RewardItemDataModel), typeof(TAG_RARITY), Premium, Text.MakeByRefType()));
    private static readonly Lazy<ConstructorInfo> cardReward = new Lazy<ConstructorInfo>(() =>
        FindCardRewardConstructor(new[] { Text, Premium, Number, Flag, Number }) ??
        FindCardRewardConstructor(new[] { Text, Premium, Number, Flag }) ??
        throw new MissingMethodException(typeof(CardRewardData).FullName, ".ctor"));

    private static ConstructorInfo FindCardRewardConstructor(Type[] parameters)
    {
        var ctor = typeof(CardRewardData).GetConstructor(Declared, null, parameters, null);
        return ctor != null && ctor.GetMethodBody() != null
            && ctor.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters) ? ctor : null;
    }

    // The standard GOLD initializer refuses while virtual currency is off outside the shop.
    internal static RewardItemDataModel CurrencyReward(RewardItemType type, int quantity) =>
        new RewardItemDataModel { ItemType = type, Quantity = quantity,
            Currency = new PriceDataModel { Currency = RewardUtils.RewardItemTypeToCurrencyType(type), Amount = quantity,
                DisplayText = quantity.ToString() } };

    internal static bool InitializeReward(RewardItemDataModel item, TAG_RARITY rarity, TAG_PREMIUM premium, out string reason)
    {
        object[] args = Updated(reward.Value, 4) ? new object[] { item, rarity, premium, 0, null } : new object[] { item, rarity, premium, null };
        bool ready = (bool)reward.Value.Invoke(null, args);
        reason = (string)args[args.Length - 1];
        return ready;
    }

    internal static CardRewardData CardReward(string id, TAG_PREMIUM premium, int quantity) =>
        (CardRewardData)cardReward.Value.Invoke(cardReward.Value.GetParameters().Length == 5
            ? new object[] { id, premium, quantity, false, 0 } : new object[] { id, premium, quantity, false });

    private static readonly Lazy<MethodInfo> portraitTexture = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CardDef), "GetPortraitTexture", null, 1, Premium, Flag, Flag));
    private static readonly Lazy<MethodInfo> portraitMaterial = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CardDef), "GetPortraitMaterial", null, 1, Premium));
    private static readonly Lazy<MethodInfo> deckCardBarPortrait = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CardDef), "GetDeckCardBarPortrait", null, 1, Premium));
    private static readonly Lazy<MethodInfo> portraitTexturePath = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CardDef), "GetPortraitTexturePath", Text, 1, Premium, Flag, Premium.MakeByRefType()));
    private static readonly Lazy<MethodInfo> portraitMaterialPath = new Lazy<MethodInfo>(() =>
        ResolveVariant(typeof(CardDef), "GetPortraitMaterialPath", Text, 1, Premium));

    internal static object PortraitTexture(this CardDef definition, TAG_PREMIUM premium) =>
        portraitTexture.Value.Invoke(definition, Updated(portraitTexture.Value, 3) ? new object[] { premium, 0, true, false } : new object[] { premium, true, false });
    internal static object PortraitMaterial(this CardDef definition, TAG_PREMIUM premium) =>
        portraitMaterial.Value.Invoke(definition, Updated(portraitMaterial.Value, 1) ? new object[] { premium, 0 } : new object[] { premium });
    internal static object DeckCardBarPortrait(this CardDef definition, TAG_PREMIUM premium) =>
        deckCardBarPortrait.Value.Invoke(definition, Updated(deckCardBarPortrait.Value, 1) ? new object[] { premium, 0 } : new object[] { premium });
    internal static string PortraitTexturePath(this CardDef definition, TAG_PREMIUM premium) =>
        (string)portraitTexturePath.Value.Invoke(definition, Updated(portraitTexturePath.Value, 3) ? new object[] { premium, 0, true, null } : new object[] { premium, true, null });
    internal static string PortraitMaterialPath(this CardDef definition, TAG_PREMIUM premium) =>
        (string)portraitMaterialPath.Value.Invoke(definition, Updated(portraitMaterialPath.Value, 1) ? new object[] { premium, 0 } : new object[] { premium });

    private static readonly Lazy<MethodInfo> updateProduct = new Lazy<MethodInfo>(() =>
    {
        var parameters = new[] { typeof(Network.Bundle) };
        return Find(typeof(ProductDataService), "UpdateServerProduct", Flag, parameters)
            ?? Require(typeof(ProductDataService), "SetProduct", Flag, parameters);
    });
    private static readonly Lazy<MethodInfo> knownPmtIds = new Lazy<MethodInfo>(() =>
        Find(typeof(ProductDataService), "get_KnownPmtIds", typeof(HashSet<long>), Type.EmptyTypes)
            ?? Require(typeof(ProductDataService), "get_ProductCatalog", typeof(HashSet<long>), Type.EmptyTypes));
    private static readonly Lazy<MethodInfo> reconcile = new Lazy<MethodInfo>(() =>
        Find(typeof(ProductDataService), "RemoveInvalidProductInfos", typeof(void), Type.EmptyTypes)
            ?? Require(typeof(ProductDataService), "ReconcileHearthstoneServerAndCommerceSdkProducts", typeof(IList<ProductInfo>), Type.EmptyTypes));

    internal static bool UpdateShopProduct(ProductDataService service, Network.Bundle bundle) =>
        (bool)updateProduct.Value.Invoke(service, new object[] { bundle });
    internal static HashSet<long> ShopProductIds(ProductDataService service) =>
        (HashSet<long>)knownPmtIds.Value.Invoke(service, null);
    internal static void ReconcileShopProducts(ProductDataService service) => reconcile.Value.Invoke(service, null);

    internal static MethodInfo[] LuckyDrawRefreshMethods()
    {
        var type = typeof(LuckyDrawButton);
        var refresh = Find(type, "RefreshData", Flag, Type.EmptyTypes);
        return refresh != null ? new[] { refresh } : new[]
        {
            Require(type, "OnEnable", typeof(void), Type.EmptyTypes),
            Require(type, "SetButtonEnabledAndVisible", typeof(void), new[] { Flag })
        };
    }
}
