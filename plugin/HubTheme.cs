using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using Material = UnityEngine.Material;
using Renderer = UnityEngine.Renderer;

// Main-menu theme: one native expansion/holiday "box dressing" on the hub, chosen in the shop's Themes tab (owner 2026-10-25).
// Retail picks the dressing as the BOX_DRESSING row whose EVENT_TIMING is active (BoxDressingManager.GetCurrentBoxDressing),
// and Box.ShowEventBoxDressing waits until server event timings arrive. Offline they never arrive, so the hub always shows
// the classic box. This answers the record from the launch theme and lifts the "timings received" gate only for the
// duration of that one native call; no global event timing, clock or server state is faked.
// The theme is fixed per launch: the profile's selection, or for "Random owned" one owned theme rolled at launch.
// Classic -> theme can be dressed live; theme -> theme or theme -> Classic needs a restart (live re-dress leaves the
// previous dressing's destroyed materials on the box), so the shop says the change appears at the next start.
internal static class HubTheme
{
    private const float PollSeconds = 2f;
    private static ManualLogSource log;
    private static ConfigFile config;
    private static ConfigEntry<string> overrideTheme, lastTheme;
    private static PropertyInfo received;
    private static FieldInfo dressingActive;
    private static DateTime stamp;
    private static float next;
    private static bool forcing, catalogLogged, active, lateDressed;
    private static string launch, shown = "", overrideApplied = "";

    // The theme this launch shows (a ThemeKeys value), or null until the profile is available.
    internal static string LaunchTheme => launch;

    internal static void Initialize(Harmony harmony, ManualLogSource logger, ConfigFile file)
    {
        log = logger;
        config = file;
#if !SOLOSTONE_RELEASE
        overrideTheme = file.Bind("Hub", "Theme", "",
            "Verification aid: a native box dressing name (e.g. VIOLET, CATA, HALLOWS_END) shown instead of the player's theme. Empty = the theme chosen in the shop.");
#endif
        lastTheme = file.Bind("Hub", "LastLaunchTheme", "",
            "Managed by SoloStone: the theme the previous launch showed, so \"Random owned\" re-rolls to a different look.");
        overrideApplied = overrideTheme?.Value ?? ""; // no Hub.Theme override in a public build (I2c)
#if !SOLOSTONE_RELEASE
        TestControlShop.LaunchHubTheme = () => launch;
#endif
        try
        {
            received = AccessTools.Property(typeof(EventTimingManager), "HasReceivedEventTimingsFromServer");
            dressingActive = AccessTools.Field(typeof(Box), "m_eventBoxDressingActive");
            harmony.Patch(AccessTools.Method(typeof(BoxDressingManager), "GetCurrentBoxDressing"),
                prefix: new HarmonyMethod(typeof(HubTheme), nameof(CurrentDressing)));
            harmony.Patch(AccessTools.Method(typeof(Box), "ShowEventBoxDressing"),
                prefix: new HarmonyMethod(typeof(HubTheme), nameof(BeforeShow)),
                postfix: new HarmonyMethod(typeof(HubTheme), nameof(AfterShow)));
            // Retail's Box.ApplyBoxDressingMaterials also paints the drawer mesh with the dressing's box material, which is
            // the dark door/button material, not the classic blue panel. Keep the drawer's own materials (all themes).
            harmony.Patch(AccessTools.Method(typeof(Box), "ApplyBoxDressingMaterials"),
                prefix: new HarmonyMethod(typeof(HubTheme), nameof(BeforeApplyMaterials)),
                postfix: new HarmonyMethod(typeof(HubTheme), nameof(AfterApplyMaterials)));
            stamp = File.GetLastWriteTimeUtc(file.ConfigFilePath);
            active = true;
            log.LogInfo("HUB_THEME installed override=" + (overrideApplied.Length == 0 ? "(none)" : overrideApplied));
        }
        catch (Exception error) { log.LogWarning("HUB_THEME hooks failed; classic box only: " + error); }
    }

