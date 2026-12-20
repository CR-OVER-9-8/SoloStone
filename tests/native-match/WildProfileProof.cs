using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

internal static partial class Program
{
    private static void WildProfileProof()
    {
        var temp = Directory.CreateTempSubdirectory("wild-profile-");
        try
        {
            VerifyWildProfile(Path.Combine(temp.FullName, "save.xml"));
            VerifyWildSweepExitCode(temp.FullName);
        }
        finally { temp.Delete(true); }
    }

    private static void VerifyWildProfile(string path)
    {
        // 1. Admitted Wild catalog and pack rules.
        Check(LocalDecks.WildEnabled && FairPackRules.IsKnown(FairPackRules.Wild), "Wild format and pack are active");
        Check(FairPackRules.NativeBoosterId(FairPackRules.Wild) == 714, "Wild pack uses BoosterDbId.WILD_PACK (714)");
        Check(FairPackRules.CurrentWildPoolVersion >= 1, "Wild pack has a valid pool version");
        var pool = FairPackRules.Eligible(FairPackRules.Wild, FairPackRules.RuleVersion, 1);
        Check(pool.Count == 52 && pool.All(c => LocalDecks.IsAdmittedWildCard(c.Id) && LocalDecks.IsLegalWildCard(c.Id)),
            "Wave-1 Wild pack pool matches 52 launch candidates");
        Check(!LocalDecks.IsLegalWildCard("GVG_054") && !LocalDecks.IsLegalWildCard("VAN_CS2_029"),
            "Unadmitted Wild cards and Classic VAN_ cards are excluded from Wild legality");
        Check(LocalDecks.IsLegalWildCard("CORE_CS2_029") && LocalDecks.IsLegalWildCard("GVG_001"),
            "Standard Core and admitted Wild cards are legal in Wild");
        Check(LocalCardCatalog.Current.All(card =>
        {
            bool usable = card.Collectible && LocalProfile.KnownLedgerCard(card.Id);
            return NativeUIProjection.ForcesWildPlayability(true, card.Id) == usable
                && NativeDeckCodeImport.WildUsable(card.Id) == usable
                && (!usable || LocalDecks.IsLegalWildCard(card.Id));
        }), "Wild admits the collectible, ledger-backed Legacy collection without expanding the pack pool");
        Check(!LocalDecks.IsAdmittedWildCard("EX1_116") && !LocalCardCatalog.IsStandardId("EX1_116")
            && !LocalDecks.IsLegalWildCard("VAN_EX1_116") && !LocalDecks.IsLegalWildCard("EX1_116t"),
            "Legacy Leeroy does not admit his Classic printing, token or change Standard or pack rules");
        Check(LocalDecks.WildCards.Value.All(c => NativeUIProjection.ForcesWildPlayability(true, c.Id) && !NativeUIProjection.ForcesWildPlayability(false, c.Id))
            && NativeUIProjection.ForcesWildPlayability(true, "LOOT_161")
            && NativeUIProjection.ForcesWildPlayability(true, "ICC_831")
            && NativeUIProjection.ForcesWildPlayability(true, "FP1_022")
            && NativeUIProjection.ForcesWildPlayability(true, "OG_133")
            && !NativeUIProjection.ForcesWildPlayability(true, "GVG_054")
            && !NativeUIProjection.ForcesWildPlayability(true, "VAN_CS2_029")
            && !NativeUIProjection.ForcesWildPlayability(true, null),
            "Native gameplay-event playability bypass covers Wild admissions when active");

        // Mech Mage launch deck: 24 Wild (12 pairs) + 6 Core (3 pairs) = 30 cards.
        string[] mechMagePairs = {
            "GVG_001", "GVG_002", "GVG_006", "GVG_013", "GVG_078", "GVG_084",
            "GVG_091", "GVG_093", "GVG_094", "GVG_102", "GVG_106", "AT_096",
            "CORE_GVG_085", "CORE_CS2_023", "CORE_CS2_029"
        };
        string[] mechMageCards = mechMagePairs.SelectMany(id => new[] { id, id }).ToArray();
        Check(mechMageCards.Length == 30, "Mech Mage deck has 30 cards");

        var options = new ProfileOptions { InfiniteDust = true };
        long wildDeckId;
        long convertedDeckId;
        int wildStars;
        int standardStars;

        using (var p = new LocalProfile(path, options))
        {
            p.CommitChange(next => { next.GoldBalance = 2000; return true; });
            Check(XDocument.Load(path).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString(),
                "fresh Wild profile writes the current schema");
            Check(p.PackCounters.All(row => row.PackType != FairPackRules.Wild),
                "fresh save lazily creates Wild pack counters only on first opening");

            // 2. Wild Pack purchase, pending reveal with PoolVersion, reload, and completion.
            var req = Guid.NewGuid().ToString();
            p.Purchase("pack-wild", 1, 100, req);
            p.Purchase("pack-wild", 1, 100, req);
            Check(p.Gold == 1900 && p.PackInventory.Single(row => row.PackType == FairPackRules.Wild).Count == 1,
                "idempotent Wild pack purchase grants one WILD pack");
            var stacks = NativeUIProjection.ProjectedPackStacks(
                p.PackInventory.Select(row => (row.PackType, row.Count)).ToArray(), null, 0, false);
            Check(stacks.Single(s => s.boosterId == 714).count == 1 && NativeUIProjection.PackTypeForBooster(714) == FairPackRules.Wild,
                "Wild pack projects on BoosterDbId 714");
            var opened = p.BeginNativePack(FairPackRules.Wild);
            Check(opened.PackType == FairPackRules.Wild && opened.PoolVersion == FairPackRules.CurrentWildPoolVersion
                && opened.Cards.Count == 5 && opened.Cards.All(c => LocalDecks.IsAdmittedWildCard(c.Id)),
                "Wild pack stamps current PoolVersion and draws 5 admitted Wild cards");
        }

        // Reload while Wild pack reveal is pending to prove deterministic PoolVersion validation across restart.
        using (var p = new LocalProfile(path, options))
        {
            Check(p.PackRevealPending && p.LastPack.PackType == FairPackRules.Wild
                && p.LastPack.PoolVersion == FairPackRules.CurrentWildPoolVersion,
                "pending Wild pack reveal survives restart and passes deterministic validation");
            p.CompleteNativePackReveal(p.PackSequence, p.LastPack.Cards.Select(c => c.Key));
            Check(!p.PackRevealPending, "Wild pack reveal completes cleanly");

            // 3. Wild crafting + Golden upgrade + refusal of unadmitted Wild card.
            var ledger = new LocalCraftingLedger(p);
            Check(ledger.CommitBatch("GVG_110", CraftDirection.Craft, 1, p.OwnedCount("GVG_110")).Ok
                && p.OwnedCount("GVG_110") >= 1, "admitted Wild Legendary (Dr. Boom) crafts");
            Check(!ledger.CommitBatch("GVG_054", CraftDirection.Craft, 1, 0).Ok, "unadmitted Wild card is refused by crafting");
            foreach (string id in mechMagePairs.Where(id => !LocalCardCatalog.IsCore(id)))
            {
                int need = Math.Max(0, 2 - p.OwnedCount(id));
                if (need > 0) Check(ledger.CommitBatch(id, CraftDirection.Craft, need, p.OwnedCount(id)).Ok, "craft Mech Mage card: " + id);
            }
            Check(LocalCrafting.CommitUpgrade(p, "GVG_001", 1, p.OwnedCount("GVG_001"), p.OwnedCount("GVG_001", 1)).Ok
                && p.OwnedCount("GVG_001", 1) >= 1, "admitted Wild Golden upgrade succeeds");

            // 4. Create Wild deck, convert Standard <-> Wild preserving Golden premium, and Wild deck code import.
            var created = p.CreateDraft("Mech Mage", "HERO_08", LocalProfile.WildFormat);
            wildDeckId = created.Id;
            p.SaveDraft(wildDeckId, "Mech Mage", "HERO_08", mechMageCards, created.SortOrder, format: LocalProfile.WildFormat);
            Check(p.GetDraft(wildDeckId).Format == LocalProfile.WildFormat && p.IsDeckComplete(wildDeckId)
                && p.WildCards(wildDeckId).Count == 0, "Wild Mech Mage deck is saved and complete");

            var stdDraft = p.CreateDraft("Convert Test", "HERO_08", LocalProfile.StandardFormat);
            convertedDeckId = stdDraft.Id;
            var premiumCards = new[] { new LocalDeckCard { Id = "GVG_001", Premium = 1 } };
            p.SavePremiumDraft(convertedDeckId, "Convert Test", "HERO_08", premiumCards, stdDraft.SortOrder, format: LocalProfile.WildFormat);
            Check(p.GetDraft(convertedDeckId).Format == LocalProfile.WildFormat
                && p.GetDraft(convertedDeckId).CardEntries.Single().Premium == 1,
                "converting draft to Wild preserves Golden premium");
            p.SaveDraftCosmetics(convertedDeckId, "Convert Test Renamed", null, LocalProfile.WildFormat);
            Check(p.GetDraft(convertedDeckId).Format == LocalProfile.WildFormat
                && p.GetDraft(convertedDeckId).CardEntries.Single().Premium == 1,
                "SaveDraftCosmetics preserves Wild format and Golden premium");

            var wildCode = NativeDeckCodeImport.Plan("HERO_08", "Imported Mech Mage", null,
                mechMagePairs.Select(id => (id, 2)), null, classic: false, wild: true);
            Check(wildCode.IsWild && wildCode.Dropped == 0 && wildCode.Cards.Count == 30,
                "Wild deck code imports all 30 Mech Mage cards cleanly");
            var imported = p.CreateDraftFromCode(wildCode.Name, wildCode.Hero, wildCode.Cards, wildCode.Sideboards, LocalProfile.WildFormat);
            Check(imported.Format == LocalProfile.WildFormat && p.IsDeckComplete(imported.Id),
                "imported Wild deck code creates a complete Wild draft");

            // 5. Wild Ranked & Casual match isolation + Wild milestones + Wild generation pool.
            standardStars = p.Ladder.StarIndex;
            p.SetPreferredPlayMode(false, LocalProfile.WildFormat);
            Check(p.IsWildPreferred && !p.PrefersCasual && !p.IsClassicPreferred, "Wild Ranked preference saved");

            var wildDeck = LocalProfile.PlayableDeck("Mech Mage", "HERO_08", mechMageCards, null, LocalProfile.WildFormat);
            var wildMatch = new NativeMatch((_, __) => { }, wildDeck, "priest", 42) { IsWild = true };
            wildMatch.Start();
            Check(wildMatch.Game.PoolFormat == GenerationFormat.Wild, "Wild match runs with GenerationFormat.Wild pool");
            var matchPool = Cards.RandomPool(wildMatch.Game, PoolDestination.Hand);
            Check(matchPool.All.Any(c => c.Id == "GVG_001") && !matchPool.All.Any(c => c.Id == "GVG_054"),
                "Wild match random pool contains admitted Wild cards and excludes unadmitted ones");

            var ranked = p.Begin("custom:" + wildDeckId, "priest", 42, null, null, null, CasualRules.WildRanked);
            p.Settle(ranked.Id, "Won", 8, false);
            p.AcknowledgeRewardPresentation(ranked.Id);
            wildStars = p.WildLadder.StarIndex;
            Check(wildStars > 0 && p.Ladder.StarIndex == standardStars && p.ClassicLadder.StarIndex == 0
                && p.WildRankedHistory.Count == 1 && p.RankedHistory.Count == 0,
                "Wild Ranked advances WildLadder without touching Standard or Classic ladders");

            var casual = p.Begin("custom:" + wildDeckId, "priest", 43, null, null, null, CasualRules.WildMode);
            p.Settle(casual.Id, "Won", 8, false);
            p.AcknowledgeRewardPresentation(casual.Id);
            Check(p.WildLadder.StarIndex == wildStars && p.WildCasualHistory.Count == 1 && p.CasualHistory.Count == 0,
                "Wild Casual updates WildCasualHistory without moving WildLadder or Standard Casual");
        }

        // 6. Reload persistence and V19/V20/V21/V22 migrations with backups.
        using (var p = new LocalProfile(path, options))
        {
            Check(p.IsWildPreferred && !p.PrefersCasual && p.WildLadder.StarIndex == wildStars
                && p.Ladder.StarIndex == standardStars && p.GetDraft(wildDeckId).Format == LocalProfile.WildFormat
                && p.IsDeckComplete(wildDeckId) && p.WildCasualHistory.Count == 1,
                "Wild profile state persists cleanly across reload");
        }

        string v19Path = Path.Combine(Path.GetDirectoryName(path), "v19.xml");
        using (var fresh = new LocalProfile(v19Path, options))
        {
            fresh.CommitChange(next => { next.GoldBalance = 500; return true; });
            fresh.Purchase("pack-standard", 1, 100, "v19-std-pack");
            fresh.BeginNativePack(FairPackRules.Standard);
        }
        var v19Doc = XDocument.Load(v19Path);
        v19Doc.Root.Element("Version").Value = "19";
        v19Doc.Save(v19Path);
        byte[] v19Bytes = File.ReadAllBytes(v19Path);
        using (var upgraded = new LocalProfile(v19Path, options))
        {
            Check(upgraded.PackRevealPending && upgraded.LastPack.PackType == FairPackRules.Standard
                && XDocument.Load(v19Path).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString(),
                "V19 save with pending Standard pack reveal upgrades cleanly");
        }
        Check(File.ReadAllBytes(v19Path + ".v19.bak").SequenceEqual(v19Bytes), "V19 upgrade writes byte-exact backup");

        string v20Path = Path.Combine(Path.GetDirectoryName(path), "v20.xml");
        var v20Doc = new XDocument(v19Doc);
        v20Doc.Root.Element("Version").Value = "20";
        v20Doc.Root.Add(new XElement("HiddenLoaners", new XElement("string", "classic-mage")));
        v20Doc.Save(v20Path);
        byte[] v20Bytes = File.ReadAllBytes(v20Path);
        using (var upgraded = new LocalProfile(v20Path))
        {
            Check(XDocument.Load(v20Path).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString(), "V20 upgrades to the current schema");
            Check(upgraded.Gold == 400 && upgraded.PackRevealPending && upgraded.LastPack.PackType == FairPackRules.Standard
                && upgraded.IsLoanerHidden("classic-mage"), "V20 upgrade preserves gold, pending Standard reveal and hidden Classic starter");
        }
        Check(File.ReadAllBytes(v20Path + ".v20.bak").SequenceEqual(v20Bytes), "V20 upgrade writes byte-exact backup");

        string v21Path = Path.Combine(Path.GetDirectoryName(path), "v21.xml");
        var v21Doc = new XDocument(v20Doc);
        v21Doc.Root.Element("Version").Value = "21";
        v21Doc.Save(v21Path);
        byte[] v21Bytes = File.ReadAllBytes(v21Path);
        using (var upgraded = new LocalProfile(v21Path))
        {
            Check(XDocument.Load(v21Path).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString(), "V21 upgrades to the current schema");
            Check(upgraded.Gold == 400 && upgraded.PackRevealPending && upgraded.LastPack.PackType == FairPackRules.Standard
                && upgraded.IsLoanerHidden("classic-mage"), "V21 upgrade preserves gold, pending Standard reveal and hidden Classic starter");
        }
        Check(File.ReadAllBytes(v21Path + ".v21.bak").SequenceEqual(v21Bytes), "V21 upgrade writes byte-exact backup");

        string v22Path = Path.Combine(Path.GetDirectoryName(path), "v22.xml");
        var v22Doc = XDocument.Load(path);
        v22Doc.Root.Element("Version").Value = "22";
        v22Doc.Save(v22Path);
        byte[] v22Bytes = File.ReadAllBytes(v22Path);
        using (var upgraded = new LocalProfile(v22Path, options))
        {
            Check(XDocument.Load(v22Path).Root.Element("Version").Value == LocalProfile.SaveVersion.ToString()
                && upgraded.IsWildPreferred && upgraded.WildLadder.StarIndex == wildStars
                && upgraded.WildCasualHistory.Count == 1 && upgraded.IsDeckComplete(wildDeckId),
                "V22 upgrade preserves the Wild preference, ladder, history and playable deck");
        }
        Check(File.ReadAllBytes(v22Path + ".v22.bak").SequenceEqual(v22Bytes), "V22 upgrade writes byte-exact backup");

        using (var upgraded = new LocalProfile(v21Path, options))
        {
            upgraded.CompleteNativePackReveal(upgraded.PackSequence, upgraded.LastPack.Cards.Select(card => card.Key));
            upgraded.SetPreferredPlayMode(false, LocalProfile.WildFormat);
            Check(upgraded.IsWildPreferred && !upgraded.PackInventory.Any(p => p.PackType == FairPackRules.Wild)
                && !upgraded.PackCounters.Any(p => p.PackType == FairPackRules.Wild)
                && !LocalDecks.WildCards.Value.Any(card => upgraded.TotalOwnedCount(card.Id) > 0),
                "migrated save has no Wild packs, counters or expansion cards");
            foreach (var hero in LocalDecks.PlayerHeroes.OrderByDescending(hero => hero == "HERO_07"))
            {
                var draft = upgraded.CreateDraft("Custom " + LocalCoreProgression.ClassName(hero), hero, LocalProfile.WildFormat);
                var deck = LocalProfile.LedgerDeck(draft.Name, hero, draft.Cards, draft.Sideboards, false, draft.Format);
                var header = NativeUIProbe.ExpectedHeader(draft.Id, deck, draft.Name, draft.SortOrder);
                var working = DeckCosmeticsSaveTests.FromHeader(header);
                bool showUnowned = false;
                NativeUIProbe.active = true;
                try
                {
                    NativeUIProbe.LocalDeckSetFilters(PegasusShared.FormatType.FT_STANDARD, true, ref showUnowned);
                    NativeUIProbe.LocalDeckSetFilters(working.FormatType, false, ref showUnowned);
                    Check(!showUnowned, "ordinary collection and Standard retain native ownership filtering");
                    NativeUIProbe.LocalDeckSetFilters(working.FormatType, true, ref showUnowned);
                }
                finally { NativeUIProbe.active = false; }
                Check(showUnowned && !NativeUIProbe.CanFilterClassicDeck(working) && deck.IsWild && !draft.Cards.Any(),
                    "empty Wild editor exposes unowned sets without Classic " + hero);
                if (hero == "HERO_08")
                {
                    var legacyMage = new[] { "CS2_171", "CS2_173", "EX1_116", "EX1_016", "EX1_298", "CS2_029" };
                    foreach (string id in legacyMage)
                    {
                        var slot = new CollectionDeckSlot { CardID = id, Owned = upgraded.TotalOwnedCount(id) > 0 };
                        slot.SetSlotCount(1, TAG_PREMIUM.NORMAL);
                        working.GetSlots().Add(slot);
                    }
                    var saved = NativeUIProbe.CommitLocalDraft(upgraded, working, DeckCosmeticsSaveTests.FromHeader(header));
                    Check(saved.Format == LocalProfile.WildFormat && NativeUIProbe.SameDeckIds(saved.Cards, legacyMage),
                        "Wild editor saves Legacy Mage cards before the first Wild pack");
                }
            }
            Check(new LocalCraftingLedger(upgraded).CommitBatch("GVG_110", CraftDirection.Craft, 1, 0).Ok
                && upgraded.OwnedCount("GVG_110") == 1 && !upgraded.PackCounters.Any(p => p.PackType == FairPackRules.Wild),
                "first Wild card crafts without purchasing or opening a Wild pack");
        }

        // 7. Tamper rejection: corrupt WildLadderState & invalid Wild PoolVersion.
        string corruptLadder = Path.Combine(Path.GetDirectoryName(path), "corrupt-wild-ladder.xml");
        File.Copy(path, corruptLadder);
        var badLadder = XDocument.Load(corruptLadder);
        badLadder.Descendants("WildLadderState").Single().Element("StarIndex").Value = "99";
        badLadder.Save(corruptLadder);
        bool rejectedLadder = false;
        try { using var ignored = new LocalProfile(corruptLadder, options); }
        catch (InvalidOperationException) { rejectedLadder = true; }
        Check(rejectedLadder, "corrupt WildLadderState is rejected on load");

        string corruptPool = Path.Combine(Path.GetDirectoryName(path), "corrupt-wild-pool.xml");
        File.Copy(path, corruptPool);
        var badPool = XDocument.Load(corruptPool);
        badPool.Descendants("LastPack").Single().Element("PoolVersion").Value = "99";
        badPool.Save(corruptPool);
        bool rejectedPool = false;
        try { using var ignored = new LocalProfile(corruptPool, options); }
        catch (InvalidOperationException) { rejectedPool = true; }
        Check(rejectedPool, "unknown Wild PoolVersion in LastPack is rejected on load");

        // 8. Review regression proofs: Wild milestone display names, stored Wild deck resilience, sideboard copy limit.
        Check(LocalLadderMilestones.DisplayName("wild-legend") == "Wild Legend"
            && LocalLadderMilestones.DisplayName("wild-45") == "Wild Silver 5",
            "Wild milestone DisplayName formats floors and Legend");
        var storedOutOfPool = LocalDecks.WildDraft("Rotated Wild", "HERO_08", new[] { "GVG_054" }, null, complete: false, stored: true);
        Check(storedOutOfPool.IsWild && storedOutOfPool.CardIds.SequenceEqual(new[] { "GVG_054" }),
            "stored Wild deck tolerates future rotated/unadmitted card on profile load");
        bool strictRejected = false;
        try { LocalDecks.WildDraft("Rotated Wild", "HERO_08", new[] { "GVG_054" }, null, complete: false, stored: false); }
        catch (InvalidOperationException) { strictRejected = true; }
        Check(strictRejected, "strict WildDraft still rejects unadmitted card on save/play");
        var beast = Cards.All.First(c => c.Collectible && LocalDecks.IsLegalWildCard(c.Id)
            && c.Rarity != Rarity.LEGENDARY
            && SabberStoneCore.Actions.DeckbuildingRules.Eligible(SabberStoneCore.Actions.DeckbuildingRules.Underbelly, c, FormatType.FT_WILD));
        var sideboardWild = LocalDecks.WildDraft("Underbelly Wild", "HERO_05",
            new[] { "JAIL_831", "CFM_315", "CFM_315" },
            new[] { new LocalSideboard { Source = "JAIL_831", Cards = new() { beast.Id, beast.Id } } }, complete: false);
        Check(sideboardWild.IsWild && sideboardWild.Sideboards["JAIL_831"].SequenceEqual(new[] { beast.Id, beast.Id }),
            "WildDraft accepts Underbelly Wild sideboard cleanly");

        Console.WriteLine("PASS Wild profile: packs (PoolVersion), crafting, decks, Convert, deck codes, Ranked/Casual ladder isolation, V19/V20/V21/V22 upgrades to the current schema, tamper rejection");
    }

