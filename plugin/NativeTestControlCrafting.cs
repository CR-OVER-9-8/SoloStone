#if !SOLOSTONE_RELEASE
using System;

// Test control for the craft-token live check (#74). craft-token-grant adds tokens to the disposable save the way a
// ranked milestone does; collection-jump flips the native Collection to one card's page. Neither clicks anything: the
// card view opens with a right-click press on collection.card.<id>, and Create/close are crafting.create/crafting.close.
internal sealed partial class NativeTestControl
{
    private void HandleCraftingTest(ControlEnvelope envelope)
    {
        AssertMainThread();
        var request = envelope.Request;
        var operation = ledger.Accept(request, out bool added);
        if (!added) { OperationReply(envelope.Connection, request, operation); return; }
        if (fault != null) Reject(operation, "Mutations frozen: " + fault);
        else if (ControlBusy().Count != 0) Reject(operation, "Another mutation unresolved");
        else if ((DateTime.UtcNow - request.ReceivedUtc).TotalSeconds > 10) Reject(operation, "Expired before execution");
        else if (!Enabled(out string enabledToken) || token != enabledToken)
        { Reject(operation, "Control flag changed"); Stop("Control flag changed"); }
        else
        {
            try
            {
                var profile = LocalLadder.Profile ?? throw new InvalidOperationException("Local profile unavailable.");
                if (LocalLadder.Screen == "Playing" || profile.HasPendingMatch) throw new InvalidOperationException("Finish the match first.");
                if (NativeCrafting.PresentationBusy || CraftingManager.GetIsInCraftingMode())
                    throw new InvalidOperationException("Close the crafting view first.");
                if (request.Command == "shop-quantity-type")
                {
                    string text = request.Text("text");
                    operation.Detail["text"] = text;
                    operation.Detail["quantity"] = NativeShop.TypeQuantityForTest(text);
                    operation.Detail["inputKind"] = "native-text-input-complete";
                    uiSampleFrame = -1;
                }
                else if (request.Command == "gold-grant")
                {
                    // The shop quotes from the ledger; a page already open keeps its stepper cap until reopened.
                    if (NativeShop.PresentationBusy) throw new InvalidOperationException("Finish the shop purchase first.");
                    int amount = request.Integer("amount");
                    int before = profile.StoredGoldBalance;
                    profile.GrantGoldForTest(amount);
                    operation.Detail["granted"] = amount;
                    operation.Detail["goldBefore"] = before;
                    operation.Detail["gold"] = profile.StoredGoldBalance;
                    operation.Detail["inputKind"] = "local-ledger";
                }
                else if (request.Command == "craft-token-grant")
                {
                    var rarity = (LocalTokenRarity)Enum.Parse(typeof(LocalTokenRarity), request.Text("rarity"));
                    int count = request.Integer("count");
                    profile.GrantCardTokensForTest(rarity, count);
                    operation.Detail["rarity"] = rarity.ToString();
                    operation.Detail["granted"] = count;
                    operation.Detail["tokens"] = profile.CardTokenCount(rarity);
                    operation.Detail["inputKind"] = "local-ledger";
                }
                else
                {
                    string cardId = request.Text("cardId");
                    var display = SceneMgr.Get()?.GetMode() == SceneMgr.Mode.COLLECTIONMANAGER
                        ? CollectionManager.Get()?.GetCollectibleDisplay() as CollectionManagerDisplay : null;
                    var pages = display?.GetPageManager() as CollectionPageManager;
                    if (pages == null || display.GetViewMode() != CollectionUtils.ViewMode.CARDS)
                        throw new InvalidOperationException("Open the Collection's card pages first.");
                    // Native resets the filters when they hide the card (the crafting tray lists missing cards).
                    bool found = pages.JumpToPageWithCard(cardId, TAG_PREMIUM.NORMAL, null, null);
                    operation.Detail["cardId"] = cardId;
                    operation.Detail["found"] = found;
                    operation.Detail["craftingTray"] = display.InCraftingMode();
                    operation.Detail["inputKind"] = "semantic-page-flip";
                    if (!found) throw new InvalidOperationException("Card not on any Collection page (press collection.craftingmode to list missing cards).");
                    uiSampleFrame = -1;
                }
                // Settled means the change was made; wait-ui observes the page flip.
                operation.Phase = "settled";
            }
            catch (Exception error) { Reject(operation, error.GetBaseException().Message); }
        }
        OperationReply(envelope.Connection, request, operation);
    }

    // #608 cash in rank (lab builds): the same atomic LocalProfile.CashInRank transaction the chest button runs, on the
    // active format. Settles at once; no client UI is driven.
    private void HandleCashInRank(ControlEnvelope envelope)
    {
        AssertMainThread();
        var request = envelope.Request;
        var operation = ledger.Accept(request, out bool added);
        if (!added) { OperationReply(envelope.Connection, request, operation); return; }
        if (fault != null) Reject(operation, "Mutations frozen: " + fault);
        else if (ControlBusy().Count != 0) Reject(operation, "Another mutation unresolved");
        else if ((DateTime.UtcNow - request.ReceivedUtc).TotalSeconds > 10) Reject(operation, "Expired before execution");
        else if (!Enabled(out string enabledToken) || token != enabledToken)
        { Reject(operation, "Control flag changed"); Stop("Control flag changed"); }
        else
        {
            try
            {
                var profile = LocalLadder.Profile ?? throw new InvalidOperationException("Local profile unavailable.");
                if (LocalLadder.Screen == "Playing" || profile.HasPendingMatch) throw new InvalidOperationException("Finish the match first.");
                string format = request.Has("format") ? request.Text("format")
                    : profile.IsClassicPreferred ? LocalProfile.ClassicFormat
                    : profile.IsWildPreferred ? LocalProfile.WildFormat : LocalProfile.StandardFormat;
                int beforeGold = profile.StoredGoldBalance, beforePacks = profile.UnopenedPacks;
                long beforeDust = profile.DustBalance;
                var receipt = profile.CashInRank(format, NativeCashInRank.EarnedBack(profile, format));
                operation.Detail["format"] = receipt.Format;
                operation.Detail["season"] = receipt.Season;
                operation.Detail["rank"] = receipt.RankLabel;
                operation.Detail["stars"] = receipt.Stars;
                operation.Detail["goldBefore"] = beforeGold;
                operation.Detail["gold"] = profile.StoredGoldBalance;
                operation.Detail["dustBefore"] = beforeDust;
                operation.Detail["dust"] = profile.DustBalance;
                operation.Detail["packsBefore"] = beforePacks;
                operation.Detail["packs"] = profile.UnopenedPacks;
                operation.Detail["packType"] = receipt.PackType;
                operation.Detail["inputKind"] = "local-ledger";
                operation.Phase = "settled";
                try { NativeUIProbe.RefreshSeasonCashIn(receipt); }
                catch (Exception error) { operation.Detail["projectionError"] = error.GetBaseException().Message; }
            }
            catch (Exception error) { Reject(operation, error.GetBaseException().Message); }
        }
        OperationReply(envelope.Connection, request, operation);
    }
}
#endif