    // Resolve once per launch, as soon as the profile is loaded. Never throws.
    private static string Resolve()
    {
        if (launch != null) return launch;
        try
        {
            var profile = LocalLadder.Profile;
            if (profile == null) return null;
            string selected = profile.SelectedHubTheme;
            string previous = lastTheme?.Value ?? "";
            launch = selected == LocalHubCosmetics.RandomTheme
                ? LocalHubCosmetics.RollTheme(profile.UsableHubThemes, previous, new Random().Next())
                : LocalHubCosmetics.KnownTheme(selected) && profile.OwnsHubTheme(selected) ? selected : LocalHubCosmetics.ClassicTheme;
            if (lastTheme != null && lastTheme.Value != launch) lastTheme.Value = launch;
            log.LogInfo("HUB_THEME launch theme=" + launch + " selected=" + selected + " previous=" + (previous.Length == 0 ? "(none)" : previous));
        }
        catch (Exception error) { launch = LocalHubCosmetics.ClassicTheme; log.LogWarning("HUB_THEME resolve failed; classic box " + error); }
        return launch;
    }

    private static bool TryTheme(out BoxDressing.BoxDressingType type)
    {
        type = default(BoxDressing.BoxDressingType);
        string value = (overrideTheme?.Value ?? "").Trim();
        if (value.Length == 0) value = Resolve() ?? "";
        if (value.Length == 0 || value == LocalHubCosmetics.ClassicTheme || value == "TEST_EVENT") return false;
        try { type = (BoxDressing.BoxDressingType)Enum.Parse(typeof(BoxDressing.BoxDressingType), value, true); }
        catch (Exception) { return false; }
        return Enum.IsDefined(typeof(BoxDressing.BoxDressingType), type);
    }

    private static bool CurrentDressing(ref BoxDressingDbfRecord __result)
    {
        try
        {
            if (!TryTheme(out var type)) return true;
            BoxDressingDbfRecord record = null;
            try { record = GameDbf.BoxDressing?.GetRecords().FirstOrDefault(row => row.BoxDressingType == type); }
            catch (Exception) { record = null; }
            if (record == null)
            {
                record = new BoxDressingDbfRecord();
                record.SetVar("BOX_DRESSING_TYPE", type);
            }
            __result = record;
            return false;
        }
        catch (Exception error) { log?.LogWarning("HUB_THEME dressing lookup failed " + error); return true; }
    }

    private static void BeforeShow()
    {
        try
        {
            if (!TryTheme(out _)) return;
            var manager = EventTimingManager.Get();
            if (manager == null || manager.HasReceivedEventTimingsFromServer) return;
            received.SetValue(manager, true, null);
            forcing = true;
        }
        catch (Exception error) { log?.LogWarning("HUB_THEME gate lift failed " + error); }
    }

    // Postfix, not finalizer: if the native call throws, Tick restores the gate on its next poll.
    private static void AfterShow() { RestoreGate(); }

    private static void RestoreGate()
    {
        if (!forcing) return;
        forcing = false;
        try { received.SetValue(EventTimingManager.Get(), false, null); }
        catch (Exception error) { log.LogWarning("HUB_THEME restore failed " + error); }
    }

    // Drawer renderer and its materials as the classic box built them, captured before the first dressing is applied.
    private static Renderer drawerMesh;
    private static Material[] drawerOriginal;
    private static string drawerLoggedState = "";

    private static Renderer DrawerMesh(Box box)
    {
        try { return box?.m_Drawer == null || UniversalInputManager.UsePhoneUI ? null : box.m_Drawer.GetDrawerMesh(); }
        catch (Exception) { return null; }
    }

    // Box renderers' materials as the classic box built them, kept from the first application, so the materials the
    // dressing painted on (the ones that changed) can be told apart from the buttons and trim it left alone.
    private static readonly System.Collections.Generic.Dictionary<Renderer, Material[]> boxClassic =
        new System.Collections.Generic.Dictionary<Renderer, Material[]>();
    private static Box boxClassicOwner;

    private static void CaptureBoxMaterials(Box box)
    {
        if (box == null || boxClassicOwner == box && boxClassic.Count > 0) return;
        boxClassic.Clear();
        foreach (var renderer in box.GetComponentsInChildren<Renderer>(true))
            if (renderer != null) boxClassic[renderer] = renderer.sharedMaterials;
        boxClassicOwner = box;
    }

