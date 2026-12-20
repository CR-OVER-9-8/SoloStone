using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Reflection.Emit;
using System.Reflection.Metadata.Ecma335;
using System.Text.RegularExpressions;

// Inspect metadata and rewrite client IL without starting Unity or invoking the client.
string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
if (!Directory.Exists(Path.Combine(root, "references/game"))) root = Directory.GetCurrentDirectory();
var argumentsList = args.ToList();
bool runtimeGuardOnly = argumentsList.Remove("--runtime-guard-only");
string gameReferences = Path.Combine(root, "references/game");
int referencesArg = argumentsList.IndexOf("--game-references");
if (referencesArg >= 0)
{
    if (referencesArg + 1 == argumentsList.Count) throw new ArgumentException("--game-references needs a directory");
    gameReferences = Path.GetFullPath(argumentsList[referencesArg + 1]);
    argumentsList.RemoveRange(referencesArg, 2);
}
foreach (string arg in argumentsList)
    if (arg.StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException("unknown argument: " + arg);
string candidatePlugin = argumentsList.SingleOrDefault();
#if DEBUG
const string configuration = "Debug";
#else
const string configuration = "Release";
#endif
string artifactPlugin = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../OfflineProbe", configuration.ToLowerInvariant(), "HSNativeUIProbe.dll"));
string pluginPath = candidatePlugin ?? (File.Exists(artifactPlugin) ? artifactPlugin : Path.Combine(root, "plugin/bin", configuration, "net48/HSNativeUIProbe.dll"));
using var plugin = new PEReader(File.OpenRead(pluginPath));
var pluginMetadata = plugin.GetMetadataReader();
UnityRuntimeGuard.Check(root, gameReferences, pluginMetadata);
if (runtimeGuardOnly) return;
using var game = new PEReader(File.OpenRead(Path.Combine(gameReferences, "Assembly-CSharp.dll")));
using var engine = new PEReader(File.OpenRead(Path.Combine(Path.GetDirectoryName(pluginPath), "SabberStoneCore.dll")));
var gameMetadata = game.GetMetadataReader();
var engineMetadata = engine.GetMetadataReader();
var signatures = new TypeNames();
var versionConstant = gameMetadata.GetConstant(Field(gameMetadata, "Network", "CosmeticVersion").GetDefaultValue());
var versionBlob = gameMetadata.GetBlobReader(versionConstant.Value);
string clientLine = versionBlob.ReadUTF16(versionBlob.Length);
bool hasVariant = clientLine switch { "37.0" => false, "37.2" => true, _ => throw new Exception("Unpinned client line " + clientLine) };
string[] Variant(int position, params string[] old) => hasVariant
    ? old.Take(position).Concat(new[] { "Int32" }).Concat(old.Skip(position)).ToArray()
    : old;
var pairSignatures = new TypeNames(qualified: true);
string manifestPath = Path.Combine(root, "plugin/client-bindings.txt");
var manifest = pluginMetadata.ManifestResources.Select(pluginMetadata.GetManifestResource)
    .Single(resource => pluginMetadata.GetString(resource.Name) == "client-bindings.txt");
var embedded = plugin.GetSectionData(plugin.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress)
    .GetReader((int)manifest.Offset, plugin.PEHeaders.CorHeader.ResourcesDirectory.Size - (int)manifest.Offset);
if (!embedded.ReadBytes(embedded.ReadInt32()).SequenceEqual(File.ReadAllBytes(manifestPath)))
    throw new Exception("Embedded client-bindings.txt differs from the disk manifest");
var nativeAlternatives = File.ReadLines(manifestPath)
    .Where(row => row.Contains(" | ", StringComparison.Ordinal)).ToArray();
if (nativeAlternatives.Length == 0) throw new Exception("The binding manifest has no dual-client contracts");
foreach (string pair in nativeAlternatives)
{
    var columns = pair.Split(" | ")[hasVariant ? 1 : 0].Split('\t');
    bool resolved = gameMetadata.TypeDefinitions
        .Where(handle => pairSignatures.GetTypeFromDefinition(gameMetadata, handle, 0) == columns[2])
        .SelectMany(handle => gameMetadata.GetTypeDefinition(handle).GetMethods())
        .Select(gameMetadata.GetMethodDefinition)
        .Where(method => gameMetadata.GetString(method.Name) == columns[3] && method.RelativeVirtualAddress != 0)
        .Select(method => method.DecodeSignature(pairSignatures, (object)null))
        .Any(signature => signature.ReturnType + "(" + string.Join(",", signature.ParameterTypes) + ")" == columns[4]);
    if (!resolved) throw new Exception("Client " + clientLine + " cannot resolve " + string.Join(" ", columns));
}
Console.WriteLine("PASS " + clientLine + " exact alternatives (" + nativeAlternatives.Length + ")");

var pageLocks = MethodSignature(gameMetadata, "CollectionPageDisplay", "UpdateCurrentPageCardLocks",
    new[] { "Boolean" }, "Void", signatures);
var showSimpleLock = MethodSignature(gameMetadata, "CollectionCardVisual", "ShowLock",
    new[] { "LockType" }, "Void", signatures);
var loadAllOptions = MethodSignature(gameMetadata, "LocalOptions", "LoadAllLines",
    new[] { "String[]", "Boolean&" }, "Boolean", signatures);
if (!Calls(game, gameMetadata, pageLocks).Contains(("CollectionCardVisual", "ShowLock"))
    || !Calls(game, gameMetadata, showSimpleLock).Contains(("CollectionCardVisual", "ShowLock"))
    || !Calls(game, gameMetadata, loadAllOptions).Contains(("LocalOptions", "LoadLine"))
    || !Calls(game, gameMetadata, Method(gameMetadata, "CollectionDeckTray", "SaveCurrentDeck")).Contains(("CollectionDeckTray", "SaveDeck"))
    || !Calls(game, gameMetadata, Method(gameMetadata, "CollectionDeckTray", "SaveDeck")).Contains(("CollectionDeck", "SendChanges"))
    || !Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "SaveLocalDraft")).Contains(("NativeUIProbe", "IsNameOnlyDraftSave")))
    throw new Exception("Collection lock, local options, or Done save call path changed.");

MethodSignature(gameMetadata, "Hearthstone.UI.PopupRoot", "ApplyPopupRendering", new[] { "UnityEngine.Transform",
    "System.Collections.Generic.HashSet`1<Hearthstone.UI.Core.IPopupRendering>", "System.Boolean", "System.Int32", "System.Boolean" },
    "System.Void", pairSignatures);

if (!Field(gameMetadata, "GameState", "m_queuedChoices").DecodeSignature(signatures, (object)null).StartsWith("Queue"))
    throw new Exception("Choice diagnostics queue contract changed");
MethodSignature(gameMetadata, "MulliganManager", "IsCoinCard", new[] { "Card" }, "Boolean", signatures);
foreach (var contract in new[] {
    ("EmoteHandler", "DetermineAvailableEmotes", Array.Empty<string>(), "Void"),
    ("EmoteHandler", "ShowEmotes", Array.Empty<string>(), "Void"),
    ("EmoteOption", "UpdateEmoteType", Array.Empty<string>(), "Void"),
    ("Card", "GetEmoteEntry", new[] { "EmoteType", "Boolean" }, "EmoteEntry"),
    ("Card", "TransitionToZone", new[] { "Zone", "ZoneChange" }, "Void"),
    ("Card", "OverrideCustomDeathSpell", new[] { "Spell" }, "Void"),
    ("OverrideCustomDeathSpell", "OnAction", new[] { "SpellStateType" }, "Void"),
    ("ZoneChange", "GetSourceZone", Array.Empty<string>(), "Zone"),
    ("GameEntity", "NotifyOfKeywordHelpPanelDisplay", new[] { "Entity" }, "String[]"),
    ("Card", "ReleaseCardSpell", new[] { "ISpell&" }, "Void"),
    ("Card", "SuppressKeywordDeaths", new[] { "Boolean" }, "Void"),
    ("Card", "SetKeywordDeathDelaySec", new[] { "Single" }, "Void"),
    ("Entity", "OnRealTimeFullEntity", new[] { "HistFullEntity" }, "Void"),
    ("Entity", "SetRealTimeIsDormant", new[] { "Int32" }, "Void")
}) MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
if (Field(gameMetadata, "EmoteHandler", "m_SorryEmoteOverride").DecodeSignature(signatures, (object)null) != "EmoteOption"
    || Field(gameMetadata, "Card", "m_customDeathSpellOverride").DecodeSignature(signatures, (object)null) != "ISpell")
    throw new Exception("Sorry slot or recycled minion death override field changed");
foreach (var (type, field, expected) in new[] {
    ("Card", "m_suppressKeywordDeaths", "Boolean"), ("Card", "m_keywordDeathDelaySec", "Single"),
    ("OverrideCustomDeathSpell", "m_SuppressKeywordDeaths", "Boolean"),
    ("OverrideCustomDeathSpell", "m_KeywordDeathDelay", "Single"), ("Spell", "m_taskList", "PowerTaskList")
})
    if (Field(gameMetadata, type, field).DecodeSignature(signatures, (object)null) != expected)
        throw new Exception("Typhoon custom death settings contract changed: " + type + "." + field);
if (Calls(game, gameMetadata, Method(gameMetadata, "OverrideCustomDeathSpell", "OnAction"))
        .Count(call => call == ("Card", "OverrideCustomDeathSpell")) != 1
    || !IlCalls.Calls(plugin.GetMethodBody(Method(pluginMetadata, "ClientBridge", "InstallTrackedDeathOverride").RelativeVirtualAddress)
        .GetILBytes(), pluginMetadata).Contains("Card.OverrideCustomDeathSpell"))
    throw new Exception("Typhoon tracking must wrap the pinned client's actual death override install");
if (!Calls(game, gameMetadata, MethodSignature(gameMetadata, "TooltipPanelManager", "UpdateKeywordHelp",
        new[] { "Entity", "Actor", "TooltipBoneSource", "Nullable`1<Single>", "Nullable`1<Vector3>" }, "Void", signatures))
        .Contains(("GameEntity", "NotifyOfKeywordHelpPanelDisplay")))
    throw new Exception("Follow must reach the native hover tooltip");
Console.WriteLine("PASS Typhoon override install, Follow hover tooltip and Dormant FULL hook contracts");
foreach (var contract in new[] {
    ("CollectionCardVisual", "OnDrag", Array.Empty<string>(), "Void"),
    ("DeckTrayCosmeticCoinContent", "WidgetEventListener", new[] { "String" }, "Void"),
    ("CollectionInputMgr", "DropCard", new[] { "Boolean" }, "Void"),
    ("CollectionInputMgr", "CanGrabItem", new[] { "Actor" }, "Boolean"),
    ("InputMgr", "set_MouseIsOverDeck", new[] { "Boolean" }, "Void")
}) MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
foreach (var contract in new[] { ("m_currentDeck", "CollectionDeck"), ("m_cosmeticCoinActor", "Actor"), ("m_animData", "AnimatedCosmeticCoin") })
    if (Field(gameMetadata, "DeckTrayCosmeticCoinContent", contract.Item1).DecodeSignature(signatures, (object)null) != contract.Item2)
        throw new Exception("Coin drag field contract changed: " + contract.Item1);
foreach (var contract in new[] {
    ("InputManager", "Update", Array.Empty<string>(), "Void"),
    ("InputManager", "get_LeftMouseButtonDown", Array.Empty<string>(), "Boolean"),
    ("InputManager", "SetDragging", new[] { "Boolean" }, "Void"),
    ("InputCollection", "GetMousePosition", Array.Empty<string>(), "Vector3"),
    ("InputCollection", "GetMouseButtonDown", new[] { "Int32" }, "Boolean"),
    ("InputCollection", "GetMouseButtonUp", new[] { "Int32" }, "Boolean"),
    ("InputCollection", "GetMouseButton", new[] { "Int32" }, "Boolean"),
    ("Spell", "ChangeStateImpl", new[] { "SpellStateType" }, "Void")
}) MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
foreach (string field in new[] { "m_leftMouseButtonIsDown", "m_touchDraggingCard", "m_targettingHeroPower" })
    if (Field(gameMetadata, "InputManager", field).DecodeSignature(signatures, (object)null) != "Boolean")
        throw new Exception("Drag cleanup field contract changed: " + field);
if (Field(gameMetadata, "InputManager", "m_lastObjectMousedDown").DecodeSignature(signatures, (object)null) != "GameObject")
    throw new Exception("Drag cleanup pressed-object contract changed");
Console.WriteLine("PASS gameplay drag native Update/pointer/cleanup and spell ChangeStateImpl contracts");
// Deck-code import (#140): the members the plugin reads to plan a pasted code and to show its result.
foreach (var contract in new[] {
    ("ShareableDeck", "get_HeroCardDbId", Array.Empty<string>(), "Int32"),
    ("ShareableDeck", "get_DeckName", Array.Empty<string>(), "String"),
    ("ShareableDeck", "get_FormatType", Array.Empty<string>(), "FormatType"),
    ("GameUtils", "TranslateDbIdToCardId", new[] { "Int32", "Boolean" }, "String"),
    ("CollectionManagerDisplay", "CanPasteShareableDeck", new[] { "ShareableDeck", "String&" }, "Boolean"),
    ("CollectionManagerDisplay", "OnDeckCreatedFromClipboard", new[] { "Int64", "String" }, "Void"),
    ("CollectionManagerDisplay", "CreateDeckFromClipboard", new[] { "ShareableDeck" }, "Void"),
    ("CollectionInputMgr", "PasteDeckInEditModeFromShareableDeck", new[] { "ShareableDeck" }, "Void"),
    ("UIStatus", "AddInfo", new[] { "String" }, "Void"),
    // Sharing a deck (#220): the client's own Copy, observed, and the pasted-text reader every paste goes through.
    ("DeckOptionsMenu", "OnCopyButtonReleased", new[] { "UIEvent" }, "Void"),
    ("ShareableDeck", "ParseDataFromDeckString", new[] { "String", "String&" }, "String"),
    ("CollectionManager", "GetEditedDeck", Array.Empty<string>(), "CollectionDeck")
}) MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
Method(gameMetadata, "ShareableDeck", "get_DeckContents");
if ((Method(gameMetadata, "ShareableDeck", "ParseDataFromDeckString").Attributes & MethodAttributes.Static) == 0)
    throw new Exception("ShareableDeck.ParseDataFromDeckString is no longer static (FindPastedDeckCode takes no instance)");
var copyObserver = Method(pluginMetadata, "NativeUIProbe", "ObserveDeckCopy");
var copyObserverSignature = copyObserver.DecodeSignature(signatures, (object)null);
var copyObserverParameters = Parameters(pluginMetadata, copyObserver);
if (copyObserverSignature.ReturnType != "Void" || copyObserverParameters.Length != 1
    || pluginMetadata.GetString(copyObserverParameters[0].Name) != "__exception" || copyObserverSignature.ParameterTypes[0] != "Exception")
    throw new Exception("ObserveDeckCopy: invalid Harmony finalizer signature (void, Exception __exception: observes and rethrows)");
// DeckCodeText accepts formats 1..4 (FT_WILD..FT_TWIST), as the client's reader checks them against PegasusShared.FormatType.
using (var pegasusFile = new PEReader(File.OpenRead(Path.Combine(gameReferences, "blizzard.bgsclient.dll"))))
{
    var pegasus = pegasusFile.GetMetadataReader();
    var formats = pegasus.TypeDefinitions.Select(pegasus.GetTypeDefinition)
        .Single(t => pegasus.GetString(t.Name) == "FormatType" && pegasus.GetString(t.Namespace) == "PegasusShared")
        .GetFields().Select(pegasus.GetFieldDefinition).Where(f => !f.GetDefaultValue().IsNil)
        .Select(f => pegasus.GetBlobReader(pegasus.GetConstant(f.GetDefaultValue()).Value).ReadInt32()).ToArray();
    if (formats.Min() != 0 || formats.Max() != 4 || formats.Length != 5)
        throw new Exception("PegasusShared.FormatType changed (" + string.Join(",", formats) + "): update DeckCodeText.MaximumFormat");
}
Console.WriteLine("PASS deck-code import and share client members");
MethodSignature(gameMetadata, "Actor", "GetPremium", Array.Empty<string>(), "TAG_PREMIUM", signatures);
Console.WriteLine("PASS Actor.GetPremium(): TAG_PREMIUM pack reveal contract");
MethodSignature(gameMetadata, "GameMgr", "ShowTransitionPopup", new[] { "String", "Int32" }, "Void", signatures);
MethodSignature(gameMetadata, "GameMgr", "LoadTransitionPopup", new[] { "String" }, "Void", signatures);
// Native Arena transport and boot: method signatures belong to the pinned client, not the offline stand-ins.
foreach (var contract in new[] {
    ("CollectionManager", "GetHeroPremium", new[] { "TAG_CLASS" }, "TAG_PREMIUM"),
    ("Network", "SendArenaSessionRequest", Array.Empty<string>(), "Void"),
    ("Network", "RequestDraftChoicesAndContents", new[] { "Boolean" }, "Void"),
    ("Network", "DraftBegin", new[] { "Boolean" }, "Void"),
    ("Network", "RedraftBegin", new[] { "Boolean" }, "Void"),
    ("Network", "MakeDraftChoice", new[] { "Int64", "Int32", "Int32", "Int32", "Boolean", "Boolean", "List`1<Int32>" }, "Void"),
    ("Network", "DraftRetire", new[] { "Int64", "Int32", "Int32", "Boolean" }, "Void"),
    ("Network", "AckDraftRewards", new[] { "Int64", "Int32", "Boolean" }, "Void"),
    ("Network", "DraftRequestDisablePremiums", Array.Empty<string>(), "Void"),
    ("Network", "RequestArenaRatingInfo", Array.Empty<string>(), "Void"),
    ("Network", "SaveArenaDeck", new[] { "Int64", "List`1<CardUserData>", "Int64", "Int32", "RuneType[]", "Boolean" }, "Void"),
    ("Network", "GetArenaSessionResponse", Array.Empty<string>(), "ArenaSessionResponse"),
    ("Network", "GetDraftChoicesAndContents", Array.Empty<string>(), "DraftChoicesAndContents"),
    ("Network", "GetBeginDraft", Array.Empty<string>(), "BeginDraft"),
    ("Network", "GetDraftChosen", Array.Empty<string>(), "DraftChosen"),
    ("Network", "GetRetiredDraft", Array.Empty<string>(), "DraftRetired"),
    ("Network", "GetRewardsAckDraftID", Array.Empty<string>(), "Int64"),
    ("Network", "GetDraftRemovePremiumsResponse", Array.Empty<string>(), "DraftChoicesAndContents"),
    ("Network", "GetArenaRatingInfoResponse", Array.Empty<string>(), "ArenaRatingInfoResponse"),
    ("Network", "GetSaveArenaDeckResponse", Array.Empty<string>(), "SaveArenaDeckResponse"),
    ("Network", "GetDraftError", Array.Empty<string>(), "DraftError"),
    ("Network", "FakeHandleType", new[] { "Int32" }, "Boolean"),
    ("DraftManager", "OnLoggedIn", Array.Empty<string>(), "Void"),
    ("DraftManager", "RegisterDisplayHandlers", Array.Empty<string>(), "Void"),
    ("DraftManager", "OnArenaSessionResponsePacket", new[] { "ArenaSessionResponse" }, "Void"),
    ("DraftManager", "FindGame", Array.Empty<string>(), "Void"),
    ("DraftManager", "GetDraftDeck", Array.Empty<string>(), "CollectionDeck"),
    ("DraftManager", "GetDraftPremium", new[] { "String", "Int32", "Int32" }, "TAG_PREMIUM"),
    ("DraftManager", "AddCardAndPackageCardsToDeck", new[] { "CollectionDeck", "CardChoice" }, "Void"),
    ("ArenaLandingPageManager", "SpendTicket", Array.Empty<string>(), "Void"),
    ("ArenaLandingPageManager", "StartMatchmaking", Array.Empty<string>(), "Void"),
    ("ArenaLandingPageManager", "ShowArenaDisclaimer", Array.Empty<string>(), "Void"),
    ("ArenaLandingPageManager", "CheckForFTUXPopup", Array.Empty<string>(), "IEnumerator"),
    ("ArenaLandingPageManager", "UpdateArenaRatingValues", new[] { "Int32", "Int32" }, "Void"),
    ("DraftDisplay", "OnEditDeckButtonReleased", Array.Empty<string>(), "Void"),
    ("GameMgr", "GetPostGameSceneMode", Array.Empty<string>(), "Mode"),
    ("BnetPresenceMgr", "SetGameFieldBlob", new[] { "UInt32", "IProtoBuf" }, "Boolean"),
    ("PresenceMgr", "SetStatus", new[] { "Enum[]" }, "Boolean"),
    ("PresenceMgr", "SetPrevStatus", Array.Empty<string>(), "Boolean")
}) MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
if (Field(gameMetadata, "DraftManager", "m_currentSlot").DecodeSignature(signatures, (object)null) != "Int32"
    || Field(gameMetadata, "DraftManager", "m_currentUndergroundSlot").DecodeSignature(signatures, (object)null) != "Int32"
    || Field(gameMetadata, "CardChoice", "PackageCardDefs").DecodeSignature(signatures, (object)null) != "List`1<CardDefinition>")
    throw new Exception("Arena package transport or draft slot field changed");
{
    // CountPackageAsOnePick adjusts m_currentSlot in the add-card prefix, before OnChosen advances it by 1 + package size.
    EntityHandle addPackage = MethodHandleSignature(gameMetadata, "DraftManager", "AddCardAndPackageCardsToDeck",
        new[] { "CollectionDeck", "CardChoice" }, "Void", signatures);
    EntityHandle setSlot = MethodHandleSignature(gameMetadata, "DraftManager", "SetSlot", new[] { "Int32" }, "Void", signatures);
    EntityHandle currentSlot = FieldHandle(gameMetadata, "DraftManager", "m_currentSlot");
    EntityHandle packageCards = FieldHandle(gameMetadata, "CardChoice", "PackageCardDefs");
    var chosen = Instructions(game, Method(gameMetadata, "DraftManager", "OnChosen")).ToList();
    int add = chosen.FindIndex(instruction => instruction == (OpCodes.Call, addPackage));
    int read = chosen.FindIndex(instruction => instruction == (OpCodes.Ldfld, currentSlot)
        || instruction == (OpCodes.Ldflda, currentSlot));
    int package = chosen.FindIndex(instruction => instruction == (OpCodes.Ldfld, packageCards));
    int store = chosen.FindIndex(instruction => instruction == (OpCodes.Call, setSlot));
    if (add < 0 || read <= add || package <= read || store <= package + 3
        || chosen[package + 1].Op != OpCodes.Callvirt || chosen[package + 1].Target.Kind != HandleKind.MemberReference
        || gameMetadata.GetString(gameMetadata.GetMemberReference((MemberReferenceHandle)chosen[package + 1].Target).Name) != "get_Count"
        || chosen[package + 2].Op != OpCodes.Add || chosen[package + 3].Op != OpCodes.Add
        || !Instructions(game, gameMetadata.GetMethodDefinition((MethodDefinitionHandle)setSlot)).Contains((OpCodes.Stfld, currentSlot)))
        throw new Exception("Arena DraftManager.OnChosen must call AddCardAndPackageCardsToDeck before reading m_currentSlot and advancing it by 1 + PackageCardDefs.Count");
}
Console.WriteLine("PASS Arena native message, boot and return contracts");
if (new[] { "m_modeToggleButtonPC", "m_modeToggleButtonPhone", "m_modeToggleButtonWidget" }
    .Any(field => Field(gameMetadata, "ArenaLandingPageManager", field).DecodeSignature(signatures, (object)null) != "WidgetInstance"))
    throw new Exception("Arena desktop/phone toggle widget contract changed");
var landingAwake = Instructions(game, Method(gameMetadata, "ArenaLandingPageManager", "Awake")).ToArray();
if (!landingAwake.Contains((OpCodes.Ldfld, FieldHandle(gameMetadata, "ArenaLandingPageManager", "m_modeToggleButtonPhone")))
    || !landingAwake.Contains((OpCodes.Ldfld, FieldHandle(gameMetadata, "ArenaLandingPageManager", "m_modeToggleButtonPC")))
    || !landingAwake.Contains((OpCodes.Stfld, FieldHandle(gameMetadata, "ArenaLandingPageManager", "m_modeToggleButtonWidget"))))
    throw new Exception("Arena Awake no longer selects the desktop or phone toggle");