    private static void VerifyWildSweepExitCode(string directory)
    {
        string candidates = Path.Combine(directory, "candidates.txt");
        string report = Path.Combine(directory, "sweep");
        const string unknownId = "WILD_SWEEP_TEST_MISSING_CARD";
        foreach (bool hasFailure in new[] { false, true })
        {
            File.WriteAllText(candidates, hasFailure ? unknownId : string.Empty);
            var start = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
                start.ArgumentList.Add(typeof(Program).Assembly.Location);
            foreach (string arg in new[] { "--wild-candidate-sweep", candidates, report }) start.ArgumentList.Add(arg);
            using var child = Process.Start(start);
            var output = child.StandardOutput.ReadToEndAsync();
            if (!child.WaitForExit(30000))
            {
                child.Kill();
                throw new TimeoutException("Wild candidate sweep did not exit");
            }
            Check(child.ExitCode == (hasFailure ? 1 : 0), "Wild candidate sweep exit code:\n" + output.GetAwaiter().GetResult());
            var failures = File.ReadAllLines(report + ".fail.txt");
            Check(hasFailure ? failures.Length == 1 && failures[0].StartsWith(unknownId + "\t", StringComparison.Ordinal)
                : failures.Length == 0, "Wild candidate sweep writes the failure report before exiting");
        }
        Console.WriteLine("PASS Wild candidate sweep exit codes and failure report");
    }
}