    private static void BeforeApplyMaterials(Box __instance)
    {
        try
        {
            CaptureBoxMaterials(__instance);
            var mesh = DrawerMesh(__instance);
            if (mesh == null || drawerOriginal != null && drawerMesh == mesh) return;
            var materials = mesh.sharedMaterials;
            if (materials == null || materials.Length == 0 || materials.Any(material => material == null)) return;
            drawerMesh = mesh;
            drawerOriginal = (Material[])materials.Clone();
        }
        catch (Exception error) { log?.LogWarning("HUB_THEME drawer capture failed " + error); }
    }

    // Runs after every native application (it is called again when the dressing finishes loading); fails closed to
    // the dressed drawer if nothing was captured or the captured materials are gone.
    private static void AfterApplyMaterials(Box __instance)
    {
        try
        {
            var mesh = DrawerMesh(__instance);
            if (mesh == null || drawerOriginal == null || drawerMesh != mesh || drawerOriginal.Any(material => material == null)) return;
            var materials = ThemedDrawer(__instance) ?? drawerOriginal;
            mesh.sharedMaterials = materials;
            string state = materials == drawerOriginal ? "classic" : drawerThemeKey;
            if (state == drawerLoggedState) return;
            drawerLoggedState = state;
            log.LogInfo("HUB_THEME drawer " + (materials == drawerOriginal ? "keeps classic" : "recoloured for " + drawerThemeKey) + " materials count=" + materials.Length);
        }
        catch (Exception error) { log?.LogWarning("HUB_THEME drawer restore failed " + error); }
    }

    // Themes whose drawer panel is recoloured: the classic blue becomes the theme's hue (target hue 0..1, saturation and
    // brightness multipliers). Only blue pixels move, so the gold frame and icons keep their colours.
    private static readonly System.Collections.Generic.Dictionary<string, float[]> drawerPalette =
        new System.Collections.Generic.Dictionary<string, float[]> { { "CATA", new[] { 0.06f, 1.1f, 1.15f } } };
    private static Material[] drawerThemed;
    private static string drawerThemeKey = "";

