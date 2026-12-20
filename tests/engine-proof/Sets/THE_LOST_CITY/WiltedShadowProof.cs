using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;
using static StandardSetsProof;

internal static class WiltedShadowProof
{
    internal static void Run() => StandardSetsProof.Case("TLC_821", Unpinned_Wilted);
    private static void Unpinned_Wilted(Game g, Controller p, string id)
    {
        var shadow = Summon(p, id); shadow.BaseHealth += 40; var enemy = Summon(p.Opponent, "CS2_182"); enemy.BaseHealth = 20;
        var spell = Add(p, "CS1_130"); p.Hero.Damage = 15;
        var multiple = g.CloneExact(history: true); Summon(multiple.Player1, id);
        ((Minion)multiple.IdEntityDic[enemy.Id]).TakeHeal((IPlayable)multiple.IdEntityDic[spell.Id], 3);
        Core2026Proof.Check(((Minion)multiple.IdEntityDic[enemy.Id]).Damage == 12,
            "#470 full-health intent triggers both forced combats and the queued heal restores nothing");
        foreach (var next in new[] { g.CloneExact(history: true), Game.LoadSnapshot(g.SaveSnapshot()), g })
        {
            var victim = (Minion)next.IdEntityDic[enemy.Id];
            victim.TakeHeal((IPlayable)next.IdEntityDic[spell.Id], 3);
            Core2026Proof.Check(victim.Damage == 6 && next.Player1.Hero.Damage == 9,
                "#470 full-health intent triggers attack and restores 0; Lifesteal on the attack still resolves");
        }
        var wounded = Summon(p.Opponent, "CS2_182"); wounded.BaseHealth = 20; wounded.Damage = 4;
        wounded.TakeHeal(spell, 3);
        Core2026Proof.Check(wounded.Damage == 7, "#470 damaged target: attack resolves first and the heal clamps against the fresh wound");
        var doomed = Summon(p.Opponent, "CS2_231"); doomed.TakeHeal(spell, 10);
        Core2026Proof.Check(doomed.Zone.Type == Zone.GRAVEYARD, "Unpinned_Wilted death resolves before heal; cannot rescue");
        shadow.Silence(); int before = enemy.Damage; enemy.TakeHeal(spell, 1);
        Core2026Proof.Check(enemy.Damage == before - 1, "Silence removes heal-intent listener");
        ParkBoard(p); var other = Summon(p, id); ParkBoard(p); before = enemy.Damage; enemy.TakeHeal(spell, 1);
        Core2026Proof.Check(enemy.Damage == before - 1 && other.Zone.Type == Zone.SETASIDE, "leave-play removes listener");
    }
}
