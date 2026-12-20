using System.Xml.Linq;
using System.Xml.Serialization;

// #188: the per-match favourite-hero draw — deterministic seeds, full coverage, base-hero fallback, deck override,
// and a pre-#188 single-favourite save that keeps working.
internal static class FavoriteHeroRotationChecks
{
    internal static void Run(string root)
    {
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
        using var fixture = new CosmeticsFixture();
        string path = Path.Combine(root, "favorite-rotation.xml");
        var serializer = new XmlSerializer(typeof(LocalProfileData));
        using (var profile = new LocalProfile(path)) profile.SelectCardBack(0);
        LocalProfileData data;
        using (var file = File.OpenRead(path)) data = (LocalProfileData)serializer.Deserialize(file)!;
        data.GoldBalance = 100000;
        using (var file = File.Create(path)) serializer.Serialize(file, data);
        long deckId;
        using (var profile = new LocalProfile(path)) {
            foreach (string product in new[] { "heroskin-HERO_08a", "heroskin-HERO_08b", "heroskin-HERO_08e" })
                profile.Purchase(product, 1, profile.PurchasePrice(product), "favorite-rotation-" + product);
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08a", true);
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
            Check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "two mage favourites in ledger order");
            var reached = new HashSet<string>();
            for (int seed = 0; seed < 200; seed++) {
                string hero = profile.PickFavoriteHeroSkin("HERO_08", new Random(seed));
                Check(hero == profile.PickFavoriteHeroSkin("HERO_08", new Random(seed)), "seeded hero draw deterministic per seed");
                Check(profile.FavoriteHeroes("HERO_08").Contains(hero), "seeded hero draw stays in the class's favourites");
                reached.Add(hero);
                Check(profile.DeckHero(null, "HERO_08", new Random(seed)) == hero, "deckless draw matches the favourite draw");
            }
            Check(reached.SetEquals(profile.FavoriteHeroes("HERO_08")), "every favourite portrait reachable across seeds");
            Check(Enumerable.Range(0, 50).All(seed => profile.PickFavoriteHeroSkin("HERO_01", new Random(seed)) == "HERO_01"),
                "class without favourites always draws its base hero");
            deckId = profile.CreateDraft("Rotation mage", "HERO_08").Id;
            // The deck's own skin wins even when it is not a favourite; a mismatched base hero ignores it.
            profile.SaveDraftCosmetics(deckId, "Override mage", new LocalDeckCosmetics { HeroSkin = "HERO_08e" });
            Check(Enumerable.Range(0, 100).All(seed => profile.DeckHero(deckId, "HERO_08", new Random(seed)) == "HERO_08e"),
                "deck's own skin wins over the favourite rotation");
            Check(Enumerable.Range(0, 20).All(seed => profile.DeckHero(deckId, "HERO_01", new Random(seed)) == "HERO_01"),
                "deck override applies only to the deck's own class");
        }
        using (var profile = new LocalProfile(path)) {
            Check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a", "HERO_08b" }), "favourites reload in ledger order");
            Check(Enumerable.Range(0, 100).All(seed => profile.DeckHero(deckId, "HERO_08", new Random(seed)) == "HERO_08e"),
                "deck override survives reload");
        }
        // A pre-#188 save holds one row per class: strip the second mage favourite to rebuild exactly that shape.
        var saved = XDocument.Load(path);
        var rows = saved.Root!.Element("FavoriteHeroSkins")!.Elements("LocalHeroFavorite").ToList();
        Check(rows.Count == 2 && (string)rows[0].Element("HeroCardId")! == "HERO_08a", "save holds the two mage favourites in order");
        rows[1].Remove();
        saved.Save(path);
        using (var profile = new LocalProfile(path)) {
            Check(profile.FavoriteHeroes("HERO_08").SequenceEqual(new[] { "HERO_08a" }), "single-favourite legacy save loads as before");
            profile.ToggleFavoriteHeroSkin("HERO_08", "HERO_08b", true);
            var reached = new HashSet<string>();
            for (int seed = 0; seed < 100; seed++) reached.Add(profile.PickFavoriteHeroSkin("HERO_08", new Random(seed)));
            Check(reached.SetEquals(new[] { "HERO_08a", "HERO_08b" }), "rotation extends over favourites added after a legacy save loads");
        }
        Console.WriteLine("PASS favourite hero rotation: deterministic seeds, full coverage, base-hero fallback, deck override, legacy save");
    }
}
