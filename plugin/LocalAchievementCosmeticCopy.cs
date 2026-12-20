using System;
using System.Linq;

// Player-facing acquisition copy for the closed achievement-exclusive cosmetic registry.
internal static class LocalAchievementCosmeticCopy
{
    internal static string ForHeroSkin(string heroSkinId, string retailFlavor, string locale, string featsLabel)
    {
        if (!AchievementExclusiveCosmetics.ContainsHeroSkin(heroSkinId)) return null;
        return Build(retailFlavor, LocalAchievementCatalog.All.Single(row => row.Reward.HeroSkinId == heroSkinId).Name, locale, featsLabel);
    }

    internal static string ForCardBack(int cardBackId, string retailDescription, string locale, string featsLabel)
    {
        if (!AchievementExclusiveCosmetics.ContainsCardBack(cardBackId)) return null;
        string flavor = (retailDescription ?? "").Replace("\r\n", "\n");
        int acquisition = flavor.IndexOf("\n\n", StringComparison.Ordinal);
        if (acquisition >= 0) flavor = flavor.Substring(0, acquisition);
        return Build(flavor, LocalAchievementCatalog.All.Single(row => row.Reward.CardBackId == cardBackId).Name, locale, featsLabel);
    }

    internal static string Build(string flavor, string feat, string locale, string featsLabel)
    {
        string prefix = (flavor ?? "").Trim();
        return (prefix.Length == 0 ? "" : prefix + "\n\n") + Hint(feat, locale, featsLabel);
    }

    private static string Hint(string feat, string locale, string featsLabel) => locale switch
    {
        "deDE" => $"Durch „{feat}“ freigeschaltet.\nÖffne „{featsLabel}“, um die Bedingung zu sehen.",
        "esES" or "esMX" => $"Se desbloquea con «{feat}».\nAbre «{featsLabel}» para consultar el requisito.",
        "frFR" => $"Débloqué via « {feat} ».\nOuvrez « {featsLabel} » pour voir la condition.",
        "itIT" => $"Si sblocca con «{feat}».\nApri «{featsLabel}» per vedere il requisito.",
        "jaJP" => $"「{feat}」を達成すると獲得。\n条件は「{featsLabel}」を開いて確認できます。",
        "koKR" => $"‘{feat}’ 달성 시 획득합니다.\n‘{featsLabel}’에서 조건을 확인할 수 있습니다.",
        "plPL" => $"Do zdobycia za „{feat}”.\nOtwórz „{featsLabel}”, aby sprawdzić warunek.",
        "ptBR" => $"Desbloqueado com «{feat}».\nAbra «{featsLabel}» para consultar o requisito.",
        "ruRU" => $"Открывается за «{feat}».\nОткройте раздел «{featsLabel}», чтобы узнать условие.",
        "thTH" => $"ได้รับเมื่อทำ “{feat}” สำเร็จ\nเปิด “{featsLabel}” เพื่อดูเงื่อนไข",
        "zhCN" => $"完成“{feat}”后获得。\n打开“{featsLabel}”查看达成条件。",
        "zhTW" => $"完成「{feat}」後獲得。\n開啟「{featsLabel}」查看達成條件。",
        _ => (string.IsNullOrWhiteSpace(feat) ? "" : "Earned through " + feat + (".!?…".Contains(feat.Last()) ? "\n" : ".\n"))
            + $"Open {featsLabel} to view the condition."
    };
}