foreach (var (owner, caller, target, called) in new[] {
    ("Hearthstone.UI.Clickable", "OnClick", "Clickable", "SetVisualState"),
    ("Hearthstone.UI.Clickable", "OnRelease", "Clickable", "SetVisualState"),
    ("DraftDisplay", "HandleArenaDraftScreenEvent", "DraftDisplay", "OnMovedToLanding"),
    ("DraftDisplay", "OnNavigateBack", "DraftDisplay", "DoHeroCancelAnimation"),
    ("DraftDisplay", "OnNavigateBack", "DraftDisplay", "ExitDraftScene"),
    ("DraftDisplay", "OnEditDeckButtonReleased", "DialogManager", "ShowPopup"),
    ("DraftPhoneDeckTray", "OnCardTileRelease", "DraftManager", "PromptToDisablePremium"),
    ("DraftDisplay", "OnCardTileRelease", "DraftDisplay", "RemoveCardFromArenaDeck"),
    ("DraftManager", "PromptToDisablePremium", "DialogManager", "ShowPopup"),
    ("ArenaLandingPageManager", "HandleArenaLandingPageEvent", "ArenaLandingPageManager", "BackButtonPress"),
    ("ArenaLandingPageManager", "OnNavigateBack", "ArenaLandingPageManager", "ExitDraftScene"),
    ("DraftScene", "Unload", "DraftDisplay", "Unload")
})
    if (!Calls(game, gameMetadata, Method(gameMetadata, owner, caller)).Contains((target, called)))
        throw new Exception("Arena UI call path changed: " + owner + "." + caller + " -> " + target + "." + called);
Console.WriteLine("PASS Arena Switch Modes and Back call paths");
// The DRAFT boot watch (plugin/arena/NativeArenaLoad.cs) reads every wait of the scene-loaded coroutines by field name.
foreach (var (typeName, fieldName, fieldType) in new[] {
    ("DraftDisplay", "m_confirmButton", "NormalButton"), ("DraftDisplay", "m_heroPower", "Actor"),
    ("DraftDisplay", "m_currentMode", "DraftMode"), ("DraftDisplay", "m_netCacheReady", "Boolean"),
    ("DraftDisplay", "m_arenaLandingPageManagerWidget", "Widget"), ("DraftScene", "m_arenaLandingPageWidget", "WidgetTemplate"),
    ("ArenaLandingPageManager", "m_isNormalWidgetLoaded", "Boolean"), ("ArenaLandingPageManager", "m_isUndergroundWidgetLoaded", "Boolean"),
    ("ArenaLandingPageManager", "m_isWidgetDoneInitialStateChanging", "Boolean"),
    ("ArenaLandingPageManager", "m_FTUECoroutine", "Coroutine"), ("ArenaLandingPageManager", "m_tavernTicketDisplay", "TavernTicketDisplay"),
    ("ArenaLandingPage", "m_playButtonNoActiveRun", "GameObject"), ("ArenaLandingPage", "m_playButtonActiveRun", "GameObject"),
    ("ArenaLandingPage", "m_getMoreTicketsButtonWidget", "WidgetInstance"), ("TavernTicketDisplay", "m_widget", "Widget"), ("SceneMgr", "m_scene", "PegasusScene") })
    if (Field(gameMetadata, typeName, fieldName).DecodeSignature(signatures, (object)null) != fieldType)
        throw new Exception("Arena boot watch field changed: " + typeName + "." + fieldName);
Console.WriteLine("PASS Arena boot watch reads the pinned client's scene-loaded waits");
var arenaBootstrap = Method(pluginMetadata, "NativeUIProbe", "Bootstrap");
var arenaBootstrapCalls = IlCalls.Calls(plugin.GetMethodBody(arenaBootstrap.RelativeVirtualAddress).GetILBytes(), pluginMetadata);
if (!arenaBootstrapCalls.Contains("NetCacheFeatures.set_ArenaRemovePremiumEnabled")
    || !arenaBootstrapCalls.Contains("NetCacheFeatures.set_WinsNeededToUnlockUndergroundArena"))
    throw new Exception("Arena bootstrap does not set premium removal and the Underground unlock threshold");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Navigate")).Contains(("NativeArena", "NavigationTarget")))
    throw new Exception("Arena post-reward routing bypasses the shared navigation target");
MethodSignature(gameMetadata, "SceneMgr", "ReloadMode", Array.Empty<string>(), "Void", signatures);
MethodSignature(gameMetadata, "DraftManager", "ClearDeckInfo", Array.Empty<string>(), "Void", signatures);
if (Field(gameMetadata, "DraftManager", "m_inRewards").DecodeSignature(signatures, (object)null) != "Boolean")
    throw new Exception("DraftManager reward state changed");
var switchModes = Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeArena", "SwitchModeVisualState")).ToArray();
var toggleFallback = Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeArena", "Underground")).ToArray();
var chooseMode = Method(pluginMetadata, "NativeArena", "SelectMode");
var chooseModeCalls = Calls(plugin, pluginMetadata, chooseMode).ToArray();
if (!switchModes.Contains(("NativeArenaMenu", "Open"))
    || toggleFallback.Contains(("NativeArenaMenu", "Open"))
    || !IlCalls.Calls(plugin.GetMethodBody(chooseMode.RelativeVirtualAddress).GetILBytes(), pluginMetadata).Contains("SceneMgr.ReloadMode")
    || !chooseModeCalls.Contains(("NativeArena", "DetachArenaBack"))
    || !chooseModeCalls.Contains(("NativeUIProbe", "Navigate")))
    throw new Exception("Arena picker must open from the visual-state intercept and detach Back handlers on reload");
var hideFavor = Method(pluginMetadata, "NativeArena", "HideCrowdsFavor");
if (!IlCalls.Calls(plugin.GetMethodBody(hideFavor.RelativeVirtualAddress).GetILBytes(), pluginMetadata).Contains("GameObject.SetActive"))
    throw new Exception("Offline Crowd's Favor must hide the banner object");
var hooks = new[] {
    ("CollectionDeck", "SendChanges", "NativeArena", "ArenaDeckChanges"),
    ("CollectionManager", "GetHeroPremium", "NativeArena", "DraftHeroPremium"),
    ("DraftManager", "GetDraftPremium", "NativeArena", "DraftPremium"),
    ("DraftManager", "PromptToDisablePremium", "NativeArena", "BeforePremiumPrompt"),
    ("DraftManager", "OnDraftRemovePremiumsResponse", "NativeArena", "RemoveEditingPremiums"),
    ("BnetBar", "HandleEscapeKey", "NativeArena", "BeforeArenaMenuEscape"),
    ("Network", "SendArenaSessionRequest", "NativeArena", "SessionRequest"),
    ("Network", "RequestDraftChoicesAndContents", "NativeArena", "ContentsRequest"),
    ("Network", "DraftBegin", "NativeArena", "BeginRequest"),
    ("Network", "MakeDraftChoice", "NativeArena", "ChoiceRequest"),
    ("Network", "DraftRetire", "NativeArena", "RetireRequest"),
    ("Network", "AckDraftRewards", "NativeArena", "AckRequest"),
    ("Network", "DraftRequestDisablePremiums", "NativeArena", "PremiumsRequest"),
    ("Network", "RequestArenaRatingInfo", "NativeArena", "RatingRequest"),
    ("Network", "SaveArenaDeck", "NativeArena", "SaveRequest"),
    ("Network", "RedraftBegin", "NativeArena", "RedraftRequest"),
    ("Network", "GetArenaSessionResponse", "NativeArena", "SessionReply"),
    ("Network", "GetDraftChoicesAndContents", "NativeArena", "ContentsReply"),
    ("Network", "GetBeginDraft", "NativeArena", "BeginReply"),
    ("Network", "GetDraftChosen", "NativeArena", "ChoiceReply"),
    ("Network", "GetRetiredDraft", "NativeArena", "RetireReply"),
    ("Network", "GetRewardsAckDraftID", "NativeArena", "AckReply"),
    ("Network", "GetDraftRemovePremiumsResponse", "NativeArena", "PremiumsReply"),
    ("Network", "GetArenaRatingInfoResponse", "NativeArena", "RatingReply"),
    ("Network", "GetSaveArenaDeckResponse", "NativeArena", "SaveReply"),
    ("Network", "GetDraftError", "NativeArena", "ErrorReply"),
    ("Box", "OnArenaButtonPressed", "NativeArena", "HomeButton"),
    ("Hub", "HandleAreanaButtonPressed", "NativeArena", "HomeArena"),
    ("ArenaLandingPageManager", "Awake", "NativeArena", "BeforeScene"),
    ("DraftDisplay", "Awake", "NativeArena", "BeforeScene"),
    ("DraftDisplay", "Unload", "NativeArena", "DetachDraftScene"),
    ("DraftDisplay", "OnDestroy", "NativeArena", "DetachDraftDisplay"),
    ("ArenaLandingPageManager", "OnDestroy", "NativeArena", "DetachLanding"),
    ("DraftDisplay", "OnMovedToLanding", "NativeArena", "BackFromDraftWidget"),
    ("ArenaLandingPageManager", "BackButtonPress", "NativeArena", "BackFromLandingWidget"),
    ("ArenaLandingPageManager", "OnNavigateBack", "NativeArena", "BackFromLandingHandler"),
    ("DraftDisplay", "ExitDraftScene", "NativeArena", "BeforeExitDraftScene"),
    ("ArenaLandingPageManager", "ExitDraftScene", "NativeArena", "BeforeExitDraftScene"),
    ("Hearthstone.UI.Clickable", "SetVisualState", "NativeArena", "SwitchModeVisualState"),
    ("ArenaLandingPageManager", "SpendTicket", "NativeArena", "Enter"),
    ("ArenaLandingPageManager", "ToggleUndergroundState", "NativeArena", "Underground"),
    ("ArenaLandingPageManager", "ShowArenaDisclaimer", "NativeArena", "Disclaimer"),
    ("ArenaLandingPageManager", "CheckForFTUXPopup", "NativeArena", "NoFtue"),
    ("ArenaLandingPageManager", "UpdateArenaRatingValues", "NativeArena", "LandingRatings"),
    ("ArenaModeToggleButton", "DetermineStartingState", "NativeArena", "ToggleStartingState"),
    ("DraftManager", "FindGame", "NativeArena", "FindGame"),
    ("DraftManager", "AddCardAndPackageCardsToDeck", "NativeArena", "CountPackageAsOnePick"),
    ("ArenaLandingPageManager", "StartMatchmaking", "NativeArena", "FindGame"),
    ("DraftDisplay", "PlayButtonPress", "NativeArena", "PlayButtonPress"),
    ("DraftDisplay", "OnEditDeckButtonReleased", "NativeArena", "ConfirmDeckEdit"),
    ("DraftManager", "IsRedraftOnLossEnabled", "NativeArena", "RedraftEnabled"),
    ("GameMgr", "GetPostGameSceneMode", "NativeArena", "ReturnToDraft"),
    ("GameMenu", "Awake", "NativeReportUI", "AddRow"),
    ("GameMenu", "GetButtons", "NativeReportUI", "ListRow"),
    ("GameMenu", "Show", "NativeReportUI", "PrepareMenu"),
    ("GameMenu", "LayoutMenu", "NativeReportUI", "FitMenu"),
    ("BnetBar", "HandleEscapeKey", "NativeReportUI", "BeforeEscape"),
    ("BnetBar", "HandleEscapeKey", "NativeStatsScreen", "BeforeEscape"),
    ("BnetBar", "HandleEscapeKey", "NativeProfileSelector", "BeforeEscape"),
    ("MulliganManager", "IsCoinCard", "ClientBridge", "RecognizeStartingCoin"),
    // #185: the menu idle kick is stopped at its own source; the pinned client must keep this exact private method.
    ("InactivePlayerKicker", "CheckInactivity", "ClientBridge", "SuppressIdleKick"),
    ("CosmeticCoinManager", "RequestSetFavoriteCosmeticCoin", "NativeUIProbe", "SelectLocalCoin"),
    ("TransitionPopup", "EnableCancelButtonIfPossible", "NativeMatchmaking", "AllowCancel"),
    ("MatchingPopupDisplay", "OnNavigateBack", "NativeMatchmaking", "BlockBack"),
    ("MatchingPopupDisplay", "OnCancelButtonReleased", "NativeMatchmaking", "AllowCancelClick"),
    ("MatchingPopupDisplay", "Hide", "NativeMatchmaking", "AllowHide"),
    ("MatchingPopupDisplay", "OnGameplaySceneLoaded", "NativeMatchmaking", "GameplayLoaded"),
    ("Box", "OnButtonMouseOver", "NativeUIProbe", "HomeModeHover"),
    ("Box", "OnButtonMouseOut", "NativeUIProbe", "HomeModeOut"),
    ("BoxScrollButton", "TriggerOver", "NativeUIProbe", "HomeScrollHover"),
    ("BoxScrollButton", "TriggerOut", "NativeUIProbe", "HomeScrollOut"),
    ("UnopenedPack", "CanOpenPack", "NativeUIProbe", "OpenLocalPack"),
    ("PackOpening", "OpenBooster", "NativeUIProbe", "BeforeOpen"),
    ("PackOpening", "IsMassPackOpenable", "NativeUIProbe", "MassOpenableOnly"),
    ("PackOpeningDirector", "FinishMassPackOpen", "NativeUIProbe", "BeforeMassDone"),
    ("Gameplay", "OnBoardLoaded", "ClientBridge", "RetryBoardLoad"),
    ("ThinkEmoteManager", "Update", "ClientBridge", "AllowIdleThinkEmotes"),
    ("Actor", "UpdatePortraitTexture", "NativeCreationPortrait", "UseFirstDragonPortrait"),
    ("GameEntity", "NotifyOfMulliganInitialized", "NativeNpcPresence", "LoadEnemyEmoteHandler"),
    ("RemoteActionHandler", "CanReceiveEnemyEmote", "NativeNpcPresence", "CanReceiveEnemyEmote"),
    ("Player", "UpdateName", "NativeNpcPresence", "UpdateOpponentName"),
    ("DeckRule_CountCopiesOfEachCard", "GetCopiesInDeck", "NativeUIProbe", "LocalDeckCopyCount"),
    ("BnetBarMenuButton", "UpdateHighlight", "NativeUIProbe", "HiddenMenuHighlight"),
    ("Options", "GetBoolImpl", "NativeUIProbe", "OnboardingOption"),
    ("Options", "SetBool", "NativeUIProbe", "MarkRemoveCardTipSeen"),
    ("TutorialDeathKnightDeckBuilding", "HasSeenTutorial", "NativeUIProbe", "DeathKnightTipSeen"),
    ("TutorialDeathKnightDeckBuilding", "SetTutorialSeen", "NativeUIProbe", "MarkDeathKnightTipSeen"),
    // #184: the collection's counterpart merge is the one place classic printings fold into owned Core reprints.
    ("CollectionManager", "FilterOutCardWithCoreOrWondersCounterparts", "NativeUIProbe", "MergeClassicReprints"),
    ("CollectionCardVisual", "ShowLock", "NativeUIProbe", "ProjectCoreLockReason"),
    ("LocalOptions", "LoadAllLines", "LocalOptionsRecovery", "SkipMalformedOptionLines"),
    ("Options", "GetBoolImpl", "LaneMute", "MuteBool"),
    ("Options", "GetFloatImpl", "LaneMute", "MuteFloat"),
    ("BoxDressingManager", "GetCurrentBoxDressing", "HubTheme", "CurrentDressing"),
    ("Box", "ShowEventBoxDressing", "HubTheme", "BeforeShow"),
    ("Box", "ShowEventBoxDressing", "HubTheme", "AfterShow"),
    ("Box", "ApplyBoxDressingMaterials", "HubTheme", "BeforeApplyMaterials"),
    ("Box", "ApplyBoxDressingMaterials", "HubTheme", "AfterApplyMaterials"),
    ("CollectionManager", "SendCreateDeck", "NativeUIProbe", "CreateLocalDraft"),
    ("CollectionManager", "OnDeckDeletedWhileOffline", "NativeUIProbe", "DeleteLocalDraft"),
    ("CollectionDeckTray", "DeleteEditingDeck", "NativeUIProbe", "PrepareEditingDeckDelete"),
    ("DeckTrayDeckListContent", "DeleteDeck", "NativeUIProbe", "DeleteLocalDraftBeforeNative"),
    ("CollectionDeckBoxVisual", "OnDeleteButtonConfirmationResponse", "NativeUIProbe", "ConfirmListDeckDelete"),
    ("DeckOptionsMenu", "OnDeleteButtonConfirmationResponse", "NativeUIProbe", "ConfirmEditingDeckDelete"),
    ("CollectionDeckTray", "OnBackOutOfDeckContentsImpl", "NativeUIProbe", "PrepareDiscardDeck"),
    ("CollectionDeck", "SendChanges", "NativeUIProbe", "SaveLocalDraft"),
    ("CollectionDeck", "SendDeckRenameChange", "NativeUIProbe", "LocalDeckRename"),
    ("CollectionManagerDisplay", "UpdateSetFilters", "NativeUIProbe", "LocalDeckSetFilters"),
    ("DeckTrayReorderableContent", "StopDragToReorder", "NativeUIProbe", "ReorderLocalDrafts"),
    ("CollectionManager", "AddPendingDeckRename", "NativeUIProbe", "ReadOnly"),
    ("CollectionManager", "AddPendingDeckEdit", "NativeUIProbe", "ReadOnly"),
    ("CollectionManagerDisplay", "CreateDeckFromClipboard", "NativeUIProbe", "PlanDeckCodeImport"),
    ("CollectionManagerDisplay", "OnDeckCreatedFromClipboard", "NativeUIProbe", "ProjectImportedDeck"),
    ("CollectionInputMgr", "PasteDeckInEditModeFromShareableDeck", "NativeUIProbe", "BlockDeckEditPaste"),
    ("ShareableDeck", "ParseDataFromDeckString", "NativeUIProbe", "FindPastedDeckCode"),
    ("DeckTrayDeckListContent", "ShouldDeckBoxesBeLocked", "NativeUIProbe", "UnlockLocalDeckBoxSlots"),
    ("CollectionDeckBoxVisual", "SetDeckID", "NativeUIProbe", "LockLoanerBox"),
    ("CollectionDeckBoxVisual", "ShowDeleteButton", "NativeUIProbe", "HideLoanerDeleteButton"),
    ("DeckOptionsMenu", "ShowConvertButton", "NativeUIProbe", "HidePersonalDeckConvert"),
    ("CollectionManager", "ShouldShowWildToStandardTutorial", "NativeUIProbe", "HidePersonalDeckTutorial"),
    ("DeckHelper", "HasChoicesToOffer", "NativeUIProbe", "HidePersonalDeckHelperChoices"),
    ("DeckTrayCardListContent", "ShowDeckHelper", "NativeUIProbe", "BlockPersonalDeckHelper"),
    ("CollectionDeckTileActor", "UpdateAllComponents", "NativeUIProbe", "RestorePersonalDeckGhost"),
    ("CollectionDeckTray", "CompleteMyDeckButtonPress", "NativeUIProbe", "BlockPersonalDeckCompletion"),
    ("RewardBoxesDisplay", "CreateRewardInstance", "NativeRewardUI", "ObserveRewardActor"),
    ("RewardBoxesDisplay", "OpenReward", "NativeRewardUI", "ObserveRewardOpened"),
    ("RewardBoxesDisplay", "OnDoneButtonShown", "NativeRewardUI", "ObserveRewardDoneReady"),
    ("RewardBoxesDisplay", "OnNavigateBack", "NativeRewardUI", "BeforeRewardNavigateBack"),
    ("RewardBoxesDisplay", "OnDestroy", "NativeRewardUI", "BeforeRewardDestroy"),
    ("BnetBar", "HandleEscapeKey", "NativeRewardUI", "BeforeRewardEscape"),
    ("NarrativeManager", "OnArenaRewardsShown", "NativeRewardUI", "SuppressOwnedArenaNarrative"),
    ("PopupDisplayManager", "CanShowRankedIntroForNewPlayer", "NativeRewardUI", "SuppressLocalRankedIntro"),
    ("DialogManager", "AddToQueue", "NativeRewardUI", "ObserveRankedIntro"),
    ("Network", "CraftingTransaction", "NativeCrafting", "CommitBatch"),
    ("Network", "MassDisenchant", "NativeCrafting", "CommitMass"),
    ("Network", "GetMassDisenchantResponse", "NativeCrafting", "MassResponse"),
    ("CollectionManager", "OnMassDisenchantResponse", "NativeCrafting", "MassCompleted"),
    ("MassDisenchant", "UpdateContents", "NativeCrafting", "PreviewMass"),
    ("CraftingManager", "GetCardValue", "NativeCrafting", hasVariant ? "PriceWithVariant" : "Price"),
    ("CraftingManager", "CanCraftCardRightNow", "NativeCrafting", "CanCraft"),
    ("CraftingUI", "DoCreate", "NativeCrafting", "BeforeCreate"),
    ("CraftingUI", "DoDisenchant", "NativeCrafting", "BeforeDisenchant"),
    ("UpgradeToGoldenPopup", "HandleEvent", "NativeCrafting", "BeforeUpgradeEvent"),
    ("CraftingUI", "UpdateCraftingButtonsAndSoulboundText", "NativeCrafting", "ProtectPremiumButton"),
    ("FixedRewardsMgr", "CanCraftCard", "NativeCrafting", "Permission"),
    ("CraftingUI", "IsCraftingEventForCardActive", "NativeCrafting", hasVariant ? "CraftingEventWithVariant" : "CraftingEvent"),
    ("CollectionManager", "RequestDeckContentsForDecksWithoutContentsLoaded", "NativeCrafting", "DeckContentsReady"),
    ("CollectionDeck", "SendChanges", "NativeCrafting", "PreserveRecipe"),
    ("Network", "ValidateAchieve", "NativeCrafting", "LocalOnly"),
    ("Network", "SetClientOptions", "NativeCrafting", "LocalOnly"),
    ("Network", "SendDeckData", "NativeCrafting", "LocalOnly"),
    ("Network", "RequestDeckContents", "NativeCrafting", "LocalOnly"),
    ("CraftingManager", "TellServerAboutWhatUserDid", "NativeCrafting", "BeforeClose"),
    ("CraftingManager", "TellServerAboutWhatUserDid", "NativeCrafting", "AfterClose"),
    ("CollectibleCard", "get_DisenchantCount", "NativeCrafting", "ClassicDisenchantCount"),
    ("MassDisenchant", "BlockUI", "NativeCrafting", "MassUnblocked"),
    ("Network", "AckCardSeenBefore", "NativeCollectionStatus", "AckSeen"),
    ("Options", "GetFormatType", "NativeFormatLock", "ReadFormat"),
    ("CollectionManagerDisplay", "AddStandardSetFilters", "NativeClassicFormatUi", "AddClassicSetFilter"),
    ("CollectionPageManager", "UpdateFiltersForDeck", "NativeClassicFormatUi", "FilterClassicDeck"),
    ("CardInfoPane", "UpdateContent", "NativeClassicFormatUi", "BeginCardInfoPaneUpdate"),
    ("CollectionManager", "GetThemeShowing", "NativeClassicFormatUi", "CardInfoPaneTheme"),
    ("HeroPickerButton", "SetClassIcon", "NativeClassicFormatUi", "ClassicHeroIcon"),
    ("DeckPickerTrayDisplay", "Awake", "NativeClassicFormatUi", "AddClassicPages"),
    ("SwitchFormatButton", "UpdateIcon", "NativeClassicFormatUi", "RestoreBadge"),
    ("SwitchFormatButton", "UpdateIcon", "NativeClassicFormatUi", "UpdateBadge"),
    ("Options", "SetFormatType", "NativeFormatLock", "StandardFormat"),
    ("DeckPickerTrayDisplay", "SwitchFormatTypeAndRankedPlayMode", "NativeFormatLock", "StandardMode"),
    ("Options", "SetInRankedPlayMode", "NativeFormatLock", "RankedPlayMode"),
    ("GameUtils", "IsFormatPlayable", "NativeClassicFormatUi", "Playable"),
    ("DeckPickerTrayDisplay", "ShowFormatTypePickerPopup", "NativeFormatLock", "PickerShown"),
    // Test lanes must not persist or re-apply window geometry in the options file they share with lane 0.
    ("GraphicsManager", "Shutdown", "LaneWindow", "KeepSharedWindowOptions"),
    ("GraphicsManager", "InitializeScreen", "LaneWindow", "KeepSharedWindowOptions"),
    ("OptionsMenu", "Awake", "NativeOptionsPanels", "AddButtons"),
    ("OptionsMenu", "Awake", "NativeTouchUiOption", "PatchGraphicsSetup"),
    ("BnetBar", "HandleEscapeKey", "NativeOptionsPanels", "BeforeEscape"),
    ("PlatformSettings", "RecomputeDeviceSettings", "NativeTouchUiOption", "AfterRecompute"),
    ("UniversalInputManager", "UpdateIsTouchMode", "NativeTouchUiOption", "AfterUpdateIsTouchMode"),
    ("UIBScrollable", "Awake", "NativeTouchUiOption", "EnableDragScroll"),
    ("InputManager", "HandleLeftMouseDown", "NativeTouchUiOption", "AfterMiniHandPress"),
    ("InputManager", "HandleLeftMouseUp", "NativeTouchUiOption", "PatchMiniHandRelease"),
    ("ZoneHand", "GetMousedOverCard", "NativeTouchUiOption", "AfterHandMouseOver"),
    ("InputManager", "HandleUpdateWhileNotHoldingCard", "NativeTouchUiOption", "AfterHoverBoardToHand"),
    ("InputManager", "HandleUpdateWhileLeftMouseButtonIsDown", "NativeTouchUiOption", "BeforeExpandedHandHold"),
    ("InputManager", "TryHandleClickOnCard", "NativeTouchUiOption", "BeforeExpandedHandRelease"),
    ("BnetBarMenuButton", "ShowGameMenuTooltip", "NativeTouchUiOption", "SkipPhoneHoverTooltip"),
    ("RankedPlayDisplay", "ShowMedalTooltip", "NativeTouchUiOption", "SkipPhoneHoverTooltip"),
    ("RankedPlayDisplay", "ShowChestTooltip", "NativeTouchUiOption", "SkipPhoneHoverTooltip"),
    ("TooltipZone", "ShowGameplayTooltip", "NativeTouchUiOption", "BeforePhoneGameplayTooltip"),
    ("TooltipZone", "ShowGameplayTooltipLarge", "NativeTouchUiOption", "BeforePhoneGameplayTooltipLarge"),
    ("TooltipZone", "ShowGameplayTooltipLarge", "NativeTouchUiOption", "AfterPhoneGameplayTooltipLarge"),
    ("ManaCrystalMgr", "Start", "NativeTouchUiOption", "DisablePhoneManaTrayShadows"),
    ("ManaCrystalMgr", "UpdateLayout", "NativeTouchUiOption", "DisablePhoneManaTrayShadows"),
    ("InputManager", "HandleRightMouseUp", "NativeTouchUiOption", "BeforeRightClickClose"),
    ("InputManager", "HandleRightMouseUp", "NativeTouchUiOption", "AfterRightClickClose"),
    ("GameMenu", "GetButtons", "NativeGameMenuTidy", "Tidy"),
    ("AlertPopup", "UpdateLayout", "NativeHelpUI", "WidenHelpText"),
    ("AlertPopup", "UpdateLayout", "NativeHelpUI", "FitHelpPopup"),
    ("UnityTouchScreenService", "GetBatteryMode", "NativePowerSource", "AlwaysMains"),
    ("GraphicsManager", "UpdateFramerateSettings", "NativePowerSource", "RememberRate"),
    ("GraphicsManager", "UpdateFramerateSettings", "NativePowerSource", "KeepRate"),
    ("MulliganManager", "BeginDealNewCards", "DeckLayout", "BeforeNativeTransition"),
    ("MulliganManager", "SkipMulligan", "DeckLayout", "BeforeNativeTransition"),
    ("MulliganManager", "OnDestroy", "DeckLayout", "BeforeNativeTransition"),
    ("MulliganManager", "ForceMulliganActive", "DeckLayout", "BeforeActiveChange"),
    // Feats: native Journal popup fed from local achievements (NativeAchievements).
    ("Hearthstone.Progression.AchievementManager", "get_TotalPointsExcludeRetired", "NativeAchievements", "TotalPoints"),
    ("Hearthstone.Progression.AchievementManager", "LoadReward", "NativeAchievements", "SkipLocalReward"),
    ("Hearthstone.Progression.AchievementManager", "GetClaimedDate", "NativeAchievements", "LocalClaimedDate"),
    ("Hearthstone.Progression.AchievementManager", "GetAchievementDataModel", "NativeAchievements", "LocalAchievementModel"),
    ("Hearthstone.Progression.AchievementManager", "ClaimAchievementReward", "NativeAchievements", "RefuseLocalClaim"),
    ("Hearthstone.Progression.AchievementCell", "HandleClaimAchievement", "NativeAchievements", "ClaimCell"),
    ("Hearthstone.Progression.Section", "LoadAchievements", "NativeAchievements", "KeepLocalSection"),
    ("Hearthstone.Progression.JournalPopup", "HandleEvent", "NativeAchievements", "PopupEvent"),
    ("Hearthstone.Progression.JournalPopup", "OnDestroy", "NativeAchievements", "PopupDestroyed"),
    ("Hearthstone.Progression.JournalTrayDisplay", "HandleTabSelected", "NativeAchievements", "TabSelected"),
    ("Hearthstone.Progression.JournalButton", "HandleEvent", "NativeAchievements", "JournalButtonEvent"),
    ("Hearthstone.Progression.JournalButton", "ShowJournal", "NativeAchievements", "JournalButtonShow"),
    ("Hearthstone.Progression.AchievementInspectionPopup", "UpdateAchievement", "NativeAchievements", "InspectionDetail"),
    // Dungeon Run (plugin/NativeRunModes.cs): the run mode's screen, the hero picker's Play, and a fight's end screen. Every patch
    // parameter is checked against its original below, a prefix's ref bool __result against the original's return type.
    ("GameMgr", "FindGameWithHero", "NativeRunModes", "FindGameWithHero"),
    ("GameMgr", "FindGame", "NativeRunModes", "FindGame"),
    ("AbsDeckPickerTrayDisplay", "OnPlayGameButtonReleased", "NativeRunModes", "PickerPlayReleased"),
    ("EndGameScreen", "Show", "NativeRunModes", "EndScreenShowing"),
    ("EndGameScreen", "Show", "NativeRunModes", "EndScreenShown"),
    ("EndGameTwoScoop", "Show", "NativeResultsUI", "BeforeScoopShow"),
    ("EndGameScreen", "ContinueEvents", "NativeRunModes", "EndScreenContinueEvents"),
    ("EndGameScreen", "ContinueButtonPress_PrevMode", "NativeRunModes", "EndScreenContinue"),
    ("EndGameScreen", "ContinueButtonPress_Common", "NativeRunModes", "EndScreenContinue"),
    ("GameState", "HasPetEndgame", "NativeRunModes", "NoPetEndgame"),
    ("AdventureConfig", "OnAdventureSceneAwake", "NativeRunModes", "AdventureSceneAwake"),
    ("AdventureConfig", "ChangeSubSceneToSelectedAdventure", "NativeRunModes", "ChooseSelectedAdventure"),
    ("AdventureConfig", "ShouldDisplayAdventure", "NativeRunModes", "ShouldDisplayAdventure"),
    ("AdventureConfig", "CanPlayMode", "NativeRunModes", "CanPlayMode"),
    ("AdventureConfig", "GetAdventurePlayerShouldSee", "NativeRunModes", "AdventurePlayerShouldSee"),
    ("AdventureChooserTray", "BackToGameModes", "NativeRunModes", "ChooserBackToModes"),
    ("AdventureProgressMgr", "OwnsWing", "NativeRunModes", "OwnsWing"),
    ("AdventureProgressMgr", "OwnsOneOrMoreAdventureWings", "NativeRunModes", "OwnsOneOrMoreWings"),
    ("AdventureProgressMgr", "IsWingEventActive", "NativeRunModes", "WingEventActive"),
    ("AdventureProgressMgr", "CanPlayScenario", "NativeRunModes", "CanPlayScenario"),
    ("AdventureProgressMgr", "HasDefeatedScenario", "NativeRunModes", "HasDefeatedScenario"),
    ("AdventureProgressMgr", "GetRewardsForDefeatingScenario", "NativeRunModes", "RewardsForDefeatingScenario"),
    ("AdventureDungeonCrawlDisplay", "OnBackButtonPress", "NativeRunModes", "DisplayBack"),
    ("AdventureDungeonCrawlDisplay", "OnNavigateBack", "NativeRunModes", "NavigateBack"),
    ("AdventureDungeonCrawlDisplay", "OnDestroy", "NativeRunModes", "ForgetDisplayNavigation"),
    ("AdventureDataDbfRecord", "get_DungeonCrawlIsRetireSupported", "NativeRunModes", "RetireSupported"),
    ("AdventureDungeonCrawlDisplay", "OnRetirePopupResponse", "NativeRunModes", "RetireAnswered"),
    ("RewardPopups", "ShowRewardsForAdventureUnlocks", "NativeRunModes", "AdventureUnlocks"),
    ("RewardUtils", "ShowReward", "NativeRunModes", "ScaleRunReward"),
    ("AdventureDungeonCrawlDisplay", "OnRewardOptionSelected", "NativeRunModes", "RewardChosen")
};
var failures = new List<string>();
// Creation portrait (#119): the plugin reads the texture of an AssetHandle<Texture> by reflection (its assembly is not referenced).
// The handle has two implicit operators taking it (to the asset and to bool), so selecting one by parameter type is ambiguous; the
// plugin must read the Asset property, which the client calls with the type argument as its return type.
{
    bool asset = false, toAsset = false, toBool = false;
    foreach (var handle in gameMetadata.MemberReferences)
    {
        var member = gameMetadata.GetMemberReference(handle);
        if (member.Parent.Kind != HandleKind.TypeSpecification) continue;
        string parent = gameMetadata.GetTypeSpecification((TypeSpecificationHandle)member.Parent).DecodeSignature(signatures, (object)null);
        if (!parent.StartsWith("AssetHandle`1<", StringComparison.Ordinal) || member.GetKind() != MemberReferenceKind.Method) continue;
        var signature = member.DecodeMethodSignature(signatures, (object)null);
        string name = gameMetadata.GetString(member.Name);
        if (name == "get_Asset" && signature.ParameterTypes.Length == 0 && signature.ReturnType == "!0") asset = true;
        if (name == "op_Implicit" && signature.ParameterTypes.Length == 1) { toAsset |= signature.ReturnType == "!0"; toBool |= signature.ReturnType == "Boolean"; }
    }
    if (!asset) failures.Add("AssetHandle<T>.Asset (returns T) is missing: the Creation portrait hook reads it");
    if (!toAsset || !toBool) failures.Add("AssetHandle<T> implicit operators changed: re-check how NativeCreationPortrait converts a handle");
    string creation = File.ReadAllText(Path.Combine(root, "plugin/NativeCreationPortrait.cs"));
    if (creation.Contains("\"op_Implicit\"") && toBool) failures.Add("NativeCreationPortrait selects op_Implicit, ambiguous with the bool operator");
    if (!creation.Contains("GetProperty(\"Asset\"")) failures.Add("NativeCreationPortrait must read the handle's Asset property");
    // Golden Creation: a premium actor shows the CardDef's portrait material, which SetPortraitTexture leaves alone, so the plugin
    // swaps in the part's material. It reads these by name; the hook is optional (a miss keeps the template's golden art), so a
    // change here is a failure of this check, not of a launch.
    try { if (Field(gameMetadata, "Actor", "m_usingInitialPortraitMaterial").DecodeSignature(signatures, (object)null) != "Boolean") failures.Add("Actor.m_usingInitialPortraitMaterial is no longer Boolean: re-check the golden Creation material hook"); }
    catch (Exception error) { failures.Add("Actor.m_usingInitialPortraitMaterial is missing: re-check the golden Creation material hook (" + error.Message + ")"); }
    try { MethodSignature(gameMetadata, "CardDef", "GetPortraitMaterial", Variant(1, "TAG_PREMIUM"), "AssetHandle`1<Material>", signatures); }
    catch (Exception error) { failures.Add("CardDef.GetPortraitMaterial returning AssetHandle<Material> is missing: re-check the golden Creation material hook (" + error.Message + ")"); }
    foreach (string required in new[] { "\"m_usingInitialPortraitMaterial\"", "PortraitMaterial(premium)", "SetPortraitMaterial(material, -1)", "TAG_PREMIUM.DIAMOND ? TAG_PREMIUM.GOLDEN", "material.mainTexture == null" })
        if (!creation.Contains(required)) failures.Add("NativeCreationPortrait golden material hook lost: " + required);
}
if (pluginMetadata.TypeDefinitions.Select(pluginMetadata.GetTypeDefinition).SelectMany(type => type.GetMethods())
    .Select(pluginMetadata.GetMethodDefinition).Any(method => pluginMetadata.GetString(method.Name) == "BlockPersonalSuggestionCraft"))
    failures.Add("DeckHelper missing-card preview must retain native crafting; obsolete blocker still present");
