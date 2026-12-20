using System.Reflection;

internal static class HeroSkinRewardChecks
{
    internal static void Run(string root)
    {
        var grant = typeof(LocalProfile).GetMethod("GrantClassRewards", BindingFlags.Static | BindingFlags.NonPublic)!;
        using var profile = new LocalProfile(Path.Combine(root, "honored-auto-equip.xml"));
        foreach (var portrait in LocalClassRewards.Portraits)
        foreach (string choice in new[] { (string)null, portrait.Hero }.Concat(
            AchievementExclusiveCosmetics.All.Where(row => row.Class == portrait.Hero).Select(row => row.HeroSkinId)))
        {
            var data = profile.FeatsSnapshot();
            if (choice != null) data.FavoriteHeroSkins.Add(new LocalHeroFavorite { Class = portrait.Hero, HeroCardId = choice });
            // Exercise settlement's real grant function at the ranked-win threshold, independent of achievement grants.
            data.Matches = Enumerable.Range(0, LocalClassRewards.HonoredPortraitWins).Select(_ => new LocalMatchRecord {
                DeckHero = portrait.Hero, Result = "Won", ClassXpBefore = 0, ClassXpAfter = 1
            }).ToList();
            grant.Invoke(null, new object[] { data, null });
            if (!data.OwnedHeroSkins.Contains(portrait.Honored)
                || data.FavoriteHeroSkins.Single(row => row.Class == portrait.Hero).HeroCardId != (choice ?? portrait.Honored))
                throw new Exception("Honored portrait must auto-equip only without an explicit choice: " + portrait.Hero);
            int count = data.FavoriteHeroSkins.Count;
            grant.Invoke(null, new object[] { data, null });
            if (data.FavoriteHeroSkins.Count != count) throw new Exception("Honored portrait grant replay changed favourites");
        }
        Console.WriteLine("PASS honored portrait grants: all classes auto-equip, explicit base/skin kept, idempotence");

        string sandboxPath = Path.Combine(root, "sandbox-portrait-grants.xml");
        var options = new ProfileOptions { AllCosmetics = true };
        using (var sandbox = new LocalProfile(sandboxPath, options)) {
            sandbox.PersistNewProfile(options);
            sandbox.MarkWelcomeSeen();
        }
        using var reloaded = new LocalProfile(sandboxPath);
        var earnedIds = LocalClassRewards.Portraits.Select(row => row.Honored).Concat(
            LocalAchievementCatalog.All.Select(row => row.Reward.HeroSkinId).Where(id => id != null)).ToHashSet();
        var saved = reloaded.FeatsSnapshot();
        if (!earnedIds.SetEquals(saved.SandboxPortraitGrants) || !earnedIds.IsSubsetOf(reloaded.OwnedHeroSkins)
            || saved.OwnedHeroSkins.Count != 0 || saved.PortraitGrants.Count != 0 || reloaded.Purchases.Count != 0)
            throw new Exception("Sandbox portrait receipts must own every ranked and Feat skin without recording earned wins or purchases.");
        Console.WriteLine("PASS Sandbox portrait receipts survive a write and reload");

        var shopSkin = LocalShop.Default.Products.First(row => row.HeroSkin != null && !earnedIds.Contains(row.HeroSkin));
        if (earnedIds.Any(profile.OwnsHeroSkin) || profile.FeatsSnapshot().SandboxPortraitGrants.Count != 0
            || reloaded.OwnsHeroSkin(shopSkin.HeroSkin))
            throw new Exception("Ordinary profiles start without Sandbox portraits, and Sandbox grants exclude shop skins.");
        try {
            reloaded.CommitChange(next => { next.SandboxPortraitGrants.Add(shopSkin.HeroSkin); return true; });
            throw new Exception("Shop skin accepted as durable Sandbox ownership.");
        }
        catch (InvalidOperationException error) when (error.Message == "Invalid Sandbox portrait grants.") { }
        var honored = LocalClassRewards.Portraits.First();
        reloaded.CommitChange(next => {
            next.PortraitGrants.Add(new LocalPortraitGrant { Hero = honored.Hero, Kind = "honored", CardId = honored.Honored });
            next.OwnedHeroSkins.Add(honored.Honored);
            return true;
        });
        if (reloaded.OwnedHeroSkins.Count(id => id == honored.Honored) != 1
            || reloaded.PortraitGrants.Single().CardId != honored.Honored || reloaded.Purchases.Count != 0)
            throw new Exception("Earned ownership must overlap Sandbox ownership without duplicating skins or changing receipts.");
        Console.WriteLine("PASS ordinary portrait ownership, unrelated Shop skin rejection, and earned overlap");

        CheckSignatureClassReward(root, grant);
    }

    private static void CheckSignatureClassReward(string root, MethodInfo grant)
    {
        const string key = "JAIL_319", hero = "HERO_08";
        using var profile = new LocalProfile(Path.Combine(root, "skeleton-key-class-reward.xml"));
        var draft = profile.CreateDraft("Skeleton Key", hero);
        profile.CommitChange(next => {
            next.PremiumCollection.Add(new LocalCardCount { Id = key, Premium = 1, Count = 1, Acquired = 1 });
            next.CustomDecks.Single().CardEntries = new() { new LocalDeckCard { Id = key, Premium = 1 } };
            next.ClassXp.Single(row => row.Hero == hero).Xp = LocalCoreProgression.LevelThresholds[29];
            grant.Invoke(null, new object[] { next, null });
            return true;
        });
        if (profile.GetDraft(draft.Id).CardEntries.Single().Premium != 3 || profile.OwnedCount(key, 1) != 1
            || profile.OwnedCount(key, 3) != 1) throw new Exception("Signature class reward must upgrade the single Golden deck slot.");
        try {
            profile.SavePremiumDraft(draft.Id, draft.Name, hero, new[] {
                new LocalDeckCard { Id = key, Premium = 1 }, new LocalDeckCard { Id = key, Premium = 3 } }, draft.SortOrder);
        }
        catch (InvalidOperationException) {
            Console.WriteLine("PASS Skeleton Key Signature reward upgrades one copy and rejects a mixed-premium duplicate");
            return;
        }
        throw new Exception("Legendary deck copy limit must apply across Signature and Golden.");
    }
}