    // Colour of the dressing's box: {hue 0..1, saturation multiplier, brightness multiplier} for the drawer recolour, from
    // the textures the dressing painted on the box (fallback: its widget's textures); null when none could be read.
    private static float[] DressingPalette(Box box)
    {
        var textures = new System.Collections.Generic.List<UnityEngine.Texture>();
        var drawer = DrawerMesh(box);
        if (boxClassicOwner == box)
            foreach (var entry in boxClassic)
            {
                var renderer = entry.Key;
                if (renderer == null || renderer == drawer) continue;
                var now = renderer.sharedMaterials;
                if (now == null || entry.Value == null) continue;
                for (int i = 0; i < now.Length && i < entry.Value.Length; i++)
                {
                    var material = now[i];
                    if (material == null || material == entry.Value[i]) continue;
                    var texture = material.mainTexture;
                    var shader = material.shader;
                    string shaderName = shader != null ? shader.name ?? "" : "";
                    if (texture != null && !textures.Contains(texture) && !shaderName.Contains("Additive") && !shaderName.Contains("Particle"))
                        textures.Add(texture);
                }
            }
        if (textures.Count == 0 && box?.m_eventBoxDressingWidget != null)
            foreach (var renderer in box.m_eventBoxDressingWidget.GetComponentsInChildren<UnityEngine.MeshRenderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material == null) continue;
                var texture = material.mainTexture;
                var shader = material.shader;
                string shaderName = shader != null ? shader.name ?? "" : "";
                if (texture != null && !textures.Contains(texture) && !shaderName.Contains("Additive") && !shaderName.Contains("Particle"))
                    textures.Add(texture);
            }
        double x = 0, y = 0, sum = 0, value = 0;
        int count = 0;
        foreach (var texture in textures)
        {
            var target = UnityEngine.RenderTexture.GetTemporary(32, 32, 0, UnityEngine.RenderTextureFormat.ARGB32);
            var previous = UnityEngine.RenderTexture.active;
            UnityEngine.Texture2D copy = null;
            try
            {
                UnityEngine.Graphics.Blit(texture, target, UnityEngine.Vector2.one, UnityEngine.Vector2.zero);
                UnityEngine.RenderTexture.active = target;
                copy = new UnityEngine.Texture2D(32, 32, UnityEngine.TextureFormat.RGBA32, false);
                copy.ReadPixels(new UnityEngine.Rect(0, 0, 32, 32), 0, 0, false);
                foreach (var p in copy.GetPixels32())
                {
                    float r = p.r / 255f, g = p.g / 255f, b = p.b / 255f;
                    float max = UnityEngine.Mathf.Max(r, UnityEngine.Mathf.Max(g, b)), min = UnityEngine.Mathf.Min(r, UnityEngine.Mathf.Min(g, b));
                    if (p.a < 200 || max < 0.25f) continue;
                    float d = max - min;
                    sum += d / max;
                    value += max;
                    count++;
                    if (d < 0.06f) continue;
                    float h = max == r ? ((g - b) / d + 6f) % 6f : max == g ? (b - r) / d + 2f : (r - g) / d + 4f;
                    double angle = h / 6f * 2 * System.Math.PI;
                    x += System.Math.Cos(angle) * d;
                    y += System.Math.Sin(angle) * d;
                }
            }
            catch (Exception) { }
            finally
            {
                UnityEngine.RenderTexture.active = previous;
                UnityEngine.RenderTexture.ReleaseTemporary(target);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }
        if (count == 0) return null;
        double turn = x * x + y * y < 1e-6 ? 0 : System.Math.Atan2(y, x) / (2 * System.Math.PI);
        float hue = (float)(turn < 0 ? turn + 1 : turn), saturation = (float)(sum / count), brightness = (float)(value / count);
        // Saturation follows the box: only fully saturated boxes (gold, lava) get the tuned boost; muted ones (lavender,
        // silver, grey) get a proportionally calmer drawer.
        float satMul = UnityEngine.Mathf.Clamp(saturation / 0.7f, 0.12f, 1.1f);
        if (satMul >= 1.1f) return new[] { hue, 1.1f, 1.15f };
        return new[] { hue, satMul, UnityEngine.Mathf.Clamp(brightness / 0.55f, 1f, 1.15f) };
    }

    private static Material[] ThemedDrawer(Box box)
    {
        string key = (overrideTheme?.Value ?? "").Trim();
        if (key.Length == 0) key = launch ?? "";
        key = key.ToUpperInvariant();
        if (key.Length == 0 || key == LocalHubCosmetics.ClassicTheme.ToUpperInvariant() || key == "TEST_EVENT") return null;
        if (drawerThemed != null && drawerThemeKey == key && drawerThemed.All(material => material != null)) return drawerThemed;
        try
        {
            if (!drawerPalette.TryGetValue(key, out var palette))
            {
                // No hand-tuned entry: take the colour from the dressing's own box textures. Not ready yet -> try next application.
                palette = DressingPalette(box);
                if (palette == null) return null;
                log?.LogInfo("HUB_THEME drawer palette for " + key + " derived from dressing hue=" + palette[0].ToString("0.000")
                    + " sat*=" + palette[1].ToString("0.00") + " val*=" + palette[2].ToString("0.00"));
            }
            var made = new Material[drawerOriginal.Length];
            for (int i = 0; i < made.Length; i++)
            {
                var source = drawerOriginal[i];
                made[i] = source.mainTexture == null ? source
                    : new Material(source) { name = source.name + " (SoloStone " + key + ")", mainTexture = Recolored(source.mainTexture, palette) };
            }
            drawerThemed = made;
            drawerThemeKey = key;
            return made;
        }
        catch (Exception error) { log?.LogWarning("HUB_THEME drawer recolour failed " + error); return null; }
    }