if (candidatePlugin == null)
{
    foreach (var handle in engineMetadata.TypeReferences)
    {
        var type = engineMetadata.GetTypeReference(handle);
        string space = engineMetadata.GetString(type.Namespace);
        string name = engineMetadata.GetString(type.Name);
        if (space == "System.Runtime.Serialization.Json" || space == "System.Text.Json" || space.StartsWith("System.Reflection.Emit")
            || name == "DataContractAttribute" || name == "DataMemberAttribute" || name == "DataContractSerializer")
            failures.Add("Unity engine references unavailable serializer/emit API: " + space + "." + name);
    }
    foreach (string api in new[] { "CloneExact", "CloneForSimulation", "TryAnswer" })
        if (!pluginMetadata.MemberReferences.Select(pluginMetadata.GetMemberReference)
            .Any(member => pluginMetadata.GetString(member.Name) == api)) failures.Add("Source plugin does not use " + api);
}
var gameplayEvent = MethodSignature(gameMetadata, "GameUtils", "IsCardGameplayEventActive",
    new[] { "String" }, "Boolean", signatures);
if ((gameplayEvent.Attributes & (MethodAttributes.Public | MethodAttributes.Static))
    != (MethodAttributes.Public | MethodAttributes.Static))
    failures.Add("GameUtils::IsCardGameplayEventActive(String) must be public static Boolean");
var proofPrefixes = pluginMetadata.TypeDefinitions.Select(pluginMetadata.GetTypeDefinition)
    .Single(type => pluginMetadata.GetString(type.Name) == "NativeUIProbe").GetMethods()
    .Select(pluginMetadata.GetMethodDefinition)
    .Where(method => pluginMetadata.GetString(method.Name) == "ProofCardPlayable").ToArray();
if (candidatePlugin == null)
{
    if (proofPrefixes.Length != 0) failures.Add("normal plugin contains candidate playability override");
}
else if (proofPrefixes.Length != 1)
    failures.Add("candidate plugin needs exact per-card playability prefix");
else
{
    var prefix = proofPrefixes[0];
    var signature = prefix.DecodeSignature(signatures, (object)null);
    if ((prefix.Attributes & MethodAttributes.Static) == 0 || signature.ReturnType != "Boolean"
        || !signature.ParameterTypes.SequenceEqual(new[] { "String", "Boolean&" })
        || !Parameters(pluginMetadata, prefix).Select(parameter => pluginMetadata.GetString(parameter.Name))
            .SequenceEqual(new[] { "__0", "__result" }))
        failures.Add("ProofCardPlayable: invalid exact string-overload Harmony prefix signature");
}
var qualifiedSignatures = new TypeNames(qualified: true);
foreach (var (typeName, methodName, patchType, patchName) in hooks)
{
    var original = (typeName, methodName) switch
    {
        ("CollectionManager", "FilterOutCardWithCoreOrWondersCounterparts") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "System.Collections.Generic.List`1<CollectibleCard>" }, "System.Void", qualifiedSignatures),
        ("CollectionCardVisual", "ShowLock") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "LockType", "String", "Boolean", "CollectionDeck" }, "Void", signatures),
        ("Options", "SetBool") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "Option", "System.Boolean" }, "System.Void", qualifiedSignatures),
        ("CollectionDeck", "SendDeckRenameChange") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "CollectionDeck", "System.Boolean", "PegasusShared.DeckType", "PegasusShared.DeckSourceType" },
            "System.Void", qualifiedSignatures),
        ("CollectionManagerDisplay", "UpdateSetFilters") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "PegasusShared.FormatType", "System.Boolean", "System.Boolean", "System.Boolean" },
            "System.Void", qualifiedSignatures),
        ("CraftingManager", "GetCardValue") => MethodSignature(gameMetadata, typeName, methodName,
            Variant(2, "String", "TAG_PREMIUM", "CardValueDbfRecord&"), "CardValue", signatures),
        ("CraftingManager", "CanCraftCardRightNow") => MethodSignature(gameMetadata, typeName, methodName,
            Variant(2, "EntityDef", "TAG_PREMIUM"), "CanCraftCardResult", signatures),
        ("CraftingUI", "IsCraftingEventForCardActive") => MethodSignature(gameMetadata, typeName, methodName,
            Variant(2, "String", "TAG_PREMIUM", "Boolean&"), "Boolean", signatures),
        // #185: the idle-kick patch selects the parameterless overload with Type.EmptyTypes, so the pinned client
        // must keep exactly instance void CheckInactivity() — a new overload or a signature change is a drift this
        // check names, not a silent patch onto whatever still matches the bare name.
        ("InactivePlayerKicker", "CheckInactivity") => MethodSignature(gameMetadata, typeName, methodName,
            Array.Empty<string>(), "Void", signatures),
        ("Hearthstone.UI.Clickable", "SetVisualState") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "Hearthstone.UI.Clickable+VisualState" }, "System.Boolean", qualifiedSignatures),
        ("UnopenedPack", "CanOpenPack") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "String&" }, "Boolean", signatures),
        ("RewardUtils", "ShowReward") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "UserAttentionBlocker", "Reward", "Boolean", "Vector3", "Vector3", "DelOnShownWithPunch", "Object" },
            "Boolean", signatures),
        ("TooltipZone", "ShowGameplayTooltip") or ("TooltipZone", "ShowGameplayTooltipLarge") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "String", "String", "Vector3", "Int32" }, "Void", signatures),
        ("AdventureConfig", "GetAdventurePlayerShouldSee") => MethodSignature(gameMetadata, typeName, methodName,
            Array.Empty<string>(), "AdventureDbId", signatures),
        ("AdventureProgressMgr", "HasDefeatedScenario") => MethodSignature(gameMetadata, typeName, methodName,
            new[] { "Int32", "Boolean&" }, "Boolean", signatures),
        _ => Method(gameMetadata, typeName, methodName)
    };
    var patch = Method(pluginMetadata, patchType, patchName);
    if (patchName == "PatchGraphicsSetup" || patchName == "PatchMiniHandRelease")
    {
        const string instructions = "IEnumerable`1<CodeInstruction>";
        var parameters = patchName == "PatchMiniHandRelease" ? new[] { instructions, "ILGenerator" } : new[] { instructions };
        MethodSignature(pluginMetadata, patchType, patchName, parameters, instructions, signatures);
        continue;
    }
    var arguments = Parameters(gameMetadata, original);
    if (typeName == "InactivePlayerKicker" && methodName == "CheckInactivity" && (original.Attributes & MethodAttributes.Static) != 0)
        failures.Add("InactivePlayerKicker::CheckInactivity must stay an instance method: the idle-kick patch pins instance System.Void()");
    if (typeName == "UnopenedPack"
        && ((original.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public
            || (arguments.Single().Attributes & ParameterAttributes.Out) == 0))
        failures.Add("UnopenedPack::CanOpenPack must be public Boolean with out String");
    var originalTypes = original.DecodeSignature(signatures, (object)null).ParameterTypes;
    var patchSignature = patch.DecodeSignature(signatures, (object)null);
    Console.WriteLine(typeName + "::" + methodName + "(" + string.Join(", ", arguments.Select(p => originalTypes[p.SequenceNumber - 1] + " " + gameMetadata.GetString(p.Name))) + ") <- " + patchName);
    foreach (var parameter in Parameters(pluginMetadata, patch))
    {
        string name = pluginMetadata.GetString(parameter.Name);
        string expected;
        if (name == "__instance")
        {
            if ((original.Attributes & MethodAttributes.Static) != 0) throw new Exception("Static target has no instance: " + methodName);
            expected = typeName.Substring(typeName.LastIndexOf('.') + 1);
        }
        else if (name == "__state")
        {
            expected = patchName == "BeforeOpen" ? "Int32&" : "Boolean&";
            if ((parameter.Attributes & ParameterAttributes.Out) == 0)
                failures.Add(patchName + ": __state must be an out parameter owned by this invocation");
        }
        else if (name == "__result")
        {
            expected = original.DecodeSignature(signatures, (object)null).ReturnType + "&";
        }
        else if (name == "__runOriginal")
        {
            expected = "Boolean";   // Harmony fills it: false when an earlier prefix already skipped the original
        }
        else if (name.StartsWith("___", StringComparison.Ordinal))
        {
            var field = Field(gameMetadata, typeName, name.Substring(3));
            bool readOnlyField = patchName == "ClassicHeroIcon" || patchName == "RestoreBadge" || patchName == "UpdateBadge"
                || patchName == "ProjectCoreLockReason"
                || patchName == "AfterMiniHandPress" || patchName == "ConfirmDeckEdit"
                || (patchName == "BeforeExpandedHandHold" && name == "___m_dragging");
            expected = field.DecodeSignature(signatures, (object)null) + (readOnlyField ? "" : "&");
        }
        else
        {
            int index;
            if (!name.StartsWith("__", StringComparison.Ordinal) || !int.TryParse(name.Substring(2), out index))
                index = Array.FindIndex(arguments, p => gameMetadata.GetString(p.Name) == name);
            if (index < 0 || index >= originalTypes.Length)
            {
                failures.Add(patchName + ": parameter " + name + " not found in " + typeName + "::" + methodName);
                continue;
            }
            expected = originalTypes[index];
        }
        string actual = patchSignature.ParameterTypes[parameter.SequenceNumber - 1];
        bool typeMatches = actual == expected
            || (!expected.EndsWith("&", StringComparison.Ordinal) && actual == expected + "&");
        if (!typeMatches) failures.Add(patchName + ": " + name + " type " + actual + " != " + expected);
    }
    if (patchSignature.ReturnType != "Boolean" && patchSignature.ReturnType != "Void")
        failures.Add(patchName + ": invalid patch return type " + patchSignature.ReturnType);
}
// LaneWindow keeps background lanes rendering: Application.runInBackground must stay settable on the pinned Unity.
using (var unityCore = new PEReader(File.OpenRead(Path.Combine(gameReferences, "UnityEngine.CoreModule.dll"))))
{
    var unity = unityCore.GetMetadataReader();
    foreach (var contract in new[] {
        ("Application", "get_productName", Array.Empty<string>(), "String"),
        ("SystemInfo", "get_operatingSystem", Array.Empty<string>(), "String")
    }) MethodSignature(unity, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
    var application = unity.TypeDefinitions.Select(unity.GetTypeDefinition)
        .Where(t => unity.GetString(t.Name) == "Application" && unity.GetString(t.Namespace) == "UnityEngine").ToArray();
    if (application.Length != 1 || !application[0].GetMethods().Select(unity.GetMethodDefinition)
            .Any(m => unity.GetString(m.Name) == "set_runInBackground"))
        failures.Add("UnityEngine.Application::set_runInBackground missing (lane background rendering)");
}
using (var imguiFile = new PEReader(File.OpenRead(Path.Combine(gameReferences, "UnityEngine.IMGUIModule.dll"))))
{
    MethodSignature(imguiFile.GetMetadataReader(), "GUIUtility", "set_systemCopyBuffer", new[] { "String" }, "Void", signatures);
    MethodSignature(imguiFile.GetMetadataReader(), "GUIUtility", "get_systemCopyBuffer", Array.Empty<string>(), "String", signatures);
}
foreach (var contract in new[] {
    ("GameMenu", "GameMenuHide", Array.Empty<string>(), "Void"),
    ("ButtonListMenu", "Show", new[] { "Boolean" }, "Void"),
    ("ButtonListMenu", "Hide", Array.Empty<string>(), "Void"),
    ("ButtonListMenu", "OnBlockerRelease", new[] { "UIEvent" }, "Void")
}) MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
if (Field(gameMetadata, "ButtonListMenu", "m_allButtons").DecodeSignature(signatures, (object)null) != "List`1<UIBButton>")
    failures.Add("Report form ButtonListMenu.m_allButtons type changed");
if (Field(gameMetadata, "GameMenu", "m_quitButton").DecodeSignature(signatures, (object)null) != "UIBButton")
    failures.Add("Report row GameMenu.m_quitButton type changed");
if (Field(gameMetadata, "ButtonListMenu", "NORMAL_SCALE").DecodeSignature(signatures, (object)null) != "Vector3")
    failures.Add("Report row GameMenu animation scale contract changed");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "OfflineProbe", "Update")).Contains(("NativeReportUI", "Update")))
    failures.Add("Report completion is not polled from main Update");
// NativeNpcPresence reflection targets (enemy emote handler placement callback, opponent name field).
Method(gameMetadata, "GameEntity", "EnemyEmoteHandlerDoneLoadingCallback");
if (!gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "Player"
        && t.Namespace.IsNil && t.GetDeclaringType().IsNil).GetFields().Select(gameMetadata.GetFieldDefinition)
    .Any(f => gameMetadata.GetString(f.Name) == "m_name"))
    failures.Add("Player.m_name missing (native opponent name)");
