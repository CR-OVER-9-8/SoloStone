using System.Reflection;
using System.Xml.Linq;
using System.Xml.Serialization;

// #188: several favourite hero skins per class, one seeded draw per match. The ledger, validation and toggle twin
// FavoriteCardBackTests at the portrait level.
internal static class FavoriteHeroSkinsTests
{
    internal static void Run(Action<bool, string> check, Action<Action, string> reject, Func<string, int, string> fresh)
    {
        using var fixture = new CosmeticsFixture();
        string path = fresh("favorite-heroes", 100000);
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        using (var profile = new LocalProfile(path)) {
            foreach (string product in new[] { "heroskin-HERO_08a", "heroskin-HERO_08b", "heroskin-HERO_08e", "heroskin-HERO_01a" })
                profile.Purchase(product, 1, profile.PurchasePrice(product), "favorite-heroes-" + product);
            // The first skin grant of a class auto-equips; later grants never touch an existing choice.
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a" }) && profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01a" }),
                "first skin grant of a class auto-equips, later grants leave the choice");
            // Two favourites for one class: the first stays the primary the old single-favourite readers show.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "both mage favourites kept in ledger order");
            check(profile.FavoriteHero("HERO_08") == "HERO_08a" && profile.FavoriteHeroSkins["HERO_08"] == "HERO_08a",
                "primary favourite is the first favorited portrait");
            // Clearing the last skin persists the base hero choice.
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01a", false);
            check(profile.FavoriteHeroSkins["HERO_01"] == "HERO_01", "unfavouriting the only favourite stores the base hero");
            // Idempotent toggles never commit (the write probe would throw first).
            profile.CommitFailure = _ => throw new IOException("unexpected write");
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01", false);
            check(profile.FavoriteHeroes("HERO_08").Count == 2, "redundant favourite add does not commit");
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08x", true), "unowned favourite add rejected");
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08x", false), "unowned favourite remove rejected");
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_08a", true), "favourite add of another class's skin rejected");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "refusals leave the committed favourites unchanged");
            profile.CommitFailure = stage => { if (stage == "write") throw new IOException("failed write"); };
            reject(() => profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", false), "favourite remove write failure");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "failed remove keeps committed favourites");
            profile.CommitFailure = null;
            try { profile.PickFavoriteHeroSkin("HERO_08", null!); throw new Exception("null random accepted"); }
            catch (ArgumentNullException) { }
            try { profile.DeckHero(null, "HERO_08", null!); throw new Exception("null random accepted"); }
            catch (ArgumentNullException) { }
        }
        check((int)XDocument.Load(path).Root!.Element("Version")! == LocalProfile.SaveVersion, "multi-favourite save uses the current schema");
        using (var profile = new LocalProfile(path)) {
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }),
                "multiple favourites XML round-trip with primary first");
            // Unfavouriting the primary promotes the next stored portrait.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", false);
            check(profile.FavoriteHero("HERO_08") == "HERO_08b" && profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08b" }),
                "unfavouriting the primary promotes the remaining favourite");
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", false);
            check(profile.FavoriteHero("HERO_08") == "HERO_08" && profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08" }),
                "unfavouriting the last favourite restores the base hero");
            // SetFavoriteHeroSkin still resets a class to one portrait next to the toggle.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
            profile.SetFavoriteHeroSkin("HERO_08", "HERO_08e");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08e" }), "SetFavoriteHeroSkin replaces the class's favourite set");
            // Quick Equip moves a secondary favourite to the front and repeats without writing.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08e", "HERO_08a" }), "second favourite appended after the primary");
            profile.EquipFavoriteHero("HERO_08", "HERO_08a");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08e" }), "promote moves the portrait to primary");
            profile.CommitFailure = _ => throw new IOException("unexpected write");
            profile.EquipFavoriteHero("HERO_08", "HERO_08a");
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08e" }), "no-op promote writes nothing");
            reject(() => profile.EquipFavoriteHero("HERO_08", "HERO_08x"), "equip of an unowned portrait rejected");
            profile.CommitFailure = null;
            profile.EquipFavoriteHero("HERO_02", "HERO_02");
            check(profile.FavoriteHeroSkins["HERO_02"] == "HERO_02", "equipping the base hero of a rowless class seeds its row");
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", false);
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08e", false);
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08" }), "cleared class falls back to the base hero");
            // Starring a skin replaces the lone base-hero row, including the pre-#188 save shape.
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01a", true);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01a" }), "starring a skin replaces the lone base-hero row");
            profile.ToggleFavoriteHeroSkin("HERO_01", "HERO_01a", false);
            check(profile.FavoriteHeroes("HERO_01").SequenceEqual(new[] { "HERO_01" }), "unfavouriting the replacement restores the fallback");
            // Leave one committed skin row behind for the XML round-trip below.
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
        }
        // Ledger validation: several favourites per class are fine, the same (class, portrait) pair is not.
        var validate = typeof(LocalProfile).GetMethod("ValidatePurchases", BindingFlags.Static | BindingFlags.NonPublic)!;
        LocalProfileData data;
        using (var stream = File.OpenRead(path)) data = (LocalProfileData)serializer.Deserialize(stream)!;
        data.FavoriteHeroSkins = new System.Collections.Generic.List<LocalHeroFavorite> {
            new LocalHeroFavorite { Class = "HERO_08", HeroCardId = "HERO_08a" },
            new LocalHeroFavorite { Class = "HERO_08", HeroCardId = "HERO_08b" },
            new LocalHeroFavorite { Class = "HERO_01", HeroCardId = "HERO_01a" } };
        bool accepted = true;
        try { validate.Invoke(null, new object[] { data, true, false }); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { accepted = false; }
        check(accepted, "validation accepts several favourites per class (cheat ownership)");
        data.FavoriteHeroSkins.Add(new LocalHeroFavorite { Class = "HERO_08", HeroCardId = "HERO_08b" });
        bool refused = false;
        try { validate.Invoke(null, new object[] { data, true, false }); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { refused = true; }
        check(refused, "validation rejects a duplicated (class, portrait) pair");
        // A duplicated pair is refused on load too, not only on commit.
        var saved = XDocument.Load(path);
        var favorites = saved.Root!.Element("FavoriteHeroSkins")!;
        favorites.Add(new XElement("LocalHeroFavorite", new XElement("Class", "HERO_08"), new XElement("HeroCardId", "HERO_08a")));
        saved.Save(path);
        reject(() => { using var probe = new LocalProfile(path); }, "duplicated favourite pair rejected on load");
        favorites.LastNode!.Remove(); saved.Save(path);
        using (var profile = new LocalProfile(path))
            check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a" }), "cleaned save reloads");

        string legacyPath = path + ".legacy";
        saved.Root!.Element("Version")!.Value = "22";
        saved.Save(legacyPath);
        byte[] v22 = File.ReadAllBytes(legacyPath);
        using (var migrated = new LocalProfile(legacyPath)) {
            check((int)XDocument.Load(legacyPath).Root!.Element("Version")! == LocalProfile.SaveVersion
                && File.ReadAllBytes(legacyPath + ".v22.bak").SequenceEqual(v22), "V22 migrates with a byte-exact backup");
            check(migrated.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a" })
                && migrated.FavoriteHeroSkins["HERO_01"] == "HERO_01", "migration preserves the single favourite and explicit base hero");
            migrated.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
        }
        using (var migrated = new LocalProfile(legacyPath))
            check(migrated.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "migrated save retains ordered multi-favourites");
        Console.WriteLine("PASS multiple favourite hero skins: auto-equip, toggle, primary order, base-hero fallback, atomic commits, ownership, validation and V22 migration");
    }
}
