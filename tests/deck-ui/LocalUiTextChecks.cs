using System.Text.Json;
using System.Text.RegularExpressions;

internal static class LocalUiTextChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var assembly = typeof(LocalUiText).Assembly;
        const string prefix = "SoloStone.Ui.";
        Dictionary<string, string> Read(string resource)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            using var json = JsonDocument.Parse(stream);
            return json.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        }

        var english = Read(prefix + "enUS.json");
        string englishHelp = string.Format(english["help.body"], NativeHelpText.DiscordInvite);
        string[] helpLines = englishHelp.Split('\n');
        check(english["help.body"] == NativeHelpText.BodyFormat && englishHelp == NativeHelpText.Body,
            "English Help resource and native fallback match");
        check(englishHelp.Length <= 720 && helpLines.Length <= 14 && helpLines.All(line => line.Length <= 120),
            "English Help fits the 1280x720 popup budget");
        check(englishHelp.Contains("not affiliated with Blizzard"), "English Help states Blizzard non-affiliation");
        CheckHelpControls(check);
        var files = assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        check(files.Contains(prefix + "zhCN.json"), "Chinese translations are embedded");
        foreach (string file in files)
        {
            var table = Read(file);
            check(english.Keys.ToHashSet().SetEquals(table.Keys), file + " matches English keys");
            foreach (var (key, value) in table)
            {
                check(!string.IsNullOrWhiteSpace(value) && !value.Contains(@"\n"), file + " valid text " + key);
                static IEnumerable<string> Slots(string text) =>
                    Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).OrderBy(v => v);
                check(Slots(value).SequenceEqual(Slots(english[key])), file + " placeholders " + key);
                _ = string.Format(value, new object[Slots(english[key]).Count()]);
            }
        }

        string locale = "zhCN";
        LocalUiText.LocaleProvider = () => locale;
        try
        {
            check(LocalUiText.Get("menu.change-profile", "") == "切换存档" && LocalUiText.Get("menu.report-issue", "") == "反馈问题",
                "Chinese game menu entries");
            check(LocalUiText.Get("report.include", "").EndsWith("开") && LocalUiText.Get("report.exclude", "").EndsWith("关"),
                "report save opt-in is explicit");
            check(LocalUiText.Format("report.summary", "", 2, "4 KB", LocalUiText.Get("report.excluded", ""), 3)
                == "压缩包内有 2 个文件，共 4 KB。\n未附带存档。\n已替换 3 处个人信息。\n未上传任何内容。", "report preview and privacy notice");
            check(LocalUiText.Get("save.choose", "") == "选择存档" && LocalUiText.Get("save.create", "") == "创建存档", "Chinese save headers");
            check(LocalUiText.Get("save.cosmetics", "") == "解锁全部外观" && LocalUiText.Get("save.cards", "") == "解锁当前环境全部卡牌"
                && LocalUiText.Get("save.hint", "").Contains("无法更改"), "Chinese sandbox options and lock warning");
            check(NpcDifficultyIds.All.Select(SaveMenuText.Level).SequenceEqual(new[] { "简单", "中等", "困难", "极限" })
                && SaveMenuText.Summary(NpcDifficultyIds.Extreme) == "敬请期待", "Chinese difficulty rows");
            check(SaveMenuText.Estimate("2.6", "31").Contains("2.6 小时") && SaveMenuText.PaceTip("relaxed-6x", "").Contains("6 倍"), "Chinese pace");
            const string name = "自定义 {0} Save";
            const string created = "2026-01-02T00:00:00Z";
            foreach (bool readable in new[] { true, false })
            {
                string body = NativeSaveDeleteText.Body(name, created, readable, true, "Bronze 3", 0, true, 4);
                check(body.Split('\n').Length == 4 && !body.Contains(@"\n") && body.Contains(name)
                    && body.Contains("2026年1月2日") && body.Contains("无法在游戏内恢复"), "Chinese confirmation preserves the name and uses real line breaks");
                check(readable ? body.Contains("青铜 3") && body.Contains("无限") && body.Contains("套牌数：4")
                    : body.Contains("无法读取") && !body.Contains("青铜"), "Chinese delete details");
            }
            var current = ProfileMenuRules.ManageRow("slot", name, false, true);
            check(current.Id == "save.current:slot" && current.Locked && current.Label == name + "（当前）"
                && ProfileMenuRules.ManageRow("legacy", name, true, false).Label == name + "（无法删除）", "Chinese labels preserve control ids");
            check(NativeSaveDeleteText.Failure("refused-current").Contains("切换存档")
                && NativeSaveDeleteText.Failure("failed:IO") == "无法删除存档：IO", "delete refusal and diagnostic");
            check(SaveMenuText.Unavailable("save file missing") == "（不可用：存档文件缺失）"
                && SaveMenuText.Unavailable("options unreadable").Contains("无法读取设置文件"), "localized unavailable rows");
            check(SaveMenuText.Notice("save-missing", name, false, "", "").Contains("存档文件缺失")
                && SaveMenuText.Notice("save-missing", name, true, "", "").Contains("移除"), "missing and removed saves are distinct");
            check(LocalUiText.Get("options.solostone", "") == "SoloStone 设置" && LocalUiText.Get("options.tracker", "") == "记牌器设置"
                && LocalUiText.Get("options.deck-inference", "").Contains("\n") && LocalUiText.Get("options.countdown", "").Contains("\n"),
                "Chinese options titles and two-line labels");
            check(LocalUiText.Format("options.pace", "", LocalUiText.Get("pace.name.standard-2x", "")) == "成长速度：标准"
                && LocalUiText.Format("options.difficulty", "", SaveMenuText.Level("hard")) == "对手难度：困难"
                && LocalUiText.Format("options.language", "", LocalUiText.Get("language.name.zhCN", "")) == "语言：简体中文"
                && LocalUiText.Format("options.restart", "", LocalUiText.Format("options.ui-mode", "", LocalUiText.Get("options.ui-mode.Phone", ""))) == "界面模式：手机（重启生效）",
                "Chinese options values, including a pending restart");
            check(LocalUiText.Get("options.tracker.enable-all", "") == "全部开启" && LocalUiText.Get("options.tracker.disable-all", "") == "全部关闭",
                "Chinese tracker master switch");
            string help = LocalUiText.Format("help.body", "", "invite");
            check(LocalUiText.Get("help.discord", "") == "加入 Discord" && help.Contains("Discord：invite\n\n")
                && help.StartsWith("SoloStone 是由社区推动的免费项目（github.com/KeyStarr/SoloStone）")
                && help.Contains("应要求退款。\n\n<b>构筑对战</b>") && help.Contains("与暴雪无关"),
                "Chinese Help starts with the refund notice, states Blizzard non-affiliation and preserves the supplied invite");
            check(LocalUiText.Get("future.key", "fallback") == "fallback", "unknown key fallback");
            foreach (var id in new[] { "frFR", null, "enUS" })
            {
                locale = id;
                help = LocalUiText.Format("help.body", "", "invite");
                check(LocalUiText.Get("options.tracker", "") == "Tracker Options" && LocalUiText.Format("options.difficulty", "", SaveMenuText.Level("hard")) == "NPC Difficulty: Hard"
                    && help.Contains("Discord: invite") && help.StartsWith("SoloStone is a free, community-driven project (github.com/KeyStarr/SoloStone).")
                    && help.Contains("should ask for a refund.\n\n<b>Constructed</b>"), "English options and Help fallback");
                check(LocalUiText.Get("menu.change-profile", "") == "Change Profile" && LocalUiText.Get("menu.report-issue", "") == "Report Issue",
                    "English game menu fallback");
                check(LocalUiText.Get("save.cosmetics", "") == "All cosmetics" && SaveMenuText.Level("medium") == "Medium"
                    && SaveMenuText.Estimate("2.6", "31") == "one meta deck ~2.6 h · half collection ~31 h", "English fallback");
                check(NativeSaveDeleteText.Body("My Save", created, true, false, "Gold 1", 1234, false, 1) ==
                    "Delete \"My Save\"?\nCreated 2 Jan 2026 · Real save\nRank Gold 1 · 1,234 gold · 1 deck\nIt leaves the save list and cannot be restored from the game.",
                    "English delete wording and singular deck");
            }
        }
        finally { LocalUiText.LocaleProvider = null; }
    }

    private static void CheckHelpControls(Action<bool, string> check)
    {
        check(NativeHelpText.IsDialogButtonId("help.discord") && NativeHelpText.IsDialogButtonId("help.close")
            && !NativeHelpText.IsDialogButtonId("home.help") && !NativeHelpText.IsDialogButtonId("help.close#2"),
            "only Help's exact dialog button ids receive the context exemption");

        var snapshot = new UiSnapshot();
        snapshot.Elements.Add(new UiElement { Id = "help.discord", Type = "Button", Label = NativeHelpText.DiscordLabel, Context = NativeHelpText.Body });
        snapshot.Elements.Add(new UiElement { Id = "help.close", Type = "Button", Label = NativeHelpText.CloseLabel, Context = NativeHelpText.Body });
        snapshot.Elements.Add(new UiElement { Id = "dialog.confirm", Type = "Button", Label = "OK", Context = NativeHelpText.Body });
        UiRules.Finish(snapshot);
        check(snapshot.Find("help.discord").Denied == null && snapshot.Find("help.close").Denied == null,
            "TestControl allows both Help buttons with the anti-scam body as context");
        check(snapshot.Find("dialog.confirm").Denied == "denylist:money", "other dialogs still check their context");

        snapshot.Find("help.discord").Label = "Payment";
        snapshot.Find("help.close").Type = "CheckoutButton";
        UiRules.Finish(snapshot);
        check(snapshot.Find("help.discord").Denied == "denylist:payment" && snapshot.Find("help.close").Denied == "denylist:checkout",
            "Help buttons still check their label and type");
    }
}

// Deck UI checks don't load the shop's native adapter or use its product ids.
internal static class NativeShopPurchase
{
    internal static bool IsLocalPmtId(long id) => throw new NotSupportedException();
}