Method(gameMetadata, "EnemyEmoteHandler", "IsSquelched");
Method(gameMetadata, "EmoteHandler", "IsValidEmoteTypeForOpponent");
foreach (string option in new[] { "HAS_SEEN_MULLIGAN", "HAS_SEEN_THE_COIN", "HAS_SEEN_STEALTH_TAUNTER", "HAS_REMOVED_CARD_FROM_DECK" })
    foreach (string owner in new[] { "Option", "ServerOptionFlag" })
        if (TryEnumValue(gameMetadata, owner, option) == null)
            failures.Add(owner + "::" + option + " match onboarding flag missing");
// #184: the offline counterpart merge hooks the client's own collection filter, and the tip's seen flag is a
// ServerOptionFlag (68) the offline NetCache never persists, which is why the save carries it instead.
if (TryEnumValue(gameMetadata, "ServerOptionFlag", "HAS_REMOVED_CARD_FROM_DECK") is not null
    && TryEnumValue(gameMetadata, "ServerOptionFlag", "HAS_REMOVED_CARD_FROM_DECK") != 68)
    failures.Add("ServerOptionFlag::HAS_REMOVED_CARD_FROM_DECK is no longer flag 68: re-check the remove-card tip persistence");
foreach (string option in new[] { "HAS_SEEN_FORGE", "HAS_SEEN_FORGE_REVAMP", "HAS_SEEN_FORGE_REVAMP_UNDERGROUND" })
    if (TryEnumValue(gameMetadata, "Option", option) == null)
        failures.Add("Option::" + option + " missing (Arena first-visit slides are suppressed through it)");
var finalizer = Method(pluginMetadata, "NativeUIProbe", "FinishLocalReorder");
var finalizerSignature = finalizer.DecodeSignature(signatures, (object)null);
var finalizerParameters = Parameters(pluginMetadata, finalizer);
if (finalizerSignature.ReturnType != "Exception" || finalizerParameters.Length != 3
    || pluginMetadata.GetString(finalizerParameters[0].Name) != "__instance"
    || finalizerSignature.ParameterTypes[0] != "DeckTrayReorderableContent"
    || pluginMetadata.GetString(finalizerParameters[1].Name) != "__exception"
    || finalizerSignature.ParameterTypes[1] != "Exception"
    || pluginMetadata.GetString(finalizerParameters[2].Name) != "__state"
    || finalizerSignature.ParameterTypes[2] != "Boolean")
    failures.Add("FinishLocalReorder: invalid Harmony finalizer signature");
// #37: the picker switch's finalizer clears the single-use switch flag even when the native body throws.
var modeDone = Method(pluginMetadata, "NativeFormatLock", "StandardModeDone");
var modeDoneSignature = modeDone.DecodeSignature(signatures, (object)null);
var modeDoneParameters = Parameters(pluginMetadata, modeDone);
if (modeDoneSignature.ReturnType != "Exception" || modeDoneParameters.Length != 3
    || pluginMetadata.GetString(modeDoneParameters[0].Name) != "__instance" || modeDoneSignature.ParameterTypes[0] != "DeckPickerTrayDisplay"
    || pluginMetadata.GetString(modeDoneParameters[1].Name) != "__exception" || modeDoneSignature.ParameterTypes[1] != "Exception"
    || pluginMetadata.GetString(modeDoneParameters[2].Name) != "__0" || modeDoneSignature.ParameterTypes[2] != "VisualsFormatType"
    || !File.ReadAllText(Path.Combine(root, "plugin/NativeFormatLock.cs")).Contains("finalizer: new HarmonyMethod(typeof(NativeFormatLock), nameof(StandardModeDone))"))
    failures.Add("NativeFormatLock.StandardModeDone: invalid Harmony finalizer signature or registration");
var pendingSend = Method(gameMetadata, "CollectionDeck", "SendChangesIfPending");
var pendingSignature = pendingSend.DecodeSignature(signatures, (object)null);
var pendingSource = Field(gameMetadata, "CollectionDeck", "m_pendingChangeSource");
if (pendingSignature.ReturnType != "Void" || Parameters(gameMetadata, pendingSend).Length != 0
    || pendingSource.DecodeSignature(signatures, (object)null) != "ChangeSource")
    failures.Add("CollectionDeck::SendChangesIfPending: pending ChangeSource contract changed");
// The hook uses erased asset/delegate types, so check the native overload contract directly.
try
{
    MethodSignature(gameMetadata, "PrefabInstanceLoadTracker", "InstantiatePrefab",
        new[] { "Context", "AssetReference", "PrefabCallback`1<GameObject>", "Object", "AssetLoadingOptions" },
        "Boolean", signatures);
}
catch { failures.Add("PrefabInstanceLoadTracker::InstantiatePrefab five-parameter Boolean contract changed"); }
foreach (var contract in new[] {
    ("SoundManager", "Get", Array.Empty<string>(), "SoundManager"),
    ("SoundManager", "IsInitialized", Array.Empty<string>(), "Boolean"),
    ("DeckTrayDeckListContent", "CreateNewDeckFromUserSelection",
        new[] { "TAG_CLASS", "String", "String", "DeckSourceType", "String" }, "Void"),
    ("CollectionManager", "OnDeckCreated", new[] { "DeckHeader", "Nullable`1<Int32>" }, "Void"),
    ("DeckOptionsMenu", "ShowConvertButton", Array.Empty<string>(), "Boolean"),
    ("CollectionManager", "ShouldShowWildToStandardTutorial", new[] { "Boolean" }, "Boolean"),
    ("DeckHelper", "HasChoicesToOffer", new[] { "CollectionDeck" }, "Boolean"),
    ("DeckTrayCardListContent", "ShowDeckHelper", new[] { "CollectionDeckSlot", "Boolean" }, "Void"),
    ("CollectionDeckTray", "CompleteMyDeckButtonPress", Array.Empty<string>(), "Void"),
    ("CollectionDeckTray", "GetCurrentDeckContext", Array.Empty<string>(), "CollectionDeck"),
    ("CollectionDeckBoxVisual", "ShowDeleteButton", new[] { "Boolean" }, "Void")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " native deck contract changed"); }

// One owned retail toast, built from local saved receipts. Pin the complete lifecycle rather than stock ShowFake.
foreach (var contract in new[] {
    ("AchievementToast", "Initialize", new[] { "AchievementDataModel" }, "Void"),
    ("AchievementToast", "Show", Array.Empty<string>(), "Void"),
    ("AchievementToast", "Hide", Array.Empty<string>(), "Void"),
    ("Widget", "get_IsReady", Array.Empty<string>(), "Boolean"),
    ("Widget", "RegisterReadyListenerDoOnce", new[] { "Action`1<Object>", "Object", "Boolean" }, "Void"),
    ("Widget", "RemoveReadyListener", new[] { "Action`1<Object>" }, "Void"),
    ("WidgetInstance", "Create", new[] { "String", "Boolean", "LoadingPolicy" }, "WidgetInstance"),
    ("WidgetInstance", "add_WidgetLoadFailed", new[] { "Action" }, "Void"),
    ("WidgetInstance", "remove_WidgetLoadFailed", new[] { "Action" }, "Void"),
    ("WidgetInstance", "OnDestroy", Array.Empty<string>(), "Void"),
    ("WidgetInstance", "Deinitialize", Array.Empty<string>(), "Void"),
    ("WidgetInstance", "Unload", Array.Empty<string>(), "Void"),
    ("AchievementDataModel", "set_Name", new[] { "String" }, "Void"),
    ("AchievementDataModel", "set_Progress", new[] { "Int32" }, "Void"),
    ("AchievementDataModel", "set_Quota", new[] { "Int32" }, "Void"),
    ("AchievementDataModel", "set_Status", new[] { "AchievementStatus" }, "Void"),
    ("AchievementDataModel", "set_NextTierID", new[] { "Int32" }, "Void"),
    ("AchievementDataModel", "set_Tier", new[] { "Int32" }, "Void"),
    ("AchievementDataModel", "set_DisplayMode", new[] { "AchievementDisplayMode" }, "Void"),
    ("AchievementDataModel", "set_IsLocked", new[] { "Boolean" }, "Void"),
    ("SpellStateAudioSource", "Play", new[] { "SpellState" }, "Void"),
    ("SoundManager", "Play", new[] { "AudioSource", "SoundDef", "AudioClip", "SoundOptions" }, "Boolean"),
    ("SoundManager", "PlayClip", new[] { "SoundPlayClipArgs", "Boolean", "SoundOptions" }, "AudioSource"),
    ("SpellStateAudioSource", "PlayNow", Array.Empty<string>(), "Void")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " achievement toast contract changed"); }
if (Field(gameMetadata, "BnetBar", "m_socialToastBone").DecodeSignature(signatures, (object)null) != "GameObject")
    failures.Add("BnetBar.m_socialToastBone achievement toast host changed");
MethodSignature(pluginMetadata, "NativeAchievementToast", "BeforeHide", new[] { "AchievementToast" }, "Void", signatures);
MethodSignature(pluginMetadata, "NativeAchievementToast", "BeforeSpellAudio", new[] { "Object", "Boolean&" }, "Void", signatures);
MethodSignature(pluginMetadata, "NativeAchievementToast", "AfterSpellAudio", new[] { "Exception", "Boolean" }, "Exception", signatures);
MethodSignature(pluginMetadata, "NativeAchievementToast", "ObserveSoundCall", new[] { "MethodBase", "Object[]" }, "Void", signatures);
MethodSignature(pluginMetadata, "NativeAchievementToast", "BeforeStateSound", new[] { "Object", "MethodBase", "Boolean&" }, "Void", signatures);
MethodSignature(pluginMetadata, "NativeAchievementToast", "AfterStateSound", new[] { "Exception", "Boolean" }, "Exception", signatures);
MethodSignature(pluginMetadata, "NativeAchievementToastSentinel", "OnDestroy", Array.Empty<string>(), "Void", signatures);
MethodSignature(pluginMetadata, "NativeAchievementStep", "CancelForContext", Array.Empty<string>(), "Void", signatures);
foreach (var contract in new[] {
    ("PlaySoundClipStateAction", "Run", new[] { "Boolean" }, "Void"),
    ("PlaySoundClipStateAction", "HandleReady", new[] { "Object" }, "Void"),
    ("SoundManager", "LoadAndPlayClip", new[] { "AssetReference", "SoundPlayClipArgs" }, "Boolean")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " achievement sound diagnostic contract changed"); }
foreach (var (owner, field, type) in new[] {
    ("StateActionImplementation", "<StateAction>k__BackingField", "StateAction"),
    ("VisualController", "m_stateCollection", "WidgetBehaviorStateCollection")
})
    try { if (Field(gameMetadata, owner, field).DecodeSignature(signatures, (object)null) != type) failures.Add(owner + "." + field + " sound diagnostic field type changed"); }
    catch { failures.Add(owner + "." + field + " achievement sound diagnostic field missing"); }
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Initialize"))
        .Contains(("NativeAchievementToast", "Initialize"))
    || !Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Update"))
        .Contains(("NativeAchievementToast", "Update")))
    failures.Add("native achievement toast is not wired into the probe lifecycle");
foreach (string soundField in new[] { "m_isMasterEnabled", "m_isMusicEnabled" })
    if (Field(gameMetadata, "SoundManager", soundField).DecodeSignature(signatures, (object)null) != "Boolean")
        failures.Add("SoundManager::" + soundField + " must stay a Boolean field (lane mute resets it)");
// Lane mute forces exactly these native option names; a rename would silently un-mute test copies.
foreach (string optionName in new[] { "SOUND", "MUSIC", "SOUND_VOLUME", "MUSIC_VOLUME", "AMBIENCE_VOLUME", "DIALOG_VOLUME", "SOUND_EFFECT_VOLUME" })
{
    // Other nested types are also called "Option": require the top-level enum.
    var optionType = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
        .Single(t => gameMetadata.GetString(t.Name) == "Option" && t.GetDeclaringType().IsNil);
    if (!optionType.GetFields().Select(gameMetadata.GetFieldDefinition).Any(f => gameMetadata.GetString(f.Name) == optionName))
        failures.Add("Option::" + optionName + " missing (lane mute)");
}
var directTagMappings = new[] {
    ("COLLECTIBLE", "COLLECTIBLE", "COLLECTIBLE"), ("CARD_SET", "CARD_SET", "CARD_SET"),
    ("CLASS", "CLASS", "CLASS"), ("CARDTYPE", "CARDTYPE", "CARDTYPE"), ("RARITY", "RARITY", "RARITY"),
    ("CARDRACE", "CARDRACE", "CARDRACE"), ("ELITE", "ELITE", "ELITE"), ("FACTION", "FACTION", "FACTION"),
    ("COST", "COST", "COST"), ("ATK", "ATK", "ATK"), ("HEALTH", "HEALTH", "HEALTH"),
    ("DURABILITY", "HEALTH", "DURABILITY"), ("SPELLPOWER", "SPELLPOWER", "SPELLPOWER"),
    ("AFFECTED_BY_SPELL_POWER", "AFFECTED_BY_SPELL_POWER", "AFFECTED_BY_SPELL_POWER"),
    ("BATTLECRY", "BATTLECRY", "BATTLECRY"), ("DEATHRATTLE", "DEATHRATTLE", "DEATHRATTLE"),
    ("SECRET", "SECRET", "SECRET"), ("TAUNT", "TAUNT", "TAUNT"), ("CHARGE", "CHARGE", "CHARGE"),
    ("RUSH", "RUSH", "RUSH"), ("DIVINE_SHIELD", "DIVINE_SHIELD", "DIVINE_SHIELD"),
    ("STEALTH", "STEALTH", "STEALTH"), ("WINDFURY", "WINDFURY", "WINDFURY"),
    ("POISONOUS", "POISONOUS", "POISONOUS"), ("FREEZE", "FREEZE", "FREEZE"),
    ("CANT_ATTACK", "CANT_ATTACK", "CANT_ATTACK"),
    ("CANT_BE_TARGETED_BY_SPELLS", "CANT_BE_TARGETED_BY_SPELLS", "CANT_BE_TARGETED_BY_SPELLS"),
    ("CANT_BE_TARGETED_BY_HERO_POWERS", "CANT_BE_TARGETED_BY_HERO_POWERS", "CANT_BE_TARGETED_BY_HERO_POWERS"),
    ("AURA", "AURA", "AURA"), ("ADJACENT_BUFF", "ADJACENT_BUFF", "ADJACENT_BUFF"),
    ("ENRAGED", "ENRAGED", "ENRAGED"), ("SILENCE", "SILENCE", "SILENCE")
};
foreach (var mapping in directTagMappings)
{
    int nativeValue = EnumValue(gameMetadata, "GAME_TAG", mapping.Item2);
    int engineValue = EnumValue(engineMetadata, "GameTag", mapping.Item3);
    if (mapping.Item1 == "DURABILITY")
    {
        if (nativeValue != EnumValue(gameMetadata, "GAME_TAG", "HEALTH")
            || engineValue != EnumValue(engineMetadata, "GameTag", "DURABILITY"))
            failures.Add("DURABILITY must map weapon-only native HEALTH to engine DURABILITY");
    }
    else if (nativeValue != engineValue) failures.Add(mapping.Item1 + ": native/engine tag values differ");
}
foreach (string tag in new[] { "CHARGE", "COUNTER", "DIVINE_SHIELD", "FREEZE", "SECRET", "SILENCE", "SPELLPOWER", "TAUNT", "WINDFURY" })
    if (EnumValue(gameMetadata, "GAME_TAG", tag) != EnumValue(engineMetadata, "GameTag", tag))
        failures.Add(tag + ": referenced native/engine tag values differ");
foreach (string tag in new[] { "CARD_SET", "FACTION", "TRIGGER_VISUAL", "TECH_LEVEL", "IS_BACON_POOL_MINION" })
    if (EnumValue(gameMetadata, "GAME_TAG", tag) != EnumValue(engineMetadata, "GameTag", tag))
        failures.Add(tag + ": metadata native/engine tag values differ");
if (TryEnumValue(gameMetadata, "GAME_TAG", "DISCARD_CARDS") != null
    || EnumValue(engineMetadata, "GameTag", "DISCARD_CARDS") != 890)
    failures.Add("DISCARD_CARDS availability contract changed");
foreach (string tag in new[] { "AttackVisualType", "DevState" })
    if (TryEnumValue(gameMetadata, "GAME_TAG", tag) != null || TryEnumValue(engineMetadata, "GameTag", tag) == null)
        failures.Add(tag + ": metadata availability contract changed");
if (EnumValue(gameMetadata, "GAME_TAG", "BACON_TRIPLE_UPGRADE_MINION_ID") != 1429
    || TryEnumValue(engineMetadata, "GameTag", "BACON_TRIPLE_UPGRADE_MINION_ID") != null)
    failures.Add("raw metadata tag 1429 availability contract changed");
foreach (var contract in new[] {
    ("GameUtils", "GetCardTagValue", new[] { "String", "GAME_TAG" }, "Int32"),
    ("EntityBase", "GetTag", new[] { "GAME_TAG" }, "Int32"),
    ("EntityBase", "GetTags", Array.Empty<string>(), "TagMap"),
    ("TagMap", "GetMap", Array.Empty<string>(), "Dictionary`2<Int32,Int32>"),
    ("EntityBase", "GetReferencedTag", new[] { "GAME_TAG" }, "Int32"),
    ("DefLoader", "HasLoadedEntityDefs", Array.Empty<string>(), "Boolean"),
    ("DefLoader", "GetEntityDef", new[] { "String" }, "EntityDef"),
    ("CardTextBuilder", "GetDefaultCardName", new[] { "EntityDef" }, "String"),
    ("CardTextBuilder", "GetRawCardName", new[] { "EntityDef" }, "String")
})
{
    var method = MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
    if (method.DecodeSignature(signatures, (object)null).ReturnType != contract.Item4)
        failures.Add(contract.Item1 + "::" + contract.Item2 + " return contract changed");
}
try
{
    MethodSignature(engineMetadata, "PowerHistoryBuilder", "FullEntity",
        new[] { "IPlayable", "Boolean" }, "PowerHistoryFullEntity", signatures);
    MethodSignature(pluginMetadata, "NativeMatch", "SnapshotVisibleTransportTags",
        new[] { "IPlayable" }, "IReadOnlyDictionary`2<Int32,Int32>", signatures);
    MethodSignature(pluginMetadata, "NativeMatch", "ValidateHistoryEntityIdentity",
        new[] { "PowerHistoryEntity" }, "Void", signatures);
    MethodSignature(pluginMetadata, "NativeUIProbe", "Navigate",
        new[] { "Mode" }, "Void", signatures);
    MethodSignature(pluginMetadata, "NativeUIProbe", "get_RewardRetryContextReady",
        Array.Empty<string>(), "Boolean", signatures);
    MethodSignature(pluginMetadata, "NativeUIProjection", "TryGetAuditDefinitionTag",
        new[] { "Boolean", "String", "Int32", "Int32&" }, "Boolean", signatures);
    MethodSignature(pluginMetadata, "ClientBridge", "PatchCopyTask",
        new[] { "Harmony", "Type", "String", "String" }, "Void", signatures);
    MethodSignature(pluginMetadata, "ClientBridge", "PatchAuraRemoval",
        new[] { "Harmony", "Type" }, "Void", signatures);
    foreach (string method in new[] {
        "RequiredProcess", "BeforeSummonCopy", "AfterSummonCopy",
        "BeforeTransformCopy", "AfterTransformCopy"
    }) Method(pluginMetadata, "CopyTransportBridge", method);
    foreach (string method in new[] { "RequiredRemoveInternal", "BeforeRemove", "AfterRemove" })
        Method(pluginMetadata, "AuraTransportBridge", method);
}
catch { failures.Add("compiled transport, copy/aura hook, reward retry, audit definition, or HUB navigation API missing"); }
foreach (string methodName in new[] { "NativeAuditMappings", "NativeMetadataMappings" })
    try { Method(pluginMetadata, "NativeUIProbe", methodName); }
    catch { failures.Add("NativeUIProbe::" + methodName + " compiled mapping missing"); }
try
{
    var guard = MethodSignature(pluginMetadata, "NativeUIProbe", "IsCanonicalDefinition",
        new[] { "EntityDef" }, "Boolean", signatures);
    if (guard.DecodeSignature(signatures, (object)null).ReturnType != "Boolean")
        failures.Add("NativeUIProbe::IsCanonicalDefinition return contract changed");
}
catch { failures.Add("NativeUIProbe::IsCanonicalDefinition compiled guard missing"); }
var localName = Method(pluginMetadata, "ClientBridge", "LocalCardName");
var localNameSignature = localName.DecodeSignature(signatures, (object)null);
if (localNameSignature.ReturnType != "Boolean"
    || !localNameSignature.ParameterTypes.SequenceEqual(new[] { "EntityDef", "String&" })
    || !Parameters(pluginMetadata, localName).Select(parameter => pluginMetadata.GetString(parameter.Name))
        .SequenceEqual(new[] { "__0", "__result" }))
    failures.Add("ClientBridge::LocalCardName: invalid Harmony name prefix signature");
