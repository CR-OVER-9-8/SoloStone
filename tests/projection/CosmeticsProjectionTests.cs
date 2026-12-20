using System.Reflection;
using System.Xml.Serialization;

internal static class CosmeticsProjectionTests
{
    internal static void Run()
    {
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
        object Call(string method, params object[] args) {
            var found = typeof(NativeUIProjection).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
            Check(found != null, "Missing cosmetics projection: " + method);
            return found!.Invoke(null, args)!;
        }
        using var fixture = new CosmeticsFixture(coins: true);
        string path = Path.Combine(Path.GetTempPath(), "cosmetics-" + Guid.NewGuid() + ".xml");
        try {
            using (var profile = new LocalProfile(path)) profile.SelectCardBack(0);
            var serializer = new XmlSerializer(typeof(LocalProfileData));
            LocalProfileData data;
            using (var file = File.OpenRead(path)) data = (LocalProfileData)serializer.Deserialize(file)!;
            data.GoldBalance = 10000;
            using (var file = File.Create(path)) serializer.Serialize(file, data);
            using (var profile = new LocalProfile(path)) {
                Check(((IEnumerable<string>)Call("CosmeticHeroes", profile)).Count() == 11, "Base heroes always projected");
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08", "Unset favourite uses base hero");
                var product = LocalShop.Default.Products.Single(p => p.HeroSkin == "HERO_08a");
                profile.Purchase(product.Id, 1, 1000, "cosmetic");
                profile.Purchase("cardback-122", 1, 500, "back");
                profile.Purchase("coin-2", 1, 300, "coin");
                NativeCoinsHarness.Run(profile, Check);
                Call("SelectCardBack", profile, 122, true);
                Check(profile.FavoriteCardBacks.SequenceEqual(new[] { 0, 122 }), "Owned nondefault back selection commits");
                Check(((IEnumerable<string>)Call("CosmeticHeroes", profile)).Count() == 12, "Post-purchase projection includes skin once");
                NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08a", true);
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08a", "Owned selection committed");
                byte[] before = File.ReadAllBytes(path);
                try { NativeHeroesHarness.SetFavorite(profile, "HERO_01", "HERO_08a", true); throw new Exception("Wrong class accepted"); }
                catch (InvalidOperationException) { }
                try { NativeHeroesHarness.SetFavorite(profile, "HERO_01", "HERO_01a", true); throw new Exception("Unowned skin accepted"); }
                catch (InvalidOperationException) { }
                try { Call("SelectCardBack", profile, 999, true); throw new Exception("Unowned back accepted"); }
                catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { }
                Check(File.ReadAllBytes(path).SequenceEqual(before), "Refusal leaves durable selection unchanged");
                profile.CommitFailure = _ => throw new IOException("selection write failure");
                try { NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08a", false); throw new Exception("Failed write accepted"); }
                catch (IOException) { }
                Check(profile.FavoriteHeroSkins["HERO_08"] == "HERO_08a" && File.ReadAllBytes(path).SequenceEqual(before), "Failed selection leaves memory/file unchanged");
                profile.CommitFailure = null;
            }
            using (var profile = new LocalProfile(path)) {
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08a", "Selected skin survives restart");
                NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08a", false);
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08", "Unfavorite restores always-owned base hero");
                Check(profile.FavoriteCardBacks.SequenceEqual(new[] { 0, 122 }), "Selected card back survives restart");
                Call("SelectCardBack", profile, 122, false);
                Check(profile.FavoriteCardBacks.Single() == 0, "Unfavorite default still selects default");
            }
            using (var profile = new LocalProfile(path)) {
                // #188: the projection's toggle keeps several favourites per class instead of replacing one.
                var second = LocalShop.Default.Products.Single(p => p.HeroSkin == "HERO_08b");
                profile.Purchase(second.Id, 1, profile.PurchasePrice(second.Id), "cosmetic-2");
                Check(profile.OwnsHeroSkin("HERO_08b") && profile.FavoriteHeroSkins["HERO_08"] == "HERO_08", "Later grant respects the saved base hero choice");
                NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08a", true);
                var projected = NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08b", true);
                Check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" })
                    && projected.SequenceEqual(new[] { ("HERO_08a", TAG_PREMIUM.NORMAL), ("HERO_08b", TAG_PREMIUM.NORMAL) }),
                    "Network favorite request keeps several favourites in ledger and cache order");
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08a", "Second favourite leaves the primary portrait first");
                byte[] before = File.ReadAllBytes(path);
                profile.CommitFailure = _ => throw new IOException("selection write failure");
                NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08b", true);
                NativeHeroesHarness.SetFavorite(profile, "HERO_01", "HERO_01", false);
                profile.CommitFailure = null;
                Check(File.ReadAllBytes(path).SequenceEqual(before), "Redundant toggles write nothing");

                int writes = 0;
                profile.CommitFailure = stage => { if (stage == "write") writes++; };
                projected = NativeHeroesHarness.QuickEquip(profile, "HERO_08", "HERO_08b");
                NativeHeroesHarness.QuickEquip(profile, "HERO_08", "HERO_08b");
                profile.CommitFailure = null;
                Check(writes == 1 && profile.FavoriteHero("HERO_08") == "HERO_08b"
                    && projected.SequenceEqual(new[] { ("HERO_08b", TAG_PREMIUM.NORMAL), ("HERO_08a", TAG_PREMIUM.NORMAL) }),
                    "Reward scroll Quick Equip promotes a starred skin once and keeps both favorites");
            }
            using (var profile = new LocalProfile(path)) {
                Check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08b", "HERO_08a" }), "Quick Equip order survives restart");
                NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08b", false);
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08a", "Unfavouriting the primary promotes the next favourite");
                NativeHeroesHarness.SetFavorite(profile, "HERO_08", "HERO_08a", false);
                Check((string)Call("FavoriteHero", profile, "HERO_08") == "HERO_08", "Unfavouriting the last favourite restores the base hero");
            }
            Console.WriteLine("PASS cosmetics ownership, purchase refresh, selection persistence and refusal");
        } finally { foreach (string file in Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + "*")) File.Delete(file); }
    }
}