    private static UnityEngine.Texture2D Recolored(UnityEngine.Texture source, float[] palette)
    {
        int width = source.width, height = source.height;
        var target = UnityEngine.RenderTexture.GetTemporary(width, height, 0, UnityEngine.RenderTextureFormat.ARGB32);
        var previous = UnityEngine.RenderTexture.active;
        UnityEngine.Texture2D copy = null;
        try
        {
            UnityEngine.Graphics.Blit(source, target, UnityEngine.Vector2.one, UnityEngine.Vector2.zero);
            UnityEngine.RenderTexture.active = target;
            copy = new UnityEngine.Texture2D(width, height, UnityEngine.TextureFormat.RGBA32, false) { name = source.name + " (SoloStone drawer)" };
            copy.ReadPixels(new UnityEngine.Rect(0, 0, width, height), 0, 0, false);
        }
        catch
        {
            if (copy != null) UnityEngine.Object.Destroy(copy);
            throw;
        }
        finally
        {
            UnityEngine.RenderTexture.active = previous;
            UnityEngine.RenderTexture.ReleaseTemporary(target);
        }
        var pixels = copy.GetPixels32();
        int moved = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            float r = p.r / 255f, g = p.g / 255f, b = p.b / 255f;
            float max = UnityEngine.Mathf.Max(r, UnityEngine.Mathf.Max(g, b)), min = UnityEngine.Mathf.Min(r, UnityEngine.Mathf.Min(g, b));
            float v = max, s = max <= 0f ? 0f : (max - min) / max;
            if (s < 0.25f || max != b) continue; // blue-dominant pixels only
            float h = (4f + (r - g) / (max - min)) / 6f;
            if (h < 0.5f || h > 0.72f) continue;
            h = ((palette[0] + (h - 0.6f) * 0.25f) % 1f + 1f) % 1f;
            s = UnityEngine.Mathf.Clamp01(s * palette[1]);
            v = UnityEngine.Mathf.Clamp01(v * palette[2]);
            float k = h * 6f;
            int sector = (int)k;
            float f = k - sector, lo = v * (1f - s), fall = v * (1f - s * f), rise = v * (1f - s * (1f - f));
            float nr, ng, nb;
            switch (sector % 6)
            {
                case 0: nr = v; ng = rise; nb = lo; break;
                case 1: nr = fall; ng = v; nb = lo; break;
                case 2: nr = lo; ng = v; nb = rise; break;
                case 3: nr = lo; ng = fall; nb = v; break;
                case 4: nr = rise; ng = lo; nb = v; break;
                default: nr = v; ng = lo; nb = fall; break;
            }
            pixels[i] = new UnityEngine.Color32((byte)(nr * 255f + 0.5f), (byte)(ng * 255f + 0.5f), (byte)(nb * 255f + 0.5f), p.a);
            moved++;
        }
        copy.SetPixels32(pixels);
        copy.wrapMode = source.wrapMode;
        copy.filterMode = source.filterMode;
        copy.Apply(false, true);
        log?.LogInfo("HUB_THEME drawer texture " + source.name + " recoloured pixels=" + moved + "/" + pixels.Length);
        return copy;
    }

    private static bool Dressed(Box box) => dressingActive != null && box != null && (bool)dressingActive.GetValue(box);

    // The shop equipped a theme. True when the box shows it now or once the shop closes (a classic box takes a theme
    // live); false when it appears only at the next start (re-dressing or undressing needs a restart).
    internal static bool Equipped(string key)
    {
        try
        {
            if (!active || (overrideTheme?.Value ?? "").Trim().Length != 0) return false;
            string current = Resolve();
            if (current == null) return false;
            if (key == current) return true;
            if (current != LocalHubCosmetics.ClassicTheme || key == LocalHubCosmetics.RandomTheme
                || key == LocalHubCosmetics.ClassicTheme || !LocalHubCosmetics.KnownTheme(key) || Dressed(Box.Get())) return false;
            // Shop.Open hid any dressing; closing it runs UpdateEventBoxDressingWithConfig, which dresses the box.
            launch = key;
            if (lastTheme != null) lastTheme.Value = key;
            log.LogInfo("HUB_THEME live classic -> " + key);
            return true;
        }
        catch (Exception error) { log?.LogWarning("HUB_THEME equip failed " + error); return false; }
    }

    internal static void Tick(float now)
    {
        if (!active || now < next) return;
        next = now + PollSeconds;
        if (forcing) { log.LogWarning("HUB_THEME native call did not complete; restoring gate"); RestoreGate(); }
        try
        {
            var scene = SceneMgr.Get();
            var box = Box.Get();
            if (scene == null || box == null || scene.GetMode() != SceneMgr.Mode.HUB) return;
            if (!catalogLogged) { catalogLogged = true; LogCatalog(box); }
            bool store = StoreManager.Get()?.IsShownOrWaitingToShow() == true;
            // The profile can load after the first dressing call: a classic box takes the launch theme once at HUB.
            if (!lateDressed && Resolve() != null && !store && !Dressed(box) && TryTheme(out _) && shown.StartsWith("none", StringComparison.Ordinal))
            {
                lateDressed = true;
                log.LogInfo("HUB_THEME dressing classic box with launch theme");
                box.UpdateEventBoxDressingWithConfig();
            }
            ReportShown(box);
            if (overrideTheme == null) return;
            var write = File.GetLastWriteTimeUtc(config.ConfigFilePath);
            if (write == stamp) return;
            stamp = write;
            config.Reload();
            string value = (overrideTheme.Value ?? "").Trim();
            if (value == overrideApplied) return;
            overrideApplied = value;
            if (Dressed(box) || value.Length == 0) { log.LogInfo("HUB_THEME override " + (value.Length == 0 ? "(none)" : value) + " applies at next start"); return; }
            log.LogInfo("HUB_THEME override live classic -> " + value);
            box.HideEventBoxDressing();
            box.UpdateEventBoxDressingWithConfig();
        }
        catch (Exception error) { active = false; log.LogWarning("HUB_THEME tick failed; disabled " + error); }
    }

    private static void ReportShown(Box box)
    {
        var spawnable = box.m_eventBoxDressingWidget == null ? null
            : box.m_eventBoxDressingWidget.GetComponentsInChildren<Spawnable>(true).FirstOrDefault();
        var item = spawnable == null ? null : AccessTools.Field(typeof(Spawnable), "m_itemData").GetValue(spawnable) as SpawnableLibrary.ItemData;
        var dressing = box.m_eventBoxDressingWidget == null ? null : box.m_eventBoxDressingWidget.GetComponentInChildren<EventBoxDressing>();
        string now = (item == null ? "none" : item.Name) + " dressing=" + (dressing == null ? "none" : dressing.gameObject.name)
            + " active=" + Dressed(box);
        if (now == shown) return;
        shown = now;
        log.LogInfo("HUB_THEME shown item=" + now);
    }

    private static void LogCatalog(Box box)
    {
        var loader = typeof(AssetLoader).GetMethod("Get").Invoke(null, null);
        var available = typeof(AssetLoader).GetMethod("IsRuntimeAssetVariantAvailable");
        var parameters = available.GetParameters();
        var options = Enum.ToObject(parameters[1].ParameterType, 0);
        Func<string, string> present = reference =>
        {
            if (string.IsNullOrEmpty(reference)) return "n/a";
            try { return (bool)available.Invoke(loader, new[] { Activator.CreateInstance(parameters[0].ParameterType, reference), options }) ? "true" : "false"; }
            catch (Exception error) { return "error:" + error.GetType().Name; }
        };
        var manager = EventTimingManager.Get();
        log.LogInfo("HUB_THEME timingsReceived=" + (manager != null && manager.HasReceivedEventTimingsFromServer));
        var spawnables = box.m_eventBoxDressingWidget == null ? new Spawnable[0]
            : box.m_eventBoxDressingWidget.GetComponentsInChildren<Spawnable>(true);
        foreach (var spawnable in spawnables)
        {
            var library = AccessTools.Field(typeof(Spawnable), "m_spawnableLibrary").GetValue(spawnable) as SpawnableLibrary;
            var items = library == null ? null : AccessTools.Field(typeof(SpawnableLibrary), "m_itemData").GetValue(library) as IList;
            if (items == null) continue;
            foreach (SpawnableLibrary.ItemData item in items)
                log.LogInfo("HUB_THEME item name=" + item.Name + " available=" + present(item.Reference));
        }
    }
}