// Held Herald card text: the pinned builder's private instance GetHeraldColossalName(Entity) reads the controller's tag 4534;
// ClientBridge prefixes it to read the card's own tag first (NativeHeraldText).
{
    var original = MethodSignature(gameMetadata, "HeraldCardTextBuilder", "GetHeraldColossalName", new[] { "Entity" }, "String", signatures);
    if ((original.Attributes & MethodAttributes.Static) != 0
        || (original.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Private)
        failures.Add("HeraldCardTextBuilder::GetHeraldColossalName(Entity) must be a private instance method");
    var herald = Method(pluginMetadata, "ClientBridge", "HeraldColossalName");
    var heraldSignature = herald.DecodeSignature(signatures, (object)null);
    if (heraldSignature.ReturnType != "Boolean"
        || !heraldSignature.ParameterTypes.SequenceEqual(new[] { "Entity", "String&" })
        || !Parameters(pluginMetadata, herald).Select(parameter => pluginMetadata.GetString(parameter.Name)).SequenceEqual(new[] { "__0", "__result" }))
        failures.Add("ClientBridge::HeraldColossalName: invalid Harmony name prefix signature");
    // Source-level: the install line patches exactly that overload with this prefix.
    string bridge = File.ReadAllText(Path.Combine(root, "plugin/ClientBridge.cs"));
    if (!bridge.Contains("typeof(HeraldCardTextBuilder), \"GetHeraldColossalName\", nameof(HeraldColossalName), new[] { typeof(Entity) }"))
        failures.Add("ClientBridge no longer registers the HeraldCardTextBuilder card-tag prefix");
    foreach (var contract in new[] { ("EntityBase", "GetTag", new[] { "GAME_TAG" }, "Int32"), ("GameStrings", "Get", new[] { "String" }, "String") })
        MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
    // The Herald keyword tooltip is the second reader of the controller's tag 4534 (Cecil scan of every method: only
    // GetHeraldColossalName, this one, and the OnTagChange comparison). The transpiler needs exactly one `ldc.i4 4534; callvirt` here.
    var tooltip = MethodSignature(gameMetadata, "TooltipPanelManager", "SetupKeywordPanelIfNecessary",
        new[] { "KeywordPanelEntityInfo", "GAME_TAG" }, "Boolean", signatures);
    var tooltipIl = game.GetMethodBody(tooltip.RelativeVirtualAddress).GetILBytes();
    int reads = 0;
    for (int i = 0; i + 5 < tooltipIl.Length; i++)
        if (tooltipIl[i] == 0x20 && tooltipIl[i + 1] == 0xB6 && tooltipIl[i + 2] == 0x11 && tooltipIl[i + 3] == 0 && tooltipIl[i + 4] == 0 && tooltipIl[i + 5] == 0x6F) reads++;
    if (reads != 1) failures.Add("TooltipPanelManager::SetupKeywordPanelIfNecessary: expected exactly one ldc.i4 4534 + callvirt read, found " + reads);
    var tooltipTag = Method(pluginMetadata, "ClientBridge", "HeraldTooltipTag");
    var tooltipTagSignature = tooltipTag.DecodeSignature(signatures, (object)null);
    if (tooltipTagSignature.ReturnType != "Int32" || !tooltipTagSignature.ParameterTypes.SequenceEqual(new[] { "Player", "EntityBase" }))
        failures.Add("ClientBridge::HeraldTooltipTag: invalid replacement signature (Player, EntityBase) -> Int32");
    Method(pluginMetadata, "ClientBridge", "HeraldTooltipTranspiler");
    // A throwing Harmony.Patch must leave the applied flag cleared (the transpiler sets it before Patch returns), or the live check lies.
    if (!bridge.Contains("catch (Exception error) { HeraldTooltipApplied = false; HeraldTooltipStatus = \"patch failed: \""))
        failures.Add("ClientBridge: a failed Herald tooltip patch must clear HeraldTooltipApplied");
    if (!bridge.Contains("typeof(TooltipPanelManager), \"SetupKeywordPanelIfNecessary\"") || !bridge.Contains("nameof(HeraldTooltipTranspiler)"))
        failures.Add("ClientBridge no longer registers the Herald tooltip transpiler");
    Console.WriteLine("PASS HeraldCardTextBuilder card-tag prefix contract");
}
foreach (var contract in new[] {
    ("AssetLoader", "LoadGameObject", new[] { "AssetReference", "GameObjectCallback", "Object", "Boolean", "Boolean" }, "Boolean"),
    ("AssetLoader", "IsRuntimeAssetVariantAvailable", new[] { "AssetReference", "AssetLoadingOptions" }, "Boolean"),
    ("RewardBoxesDisplay", "SetLayer", new[] { "GameLayer" }, "Void"),
    ("RewardBoxesDisplay", "SetRewards", new[] { "List`1<RewardData>", "List`1<RewardData>" }, "Void"),
    ("RewardBoxesDisplay", "AnimateRewards", Array.Empty<string>(), "Void"),
    ("RewardBoxesDisplay", "RegisterDoneCallback", new[] { "Action" }, "Void"),
    // Post-match DETAILED RESULTS: a Done clone on the same PegUI release path, shown like RewardBoxesDisplay.AllDone.
    ("RewardBoxesDisplay", "OnDoneButtonPressed", new[] { "UIEvent" }, "Void"),
    ("NormalButton", "SetText", new[] { "String" }, "Void"),
    ("PegUIElement", "AddEventListener", new[] { "UIEventType", "Handler" }, "Boolean"),
    ("PegUIElement", "ClearEventListeners", Array.Empty<string>(), "Void"),
    ("PegUIElement", "SetEnabled", new[] { "Boolean", "Boolean" }, "Void"),
    ("RenderUtils", "EnableColliders", new[] { "GameObject", "Boolean" }, "Void"),
    ("Spell", "ActivateState", new[] { "SpellStateType" }, "Void"),
    ("GoldRewardData", ".ctor", new[] { "Int64" }, "Void"),
    // GAMEPLAY reward boxes are framed for the end-game layer-19 camera; HUB Box buttons are gated under them.
    ("CameraUtils", "FindFirstByLayerMask", new[] { "LayerMask" }, "Camera"),
    ("Box", "OnButtonPressed", new[] { "UIEvent" }, "Void"),
    // Off-screen/stranded reward boxes fall back to the saved-rewards popup: framing camera input, back-stack cleanup.
    ("PegUI", "AddInputCamera", new[] { "Camera" }, "Void"),
    ("PegUI", "RemoveInputCamera", new[] { "Camera" }, "Void"),
    ("Navigation", "RemoveHandler", new[] { "NavigateBackHandler" }, "Boolean"),
    ("RewardBoxesDisplay", "OnNavigateBack", Array.Empty<string>(), "Boolean"),
    ("RewardBoxesDisplay", "GetPackageData", new[] { "Int32" }, "List`1<RewardPackageData>"),
    // Reward V3 match dust: an Arcane Dust reward box beside gold and the pack.
    ("ArcaneDustRewardData", ".ctor", new[] { "Int32" }, "Void"),
    ("BoosterPackRewardData", ".ctor", new[] { "Int32", "Int32" }, "Void"),
    // Reward watchdog hit test: PegUI's own pick at a moved mouse position, mouse mode only (NativeRewardUI.Probe).
    ("PegUI", "FindHitElement", Array.Empty<string>(), "PegUIElement"),
    ("UniversalInputManager", "IsTouchMode", Array.Empty<string>(), "Boolean"),
    ("EndGameScreen", "Get", Array.Empty<string>(), "EndGameScreen")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch
    {
        var owner = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
            .Single(typeDef => gameMetadata.GetString(typeDef.Name) == contract.Item1);
        string actual = string.Join(" | ", owner.GetMethods().Select(gameMetadata.GetMethodDefinition)
            .Where(method => gameMetadata.GetString(method.Name) == contract.Item2)
            .Select(method => { var signature = method.DecodeSignature(signatures, (object)null);
                return signature.ReturnType + "(" + string.Join(",", signature.ParameterTypes) + ")"; }));
        failures.Add(contract.Item1 + "::" + contract.Item2 + " native reward contract changed: " + actual);
    }
foreach (var contract in new[] {
    ("GameObjectCallback", "Invoke", new[] { "AssetReference", "GameObject", "Object" }, "Void"),
    ("AssetReference", "op_Implicit", new[] { "String" }, "AssetReference"),
    // DETAILED RESULTS label fit (NativeRewardUI.FitLabel): UberText lives outside Assembly-CSharp; pinned by its call sites.
    ("UberText", "UpdateNow", new[] { "Boolean" }, "Void"),
    ("UberText", "set_ResizeToFit", new[] { "Boolean" }, "Void"),
    ("UberText", "set_WordWrap", new[] { "Boolean" }, "Void")
})
    try { MemberReferenceSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " external native reward contract changed"); }
try
{
    if (Field(pluginMetadata, "LocalProfileData", "PendingRewardPresentationId").DecodeSignature(signatures, (object)null) != "String")
        failures.Add("LocalProfileData::PendingRewardPresentationId compiled type changed");
    MethodSignature(pluginMetadata, "LocalProfile", "get_PendingRewardPresentation", Array.Empty<string>(), "LocalMatchRecord", signatures);
    MethodSignature(pluginMetadata, "LocalProfile", "AcknowledgeRewardPresentation", new[] { "String" }, "Boolean", signatures);
    MethodSignature(pluginMetadata, "NativeRewardUI", "Update", Array.Empty<string>(), "Void", signatures);
}
catch { failures.Add("compiled durable reward presentation API missing"); }
foreach (var contract in new[] {
    ("CollectionDeckBoxVisual", "OnDeleteButtonConfirmationResponse", new[] { "Response", "Object" }, "Void"),
    ("DeckOptionsMenu", "OnDeleteButtonConfirmationResponse", new[] { "Response", "Object" }, "Void"),
    ("CollectionDeckTray", "OnBackOutOfDeckContentsImpl", new[] { "Boolean" }, "Boolean"),
    ("DialogManager", "add_OnDialogHidden", new[] { "Action" }, "Void"),
    ("DialogManager", "remove_OnDialogHidden", new[] { "Action" }, "Void"),
    ("DialogBase", "AddHideListener", new[] { "HideCallback" }, "Void"),
    ("AlertPopup", "GetInfo", Array.Empty<string>(), "PopupInfo"),
    ("CacheCollection", "get_DeckReordering", Array.Empty<string>(), "Boolean"),
    ("CacheCollection", "set_DeckReordering", new[] { "Boolean" }, "Void"),
    ("DeckTrayDeckListContent", "get_CanDragToReorderDecks", Array.Empty<string>(), "Boolean")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " delete/reorder contract changed"); }
// Flip All (NativePackFlip) and mass opening: hidden cards, Done spot, async widgets and full-batch feed.
foreach (var contract in new[] {
    ("PackOpening", "OnFakeBoosterOpened", Array.Empty<string>(), "IEnumerator"),
    ("PackOpeningDirector", "FinishMassPackOpen", Array.Empty<string>(), "Void"),
    ("PackOpening", "IsMassPackOpenable", new[] { "UnopenedPack" }, "Boolean"),
    ("PackOpeningDirector", "SetNumPacksOpened", new[] { "Int32" }, "Void"),
    ("PackOpeningCard", "ForceReveal", new[] { "Boolean" }, "Void"), ("PackOpeningCard", "IsReady", Array.Empty<string>(), "Boolean"),
    ("PackOpeningCard", "IsRevealEnabled", Array.Empty<string>(), "Boolean"), ("PackOpeningCard", "IsInputEnabled", Array.Empty<string>(), "Boolean"),
    ("PackOpeningCard", "IsRevealed", Array.Empty<string>(), "Boolean")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " flip-all contract changed"); }
foreach (var contract in new[] {
    ("PackOpeningDirector", "m_hiddenCards", "HiddenCards"), ("HiddenCards", "m_cards", "List`1<PackOpeningCard>"),
    ("PackOpeningDirector", "m_massPackOpeningSummary", "MassPackOpeningSummary"),
    ("PackOpeningDirector", "m_massPackOpeningHighlights", "MassPackOpeningHighlights"),
    ("MassPackOpeningSummary", "m_cards", "List`1<BoosterCard>"), ("MassPackOpeningSummary", "m_numPacksOpened", "Int32"),
    ("PackOpening", "m_centerPack", "GameObject"), ("PackOpening", "m_lastOpenedBoosterId", "Int32"),
    ("PackOpening", "m_packOpeningId", "Int32"), ("PackOpening", "m_autoOpenPending", "Boolean"),
    ("PackOpening", "m_fakeBoosterCards", "List`1<BoosterCard>"),
    ("PackOpening", "m_BackButton", "UIBButton"), ("PackOpening", "m_Bones", "PackOpeningBones"), ("PackOpeningBones", "m_DoneButton", "Transform")
})
    try { if (Field(gameMetadata, contract.Item1, contract.Item2).DecodeSignature(signatures, (object)null) != contract.Item3) failures.Add(contract.Item1 + "::" + contract.Item2 + " flip-all field changed"); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " flip-all field missing"); }
foreach (var contract in new[] {
    ("RewardBoxesDisplay", "m_DoneButton", "NormalButton"), ("NormalButton", "m_button", "GameObject"),
    ("RewardBoxesDisplay", "m_RewardSet", "RewardSet"), ("RewardSet", "m_RewardDust", "GameObject"),
    ("DialogManager", "m_currentDialog", "DialogBase"), ("DeckOptionsMenu", "m_deck", "CollectionDeck"),
    // Reward watchdog and HUB gate: box instances, revealed reward actors, queued presentation popups, input cameras.
    ("RewardBoxesDisplay", "m_rewardPackageInstances", "List`1<GameObject>"), ("RewardBoxesDisplay", "m_RewardObjects", "GameObject[]"),
    ("DialogManager", "m_dialogRequests", "Queue`1<DialogRequest>"), ("PegUI", "m_UICams", "List`1<Camera>"),
    ("DeckTrayDeckListContent", "m_traySections", "List`1<TraySection>"),
    ("DeckTrayDeckListContent", "m_deckOptionsMenu", "DeckOptionsMenu"),
    // GAMEPLAY reward boxes: the end-game continue hitbox and prompt are switched off under them; the watchdog
    // hit test moves the input manager's mouse; the compact card's cancel icon is hidden.
    ("EndGameScreen", "m_hitbox", "PegUIElement"), ("EndGameScreen", "m_continueText", "UberText"),
    ("UniversalInputManager", "m_mousePosition", "Vector3"),
    ("AlertPopup", "m_cancelButton", "UIBButton"),
    // Finding Opponent Cancel plate: retail disabled look (face-down flip) and the test-control report.
    ("TransitionPopup", "m_cancelButton", "UIBButton"), ("UIBButton", "m_RootObject", "GameObject"),
    ("UIBButton", "m_DisabledRotation", "Vector3"),
    ("AlertPopup", "m_buttonIconsSet1", "List`1<GameObject>"), ("AlertPopup", "m_buttonIconsSet2", "List`1<GameObject>")
})
{
    var field = Field(gameMetadata, contract.Item1, contract.Item2);
    if (field.DecodeSignature(signatures, (object)null) != contract.Item3)
        failures.Add(contract.Item1 + "::" + contract.Item2 + " owner field changed: " + field.DecodeSignature(signatures, (object)null));
}
// Per-deck cosmetics (card back, hero skin, random-hero toggle) saved with personal decks.
foreach (var contract in new[] {
    ("CollectionDeck", "CardBackID", "Nullable`1<Int32>"), ("CollectionDeck", "HeroOverridden", "Boolean"),
    ("CollectionDeck", "RandomHeroUseFavorite", "Boolean")
})
    if (Field(gameMetadata, contract.Item1, contract.Item2).DecodeSignature(signatures, (object)null) != contract.Item3)
        failures.Add(contract.Item1 + "::" + contract.Item2 + " deck cosmetics field changed");
foreach (var contract in new[] {
    ("CosmeticCoinManager", "RequestSetFavoriteCosmeticCoin", new[] { "Int32", "Boolean" }, "Void"),
    ("NetCache", "ProcessNewFavoriteCoin", new[] { "Int32", "Boolean" }, "Void"),
    ("CosmeticCoinManager", "GetCoinIdFromCoinCard", new[] { "String" }, "Int32"),
    ("CardBackManager", "get_TheRandomCardBackID", Array.Empty<string>(), "Int32"),
    ("CollectionDeck", "get_HeroCardID", Array.Empty<string>(), "String"),
    ("CollectionDeck", "set_HeroCardID", new[] { "String" }, "Void"),
    ("DeckHeader", "get_CardBack", Array.Empty<string>(), "Nullable`1<Int32>"),
    ("DeckHeader", "set_HeroOverridden", new[] { "Boolean" }, "Void"),
    ("DeckHeader", "set_RandomHeroUseFavorite", new[] { "Boolean" }, "Void")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " deck cosmetics contract changed"); }
foreach (string owner in new[] { "CollectionDeckBoxVisual", "DeckOptionsMenu" })
    if ((Method(gameMetadata, owner, "OnDeleteButtonConfirmationResponse").Attributes & MethodAttributes.MemberAccessMask)
        != MethodAttributes.Private) failures.Add(owner + " delete response is no longer private");
foreach (var contract in new[] {
    ("Network", "CraftingTransaction", new[] { "CraftingPendingTransaction", "Int32", "Int32", "Int32", "Int32", "Int32" }, "Void"),
    ("CraftingManager", "TellServerAboutWhatUserDid", Array.Empty<string>(), "Void"),
    ("CollectionManager", "OnMassDisenchantResponse", Array.Empty<string>(), "Void"),
    ("MassDisenchant", "BlockUI", new[] { "Boolean" }, "Void"),
    ("CollectionDeck", "MarkNetworkContentsLoaded", Array.Empty<string>(), "Void"),
    ("CollectionDeck", "InsertSlotWithCard", Variant(2, "String", "TAG_PREMIUM", "Boolean", "Int32"), "CollectionDeckSlot"),
    ("CollectionDeck", "GetAllSideboards", Array.Empty<string>(), "Dictionary`2<String,SideboardDeck>"),
    ("CollectionDeckTray", "GetDecksContent", Array.Empty<string>(), "DeckTrayDeckListContent"),
    ("DeckTrayDeckListContent", "RefreshMissingCardIndicators", Array.Empty<string>(), "Void"),
    ("CraftingManager", "ResetUnCommitedArcaneDustChanges", Array.Empty<string>(), "Void"),
    // Collection seen state and dust frame (NativeCollectionStatus): native marks seen, then acknowledges once.
    ("CollectionManager", "MarkAllInstancesAsSeen", Variant(2, "String", "TAG_PREMIUM"), "Void"),
    ("Network", "AckCardSeenBefore", new[] { "Int32", "TAG_PREMIUM" }, "Void"),
    ("GameUtils", "TranslateDbIdToCardId", new[] { "Int32", "Boolean" }, "String"),
    ("BnetBar", "ToggleActive", new[] { "Boolean" }, "Void"),
    ("BnetBar", "RefreshCurrency", Array.Empty<string>(), "Void"),
    ("BnetBar", "TryGetRelevantCurrencyFrame", new[] { "CurrencyType", "CurrencyFrame&" }, "Boolean"),
    // HUB / Shop gold and Collection dust frames read CurrencyManager caches the plugin fills (NativeShop.LocalCurrency).
    ("CurrencyFrame", "GetVisibleCurrencies", Array.Empty<string>(), "IEnumerable`1<CurrencyType>"),
    ("CurrencyManager", "GetCurrencyCache", new[] { "CurrencyType" }, "CurrencyCache"),
    ("CurrencyManager", "UpdateWallet", new[] { "CurrencyType" }, "Void"),
    ("CurrencyCache", "UpdateBalance", new[] { "Int64" }, "Void"),
    ("CurrencyCache", "IsCached", Array.Empty<string>(), "Boolean"),
    ("WalletDataModel", "get_AllowRealMoneyPurchases", Array.Empty<string>(), "Boolean"),
    ("WalletDataModel", "set_AllowRealMoneyPurchases", new[] { "Boolean" }, "Void")
})
    MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures);
if (Field(gameMetadata, "BnetBar", "m_isLoggedIn").DecodeSignature(signatures, (object)null) != "Boolean")
    failures.Add("BnetBar login layout flag changed");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Update")).Contains(("NativeCollectionStatus", "Update")))
    failures.Add("Bottom currency bar lost its per-frame scene check");
if (Field(gameMetadata, "CurrencyManager", "m_walletDataModel").DecodeSignature(signatures, (object)null) != "WalletDataModel")
    failures.Add("CurrencyManager wallet model field changed");
// Retail picks the bar currencies per scene (HUB gold, Collection dust) unless an open store chooses them.
if (!Calls(game, gameMetadata, Method(gameMetadata, "CurrencyFrame", "GetVisibleCurrencies")).Contains(("IStore", "GetVisibleCurrencies")))
    failures.Add("CurrencyFrame::GetVisibleCurrencies no longer asks the open store");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeCollectionStatus", "Tick")).Contains(("NativeShop", "RefreshGold")))
    failures.Add("Currency bar no longer publishes gold when it appears");
foreach (string refresh in new[] { "RefreshDust", "RefreshGold" })
    if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeShop", "WalletUpdate")).Contains(("NativeShop", refresh)))
        failures.Add("NativeShop wallet update lost its per-frame " + refresh);
if (!Calls(game, gameMetadata, Method(gameMetadata, "CollectionManager", "MarkAllInstancesAsSeen")).Contains(("Network", "AckCardSeenBefore")))
    failures.Add("CollectionManager::MarkAllInstancesAsSeen no longer acknowledges through Network::AckCardSeenBefore");
foreach (string field in new[] { "m_pendingClientTransaction", "m_pendingServerTransaction" })
    if (Field(gameMetadata, "CraftingManager", field).DecodeSignature(signatures, (object)null) != "CraftingPendingTransaction")
        failures.Add("Crafting pending-state field changed: " + field);
foreach (string field in new[] { "NormalCreateCount", "NormalDisenchantCount", "GoldenCreateCount", "GoldenDisenchantCount",
    "GoldenUpgradeFromNormalCount", "GoldenUpgradeFromNothingCount", "SignatureDisenchantCount", "DiamondDisenchantCount" })
    if (Field(gameMetadata, "CraftingPendingTransaction", field).DecodeSignature(signatures, (object)null) != "Int32")
        failures.Add("Crafting batch counter changed: " + field);
// TryReadBatch maps the premium counters to TAG_PREMIUM by index, and BeforeClose writes Premium on the pending transaction.
foreach (var premium in new[] { ("NORMAL", 0), ("GOLDEN", 1), ("DIAMOND", 2), ("SIGNATURE", 3) })
    if (EnumValue(gameMetadata, "TAG_PREMIUM", premium.Item1) != premium.Item2)
        failures.Add("TAG_PREMIUM." + premium.Item1 + " is no longer " + premium.Item2);
if (Field(gameMetadata, "CraftingPendingTransaction", "Premium").DecodeSignature(signatures, (object)null) != "TAG_PREMIUM")
    failures.Add("CraftingPendingTransaction premium field changed");
MethodSignature(pluginMetadata, "NativeCrafting", "CloseFailed", new[] { "CraftingManager", "Exception" }, "Exception", signatures);
MethodSignature(pluginMetadata, "LocalProfile", "Settle", new[] { "String", "String", "Int32", "Boolean", "LocalRewardFacts", "Nullable`1<Double>", "Nullable`1<Boolean>", "LocalAchievementMatchEvidence", "LocalPetXpCounts", "LocalMatchCardStats" }, "LocalMatchRecord", signatures);
MethodSignature(pluginMetadata, "NativeCrafting", "SettlementDust", new[] { "LocalProfile" }, "Void", signatures);
MethodSignature(pluginMetadata, "NativeCrafting", "CraftingLogin", new[] { "IEnumerable`1<CodeInstruction>", "MethodBase" },
    "IEnumerable`1<CodeInstruction>", signatures);
foreach (var target in new[] { ("CreateButton", "OnRelease", 1), ("DisenchantButton", "OnRelease", 1),
    ("CraftingUI", "UpdateCraftingButtonsAndSoulboundText", 3) })
{
    var method = MethodSignature(gameMetadata, target.Item1, target.Item2, Array.Empty<string>(), "Void", signatures);
    int count = Calls(game, gameMetadata, method).Count(call => call == ("Network", "IsLoggedIn"));
    if (count != target.Item3) failures.Add(target.Item1 + "::" + target.Item2 + " crafting login call sites changed: " + count);
}
// ClassicTransaction keeps Classic (VAN_*) pending transactions on their shown card ID instead of Legacy counterparts,
// and ClassicDisenchantCount exposes craftable Normal Classic duplicates to Mass Disenchant without lighting up for premiums.
MethodSignature(pluginMetadata, "NativeCrafting", "ClassicTransaction", new[] { "IEnumerable`1<CodeInstruction>", "MethodBase" },
    "IEnumerable`1<CodeInstruction>", signatures);
MethodSignature(pluginMetadata, "NativeCrafting", "RedirectClassicTransaction", new[] { "String" }, "Boolean", signatures);
MethodSignature(pluginMetadata, "NativeCrafting", "ClassicDisenchantCount", new[] { "CollectibleCard", "Int32&" }, "Void", signatures);
var isClassicById = MethodHandleSignature(gameMetadata, "GameUtils", "IsClassicCard", new[] { "String" }, "Boolean", signatures);
foreach (var target in new[] { ("CraftingManager", "SetupActor"), ("CraftingManager", "SwitchPremiumView"),
    ("CraftingManager", "IsPendingTransactionForCard") })
{
    var method = Method(gameMetadata, target.Item1, target.Item2);
    int count = CallHandles(game, method).Count(handle => handle == isClassicById);
    if (count != 1) failures.Add(target.Item1 + "::" + target.Item2 + " classic transaction IsClassicCard(String) call sites changed: " + count);
}
MethodSignature(gameMetadata, "CollectibleCard", "get_DisenchantCount", Array.Empty<string>(), "Int32", signatures);
// MissingCardSet replaces exactly these native reads of a CardSet record that is null offline for timing-only sets.
MethodSignature(pluginMetadata, "NativeCrafting", "MissingCardSet", new[] { "IEnumerable`1<CodeInstruction>" },
    "IEnumerable`1<CodeInstruction>", signatures);
MethodSignature(pluginMetadata, "NativeCrafting", "FeaturedCardSet", new[] { "CardSetDbfRecord" }, "Boolean", signatures);
MethodSignature(pluginMetadata, "NativeCrafting", "CoreCardSet", new[] { "CardSetDbfRecord" }, "Boolean", signatures);
{
    var soulbound = Calls(game, gameMetadata, MethodSignature(gameMetadata, "CraftingUI", "UpdateCraftingButtonsAndSoulboundText",
        Array.Empty<string>(), "Void", signatures)).ToList();
    foreach (var call in new[] { ("GameDbfIndex", "GetCardSet"), ("CardSetDbfRecord", "get_IsFeaturedCardSet"), ("CardSetDbfRecord", "get_IsCoreCardSet") })
        if (soulbound.Count(found => found == call) != 1)
            failures.Add("CraftingUI soulbound card-set call sites changed: " + call.Item1 + "::" + call.Item2);
    MethodSignature(gameMetadata, "CraftingManager", "GetShownCardInfo", hasVariant ? new[] { "EntityDef&", "TAG_PREMIUM&", "Int32&" } : new[] { "EntityDef&", "TAG_PREMIUM&" }, "Boolean", signatures);
}
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "SaveLocalDraft"))
    .Contains(("NativeUIProbe", "IsUnrestoredCraftingRecipe")))
    failures.Add("Saved-deck hook lost its crafting reconciliation guard.");
// Check every policy path against the pinned client, without loading Unity.
MethodSignature(gameMetadata, "PackOpeningButton", "SetPackCount", new[] { "Int32" }, "Void", signatures);
MethodSignature(gameMetadata, "BoxMenuButton", "SetText", new[] { "String" }, "Void", signatures);
MethodSignature(gameMetadata, "BoxMenuButton", "GetText", Array.Empty<string>(), "String", signatures);
MethodSignature(gameMetadata, "TooltipZone", "ShowBoxTooltip", new[] { "String", "String", "Int32" }, "Void", signatures);
MethodSignature(gameMetadata, "BoxDrawer", "GetDrawerMesh", Array.Empty<string>(), "Renderer", signatures);
foreach (string caller in new[] { "ConfigureHomeButtons", "PublishBoosters" })
    if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", caller)).Contains(("NativeHomeUI", "RefreshDrawer")))
        failures.Add(caller + ": home badge refresh missing");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeHiddenEntries", "Apply")).Contains(("NativeHomeUI", "DisableMode")))
    failures.Add("Home policy no longer restores disabled native mode faces");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeHiddenEntries", "Apply")).Contains(("NativeHomeUI", "ApplyModePolicy")))
    failures.Add("Home policy no longer relabels/reorders the disabled mode faces");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeHiddenEntries", "Apply")).Contains(("NativeHomeUI", "HideJournalLabels")))
    failures.Add("Home refresh policy no longer hides detached Journal labels");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Update")).Contains(("NativeHomeUI", "UpdateJournal")))
    failures.Add("Home update lost its late-bound Journal enforcement and diagnostics");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "LocalHubStart")).Contains(("NativeHomeUI", "BeginHub")))
    failures.Add("HUB load no longer resets Journal diagnostics");