// Run both production favorite hooks and the cache builder with client boundaries stubbed.
internal static partial class NativeHeroesHarness
{
    private enum TAG_CLASS { }
    private static class NetCache
    {
        internal sealed class CardDefinition { internal string Name; internal TAG_PREMIUM Premium; }
        internal sealed class NetCacheFavoriteHeroes
        {
            internal readonly List<(TAG_CLASS, CardDefinition)> FavoriteHeroes = new();
        }
    }

    private sealed class Network
    {
        internal void SetFavoriteHero(TAG_CLASS tag, NetCache.CardDefinition hero, bool favorite) =>
            throw new Exception("Native favorite request reached retail");
    }

    private static readonly IReadOnlyList<string> Heroes = LocalDecks.PlayerHeroes;
    private static readonly bool IsolatedLaunch = true, active = true, ready = true;
    private static LocalProfile Profile;
    private static Exception failure;
    private static NetCache.NetCacheFavoriteHeroes favorites;
    private static void CosmeticSelectionFailed(Exception error, bool saved) { failure = error; }
    private static void RefreshCosmetics() { favorites = CosmeticFavorites(); }

    internal static (string Id, TAG_PREMIUM Premium)[] SetFavorite(LocalProfile profile, string heroClass,
        string id, bool favorite, TAG_PREMIUM premium = TAG_PREMIUM.NORMAL) =>
        Request(profile, heroClass, id, premium, (tag, hero) => {
            if (SetLocalHeroFavorite(tag, hero, favorite)) throw new Exception("Native favorite request reached retail");
        });

    internal static (string Id, TAG_PREMIUM Premium)[] QuickEquip(LocalProfile profile, string heroClass,
        string id, TAG_PREMIUM premium = TAG_PREMIUM.NORMAL) =>
        Request(profile, heroClass, id, premium, (tag, hero) => QuickEquipHero(new Network(), tag, hero, true));

    private static (string Id, TAG_PREMIUM Premium)[] Request(LocalProfile profile, string heroClass,
        string id, TAG_PREMIUM premium, Action<TAG_CLASS, NetCache.CardDefinition> request)
    {
        Profile = profile;
        try {
            var tag = (TAG_CLASS)(int)LocalDecks.HeroClass(heroClass);
            request(tag, new NetCache.CardDefinition { Name = id, Premium = premium });
            if (failure != null) throw failure;
            return favorites.FavoriteHeroes.Where(row => row.Item1 == tag)
                .Select(row => (row.Item2.Name, row.Item2.Premium)).ToArray();
        }
        finally { Profile = null; failure = null; favorites = null; }
    }
}
