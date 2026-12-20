using PegasusShared;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using UnityEngine;

// The installed popup still sends Classic events, but no longer has a control to send one.
internal static class NativeClassicFormatUi
{
    private const string Icon = "Icon_Classic.mat:0cb55844ed9d9cf428ec3159d69d9ee5";
    private const string Badge = "SwitchFormatButton_Classic.mat:38fa392aef58eb345981787169443408";
    private static Material icon, badge;
    private static Mesh classicIconFace;
    private static FieldInfo setFilterTray, formatConfig, selectedSetFilter, setFilterToggle;
    private static Transform failedWrapper;
    private sealed class PlayPickerLayout
    {
        internal readonly List<(Transform Target, Vector3 Position)> Positions = new List<(Transform, Vector3)>();
        internal (Transform Source, Transform Target)[] Scales;
        internal Renderer WildIcon;
        internal GameObject WildBanner, ClassicRoot, ClassicBanner;
    }
    private static readonly ConditionalWeakTable<PegUIElement, PlayPickerLayout> playPickerLayouts =
        new ConditionalWeakTable<PegUIElement, PlayPickerLayout>();
    private static readonly ConditionalWeakTable<Widget, Transform> collectionClassicSlots =
        new ConditionalWeakTable<Widget, Transform>();
    private static ManualLogSource log;
    [ThreadStatic]
    private static bool updatingCardInfoPane;
    private static readonly MethodInfo popupEvent = AccessTools.Method(typeof(DeckPickerTrayDisplay), "OnFormatTypePickerPopupEvent", new[] { typeof(string) });

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        setFilterTray = AccessTools.Field(typeof(CollectibleDisplay), "m_setFilterTray")
            ?? throw new MissingFieldException(nameof(CollectibleDisplay), "m_setFilterTray");
        formatConfig = AccessTools.Field(typeof(DeckPickerTrayDisplay), "m_formatConfig")
            ?? throw new MissingFieldException(nameof(DeckPickerTrayDisplay), "m_formatConfig");
        harmony.Patch(AccessTools.Method(typeof(RankMgr), nameof(RankMgr.IsFormatAllowedInLeague)),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(AllowClassicLeague)));
        harmony.Patch(AccessTools.Method(typeof(CollectionManagerDisplay), "AddStandardSetFilters"),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(AddClassicSetFilter)));
        harmony.Patch(AccessTools.Method(typeof(CollectionManagerDisplay), "CanPasteShareableDeck",
            new[] { typeof(ShareableDeck), typeof(string).MakeByRefType() }),
            postfix: new HarmonyMethod(typeof(NativeUIProbe), nameof(NativeUIProbe.AllowClassicClipboardPaste)));
        harmony.Patch(AccessTools.Method(typeof(CollectionPageManager), "UpdateFiltersForDeck"),
            prefix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(FilterClassicDeck)));
        harmony.Patch(AccessTools.Method(typeof(CardInfoPane), "UpdateContent", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(BeginCardInfoPaneUpdate)),
            finalizer: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(EndCardInfoPaneUpdate)));
        harmony.Patch(AccessTools.Method(typeof(CollectionManager), "GetThemeShowing", new[] { typeof(CollectionDeck) }),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(CardInfoPaneTheme)));
        harmony.Patch(AccessTools.Method(typeof(DeckPickerTrayDisplay), "Awake"),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(AddClassicPages)));
        harmony.Patch(AccessTools.Method(typeof(DeckPickerTrayDisplay), "GetFormatPickerEvent", Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(PrepareFormatPicker)));
        harmony.Patch(popupEvent, prefix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(SelectCollectionClassic)));
        harmony.Patch(AccessTools.Method(typeof(DeckPickerTrayDisplay), "ShowFormatTypePickerPopup", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(OpenCollectionClassicSlot)),
            finalizer: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(RestoreCollectionFormat)));
        harmony.Patch(AccessTools.Method(typeof(GameUtils), "IsFormatPlayable", new[] { typeof(VisualsFormatType) }),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(Playable)));
    }

    internal static void InstallDecorations(Harmony harmony)
    {
        NativeClassicMedal.Initialize(harmony);
        harmony.Patch(AccessTools.Method(typeof(HeroPickerButton), "SetClassIcon"),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(ClassicHeroIcon)));
        harmony.Patch(AccessTools.Method(typeof(SwitchFormatButton), "UpdateIcon"),
            prefix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(RestoreBadge)),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(UpdateBadge)));
        selectedSetFilter = AccessTools.Field(typeof(SetFilterTray), "m_selected")
            ?? throw new MissingFieldException(nameof(SetFilterTray), "m_selected");
        setFilterToggle = AccessTools.Field(typeof(SetFilterTray), "m_toggleButton")
            ?? throw new MissingFieldException(nameof(SetFilterTray), "m_toggleButton");
        harmony.Patch(AccessTools.PropertySetter(typeof(SetFilterItem), nameof(SetFilterItem.IconOffset)),
            postfix: new HarmonyMethod(typeof(NativeClassicFormatUi), nameof(RefreshClassicFilterIcon)));
    }

    private static void AddClassicSetFilter(CollectionManagerDisplay __instance)
    {
        if (!NativeUIProbe.IsolatedLaunch || LocalDecks.ClassicCards.Value.Length == 0) return;
        var set = GameDbf.GetIndex().GetCardSet(TAG_CARD_SET.VANILLA);
        if (set == null) return;
        var select = (SetFilterItem.ItemSelectedCallback)Delegate.CreateDelegate(typeof(SetFilterItem.ItemSelectedCallback),
            __instance, AccessTools.Method(typeof(CollectionManagerDisplay), "SetFilterCallback"));
        // The browsing tray uses FT_WILD even when showing Standard. Only the Classic editor
        // restricts class tabs to the original nine. EditModeOnly also removes the row on Done.
        // PopulateSetFilters can select a row before Arrange applies EditModeOnly.
        ((SetFilterTray)setFilterTray.GetValue(__instance)).AddItem(NativeStrings.Get("GLOBAL_CLASSIC", "Classic"), set.FilterIconTexture,
            new UnityEngine.Vector2((float)set.FilterIconOffsetX, (float)set.FilterIconOffsetY),
            (sets, cards, format, item, transition) => {
                if (NativeUIProbe.CanFilterClassicDeck(CollectionManager.Get()?.GetEditedDeck()))
                    select(sets, cards, format, item, transition);
            }, new List<TAG_CARD_SET> { TAG_CARD_SET.VANILLA }, FormatType.FT_CLASSIC, false, true);
    }

    private static void RefreshClassicFilterIcon(SetFilterItem __instance, UnityEngine.Vector2? __0)
    {
        if (!NativeUIProbe.IsolatedLaunch || !__0.HasValue || __instance.FormatType != FormatType.FT_CLASSIC) return;
        var texture = __instance.IconTexture;
        if (texture == null) return;
        // The native asset callback sets the row's texture and offset after the tray may already have selected it.
        var tray = __instance.GetComponentInParent<SetFilterTray>(true);
        if (tray != null && (selectedSetFilter.GetValue(tray) as SetFilterItem) == __instance)
            (setFilterToggle.GetValue(tray) as CollectionSetFilterDropdownToggle)?.SetToggleIcon(texture, __0.Value);
    }

    private static void FilterClassicDeck(CollectionPageManager __instance, CollectionDeck __0)
    {
        if (NativeUIProbe.IsolatedLaunch && NativeUIProbe.CanFilterClassicDeck(__0))
            __instance.FilterByCardSets(new System.Collections.Generic.List<TAG_CARD_SET> { TAG_CARD_SET.VANILLA }, false);
    }

    // The card info pane has no Classic theme assets in this client; use the Standard pane theme
    // while keeping the card's Classic set label and the Classic collection book theme.
    private static void BeginCardInfoPaneUpdate(out bool __state)
    {
        __state = updatingCardInfoPane;
        updatingCardInfoPane = true;
    }

    private static void EndCardInfoPaneUpdate(bool __state)
    {
        updatingCardInfoPane = __state;
    }

    private static void CardInfoPaneTheme(ref FormatType __result)
    {
        if (updatingCardInfoPane && NativeUIProbe.IsolatedLaunch)
            __result = (FormatType)NativeUIProjection.CardInfoPaneTheme((int)__result);
    }

    private static Material sepiaHeroIcon;

    private static void ClassicHeroIcon(GameObject ___m_heroClassIcon)
    {
        if (!ClassicCompatibility.Decorations || !NativeUIProbe.IsolatedLaunch || SceneMgr.Get()?.GetMode() != SceneMgr.Mode.COLLECTIONMANAGER
            || Options.GetFormatType() != FormatType.FT_CLASSIC || ___m_heroClassIcon == null) return;

        // The current widget draws its normal icon even on the Classic tray. Keep the class's
        // atlas coordinates on its existing per-renderer material instance.
        if (sepiaHeroIcon == null)
            sepiaHeroIcon = LoadMaterial("HeroPickerButton_ClassIcon_Sepia.mat:4d2402d9346fe9e419597ba13270ab7f");
        var material = ___m_heroClassIcon.GetComponent<Renderer>()?.material;
        if (material == null || sepiaHeroIcon == null) return;
        var offset = material.mainTextureOffset;
        var scale = material.mainTextureScale;
        int queue = material.renderQueue;
        material.shader = sepiaHeroIcon.shader;
        material.CopyPropertiesFromMaterial(sepiaHeroIcon);
        material.name = sepiaHeroIcon.name + " (Instance)";
        material.mainTextureOffset = offset;
        material.mainTextureScale = scale;
        material.renderQueue = queue;
    }

    internal static void ReloadHeroes(DeckPickerTrayDisplay tray)
    {
        // A format switch updates the valid classes but leaves the previously instantiated hero buttons in place.
        var load = AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "LoadHeroButtons");
        tray.StartCoroutine((IEnumerator)load.Invoke(tray, new object[] { null }));
    }

    private static void AllowClassicLeague(FormatType __0, ref bool __result)
    {
        if (__0 == FormatType.FT_CLASSIC && NativeUIProbe.IsolatedLaunch)
            __result = NativeFormatLock.ClassicPlayAvailable;
    }

    private static void AddClassicPages(DeckPickerTrayDisplay __instance)
    {
        if (!NativeUIProbe.IsolatedLaunch || !ClassicCompatibility.Enabled) return;
        var pages = (IDictionary)formatConfig.GetValue(__instance);
        if (pages == null || !pages.Contains(VisualsFormatType.VFT_STANDARD)) {
            ClassicCompatibility.Disable("The deck tray has no compatible format configuration.");
            return;
        }
        if (!pages.Contains(VisualsFormatType.VFT_CLASSIC))
            pages.Add(VisualsFormatType.VFT_CLASSIC, pages[VisualsFormatType.VFT_STANDARD]);
    }

    private static void Playable(VisualsFormatType __0, ref bool __result)
    {
        if (NativeUIProbe.IsolatedLaunch && __0 == VisualsFormatType.VFT_CLASSIC)
            __result = IsCollectionScreen ? LocalDecks.ClassicStarters.Count != 0 : NativeFormatLock.ClassicPlayAvailable;
    }

    private static Material LoadMaterial(string reference)
    {
        if (!ClassicCompatibility.Decorations) return null;
        try {
            object loader = NativeUIProbe.RewardAssetLoader;
            var load = loader.GetType().GetMethods().Single(m => m.Name == "LoadMaterial" && m.GetParameters().Length == 2);
            return (Material)load.Invoke(loader, new[] { NativeRewardUI.AssetReference(load.GetParameters()[0].ParameterType, reference), false });
        } catch (Exception error) when (!(error is OutOfMemoryException)) {
            ClassicCompatibility.Decorations = false;
            log?.LogWarning("Classic artwork unavailable: " + error.Message);
            return null;
        }
    }

    private sealed class ClassicBadgeGuard : MonoBehaviour
    {
        private SwitchFormatButton button;
        private MeshRenderer owner;
        private Material classic, previousBadge;
        private bool replacedBadge, replacedMesh;
        private Renderer yearOverlay;
        private bool yearWasEnabled;
        private MeshFilter badgeMesh;
        private Mesh previousMesh, classicSourceMesh;

        internal void Apply(SwitchFormatButton target, MeshRenderer renderer, Material classicBadge)
        {
            button = target;
            owner = renderer;
            classic = classicBadge;
            enabled = true;
            Enforce();
        }

        internal void Restore(MeshRenderer renderer)
        {
            enabled = false;
            if (owner == null || owner != renderer) return;
            if (replacedBadge && owner.sharedMaterial == classic) owner.sharedMaterial = previousBadge;
            if (yearOverlay != null) yearOverlay.enabled = yearWasEnabled;
            if (replacedMesh && badgeMesh != null) badgeMesh.sharedMesh = previousMesh;
            replacedBadge = replacedMesh = false;
            button = null;
            owner = null;
            classic = null;
            previousBadge = null;
            yearOverlay = null;
            yearWasEnabled = false;
            badgeMesh = null;
            previousMesh = null;
            classicSourceMesh = null;
        }

        private void LateUpdate()
        {
            if (button == null || owner == null || classic == null)
            {
                enabled = false;
                return;
            }
            Enforce();
        }

        private void Enforce()
        {
            if (owner.sharedMaterial != classic)
            {
                previousBadge = owner.sharedMaterial;
                owner.sharedMaterial = classic;
                replacedBadge = true;
            }
            if (yearOverlay == null || classicSourceMesh == null)
            {
                var renderers = button.GetComponentsInChildren<MeshRenderer>(true);
                if (yearOverlay == null)
                    yearOverlay = renderers.FirstOrDefault(r => r.name == "IconYear_Quad");
                if (classicSourceMesh == null)
                {
                    var classicMesh = renderers.FirstOrDefault(r => r != owner && r.sharedMaterial == classic);
                    classicSourceMesh = classicMesh == null ? null : classicMesh.GetComponent<MeshFilter>()?.sharedMesh;
                }
            }
            if (yearOverlay != null && yearOverlay.enabled)
            {
                yearWasEnabled = true;
                yearOverlay.enabled = false;
            }
            if (badgeMesh == null) badgeMesh = owner.GetComponent<MeshFilter>();
            if (badgeMesh != null && classicSourceMesh != null && badgeMesh.sharedMesh != classicSourceMesh)
            {
                previousMesh = badgeMesh.sharedMesh;
                badgeMesh.sharedMesh = classicSourceMesh;
                replacedMesh = true;
            }
        }
    }

    private static void RestoreBadge(SwitchFormatButton __instance, MeshRenderer ___m_buttonRenderer)
    {
        var guard = __instance == null ? null : __instance.GetComponent<ClassicBadgeGuard>();
        if (guard != null) guard.Restore(___m_buttonRenderer);
    }

    private static void UpdateBadge(SwitchFormatButton __instance, VisualsFormatType ___m_visualsFormatType, MeshRenderer ___m_buttonRenderer)
    {
        if (!NativeUIProbe.IsolatedLaunch || ___m_visualsFormatType != VisualsFormatType.VFT_CLASSIC || ___m_buttonRenderer == null) return;
        try
        {
            if (badge == null) badge = LoadMaterial(Badge);
            if (badge != null)
            {
                // The button's initial Standard VisualController state can finish after UpdateIcon and re-enable IconYear_Quad.
                var guard = __instance.GetComponent<ClassicBadgeGuard>() ?? __instance.gameObject.AddComponent<ClassicBadgeGuard>();
                guard.Apply(__instance, ___m_buttonRenderer, badge);
            }
        }
        catch (Exception error) { log.LogWarning("Classic switcher badge: " + error.Message); }
    }

    internal static bool Failed(Transform popup) => failedWrapper != null && failedWrapper.IsChildOf(popup);

    internal static bool IsCollectionScreen => SceneMgr.Get()?.GetMode() == SceneMgr.Mode.COLLECTIONMANAGER;

    private static void PrepareFormatPicker(DeckPickerTrayDisplay __instance, Widget ___m_formatTypePickerWidget,
        bool ___m_inHeroPicker, ref string __result)
    {
        var picker = ___m_formatTypePickerWidget;
        if (!NativeUIProbe.IsolatedLaunch || LocalDecks.ClassicStarters.Count == 0 || picker == null) return;
        if (SceneMgr.Get()?.GetMode() == SceneMgr.Mode.TOURNAMENT)
        {
            if (!NativeFormatLock.ClassicPlayAvailable) return;
            // Use the full native row as the animation source, including the disabled Wild slot.
            if (EnsureButton(picker.transform, __instance) != null && __result == "2BUTTONS")
                __result = "3BUTTONS";
            return;
        }
        if (!___m_inHeroPicker || !IsCollectionScreen || (__result != "2BUTTONS" && __result != "2BUTTONS_WILD")) return;

        try
        {
            if (!collectionClassicSlots.TryGetValue(picker, out _))
            {
                var wrapper = picker.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "FormatWrapper");
                var slot = wrapper?.Find("Casual");
                var mesh = slot?.Find("CasualButtonWrapper/CasualButton_mesh")?.GetComponent<MeshRenderer>();
                var banner = slot?.Find("CasualDescriptionBannerWrapper");
                if (mesh == null || banner == null || slot.GetComponentInChildren<Clickable>(true) == null) return;

                var texts = banner.GetComponentsInChildren(ProfileFormKit.TextType, true);
                if (texts.Length == 0) return;
                SetClassicPickerText(texts);
                SetClassicPickerIcon(mesh);
                collectionClassicSlots.Add(picker, slot);
            }

            // The deck editor uses the Casual slot for Classic. Keep Wild visible when the client offered it.
            if (__result == "2BUTTONS_WILD") __result = "3BUTTONS";
        }
        catch (Exception error) when (!(error is OutOfMemoryException))
        {
            log?.LogWarning("Classic deck editor picker: " + error.Message);
        }
    }

    private static void SelectCollectionClassic(Widget ___m_formatTypePickerWidget, ref string __0)
    {
        if (__0 == "CASUAL_BUTTON_CLICKED" && IsCollectionScreen && ___m_formatTypePickerWidget != null &&
            collectionClassicSlots.TryGetValue(___m_formatTypePickerWidget, out _))
            __0 = "CLASSIC_BUTTON_CLICKED";
    }

    private static void OpenCollectionClassicSlot(Widget ___m_formatTypePickerWidget,
        ref VisualsFormatType ___m_visualsFormatType, out bool __state)
    {
        __state = ___m_visualsFormatType == VisualsFormatType.VFT_CLASSIC && IsCollectionScreen &&
            ___m_formatTypePickerWidget != null && collectionClassicSlots.TryGetValue(___m_formatTypePickerWidget, out _);
        // The native OPEN animation uses this value to return the selected badge to its slot.
        if (__state) ___m_visualsFormatType = VisualsFormatType.VFT_CASUAL;
    }

    private static void RestoreCollectionFormat(ref VisualsFormatType ___m_visualsFormatType, bool __state)
    {
        if (__state) ___m_visualsFormatType = VisualsFormatType.VFT_CLASSIC;
    }

    internal static bool IsCollectionClassicButton(Widget picker, Clickable clickable) =>
        IsCollectionScreen && collectionClassicSlots.TryGetValue(picker, out var slot) && clickable.transform.IsChildOf(slot);

    private static void SetClassicPickerText(Component[] texts)
    {
        foreach (var text in texts)
        {
            AccessTools.Property(ProfileFormKit.TextType, "GameStringLookup").SetValue(text, false, null);
            ProfileFormKit.SetText(text, text.name.EndsWith("_Header", StringComparison.Ordinal)
                ? NativeStrings.Get("GLOBAL_CLASSIC", "Classic")
                : NativeStrings.Get("GLUE_TOURNAMENT_CLASSIC_DESC", "Build a deck with Classic cards."));
            ProfileFormKit.UpdateNow(text);
        }
    }

    private static void SetClassicPickerIcon(Renderer mesh)
    {
        if (!ClassicCompatibility.Decorations) return;
        if (icon == null) icon = LoadMaterial(Icon);
        var filter = mesh.GetComponent<MeshFilter>();
        if (icon == null || filter == null || filter.sharedMesh == null) return;
        if (classicIconFace == null)
        {
            // The native shield has a trimmed, asymmetric UV map. This artwork needs its entire texture.
            var bounds = filter.sharedMesh.bounds;
            float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            float left = bounds.center.x - radius, right = bounds.center.x + radius;
            float top = bounds.center.z - radius, bottom = bounds.center.z + radius;
            float y = bounds.max.y;
            classicIconFace = new Mesh {
                name = "Classic picker icon face",
                vertices = new[] { new Vector3(left, y, top), new Vector3(right, y, top),
                    new Vector3(left, y, bottom), new Vector3(right, y, bottom) },
                uv = new[] { UnityEngine.Vector2.one, UnityEngine.Vector2.up, UnityEngine.Vector2.right, UnityEngine.Vector2.zero },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
        }
        filter.sharedMesh = classicIconFace;
        mesh.sharedMaterial = icon;
    }

    internal static void UpdatePlayPickerLayout(PegUIElement button)
    {
        if (!playPickerLayouts.TryGetValue(button, out var layout)) return;
        foreach (var (target, position) in layout.Positions)
            if (target != null && target.localPosition != position) target.localPosition = position;
        // The native row grows its icons and banners from zero scale during OPEN. Match the cloned Wild visuals.
        foreach (var (source, target) in layout.Scales)
            if (source != null && target != null && target.localScale != source.localScale) target.localScale = source.localScale;
        bool showIcon = layout.WildIcon != null && layout.WildIcon.enabled && layout.WildIcon.gameObject.activeInHierarchy;
        if (layout.ClassicRoot.activeSelf != showIcon) layout.ClassicRoot.SetActive(showIcon);
        bool showBanner = layout.WildBanner.activeInHierarchy;
        if (layout.ClassicBanner.activeSelf != showBanner) layout.ClassicBanner.SetActive(showBanner);
    }

    internal static PegUIElement EnsureButton(Transform popup, DeckPickerTrayDisplay tray)
    {
        Transform wrapper = popup.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "FormatWrapper");
        if (wrapper == null || wrapper == failedWrapper) return null;
        Transform existing = wrapper.Find("ClassicFormat");
        if (existing != null) return existing.GetComponentInChildren<PegUIElement>(true);
        Transform standard = wrapper.Find("StandardFormat"), wild = wrapper.Find("WildFormat"), casual = wrapper.Find("Casual");
        if (standard == null || wild == null || casual == null) return null;
        var anchors = new[] { standard.Find("StandardButtonWrapper"), wild.Find("WildButtonWrapper"), casual.Find("CasualButtonWrapper") };
        var homes = new[] { standard.Find("StandardActiveBone"), wild.Find("WildActiveBone"), casual.Find("CasualActiveBone") };
        Transform banner = wild.Find("WildDescriptionBannerWrapper");
        if (anchors.Any(a => a == null) || homes.Any(h => h == null) || banner == null) return null;
        var wildIcon = anchors[1].Find("WildButton_mesh")?.GetComponent<MeshRenderer>();
        if (wildIcon == null) return null;
        var root = new GameObject("ClassicFormat");
        root.SetActive(false);
        root.layer = wild.gameObject.layer;
        root.transform.SetParent(wrapper, false);
        root.transform.localRotation = wild.localRotation;
        root.transform.localScale = wild.localScale;
        root.transform.localPosition = wild.localPosition;
        try
        {
            // Copy only the authored visuals. The Wild Clickable and its disabled-state/event bindings stay on Wild.
            Transform button = new GameObject("ClassicButtonWrapper").transform;
            button.gameObject.layer = anchors[1].gameObject.layer;
            button.SetParent(root.transform, false);
            button.localPosition = homes[1].localPosition;
            button.localRotation = homes[1].localRotation;
            button.localScale = anchors[1].localScale;
            Transform mesh = UnityEngine.Object.Instantiate(wildIcon.transform, button, false);
            Transform label = UnityEngine.Object.Instantiate(banner, root.transform, false);
            var texts = label.GetComponentsInChildren(ProfileFormKit.TextType, true);
            foreach (var t in label.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("UberText_RenderObject", StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
            root.SetActive(true);
            SetClassicPickerText(texts);
            var bounds = mesh.GetComponent<MeshFilter>().sharedMesh.bounds;
            SetClassicPickerIcon(mesh.GetComponent<Renderer>());
            var collider = mesh.gameObject.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            var hit = mesh.gameObject.AddComponent<PegUIElement>();
            Transform glow = mesh.Find("ButtonHover_Glow");
            if (glow != null)
            {
                hit.AddEventListener(UIEventType.ROLLOVER, _ => glow.gameObject.SetActive(true));
                hit.AddEventListener(UIEventType.ROLLOUT, _ => glow.gameObject.SetActive(false));
            }
            hit.AddEventListener(UIEventType.RELEASE, _ => {
                if (tray != null && tray.IsModeSwitchShowing)
                    popupEvent.Invoke(tray, new object[] { "CLASSIC_BUTTON_CLICKED" });
            });

            // These glyph meshes were created after the popup registered its authored children.
            // A null set registers them for cleanup with the popup's own render pass.
            var popupRoot = wrapper.GetComponentInParent<Hearthstone.UI.PopupRoot>();
            if (popupRoot != null)
                AccessTools.Method(typeof(Hearthstone.UI.PopupRoot), "ApplyPopupRendering")
                    .Invoke(popupRoot, new object[] { label, null, true, banner.gameObject.layer, true });

            // Measure the stationary anchors, since native OPEN animates the actual buttons from the switcher.
            var slots = new[] { anchors[0], anchors[1], button, anchors[2] };
            var rests = new[] { homes[0].localPosition, homes[1].localPosition, homes[1].localPosition, homes[2].localPosition };
            var ends = new[] { homes[1], homes[2] }.Select(a => wrapper.InverseTransformPoint(a.position)).OrderBy(p => p.x).ToArray();
            var layout = new PlayPickerLayout {
                WildIcon = wildIcon, WildBanner = banner.gameObject, ClassicRoot = root, ClassicBanner = label.gameObject,
                Scales = new[] { (wild, root.transform), (anchors[1], button), (wildIcon.transform, mesh),
                    (banner, label), (banner.Find("WildBanner"), label.Find("WildBanner")) }
            };
            for (int i = 0; i < slots.Length; ++i)
            {
                Transform slot = slots[i];
                Vector3 center = Vector3.Lerp(ends[0], ends[1], i / 3f);
                Transform owner = slot.parent;
                slot.localPosition = rests[i];
                owner.localScale *= 0.75f;
                Vector3 scaled = wrapper.InverseTransformPoint(slot.position);
                owner.localPosition += center - scaled;
                // The native opening animation moves the format root and can also move the badge within it.
                layout.Positions.Add((owner, owner.localPosition));
                layout.Positions.Add((slot, slot.localPosition));
            }
            playPickerLayouts.Add(hit, layout);
            UpdatePlayPickerLayout(hit);
            return hit;
        }
        catch (Exception error)
        {
            failedWrapper = wrapper;
            UnityEngine.Object.Destroy(root);
            log.LogWarning("Classic picker button: " + error.Message);
            return null;
        }
    }
}