// Native format picker, match formats, medals and results.
foreach (var contract in new[] {
    ("DeckPickerTrayDisplay", "SwitchFormatTypeAndRankedPlayMode", new[] { "VisualsFormatType" }, "Void"),
    ("SwitchFormatButton", "UpdateIcon", Array.Empty<string>(), "Void"),
    ("DeckPickerTrayDisplay", "OnFormatTypePickerPopupEvent", new[] { "String" }, "Void"),
    ("DeckPickerTrayDisplay", "ShowFormatTypePickerPopup", Array.Empty<string>(), "Void"),
    ("DeckPickerTrayDisplay", "get_IsModeSwitchShowing", Array.Empty<string>(), "Boolean"),
    ("GameUtils", "GetStandardSets", Array.Empty<string>(), "TAG_CARD_SET[]"),
    ("GameUtils", "GetAllWildPlayableSets", Array.Empty<string>(), "TAG_CARD_SET[]"),
    ("GameUtils", "GetCardSetFormat", new[] { "TAG_CARD_SET" }, "FormatType"),
    ("GameUtils", "IsFormatPlayable", new[] { "VisualsFormatType" }, "Boolean"),
    ("CacheGames", "set_RankedStandard", new[] { "Boolean" }, "Void"),
    ("CacheGames", "set_RankedWild", new[] { "Boolean" }, "Void"),
    ("CacheGames", "set_Casual", new[] { "Boolean" }, "Void"),
    ("MedalInfoTranslator", "GetCurrentMedal", new[] { "FormatType" }, "TranslatedMedalInfo"),
    ("MedalInfoTranslator", "GetChangeType", new[] { "FormatType" }, "RankChangeType"),
    ("RankChangeTwoScoop_NEW", "Initialize", new[] { "MedalInfoTranslator", "FormatType", "Action" }, "Void"),
    ("PegUIElement", "SetEnabled", new[] { "UIEventType", "Boolean" }, "Void"),
    ("PegUIElement", "SetEnabled", new[] { "Boolean", "Boolean" }, "Void"),
    ("PegUIElement", "IsEnabled", Array.Empty<string>(), "Boolean"),
    ("UIBButton", "Flip", new[] { "Boolean", "Boolean" }, "Void"),
    ("Clickable", "get_Active", Array.Empty<string>(), "Boolean"),
    ("Clickable", "set_Active", new[] { "Boolean" }, "Void"),
    ("PegUIElement", "AddEventListener", new[] { "UIEventType", "Handler" }, "Boolean"),
    ("NotificationManager", "CreatePopupText",
        new[] { "UserAttentionBlocker", "Vector3", "Vector3", "String", "Boolean", "PopupTextType" }, "Notification"),
    ("NotificationManager", "DestroyNotificationNowWithNoAnim", new[] { "Notification" }, "Void"),
    ("Notification", "ShowPopUpArrow", new[] { "PopUpArrowDirection" }, "Void"),
    ("OverlayUI", "GetRelativePosition", new[] { "Vector3", "Camera", "Transform", "Single" }, "Vector3"),
    ("TutorialEntity", "GetTextScale", Array.Empty<string>(), "Vector3"),
    ("WidgetBehaviorStateCollection", "get_States", Array.Empty<string>(), "IList`1<WidgetBehaviorState>"),
    ("WidgetBehaviorState", "get_Actions", Array.Empty<string>(), "IEnumerable`1<StateAction>"),
    ("StateAction", "get_Type", Array.Empty<string>(), "ActionType"),
    ("StateAction", "GetString", new[] { "Int32" }, "String")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " Standard format contract changed"); }
// Several types are named Options: resolve the global one (as the hook table does) before checking signatures.
foreach (var contract in new[] {
    ("SetFormatType", new[] { "FormatType" }, "Void"), ("GetFormatType", Array.Empty<string>(), "FormatType"),
    ("SetInRankedPlayMode", new[] { "Boolean" }, "Void"), ("GetInRankedPlayMode", Array.Empty<string>(), "Boolean")
})
    try
    {
        var signature = Method(gameMetadata, "Options", contract.Item1).DecodeSignature(signatures, (object)null);
        if (!signature.ParameterTypes.SequenceEqual(contract.Item2) || signature.ReturnType != contract.Item3)
            failures.Add("Options::" + contract.Item1 + " Standard format contract changed");
    }
    catch { failures.Add("Options::" + contract.Item1 + " Standard format contract missing"); }
foreach (var contract in new[] {
    ("DeckPickerTrayDisplay", "m_formatTypePickerWidget", "Widget"), ("DeckPickerTrayDisplay", "m_switchFormatButton", "SwitchFormatButton"),
    ("SwitchFormatButton", "m_buttonRenderer", "MeshRenderer"), ("SwitchFormatButton", "m_visualsFormatType", "VisualsFormatType"),
    ("Clickable", "m_stateCollection", "WidgetBehaviorStateCollection"), ("GameMgr", "m_nextFormatType", "FormatType"),
    ("Clickable", "m_boundsCollider", "Collider"), ("Clickable", "m_geometryColliders", "List`1<Collider>")
})
    try
    {
        var field = Field(gameMetadata, contract.Item1, contract.Item2);
        if (field.DecodeSignature(signatures, (object)null) != contract.Item3)
            failures.Add(contract.Item1 + "::" + contract.Item2 + " Standard format field changed: " + field.DecodeSignature(signatures, (object)null));
    }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " Standard format field missing"); }
if (TryEnumValue(gameMetadata, "FormatType", "FT_STANDARD") != 2 || TryEnumValue(gameMetadata, "FormatType", "FT_WILD") != 1
    || TryEnumValue(gameMetadata, "Option", "IN_RANKED_PLAY_MODE") == null || TryEnumValue(gameMetadata, "VisualsFormatType", "VFT_STANDARD") == null
    || TryEnumValue(gameMetadata, "VisualsFormatType", "VFT_CASUAL") == null)
    failures.Add("Standard format enum contract changed (FT_STANDARD/FT_WILD/IN_RANKED_PLAY_MODE/VFT_STANDARD)");
// Live 2026-10-25: the material-only grey was invisible; locked picker buttons use the native inactive Clickable state.
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeFormatLock", "Lock")).Contains(("NativeFormatLock", "Grey")))
    failures.Add("Format picker lock no longer greys the locked button art");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Update")).Contains(("NativeFormatLock", "Update")))
    failures.Add("Probe update no longer runs the format picker lock");
// Live 2026-10-25 (B1): new-deck cosmetic presses; every tray write path binds the tray to the edited deck first.
foreach (var contract in new[] {
    ("DeckTrayCardBackContent", "AnimateInCardBack", new[] { "Int32", "GameObject" }, "Boolean"),
    ("DeckTrayCardBackContent", "UpdateCardBack", new[] { "Int32", "Boolean", "GameObject" }, "Void"),
    ("DeckTrayCardBackContent", "ToggleFavoritesOnly", new[] { "Boolean" }, "Void"),
    ("DeckTrayCardBackContent", "RemoveCardBack", Array.Empty<string>(), "Void"),
    ("DeckTrayCardBackContent", "GrabCardBack", Array.Empty<string>(), "Void"),
    ("DeckTrayCardBackContent", "PreAnimateContentEntrance", Array.Empty<string>(), "Boolean"),
    ("DeckTrayCosmeticCoinContent", "AnimateInCosmeticCoin", new[] { "Actor" }, "Void"),
    ("DeckTrayCosmeticCoinContent", "UpdateCosmeticCoin", new[] { "Int32", "Boolean", "Actor" }, "Void"),
    ("DeckTrayCosmeticCoinContent", "ToggleFavoritesOnly", new[] { "Boolean" }, "Void"),
    ("DeckTrayCosmeticCoinContent", "RemoveCosmeticCoin", Array.Empty<string>(), "Void"),
    ("DeckTrayCosmeticCoinContent", "GrabCosmeticCoin", Array.Empty<string>(), "Void"),
    ("CollectionDeckTray", "AnimateInCosmeticCoin", new[] { "Actor" }, "Void"),
    ("DeckTrayHeroSkinContent", "AnimateInHeroSkin", new[] { "Actor" }, "Void"),
    ("DeckTrayHeroSkinContent", "UpdateHeroSkin", new[] { "String", "TAG_PREMIUM", "Boolean", "Actor" }, "Void"),
    ("DeckTrayHeroSkinContent", "ToggleFavoritesOnly", new[] { "Boolean" }, "Void"),
    ("DeckTrayHeroSkinContent", "RemoveHeroSkin", Array.Empty<string>(), "Void"),
    ("DeckTrayHeroSkinContent", "GrabHeroSkin", Array.Empty<string>(), "Void"),
    ("DeckTrayHeroSkinContent", "PreAnimateContentEntrance", Array.Empty<string>(), "Boolean"),
    ("CollectionManager", "IsInEditMode", Array.Empty<string>(), "Boolean"),
    ("CollectionManager", "GetEditedDeck", Array.Empty<string>(), "CollectionDeck")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " cosmetic tray binding contract changed"); }
foreach (string tray in new[] { "DeckTrayCardBackContent", "DeckTrayHeroSkinContent", "DeckTrayCosmeticCoinContent" })
    try
    {
        if (Field(gameMetadata, tray, "m_currentDeck").DecodeSignature(signatures, (object)null) != "CollectionDeck")
            failures.Add(tray + "::m_currentDeck type changed");
    }
    catch { failures.Add(tray + "::m_currentDeck missing"); }
if (!Calls(game, gameMetadata, Method(gameMetadata, "CollectionCardVisual", "OnRelease"))
    .Contains(("CollectionDeckTray", "AnimateInCosmeticCoin")))
    failures.Add("Collection coin left-click no longer reaches native tray assignment");
foreach (var contract in new[] {
    ("CosmeticCoinDbfRecord", "get_CardRecord", Array.Empty<string>(), "CardDbfRecord"),
    ("CardDataModel", "set_CardId", new[] { "String" }, "Void"),
    ("CoinPreview", "EnterPreviewWhenReady", new[] { "CardDataModel", "Int32", "Transform" }, "Void")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " coin preview binding changed"); }
// Live 2026-10-25 (B2): test control maps the human's cosmetic hero skin through these NativeMatch fields by name.
foreach (string field in new[] { "cosmeticHero", "cosmeticBaseHero", "npcProfile", "opponentDeck" })
    try { Field(pluginMetadata, "NativeMatch", field); }
    catch { failures.Add("Test-control presentation field missing: NativeMatch::" + field); }
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Initialize")).Contains(("NativeUIProbe", "InitializeCosmeticTrayBinding")))
    failures.Add("Probe initialization no longer binds the cosmetic trays");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "BindCosmeticTray")).Contains(("NativeUIProbe", "BindTrayDeck")))
    failures.Add("Cosmetic tray binding lost its shared rule");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Initialize")).Contains(("NativeFormatLock", "Initialize")))
    failures.Add("Probe initialization no longer installs the Standard format lock");
// HubTheme (main-menu themes): dressing state, re-dress calls and the per-call timings gate.
if (Field(gameMetadata, "Box", "m_eventBoxDressingActive").DecodeSignature(signatures, (object)null) != "Boolean")
    failures.Add("Box dressing state field changed");
MethodSignature(gameMetadata, "Box", "UpdateEventBoxDressingWithConfig", Array.Empty<string>(), "Void", signatures);
MethodSignature(gameMetadata, "Box", "HideEventBoxDressing", Array.Empty<string>(), "Void", signatures);
MethodSignature(gameMetadata, "Box", "ShowEventBoxDressing", Array.Empty<string>(), "Void", signatures);
MethodSignature(gameMetadata, "Box", "ApplyBoxDressingMaterials", new[] { "BoxDressingMaterials" }, "Void", signatures);
MethodSignature(gameMetadata, "BoxDressingManager", "GetCurrentBoxDressing", Array.Empty<string>(), "BoxDressingDbfRecord", signatures);
MethodSignature(gameMetadata, "EventTimingManager", "get_HasReceivedEventTimingsFromServer", Array.Empty<string>(), "Boolean", signatures);
MethodSignature(gameMetadata, "EventTimingManager", "set_HasReceivedEventTimingsFromServer", new[] { "Boolean" }, "Void", signatures);
// Theme/board shop tiles: a DRAFT bundle item becomes an ARENA_TICKET reward (pinned RewardFactory); tiles are renamed in place.
MethodSignature(gameMetadata, "ProductDataModel", "set_Name", new[] { "String" }, "Void", signatures);
if (TryEnumValue(gameMetadata, "RewardItemType", "ARENA_TICKET") != 6) failures.Add("RewardItemType.ARENA_TICKET changed");
MethodSignature(gameMetadata, "Box", "GetOldJournalButton", Array.Empty<string>(), "JournalButton", signatures);
MethodSignature(gameMetadata, "WidgetInstance", "get_Widget", Array.Empty<string>(), "WidgetTemplate", signatures);
if (Field(gameMetadata, "Box", "m_journalButtonWidget").DecodeSignature(signatures, (object)null) != "Widget")
    failures.Add("Journal widget host type changed");
foreach (string field in new[] { "m_storeText", "m_storeClosedText" })
    if (Field(gameMetadata, "StoreButton", field).DecodeSignature(signatures, (object)null) != "UberText")
        failures.Add("Native Store text mesh type changed: " + field);
// NativeTierRewardCaption gates centring, and NativeTierRewardStep the player wait, on these private display fields.
foreach (var (field, type) in new[] { ("m_isAnimating", "Boolean"), ("m_isHidePending", "Boolean"), ("m_numAnimationsRemaining", "Int32") })
    if (Field(gameMetadata, "RankedRewardDisplay", field).DecodeSignature(signatures, (object)null) != type)
        failures.Add("RankedRewardDisplay state field changed: " + field);
string hiddenPolicy = File.ReadAllText(Path.Combine(root, "plugin/NativeHiddenEntries.cs"));
var hiddenRows = Regex.Matches(hiddenPolicy, "new Entry\\(\"[^\"]+\", \"([^\"]+)\", \"[^\"]+\", \"[^\"]+\", \"([^\"]+)\"");
foreach (Match row in hiddenRows)
{
    foreach (string target in row.Groups[1].Value.Split('|'))
    {
        try
        {
            string[] parts = target.Split('.');
            int member = parts.Length - 1;
            TypeDefinition owner = default;
            for (; member > 0; member--)
            {
                string name = string.Join(".", parts.Take(member));
                var candidates = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
                    .Where(type => (gameMetadata.GetString(type.Namespace) + "." + gameMetadata.GetString(type.Name)).TrimStart('.') == name).ToArray();
                if (candidates.Length == 1) { owner = candidates[0]; break; }
            }
            if (member == 0) throw new Exception("owner missing");
            foreach (string name in parts.Skip(member).Where(name => name != "$self"))
            {
                var field = owner.GetFields().Select(gameMetadata.GetFieldDefinition)
                    .Single(field => gameMetadata.GetString(field.Name) == name);
                string fieldType = field.DecodeSignature(signatures, (object)null);
                if (name != parts.Last()) owner = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
                    .Single(type => gameMetadata.GetString(type.Name) == fieldType);
            }
        }
        catch { failures.Add(target + ": hidden-entry target changed"); }
    }
    foreach (string handler in row.Groups[2].Value.Split('|')) CheckHiddenMethod(handler);
}
string refreshes = hiddenPolicy.Split("string[] RefreshHooks = {")[1].Split("};")[0];
foreach (Match hook in Regex.Matches(refreshes, "\"([^\"]+)\"")) CheckHiddenMethod(hook.Groups[1].Value);
foreach (string hook in new[] { "Box.FireButtonPressEvent", "Hub.OnBoxButtonPressed", "GameMenu.GetButtons" }) CheckHiddenMethod(hook);
foreach (string hook in new[] { "Apply", "Block", "GuardBoxRoute", "FilterMenuButtons" })
    try { Method(pluginMetadata, "NativeHiddenEntries", hook); }
    catch { failures.Add("NativeHiddenEntries::" + hook + " compiled hook missing"); }
foreach (var contract in new[] {
    ("Box", "FireButtonPressEvent", new[] { "ButtonType", "Boolean" }, "Void"),
    ("Hub", "OnBoxButtonPressed", new[] { "ButtonType", "Boolean", "Object" }, "Void"),
    ("GameMenu", "GetButtons", Array.Empty<string>(), "List`1<UIBButton>"),
    ("CurrencyFrame", "AllowRecharge", new[] { "CurrencyType" }, "Boolean")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " hidden-entry hook signature changed"); }
void CheckHiddenMethod(string path)
{
    int split = path.LastIndexOf('.');
    string ownerName = path[..split];
    string methodName = path[(split + 1)..];
    try
    {
        var owner = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition).Single(type =>
            (gameMetadata.GetString(type.Namespace) + "." + gameMetadata.GetString(type.Name)).TrimStart('.') == ownerName);
        var methods = owner.GetMethods().Select(gameMetadata.GetMethodDefinition)
            .Where(method => gameMetadata.GetString(method.Name) == methodName).ToArray();
        if (methods.Length != 1) throw new Exception("missing or ambiguous method");
    }
    catch { failures.Add(path + ": hidden-entry native hook changed"); }
}
// Raised deck limit: NativeDeckLimits transpiles exactly these retail tray literals (27 decks, 29 sections, 25/26 slots).
foreach (var site in new[] {
    ("DeckTrayDeckListContent", "CreateTraySections", new[] { 27, 29 }),
    ("DeckTrayDeckListContent", "RefreshTraySectionPositions", new[] { 29 }),
    ("DeckTrayDeckListContent", "GetLastUnusedTraySection", new[] { 27 }),
    ("DeckTrayDeckListContent", "GetLastUsedTraySection", new[] { 27 }),
    ("DeckTrayDeckListContent", "CanShowNewDeckButton", new[] { 27 }),
    ("<DeleteDeckAnimation>", "MoveNext", new[] { 25, 26, 26 }),
    ("CollectionDeckTray", "OnDeckCountUpdated", new[] { 27 })
})
{
    try
    {
        MethodDefinition method;
        if (site.Item1.StartsWith("<"))
        {
            var owner = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "DeckTrayDeckListContent"
                && t.Namespace.IsNil && t.GetDeclaringType().IsNil);
            var nested = owner.GetNestedTypes().Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name).StartsWith(site.Item1));
            method = nested.GetMethods().Select(gameMetadata.GetMethodDefinition).Single(m => gameMetadata.GetString(m.Name) == "MoveNext");
        }
        else method = Method(gameMetadata, site.Item1, site.Item2);
        var literals = Int32Literals(game, method).Where(value => value == 25 || value == 26 || value == 27 || value == 29).OrderBy(v => v);
        if (!literals.SequenceEqual(site.Item3.OrderBy(v => v)))
            failures.Add(site.Item1 + "::" + site.Item2 + " deck tray literals changed: " + string.Join(",", literals));
    }
    catch (Exception error) { failures.Add(site.Item1 + "::" + site.Item2 + " deck tray site missing: " + error.Message); }
}
// SoloStone Help (NativeHelpUI): a HUB button cloned from the Game Menu's own row template (no Game Menu row of its own),
// one AlertPopup. The Change Profile row (NativeProfileSelector) is the only plugin row the Game Menu still gets.
const string HelpButton = "HUB Help button", ProfileRow = "Game Menu Change Profile row";
foreach (var contract in new[] {
    ("ButtonListMenu", "CreateMenuButton", new[] { "String", "String", "Handler" }, "UIBButton", ProfileRow),
    ("GameMenu", "IsInGameMenu", Array.Empty<string>(), "Boolean", ProfileRow),
    ("BnetBar", "HideGameMenu", Array.Empty<string>(), "Void", ProfileRow),
    ("Box", "IsInStateWithButtons", Array.Empty<string>(), "Boolean", HelpButton),
    ("GameUtils", "InstantiateGameObject", new[] { "String", "GameObject", "Boolean" }, "Object", HelpButton),
    ("CameraUtils", "FindFirstByLayerMask", new[] { "LayerMask" }, "Camera", HelpButton),
    ("DialogManager", "ShowUniquePopup", new[] { "PopupInfo" }, "Boolean", HelpButton),
    ("UIBButton", "SetText", new[] { "String" }, "Void", HelpButton),
    ("PegUIElement", "ClearEventListeners", Array.Empty<string>(), "Void", HelpButton)
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " " + contract.Item5 + " method contract changed"); }
foreach (var (owner, field, type, user) in new[] { ("ButtonListMenu", "m_menu", "ButtonListMenuDef", HelpButton),
    ("ButtonListMenuDef", "m_headerText", "UberText", HelpButton), ("ButtonListMenuDef", "m_templateButton", "UIBButton", HelpButton),
    ("UIBButton", "m_ButtonText", "UberText", HelpButton), ("BnetBar", "m_currentTime", "UberText", HelpButton),
    ("BnetBar", "m_menuButton", "BnetBarMenuButton", HelpButton), ("GameMenu", "m_optionsButton", "UIBButton", ProfileRow),
    ("ButtonListMenu", "m_menuDefPrefab", "String", HelpButton) })
    try { if (Field(gameMetadata, owner, field).DecodeSignature(signatures, (object)null) != type) failures.Add(owner + "." + field + " " + user + " field type changed"); }
    catch { failures.Add(owner + "." + field + " " + user + " field missing"); }
try
{
    MemberReferenceSignature(gameMetadata, "UberText", "set_TextColor", new[] { "Color" }, "Void", signatures);
    MemberReferenceSignature(gameMetadata, "UberText", "get_Width", Array.Empty<string>(), "Single", signatures);
    MemberReferenceSignature(gameMetadata, "UberText", "set_Width", new[] { "Single" }, "Void", signatures);
}
catch { failures.Add("UberText achievement text color/width contract missing"); }
try
{
    var alertPopup = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "AlertPopup" && t.Namespace.IsNil);
    var popupInfo = alertPopup.GetNestedTypes().Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "PopupInfo");
    var iconSet = popupInfo.GetNestedTypes().Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "IconSet");
    if (popupInfo.GetFields().Select(gameMetadata.GetFieldDefinition).Single(f => gameMetadata.GetString(f.Name) == "m_iconSet")
            .DecodeSignature(signatures, (object)null) != "IconSet"
        || !iconSet.GetFields().Select(gameMetadata.GetFieldDefinition).Any(f => gameMetadata.GetString(f.Name) == "None"))
        failures.Add("AlertPopup.PopupInfo.m_iconSet/IconSet.None help popup contract changed");
}
catch { failures.Add("AlertPopup.PopupInfo.IconSet help popup contract missing"); }
// The HUB button loads the menu definition by the client's own literal (ButtonListMenu.m_menuDefPrefab initializer).
string helpPrefab = Regex.Match(File.ReadAllText(Path.Combine(root, "plugin/NativeHelpUI.cs")), "MenuDefPrefab = \"([^\"]+)\"").Groups[1].Value;
if (helpPrefab.Length == 0 || !UserStrings(gameMetadata).Contains(helpPrefab))
    failures.Add("Help button menu-definition prefab literal not found in pinned client: " + helpPrefab);
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Update")).Contains(("NativeHelpUI", "Update")))
    failures.Add("Probe update no longer drives the HUB help button");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Initialize")).Contains(("NativeHelpUI", "Initialize")))
    failures.Add("Probe initialization no longer installs the help popup layout hooks");
// Steam Deck foundation: exact layout/controls hooks and the native geometry contract.
foreach (var contract in new[] {
    ("MulliganManager", "GetStartingCards", Array.Empty<string>(), "List`1<Card>"),
    ("MulliganManager", "GetMulliganButton", Array.Empty<string>(), "GameObject"),
    ("MulliganManager", "GetMulliganBanner", Array.Empty<string>(), "GameObject"),
    ("MulliganManager", "IsMulliganActive", Array.Empty<string>(), "Boolean"),
    ("MulliganManager", "IsMulliganIntroActive", Array.Empty<string>(), "Boolean"),
    ("MulliganManager", "IsCustomIntroActive", Array.Empty<string>(), "Boolean"),
    ("ButtonListMenu", "Awake", Array.Empty<string>(), "Void"),
    ("ButtonListMenu", "LayoutMenu", Array.Empty<string>(), "Void"),
    ("OptionsMenu", "Hide", new[] { "Boolean" }, "Void"),
    ("OptionsMenu", "Show", Array.Empty<string>(), "Void"),
    ("OptionsMenu", "IsShown", Array.Empty<string>(), "Boolean"),
    ("SceneMgr", "IsModeRequested", new[] { "Mode" }, "Boolean"),
    ("DialogManager", "ShowingDialog", Array.Empty<string>(), "Boolean")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " Deck contract changed"); }
foreach (var (owner, field, type) in new[] {
    ("UniversalInputManager", "m_gameDialogActiveCount", "Int32"),
    ("UniversalInputManager", "m_systemDialogActive", "Boolean"),
    ("UniversalInputManager", "m_notificationDialogActive", "Boolean"),
    ("DialogManager", "m_currentDialog", "DialogBase"),
    ("DialogManager", "m_loadingDialog", "Boolean"),
    ("MulliganManager", "m_waitingForUserInput", "Boolean"),
    ("MulliganManager", "mulliganButtonWidget", "MulliganButton"),
    ("OptionsMenu", "m_soundOptionsButton", "UIBButton"),
    ("OptionsMenu", "m_miscellaneousButton", "UIBButton"),
    ("OptionsMenu", "m_graphicsRes", "DropdownControl"),
    ("OptionsMenu", "m_graphicsQuality", "DropdownControl"),
    ("OptionsMenu", "m_graphicsFps", "DropdownControl"),
    ("OptionsMenu", "m_signatureTextDisplayDropdown", "DropdownControl"),
    ("OptionsMenu", "m_middleBottomRightPane", "MultiSliceElement"),
    ("ButtonListMenuDef", "m_headerText", "UberText")
})
    try { if (Field(gameMetadata, owner, field).DecodeSignature(signatures, (object)null) != type) failures.Add(owner + "." + field + " Deck field type changed"); }
    catch { failures.Add(owner + "." + field + " Deck field missing"); }
foreach (var (method, target) in new[] { ("InitializeGameplay", "Initialize"), ("Update", "Tick"), ("OnDestroy", "Shutdown") })
    if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "OfflineProbe", method)).Contains(("DeckExperience", target)))
        failures.Add("OfflineProbe::" + method + " does not drive DeckExperience::" + target);
// Production menus bind exact native owners and never submit diagnostic or transaction shortcuts.
foreach(var (owner,field,type) in new[]{
    ("PegUI","m_mouseDownElement","PegUIElement"), ("PegUI","m_currentElement","PegUIElement"), ("PegUI","m_prevElement","PegUIElement"),
    ("PegUI","m_mouseDownTimer","Single"), ("PegUI","m_lastClickTimer","Single"),
    ("UniversalInputManager","m_inputOwner","GameObject"), ("UniversalInputManager","m_inputCanceledCallback","TextInputCanceledCallback"), ("HeroPickerDisplay","m_deckPickerTray","DeckPickerTrayDisplay"),
    ("AbsDeckPickerTrayDisplay","m_heroButtons","List`1<HeroPickerButton>"), ("AbsDeckPickerTrayDisplay","m_playButton","PlayButton"),
    ("DeckPickerTrayDisplay","m_currentPageIndex","Int32"), ("DeckPickerTrayDisplay","m_deckPickerMode","DeckPickerMode"),
    ("DeckPickerTrayDisplay","m_doingDeckShareTransition","Boolean"),
    ("DeckTemplatePicker","m_pickerButtons","List`1<DeckTemplatePickerButton>"), ("DeckTemplatePicker","m_currentSelectedClass","TAG_CLASS"),
    ("DeckTemplatePicker","m_currentSelectedDeck","TemplateDeck"), ("DeckTemplatePicker","m_customDeckButton","DeckTemplatePickerButton"),
    ("DeckTemplatePicker","m_chooseButton","PlayButton"), ("DeckTemplatePicker","m_phoneBackButton","UIBButton"),
    ("DropdownControl","m_items","List`1<DropdownMenuItem>"), ("DropdownMenuItem","m_value","Object"),
    ("CollectibleDisplay","m_setFilterTray","SetFilterTray"), ("CollectionManagerDisplay","m_manaTabManager","ManaFilterTabManager"),
    ("CollectibleDisplay","m_inputBlockers","Int32"), ("CollectionPageManager","m_classTabs","List`1<CollectionClassTab>"),
    ("ManaFilterTabManager","m_tabs","List`1<ManaFilterTab>"), ("SetFilterTray","m_items","List`1<SetFilterItem>"), ("SetFilterTray","m_isAnimating","Boolean"),
    ("DeckTrayDeckListContent","m_traySections","List`1<TraySection>"), ("DeckTrayDeckListContent","m_deckOptionsMenu","DeckOptionsMenu"),
    ("DeckTrayCardListContent","m_cardTiles","List`1<DeckTrayDeckTileVisual>"), ("DeckTrayCardListContent","m_sideboardDoneButton","UIBButton"),
    ("DeckOptionsMenu","m_renameButton","PegUIElement"), ("DeckOptionsMenu","m_deleteButton","PegUIElement"), ("DeckOptionsMenu","m_deckInfo","CollectionDeckInfo"), ("DeckOptionsMenu","m_deck","CollectionDeck"),
    ("DeckTrayDeckListContent","m_deckInfoTooltip","CollectionDeckInfo"),
    ("CollectionDeckTileActor","m_sideboardSectionWidget","DeckCardBarSideboardWidget"), ("DeckCardBarSideboardWidget","m_sideboardButton","UIBButton"),
    ("CraftingUI","m_isAnimating","Boolean"), ("CraftingUI","m_buttonCreate","CreateButton"), ("CraftingUI","m_buttonDisenchant","DisenchantButton"),
    ("CraftingTray","m_massDisenchantButton","PegUIElement"), ("CraftingTray","m_premiumOwnedCheckbox","CheckBox"), ("CraftingTray","m_premiumMissingCheckbox","CheckBox"),
    ("MassDisenchant","m_disenchantButton","NormalButton"), ("MassDisenchant","m_infoButton","UIBButton"),
    ("RelatedCardsTray","m_relatedCardList","DataModelList`1<CardTileDataModel>"), ("RelatedCardsTray","m_bundledCardList","DataModelList`1<CardTileDataModel>"),
    ("Clickable","m_stateCollection","WidgetBehaviorStateCollection"), ("Clickable","m_pegUiElement","PegUIElement"),
    ("PurchaseAuthWindow","m_purchaseAuth","StorePurchaseAuth"), ("ProductPageController","m_quantityPrompt","StoreQuantityPrompt"),
    ("PackOpening","m_draggedPack","UnopenedPack"), ("PackOpening","m_Socket","PackOpeningSocket"), ("PackOpening","m_director","PackOpeningDirector"),
    ("PackOpeningDirector","m_hiddenCards","HiddenCards"), ("PackOpeningDirector","m_doneButton","NormalButton"),
    ("HiddenCards","m_cards","List`1<PackOpeningCard>"), ("PackOpeningCard","m_revealButton","PegUIElement"), ("PackOpeningCard","m_cardNumber","Int32"), ("PackOpeningCard","m_boosterCard","BoosterCard"),
    ("RewardBoxesDisplay","m_rewardPackageInstances","List`1<GameObject>"),
    ("RewardPackage","m_RewardIndex","Int32"), ("RewardBoxesDisplay","m_doneButtonFinishedShown","Boolean"),
    ("GameModeDisplay","m_playButton","PlayButton"), ("GameModeDisplay","m_backButton","UIBButton")
})
    try {
        var nativeOwner=gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition).Single(t=>gameMetadata.GetString(t.Name)==owner
            && t.GetFields().Select(gameMetadata.GetFieldDefinition).Any(f=>gameMetadata.GetString(f.Name)==field));
        string actual=nativeOwner.GetFields().Select(gameMetadata.GetFieldDefinition).Single(f=>gameMetadata.GetString(f.Name)==field).DecodeSignature(signatures,(object)null);
        if(actual!=type) failures.Add(owner+"::"+field+" menu binding expected "+type+", got "+actual);
    } catch { failures.Add(owner+"::"+field+" menu field missing"); }
foreach(var contract in new[]{
    ("PegUI","MouseInputUpdate",Array.Empty<string>(),"Void"),
    ("PegUI","GetMouseDownElement",Array.Empty<string>(),"PegUIElement"),
    ("PegUIElement","TriggerReleaseAll",new[]{"Boolean"},"Void"),
    ("PackOpening","UpdateDraggedPack",Array.Empty<string>(),"Void"),
    ("UniversalInputManager","UserCancelTextInput",Array.Empty<string>(),"Void"),
    ("CollectiblePageManager","GetCurrentCollectiblePage",Array.Empty<string>(),"CollectiblePageDisplay"),
    ("DropdownControl","isMenuShown",Array.Empty<string>(),"Boolean"),
    ("CraftingButton","GetCraftingState",Array.Empty<string>(),"CraftingState"),
    ("CraftingManager","GetShownActor",Array.Empty<string>(),"Actor"),
    ("WidgetBehavior","GetDataModel",new[]{"Int32","IDataModel&"},"Boolean"),
    ("StateAction","GetString",new[]{"Int32"},"String"),
    ("GameModeButton","GetGameModeButtonDataModel",Array.Empty<string>(),"GameModeButtonDataModel")
})
    try {
        gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition).Where(t=>gameMetadata.GetString(t.Name)==contract.Item1)
            .SelectMany(t=>t.GetMethods().Select(gameMetadata.GetMethodDefinition)).Single(m=>gameMetadata.GetString(m.Name)==contract.Item2
                && m.DecodeSignature(signatures,(object)null).ParameterTypes.SequenceEqual(contract.Item3)
                && m.DecodeSignature(signatures,(object)null).ReturnType==contract.Item4);
    }
    catch {failures.Add(contract.Item1+"::"+contract.Item2+" menu method changed");}
foreach(var (owner,name) in new[]{("PegUI","MouseInputUpdate"),("PackOpening","UpdateDraggedPack"),("UniversalInputManager","UserCancelTextInput")})
    if((Method(gameMetadata,owner,name).Attributes & MethodAttributes.MemberAccessMask)!=MethodAttributes.Private)
        failures.Add(owner+"::"+name+" private menu hook changed");
if (!Calls(plugin, pluginMetadata, Method(pluginMetadata, "NativeUIProbe", "Initialize")).Contains(("NativeAchievements", "Initialize")))
    failures.Add("Probe initialization no longer installs the native achievement browser");
foreach (var contract in new[] {
    ("BnetBar", "ToggleGameMenu", Array.Empty<string>(), "Void"),
    ("MultiSliceElement", "UpdateSlices", Array.Empty<string>(), "Void"),
    ("GameMenu", "Show", new[] { "Boolean" }, "Void"),
    ("GameMenu", "Hide", Array.Empty<string>(), "Void"),
    ("GameMenu", "OnDestroy", Array.Empty<string>(), "Void"),
    ("BaseHeroSkinInfoManager", "EnterPreview", new[] { "CollectionCardVisual" }, "Void"),
    ("CardBackManager", "GetCollectionManagerCardBackPurchaseProductId", new[] { "Int32" }, "Int32"),
    ("HeroSkinUtils", "GetCollectionManagerHeroSkinPurchaseProductData", new[] { "String" }, "HeroSkinProductData"),
    ("CardBackInfoManager", "EnterPreview", new[] { "Int32", "CollectionCardVisual" }, "Void"),
    ("EntityDef", "GetFlavorText", Array.Empty<string>(), "String")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " achievement browser contract changed"); }
foreach (var (owner, field, type) in new[] {
    ("BaseHeroSkinInfoManager", "m_currentEntityDef", "EntityDef"),
    ("BaseHeroSkinInfoManager", "m_vanillaHeroDescription", "UberText"),
    ("BaseHeroSkinInfoManager", "m_newHeroDescription", "UberText"),
    ("CollectionPageManager", "m_coinsTab", "CollectionClassTab"),
    ("CoinPreview", "m_favoriteButton", "UIBButton"),
    ("CoinPreview", "m_clickable", "Clickable"),
    ("CardBackInfoManager", "m_currentCardBackIdx", "Nullable`1<Int32>"),
    ("CardBackInfoManager", "m_description", "UberText")
})
    try { if (Field(gameMetadata, owner, field).DecodeSignature(signatures, (object)null) != type) failures.Add(owner + "." + field + " acquisition-copy field type changed"); }
    catch { failures.Add(owner + "." + field + " acquisition-copy field missing"); }
// NPC choice backs: ClientBridge.OpposingChoiceRevealed reads the opposing ChoiceCardMgr state to pace the NPC's pick.
foreach (var contract in new[] {
    ("ChoiceCardMgr", "Get", Array.Empty<string>(), "ChoiceCardMgr"),
    ("ChoiceCardMgr", "GetChoiceStateForPlayer", new[] { "Int32" }, "ChoiceState"),
    ("GameState", "GetOpposingSidePlayer", Array.Empty<string>(), "Player"),
    ("GameState", "GetOpponentEntityChoices", Array.Empty<string>(), "EntityChoices")
})
    try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch { failures.Add(contract.Item1 + "::" + contract.Item2 + " opposing choice reveal contract changed"); }
try
{
    var manager = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
        .Single(t => gameMetadata.GetString(t.Name) == "ChoiceCardMgr" && t.GetDeclaringType().IsNil);
    var state = manager.GetNestedTypes().Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "ChoiceState");
    if ((state.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.NestedPublic) throw new Exception("ChoiceState not public");
    foreach (var (field, type) in new[] { ("m_choiceID", "Int32"), ("m_hasBeenRevealed", "Boolean"), ("m_hasBeenConcealed", "Boolean") })
    {
        var definition = state.GetFields().Select(gameMetadata.GetFieldDefinition).Single(f => gameMetadata.GetString(f.Name) == field);
        if ((definition.Attributes & FieldAttributes.Public) == 0 || definition.DecodeSignature(signatures, (object)null) != type)
            throw new Exception(field);
    }
    // ClientBridge's received probe reads Network.EntityChoices.ID of the opponent's processed choice.
    var network = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
        .Single(t => gameMetadata.GetString(t.Name) == "Network" && t.Namespace.IsNil && t.GetDeclaringType().IsNil);
    var choices = network.GetNestedTypes().Select(gameMetadata.GetTypeDefinition).Single(t => gameMetadata.GetString(t.Name) == "EntityChoices");
    if (!choices.GetProperties().Select(gameMetadata.GetPropertyDefinition).Any(p => gameMetadata.GetString(p.Name) == "ID")
        && !choices.GetFields().Select(gameMetadata.GetFieldDefinition).Any(f => gameMetadata.GetString(f.Name) == "ID"))
        throw new Exception("Network.EntityChoices.ID");
    // Several metadata types are named Player; Method() selects the global gameplay one.
    if (Method(gameMetadata, "Player", "GetPlayerId").DecodeSignature(signatures, (object)null).ReturnType != "Int32") throw new Exception("Player.GetPlayerId");
    Method(pluginMetadata, "ClientBridge", "OpposingChoiceRevealed");
}
catch (Exception error) { failures.Add("ChoiceCardMgr.ChoiceState opposing reveal contract changed: " + error.Message); }
// Startup ordering: Mono runs a class's static initializers while JIT-compiling a method that touches its statics. The card
// catalogs (NativeUIProjection -> LocalEconomy -> engine Cards, ~3 s) must start after the isolation guard, in their own
// measured STARTUP_TIMING stage, so InitializeProbe never touches NativeUIProjection itself.
{
    var probeInit = Method(pluginMetadata, "OfflineProbe", "InitializeProbe");
    var loanerPath = Method(pluginMetadata, "OfflineProbe", "ConfigureLoanerGroupPath");
    if (StaticOwners(plugin, pluginMetadata, probeInit).Concat(Calls(plugin, pluginMetadata, probeInit).Select(call => call.Type)).Contains("NativeUIProjection"))
        failures.Add("OfflineProbe.InitializeProbe touches NativeUIProjection: its catalogs would initialize before the isolation guard");
    var gameplay = Method(pluginMetadata, "OfflineProbe", "InitializeGameplay");
    if (Calls(plugin, pluginMetadata, probeInit).Contains(("OfflineProbe", "ConfigureLoanerGroupPath"))
        || !Calls(plugin, pluginMetadata, gameplay).Contains(("OfflineProbe", "ConfigureLoanerGroupPath"))
        || (loanerPath.ImplAttributes & System.Reflection.MethodImplAttributes.NoInlining) == 0
        || !StaticOwners(plugin, pluginMetadata, loanerPath).Contains("NativeUIProjection"))
        failures.Add("OfflineProbe.ConfigureLoanerGroupPath no longer isolates the card catalog initialization");
}
// #146: the start-of-turn banner hold (NativeTurnBannerHold) postfixes GameState.CanProcessPowerQueue and reads the turn-start banner state.
foreach (var contract in new[] {
    ("GameState", "CanProcessPowerQueue", Array.Empty<string>(), "Boolean"),
    ("GameState", "IsGameOverNowOrPending", Array.Empty<string>(), "Boolean"),
    ("GameState", "WasRestartRequested", Array.Empty<string>(), "Boolean"),
    ("GameState", "IsLocalSidePlayerTurn", Array.Empty<string>(), "Boolean"),
    ("GameState", "GetPowerProcessor", Array.Empty<string>(), "PowerProcessor"),
    ("PowerProcessor", "GetPowerQueue", Array.Empty<string>(), "PowerQueue"),
    ("PowerTaskList", "GetBlockStart", Array.Empty<string>(), "HistBlockStart"),
    ("PowerTaskList", "IsStartOfBlock", Array.Empty<string>(), "Boolean"),
    ("PowerTaskList", "GetSourceEntity", new[] { "Boolean" }, "Entity"),
    ("EntityBase", "IsSecret", Array.Empty<string>(), "Boolean"),
    ("TurnStartManager", "Get", Array.Empty<string>(), "TurnStartManager"),
    ("TurnStartManager", "IsListeningForTurnEvents", Array.Empty<string>(), "Boolean"),
    ("TurnStartManager", "NotifyOfTriggerVisual", Array.Empty<string>(), "Void"),
    ("TurnStartManager", "IsTurnStartIndicatorShowing", Array.Empty<string>(), "Boolean"),
    ("HistBlockStart", "get_TriggerKeyword", Array.Empty<string>(), "Int32"),
    ("HistBlockStart", "get_BlockType", Array.Empty<string>(), "Type")
}) try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
    catch (Exception) { failures.Add("turn banner hold: client contract changed: " + contract.Item1 + "." + contract.Item2); }
{
    var holdPatch = Method(pluginMetadata, "NativeTurnBannerHold", "AfterCanProcessPowerQueue");
    var holdSignature = holdPatch.DecodeSignature(signatures, (object)null);
    var holdParameters = Parameters(pluginMetadata, holdPatch);
    if (holdSignature.ReturnType != "Void" || holdParameters.Length != 2
        || pluginMetadata.GetString(holdParameters[0].Name) != "__instance" || holdSignature.ParameterTypes[0] != "GameState"
        || pluginMetadata.GetString(holdParameters[1].Name) != "__result" || holdSignature.ParameterTypes[1] != "Boolean&")
        failures.Add("NativeTurnBannerHold.AfterCanProcessPowerQueue: invalid Harmony postfix signature");
    if (!File.ReadAllText(Path.Combine(root, "plugin/NativeTurnBannerHold.cs")).Contains("postfix: new HarmonyMethod(typeof(NativeTurnBannerHold)")
        || !File.ReadAllText(Path.Combine(root, "plugin/ClientBridge.cs")).Contains("NativeTurnBannerHold.Initialize(harmony, logger)"))
        failures.Add("NativeTurnBannerHold is not registered");
}
// Dungeon Run (plugin/NativeRunModes.cs): every client member the run mode's screen, its fights and its save data stand on.
foreach (var contract in new[] {
    ("EndGameTwoScoop", "Show", new[] { "Boolean" }, "Void"),
    ("EndGameScreen", "ShowTwoScoop", Array.Empty<string>(), "Void"),
    ("EndGameScreen", "ShowTwoScoopWhenReady", Array.Empty<string>(), "IEnumerator"),
    ("GameUtils", "GetHeroLevel", new[] { "TAG_CLASS" }, "HeroLevel"),
    ("NetCacheHeroLevels", "get_Levels", Array.Empty<string>(), "List`1<HeroLevel>"),
    ("HeroLevel", "get_PrevLevel", Array.Empty<string>(), "LevelInfo"),
    ("HeroLevel", "get_CurrentLevel", Array.Empty<string>(), "LevelInfo"),
    ("LevelInfo", "get_Level", Array.Empty<string>(), "Int32"),
    ("LevelInfo", "get_MaxLevel", Array.Empty<string>(), "Int32"),
    ("LevelInfo", "get_XP", Array.Empty<string>(), "Int64"),
    ("LevelInfo", "get_MaxXP", Array.Empty<string>(), "Int64"),
    // The scene's way onto the run screen, and the stack the client reads when a fight starts (IL checks below).
    ("AdventureConfig", "ResetSubScene", Array.Empty<string>(), "Void"),
    ("AdventureConfig", "ResetSubScene", new[] { "Adventuresubscene" }, "Void"),
    ("AdventureConfig", "ChangeSubScene", new[] { "Adventuresubscene", "Boolean" }, "Void"),
    ("AdventureConfig", "RemoveSubSceneIfOnTopOfStack", new[] { "Adventuresubscene" }, "Void"),
    ("AdventureConfig", "ChangeSubSceneToSelectedAdventure", Array.Empty<string>(), "Void"),
    ("AdventureConfig", "SetSelectedAdventureMode", new[] { "AdventureDbId", "AdventureModeDbId" }, "Void"),
    ("AdventureConfig", "GetAdventureDataRecord", new[] { "AdventureDbId", "AdventureModeDbId" }, "AdventureDataDbfRecord"),
    ("AdventureDataDbfRecord", "get_DungeonCrawlSelectChapter", Array.Empty<string>(), "Boolean"),
    ("AdventureConfig", "GetSelectedAdventure", Array.Empty<string>(), "AdventureDbId"),
    ("AdventureConfig", "GetSelectedMode", Array.Empty<string>(), "AdventureModeDbId"),
    ("AdventureConfig", "get_CurrentSubScene", Array.Empty<string>(), "Adventuresubscene"),
    ("AdventureConfig", "SubSceneGoBack", new[] { "Boolean" }, "Void"),
    ("AdventureConfig", "ShouldDisplayAdventure", new[] { "AdventureDbId" }, "Boolean"),
    ("AdventureConfig", "CanPlayMode", new[] { "AdventureDbId", "AdventureModeDbId", "Boolean" }, "Boolean"),
    ("AdventureConfig", "GetAdventurePlayerShouldSee", Array.Empty<string>(), "AdventureDbId"),
    ("AdventureChooserTray", "BackToGameModes", Array.Empty<string>(), "Void"),
    ("AdventureProgressMgr", "OwnsWing", new[] { "Int32" }, "Boolean"),
    ("AdventureProgressMgr", "OwnsOneOrMoreAdventureWings", new[] { "AdventureDbId" }, "Boolean"),
    ("AdventureProgressMgr", "IsWingEventActive", new[] { "Int32" }, "Boolean"),
    ("AdventureProgressMgr", "CanPlayScenario", new[] { "Int32", "Boolean" }, "Boolean"),
    ("AdventureProgressMgr", "HasDefeatedScenario", new[] { "Int32", "Boolean&" }, "Boolean"),
    ("AdventureProgressMgr", "GetRewardsForDefeatingScenario", new[] { "Int32", "HashSet`1<RewardTiming>" }, "List`1<RewardData>"),
    ("PlayButton", "Enable", Array.Empty<string>(), "Void"),
    ("AdventureDungeonCrawlDisplay", "Get", Array.Empty<string>(), "AdventureDungeonCrawlDisplay"),
    ("AdventureDungeonCrawlDisplay", "EnablePlayButton", Array.Empty<string>(), "Void"),
    ("AdventureDungeonCrawlDisplay", "OnDestroy", Array.Empty<string>(), "Void"),
    ("AdventureDungeonCrawlPlayMat", "GetPlayMatState", Array.Empty<string>(), "PlayMatState"),
    ("AdventureDataDbfRecord", "get_DungeonCrawlIsRetireSupported", Array.Empty<string>(), "Boolean"),
    ("AdventureDataDbfRecord", "get_AdventureId", Array.Empty<string>(), "Int32"),
    ("AdventureDataDbfRecord", "get_ModeId", Array.Empty<string>(), "Int32"),
    ("GameSaveDataManager", "SaveSubkey", new[] { "SubkeySaveRequest", "OnSaveDataResponseDelegate" }, "Boolean"),
    ("GameSaveDataManager", "ApplyGameSaveDataUpdate", new[] { "GameSaveDataUpdate" }, "Void"),
    ("BasePhoneDeckTray", "OnCardCountUpdated", new[] { "Int32", "Int32" }, "Void"),
    ("CollectionDeck", "GetMaxCardCount", Array.Empty<string>(), "Int32"),
    ("SceneMgr", "GetScene", Array.Empty<string>(), "PegasusScene"),
    ("SceneMgr", "IsSceneLoaded", Array.Empty<string>(), "Boolean"),
    ("SceneMgr", "IsTransitionNowOrPending", Array.Empty<string>(), "Boolean"),
    ("PopupDisplayManager", "get_RewardPopups", Array.Empty<string>(), "RewardPopups"),
    ("RewardData", "LoadRewardObject", new[] { "DelOnRewardLoaded" }, "Void"),
    ("DelOnRewardLoaded", "Invoke", new[] { "Reward", "Object" }, "Void"),
    ("RewardPopups", "DisplayRewardObject", new[] { "Reward", "DelOnShownWithPunch" }, "Boolean"),
    ("RewardPopups", "DisplayRewardObject", new[] { "Reward", "DelOnShownWithPunch", "Object" }, "Boolean"),
    ("DelOnShownWithPunch", "Invoke", new[] { "Object" }, "Void"),
    ("Reward", "RegisterClickListener", new[] { "OnClickedCallback" }, "Boolean"),
    ("Reward", "RemoveClickListener", new[] { "OnClickedCallback" }, "Boolean"),
    ("Reward", "EnableClickCatcher", new[] { "Boolean" }, "Void"),
    ("Reward", "RegisterHideListener", new[] { "OnHideCallback", "Object" }, "Boolean"),
    ("Reward", "Hide", new[] { "Boolean" }, "Void"),
    ("ScreenEffectsHandle", "StartEffect", new[] { "ScreenEffectParameters", "Action" }, "Void"),
    ("ScreenEffectsHandle", "StopEffect", new[] { "Action" }, "Void"),
    ("DialogManager", "ShowPopup", new[] { "PopupInfo" }, "Void")
}) try { MethodSignature(gameMetadata, contract.Item1, contract.Item2, contract.Item3, contract.Item4, signatures); }
catch (Exception) { failures.Add("Dungeon Run: client contract changed: " + contract.Item1 + "." + contract.Item2); }
foreach (var (owner, field, type) in new[] {
    ("EndGameScreen", "m_twoScoop", "EndGameTwoScoop"),
    ("AdventureDungeonCrawlDisplay", "m_playMat", "AdventureDungeonCrawlPlayMat"),
    ("AdventureDungeonCrawlDisplay", "m_dungeonCrawlDeckTray", "AdventureDungeonCrawlDeckTray"),
    ("AdventureDungeonCrawlDeckTray", "m_deck", "CollectionDeck"),
    ("AdventureBonusChallengeDisplay", "m_playButton", "PlayButton"),
    ("Reward", "ScreenEffectsHandle", "ScreenEffectsHandle"),
    ("ScreenEffectParameters", "BlurVignetteDesaturatePerspective", "ScreenEffectParameters")
}) try { if (Field(gameMetadata, owner, field).DecodeSignature(signatures, (object)null) != type) failures.Add("Dungeon Run: field type changed: " + owner + "." + field); }
catch (Exception) { failures.Add("Dungeon Run: field missing: " + owner + "." + field); }
// The client's retired flag is the subkey the run projection reads (RunSaveData.IsRunRetired).
try { if (TryEnumValue(gameMetadata, "GameSaveKeySubkeyId", "DUNGEON_CRAWL_IS_RUN_RETIRED") != 662) failures.Add("Dungeon Run: the client's retired flag moved from subkey 662 (RunSaveData.IsRunRetired)"); }
catch (Exception error) { failures.Add("Dungeon Run: the client's retired flag is missing: " + error.Message); }
// What the built plugin does with them, in its own intermediate code.
try
{
    List<string> Body(MethodDefinition method) => IlCalls.Calls(plugin.GetMethodBody(method.RelativeVirtualAddress).GetILBytes(), pluginMetadata).ToList();
    int At(List<string> calls, string call) => calls.FindIndex(one => one == call);
    List<string> ClientCalls(MethodDefinition method) => IlCalls.Calls(game.GetMethodBody(method.RelativeVirtualAddress).GetILBytes(), gameMetadata);
    var rewardDisplay = ClientCalls(MethodSignature(gameMetadata, "RewardPopups", "DisplayRewardObject",
        new[] { "Reward", "DelOnShownWithPunch", "Object" }, "Boolean", signatures));
    int positionReward = At(rewardDisplay, "RewardPopups.PositionReward");
    int punchScale = At(rewardDisplay, "RewardPopups.GetRewardPunchScale");
    int restScale = At(rewardDisplay, "RewardPopups.GetRewardScale");
    if (positionReward < 0 || punchScale <= positionReward || restScale <= punchScale
        || At(rewardDisplay, "RewardUtils.ShowReward") <= restScale)
        failures.Add("Dungeon Run: native reward display must position the item and pass both animation targets to ShowReward.");
    var heroIntroIterator = gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
        .Select(type => gameMetadata.GetString(type.Name))
        .Single(name => name.StartsWith("<WaitForHeroesAndStartAnimations>d__", StringComparison.Ordinal));
    var heroIntroCalls = ClientCalls(MethodSignature(gameMetadata, heroIntroIterator,
        "MoveNext", Array.Empty<string>(), "Boolean", signatures));
    if (heroIntroCalls.Count(call => call == "LoadingScreen.IsTransitioning") != 1
        || heroIntroCalls.Count(call => call == "SoundManager.IsActive") != 3)
        failures.Add("Local versus intro expects one reveal and three announcer playback waits");
    var matchStartupCalls = Body(Method(pluginMetadata, "ClientBridge", "Initialize"));
    var versusTimeoutCalls = Body(Method(pluginMetadata, "NativeVersusIntro", "StillWaiting"));
    if (!matchStartupCalls.Contains("NativeVersusIntro.Initialize")
        || !versusTimeoutCalls.Contains("NativeRunModes.get_OwnsMonsterHuntFight")
        || !versusTimeoutCalls.Contains("ClientBridge.get_OwnsClassicMatch"))
        failures.Add("Local versus intro recovery must install for both Monster Hunt and Classic matches");
    var cardInfoPaneCalls = ClientCalls(MethodSignature(gameMetadata, "CardInfoPane", "UpdateContent", Array.Empty<string>(), "Void", signatures));
    if (!cardInfoPaneCalls.Contains("CollectionManager.GetThemeShowing"))
        failures.Add("Classic crafting card info pane expects CardInfoPane.UpdateContent to query CollectionManager.GetThemeShowing");
    var endCardInfoPane = Method(pluginMetadata, "NativeClassicFormatUi", "EndCardInfoPaneUpdate");
    var endCardInfoPaneSig = endCardInfoPane.DecodeSignature(signatures, (object)null);
    var endCardInfoPaneParams = Parameters(pluginMetadata, endCardInfoPane);
    if (endCardInfoPaneSig.ReturnType != "Void" || endCardInfoPaneParams.Length != 1
        || pluginMetadata.GetString(endCardInfoPaneParams[0].Name) != "__state" || endCardInfoPaneSig.ParameterTypes[0] != "Boolean")
        failures.Add("EndCardInfoPaneUpdate: invalid Harmony finalizer signature (void, bool __state)");

    var showWhenReady = MethodSignature(gameMetadata, gameMetadata.TypeDefinitions.Select(gameMetadata.GetTypeDefinition)
        .Select(type => gameMetadata.GetString(type.Name)).Single(name => name.StartsWith("<ShowTwoScoopWhenReady>d__", StringComparison.Ordinal)),
        "MoveNext", Array.Empty<string>(), "Boolean", signatures);
    var nativeScoop = ClientCalls(Method(gameMetadata, "EndGameTwoScoop", "Show"));
    if (!ClientCalls(Method(gameMetadata, "EndGameScreen", "ShowTwoScoop")).Contains("EndGameScreen.ShowTwoScoopWhenReady")
        || !ClientCalls(showWhenReady).Contains("EndGameTwoScoop.Show")
        || !nativeScoop.Contains("GameUtils.GetHeroLevel") || !nativeScoop.Contains("HeroXPBar.UpdateDisplay"))
        failures.Add("Dungeon Run: the native end screen coroutine must reach scoop Show and drive the Hero XP bar");
    var scoop = Body(Method(pluginMetadata, "NativeResultsUI", "BeforeScoopShow"));
    var xp = Body(Method(pluginMetadata, "NativeRunModes", "PresentFightXp"));
    int settle = At(xp, "NativeRunModes.TrySettleFight");
    var rankedXp = Body(Method(pluginMetadata, "NativeUIProbe", "PublishResultsHeroLevels"));
    if (!scoop.Contains("NativeRunModes.PresentFightXp") || settle < 0 || At(xp, "NativeUIProbe.PublishHeroXp") <= settle
        || !rankedXp.Contains("NativeUIProbe.PublishHeroXp"))
        failures.Add("Dungeon Run: the scoop must settle before publishing XP through the results cache projection");
    var update = Body(Method(pluginMetadata, "NativeRunModes", "Update"));
    int restore = At(update, "NativeUIProbe.PublishProfileHeroLevels");
    if (restore < 0 || At(update, "NativeUIProbe.RefreshCoreProgression") <= restore)
        failures.Add("Dungeon Run: restore the hero-level cache and refresh collection after the end screen");
    // A scene reset straight onto the run screen (ResetSubScene with a subscene) empties the client's subscene back stack, and the
    // client reads that stack's top without a count when the game starts: the fight of a resumed run would never start. The
    // scene takes the client's own step from its chooser instead: the parameterless ResetSubScene, then ChangeSubScene.
    MemberReferenceSignature(pluginMetadata, "AdventureConfig", "ResetSubScene", Array.Empty<string>(), "Void", signatures);
    MemberReferenceSignature(pluginMetadata, "AdventureConfig", "ChangeSubScene", new[] { "Adventuresubscene", "Boolean" }, "Void", signatures);
    var awake = Body(Method(pluginMetadata, "NativeRunModes", "AdventureSceneAwake"));
    int reset = At(awake, "AdventureConfig.ResetSubScene"), change = At(awake, "AdventureConfig.ChangeSubScene");
    if (reset < 0 || change < reset)
        failures.Add("Dungeon Run: the adventure scene is not moved onto the run screen by ResetSubScene() then ChangeSubScene (an empty subscene back stack stops a resumed run's fight from starting)");
    // Back answers only on the run screen that is showing, and not while its play mat changes over.
    var back = Body(Method(pluginMetadata, "NativeRunModes", "NavigateBack"));
    int showing = At(back, "AdventureConfig.get_CurrentSubScene"), mat = At(back, "AdventureDungeonCrawlPlayMat.GetPlayMatState");
    int leave = At(back, "NativeModesMenu.Open");
    if (!back.Contains("AdventureDungeonCrawlDisplay.Get") || showing < 0 || mat < showing || leave < mat)
        failures.Add("Dungeon Run: the navigation Back handler must ask for the run screen and its play mat's state before it leaves for the Modes screen");
    // The run screen's own Back leaves without the client's navigation, which is what pops the display's handler off its
    // stack: a destroyed display that keeps its handler there answers false forever and blocks every Back under it (#494).
    var forget = Body(Method(pluginMetadata, "NativeRunModes", "ForgetDisplayNavigation"));
    if (!forget.Contains("AdventureDungeonCrawlDisplay.Get") || !forget.Contains("Navigation.RemoveHandler"))
        failures.Add("Dungeon Run: the display's OnDestroy must drop the run screen's stranded Back handler from the navigation stack (#494)");
    // The client reads Retire support once to wire the click and again when it shows the resumed run.
    const string retireGetter = "AdventureDataDbfRecord.get_DungeonCrawlIsRetireSupported";
    List<string> DisplayCalls(string name) => IlCalls.Calls(game.GetMethodBody(Method(gameMetadata, "AdventureDungeonCrawlDisplay", name).RelativeVirtualAddress).GetILBytes(), gameMetadata);
    var initialize = DisplayCalls("InitializeFromGameSaveData");
    int active = At(initialize, "DungeonCrawlUtil.IsDungeonRunActive"), showRetire = At(initialize, retireGetter);
    if (!DisplayCalls("StartRun").Contains(retireGetter) || active < 0 || showRetire <= active
        || initialize.ElementAtOrDefault(showRetire + 1) != "GameObject.SetActive")
        failures.Add("Dungeon Run: Retire support must feed both the native click handler and the active run's button visibility");
    // Retire saves first: the screen is left only in the save's answer, so a refused save keeps it.
    MemberReferenceSignature(pluginMetadata, "GameSaveDataManager", "SaveSubkey", new[] { "SubkeySaveRequest", "OnSaveDataResponseDelegate" }, "Boolean", signatures);
    var retire = Body(Method(pluginMetadata, "NativeRunModes", "RetireAnswered"));
    if (!retire.Contains("GameSaveDataManager.SaveSubkey") || retire.Contains("NativeModesMenu.Open"))
        failures.Add("Dungeon Run: Retire must save before it leaves the screen (a refused save leaves Retire to be chosen again)");
    foreach (var (method, commit) in new[] { ("Write", "RetireRun"), ("TrySettleFight", "ResolveRunFight") })
    {
        var payout = Body(Method(pluginMetadata, "NativeRunModes", method));
        int saved = At(payout, "LocalProfile." + commit);
        if (saved < 0 || At(payout, "NativeCrafting.RefreshProfileDust") <= saved)
            failures.Add("Dungeon Run: refresh crafting dust after a successful " + commit + " payout");
    }
    // A run fight marker the save refused to roll back refuses every match start: each start and each scene change rolls it back first.
    if (!Body(MethodSignature(pluginMetadata, "LocalLadder", "StartSelected", new[] { "String", "LocalDeck", "Boolean", "Boolean", "Boolean", "Boolean", "Boolean", "Boolean" }, "Void", signatures))
            .Contains("NativeRunModes.FlushFailedStart")
        || !Body(Method(pluginMetadata, "NativeUIProbe", "Navigate")).Contains("NativeRunModes.FlushFailedStart"))
        failures.Add("Dungeon Run: every match start and every scene change must roll back a refused run fight marker first (FlushFailedStart)");
    var saves = Body(Method(pluginMetadata, "NativeUIProbe", "SavePreferences"));
    if (!saves.Contains("NativeRunModes.TryWrite") || saves.Contains("NativeRunModes.Write"))
        failures.Add("Dungeon Run: a run write the save refuses is answered as a failed save (TryWrite); it must not block the native UI");
}
catch (Exception error) { failures.Add("Dungeon Run: the plugin's run mode glue changed: " + error.Message); }
PackHookIlChecks.Run(gameReferences, (ok, message) => { if (!ok) failures.Add(message); });
TouchUiTranspilerChecks.Run(gameReferences, (ok, message) => { if (!ok) failures.Add(message); });
if (failures.Count != 0) throw new Exception(string.Join("\n", failures));
Console.WriteLine("PASS native pack, deck, reward, crafting and onboarding hooks, scoped login sites, card audit APIs and reconcile contract against pinned metadata");

static IEnumerable<MethodDefinitionHandle> CallHandles(PEReader pe, MethodDefinition method) =>
    Instructions(pe, method).Where(instruction => (instruction.Op == OpCodes.Call || instruction.Op == OpCodes.Callvirt)
        && instruction.Target.Kind == HandleKind.MethodDefinition).Select(instruction => (MethodDefinitionHandle)instruction.Target);

static IEnumerable<(OpCode Op, EntityHandle Target)> Instructions(PEReader pe, MethodDefinition method)
{
    var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null))
        .ToDictionary(opcode => unchecked((ushort)opcode.Value));
    byte[] il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes();
    for (int offset = 0; offset < il.Length;)
    {
        ushort code = il[offset++];
        if (code == 0xfe) code = (ushort)(0xfe00 | il[offset++]);
        OpCode opcode = opcodes[code];
        yield return (opcode, opcode.OperandType is OperandType.InlineMethod or OperandType.InlineField
            ? MetadataTokens.EntityHandle(BitConverter.ToInt32(il, offset)) : default);
        offset += opcode.OperandType switch {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
            _ => 4
        };
    }
}

static MethodDefinitionHandle MethodHandleSignature(MetadataReader reader, string typeName, string methodName, string[] parameterTypes, string returnType, TypeNames signatures)
{
    var matches = reader.TypeDefinitions.Where(handle => signatures.GetTypeFromDefinition(reader, handle, 0) == typeName)
        .SelectMany(handle => reader.GetTypeDefinition(handle).GetMethods())
        .Where(handle => {
            var method = reader.GetMethodDefinition(handle);
            return reader.GetString(method.Name) == methodName
                && method.DecodeSignature(signatures, (object)null).ParameterTypes.SequenceEqual(parameterTypes)
                && method.DecodeSignature(signatures, (object)null).ReturnType == returnType;
        }).ToArray();
    if (matches.Length != 1)
        throw new Exception(typeName + "::" + methodName + "(" + string.Join(", ", parameterTypes) + ") -> " + returnType + " matches: " + matches.Length);
    return matches[0];
}

static IEnumerable<(string Type, string Method)> Calls(PEReader pe, MetadataReader reader, MethodDefinition method)
{
    var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null))
        .ToDictionary(opcode => unchecked((ushort)opcode.Value));
    byte[] il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes();
    for (int offset = 0; offset < il.Length;)
    {
        ushort code = il[offset++];
        if (code == 0xfe) code = (ushort)(0xfe00 | il[offset++]);
        OpCode opcode = opcodes[code];
        if (opcode == OpCodes.Call || opcode == OpCodes.Callvirt)
        {
            EntityHandle handle = MetadataTokens.EntityHandle(BitConverter.ToInt32(il, offset));
            if (handle.Kind == HandleKind.MethodDefinition)
            {
                var called = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
                yield return (reader.GetString(reader.GetTypeDefinition(called.GetDeclaringType()).Name), reader.GetString(called.Name));
            }
        }
        offset += opcode.OperandType switch {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
            _ => 4
        };
    }
}

static IEnumerable<string> StaticOwners(PEReader pe, MetadataReader reader, MethodDefinition method)
{
    var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null))
        .ToDictionary(opcode => unchecked((ushort)opcode.Value));
    byte[] il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes();
    for (int offset = 0; offset < il.Length;)
    {
        ushort code = il[offset++];
        if (code == 0xfe) code = (ushort)(0xfe00 | il[offset++]);
        OpCode opcode = opcodes[code];
        if (opcode == OpCodes.Ldsfld || opcode == OpCodes.Stsfld || opcode == OpCodes.Ldsflda)
        {
            EntityHandle handle = MetadataTokens.EntityHandle(BitConverter.ToInt32(il, offset));
            if (handle.Kind == HandleKind.FieldDefinition)
                yield return reader.GetString(reader.GetTypeDefinition(reader.GetFieldDefinition((FieldDefinitionHandle)handle).GetDeclaringType()).Name);
        }
        offset += opcode.OperandType switch {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
            _ => 4
        };
    }
}

static IEnumerable<int> Int32Literals(PEReader pe, MethodDefinition method)
{
    var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null))
        .ToDictionary(opcode => unchecked((ushort)opcode.Value));
    byte[] il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes();
    for (int offset = 0; offset < il.Length;)
    {
        ushort code = il[offset++];
        if (code == 0xfe) code = (ushort)(0xfe00 | il[offset++]);
        OpCode opcode = opcodes[code];
        if (opcode == OpCodes.Ldc_I4_S) yield return (sbyte)il[offset];
        else if (opcode == OpCodes.Ldc_I4) yield return BitConverter.ToInt32(il, offset);
        offset += opcode.OperandType switch {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
            _ => 4
        };
    }
}

static MethodDefinition Method(MetadataReader reader, string typeName, string methodName)
{
    // "Namespace.Type" names a namespaced type; a bare name means the global namespace.
    int dot = typeName.LastIndexOf('.');
    string space = dot < 0 ? "" : typeName.Substring(0, dot), shortName = typeName.Substring(dot + 1);
    var type = reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(t => reader.GetString(t.Name) == shortName
        && reader.GetString(t.Namespace) == space && t.GetDeclaringType().IsNil);
    return type.GetMethods().Select(reader.GetMethodDefinition).Single(m => reader.GetString(m.Name) == methodName);
}
static MethodDefinition MethodSignature(MetadataReader reader, string typeName, string methodName, string[] parameterTypes, string returnType, TypeNames signatures)
{
    var matches = reader.TypeDefinitions.Where(handle => signatures.GetTypeFromDefinition(reader, handle, 0) == typeName)
        .SelectMany(handle => reader.GetTypeDefinition(handle).GetMethods()).Select(reader.GetMethodDefinition).Where(method => reader.GetString(method.Name) == methodName
        && method.DecodeSignature(signatures, (object)null).ParameterTypes.SequenceEqual(parameterTypes)
        && method.DecodeSignature(signatures, (object)null).ReturnType == returnType).ToArray();
    if (matches.Length != 1)
        throw new InvalidOperationException(typeName + "." + methodName + " " + returnType + "(" + string.Join(", ", parameterTypes) + ") has " + matches.Length + " matches");
    return matches[0];
}
static MemberReference MemberReferenceSignature(MetadataReader reader, string typeName, string methodName,
    string[] parameterTypes, string returnType, TypeNames signatures)
{
    return reader.MemberReferences.Select(reader.GetMemberReference).Single(member =>
    {
        if (reader.GetString(member.Name) != methodName || member.Parent.Kind != HandleKind.TypeReference
            || reader.GetString(reader.GetTypeReference((TypeReferenceHandle)member.Parent).Name) != typeName)
            return false;
        var signature = member.DecodeMethodSignature(signatures, (object)null);
        return signature.ParameterTypes.SequenceEqual(parameterTypes) && signature.ReturnType == returnType;
    });
}
static int EnumValue(MetadataReader reader, string typeName, string fieldName) =>
    TryEnumValue(reader, typeName, fieldName) ?? throw new Exception(typeName + "." + fieldName + " missing from compiled metadata");
static int? TryEnumValue(MetadataReader reader, string typeName, string fieldName)
{
    var type = reader.TypeDefinitions.Select(reader.GetTypeDefinition)
        .Single(t => reader.GetString(t.Name) == typeName && t.GetDeclaringType().IsNil);
    var field = type.GetFields().Select(reader.GetFieldDefinition)
        .SingleOrDefault(candidate => reader.GetString(candidate.Name) == fieldName);
    if (field.Equals(default(FieldDefinition)) || field.GetDefaultValue().IsNil) return null;
    var constant = reader.GetConstant(field.GetDefaultValue());
    return reader.GetBlobReader(constant.Value).ReadInt32();
}
static FieldDefinition Field(MetadataReader reader, string typeName, string fieldName) =>
    reader.GetFieldDefinition(FieldHandle(reader, typeName, fieldName));

static FieldDefinitionHandle FieldHandle(MetadataReader reader, string typeName, string fieldName)
{
    return reader.TypeDefinitions.Select(reader.GetTypeDefinition).Where(t => reader.GetString(t.Name) == typeName)
        .SelectMany(type => type.GetFields()).Single(field => reader.GetString(reader.GetFieldDefinition(field).Name) == fieldName);
}
static HashSet<string> UserStrings(MetadataReader reader)
{
    var strings = new HashSet<string>(StringComparer.Ordinal);
    for (var handle = MetadataTokens.UserStringHandle(1); !handle.IsNil; handle = reader.GetNextHandle(handle))
        strings.Add(reader.GetUserString(handle));
    return strings;
}
static Parameter[] Parameters(MetadataReader reader, MethodDefinition method) => method.GetParameters()
    .Select(reader.GetParameter).Where(p => p.SequenceNumber != 0).OrderBy(p => p.SequenceNumber).ToArray();

sealed class TypeNames(bool qualified = false) : ISignatureTypeProvider<string, object>
{
    public string GetPrimitiveType(PrimitiveTypeCode code) => (qualified ? "System." : "") + code;
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind)
    {
        var type = reader.GetTypeDefinition(handle);
        var parent = type.GetDeclaringType();
        return qualified && !parent.IsNil
            ? GetTypeFromDefinition(reader, parent, kind) + "+" + reader.GetString(type.Name)
            : Name(reader, type.Namespace, type.Name);
    }
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind)
    {
        var type = reader.GetTypeReference(handle);
        return qualified && type.ResolutionScope.Kind == HandleKind.TypeReference
            ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, kind) + "+" + reader.GetString(type.Name)
            : Name(reader, type.Namespace, type.Name);
    }
    private string Name(MetadataReader reader, StringHandle space, StringHandle name) =>
        (qualified && !space.IsNil ? reader.GetString(space) + "." : "") + reader.GetString(name);
    public string GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte kind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    public string GetGenericInstantiation(string genericType, ImmutableArray<string> arguments) => genericType + "<" + string.Join(",", arguments) + ">";
    public string GetSZArrayType(string type) => type + "[]";
    public string GetArrayType(string type, ArrayShape shape) => type + "[" + shape.Rank + "]";
    public string GetByReferenceType(string type) => type + "&";
    public string GetPointerType(string type) => type + "*";
    public string GetPinnedType(string type) => type;
    public string GetModifiedType(string modifier, string type, bool required) => type;
    public string GetGenericMethodParameter(object context, int index) => "!!" + index;
    public string GetGenericTypeParameter(object context, int index) => "!" + index;
    public string GetFunctionPointerType(MethodSignature<string> signature) => throw new NotSupportedException();
}
