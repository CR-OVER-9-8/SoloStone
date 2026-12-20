using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    [GroupProof("batch5-card-presentation", ProofKind.Native)]
    private static void Batch5CardPresentation()
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var owner = match.Game.CurrentPlayer;
            foreach (var old in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(old));

            List<PowerHistoryData> Play(IPlayable source, ICharacter target = null)
            {
                owner.UsedMana = 0;
                FlushFieldHistory(match);
                int cursor = capture.WirePackets.Count;
                InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
                    && t.Source?.Id == source.Id && t.Target?.Id == target?.Id));
                FlushFieldHistory(match);
                return capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
            }

            var minions = new[] { "CS2_231", "CS2_182" }.Select(id => (Minion)QuestNativeProof.Add(owner, id)).ToArray();
            var fireball = QuestNativeProof.Add(owner, "CS2_029");
            var buffRows = Play(QuestNativeProof.Add(owner, "GIL_128"));
            AssertEmerissHistory(buffRows, minions, owner.Hero.Id, bot);
            Check(fireball.Zone == owner.HandZone && fireball.AppliedEnchantments?.Count is null or 0,
                "Emeriss leaves the Fire spell in hand unbuffed");

            var enemyHero = owner.Opponent.Hero;
            enemyHero.Damage = 7;
            var chow = (Minion)QuestNativeProof.Add(owner, "FP1_001");
            Play(chow);
            int deathCursor = capture.WirePackets.Count;
            chow.ToBeDestroyed = true;
            match.Game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            var deathRows = capture.HistorySnapshots(deathCursor).SelectMany(p => p.List).ToList();
            int trigger = deathRows.FindIndex(row => row.HasPowerStart && row.PowerStart.Source == chow.Id
                && (int)row.PowerStart.Type == (int)BlockType.TRIGGER);
            Check(trigger >= 0, "Zombie Chow sends a Deathrattle trigger");
            var metadata = deathRows.Skip(trigger + 1).TakeWhile(row => !row.HasPowerEnd)
                .Where(row => row.HasMetaData).Select(row => row.MetaData).ToArray();
            Check(metadata.Count(m => (int)m.Type == (int)MetaDataType.TARGET) == 1
                && metadata.Any(m => (int)m.Type == (int)MetaDataType.TARGET && m.Data == chow.Id
                    && m.Info.SequenceEqual(new[] { enemyHero.Id }))
                && metadata.Any(m => (int)m.Type == (int)MetaDataType.HEALING && m.Data == 5
                    && m.Info.SequenceEqual(new[] { enemyHero.Id })) && enemyHero.Damage == 2,
                "Zombie Chow explicitly targets and heals only the enemy hero in the Deathrattle block");

            var winds = QuestNativeProof.Add(owner, "FIR_910");
            var storm = Play(winds, enemyHero);
            AssertScorchingWindsHistory(storm, winds.Id, enemyHero.Id, fireball.Id);
            Check(fireball.Zone == owner.GraveyardZone && enemyHero.Damage == 8,
                "Scorching Winds discards Fireball and deals both impacts");

            CheckPlayAdmission(capture, "Batch 5 card presentation");
            capture.SerializeAll();
            match.StopNpc();
        }
        Console.WriteLine("PASS Emeriss grouped/private buffs, Zombie Chow healing target, Scorching Winds separate damage blocks and R7, both seats");
    }

    private static void AssertEmerissHistory(List<PowerHistoryData> rows, Minion[] minions, int heroId, bool bot)
    {
        Check(minions.All(m => m.AttackDamage == 2 * m.Card.ATK && m.Health == 2 * m.Card.Health),
            "Emeriss doubles both minions' stats");
        var hostIds = minions.Select(m => m.Id).ToArray();
        var enchantIds = minions.Select(m => m.AppliedEnchantments.Single().Id).ToHashSet();
        var stats = rows.Where(row => row.HasTagChange && hostIds.Contains(row.TagChange.Entity)
            && row.TagChange.Tag is (int)GameTag.ATK or (int)GameTag.HEALTH).ToArray();
        if (bot)
        {
            Check(!rows.Any(row => row.HasSubSpellStart || row.HasSubSpellEnd) && stats.Length == 0,
                "Emeriss hides hand-buff animation and stats from the opponent");
            Check(rows.Where(row => hostIds.Contains(SnapshotEntity(row)) || enchantIds.Contains(SnapshotEntity(row)))
                .All(row => string.IsNullOrEmpty(SnapshotName(row)) && SnapshotTag(row, GameTag.ATTACHED) == 0
                    && SnapshotTag(row, GameTag.CREATOR) == 0), "Emeriss hides buffed cards and their attachments");
            return;
        }

        var start = rows.Single(row => row.HasSubSpellStart);
        var end = rows.Single(row => row.HasSubSpellEnd);
        Check(start.SubSpellStart.SpellPrefabGuid == HandBuffPrefab && start.SubSpellStart.SourceEntityId == heroId
            && start.SubSpellStart.TargetEntityIds.SequenceEqual(hostIds), "Emeriss sends one ordered buff scope for both minions");
        var scoped = rows.Skip(rows.IndexOf(start) + 1).TakeWhile(row => row != end).ToArray();
        Check(rows.IndexOf(start) < rows.IndexOf(end) && stats.Length == 4 && stats.All(scoped.Contains)
            && scoped.Where(row => row.HasShowEntity && enchantIds.Contains(row.ShowEntity.Entity))
                .Select(row => SnapshotTag(row, GameTag.ATTACHED)).SequenceEqual(hostIds),
            "Emeriss sends both attachment reveals and all four stat updates inside the same buff scope");
    }

    private static void AssertScorchingWindsHistory(List<PowerHistoryData> rows, int sourceId, int targetId, int discardedId)
    {
        var blocks = new Stack<int>();
        var impacts = new List<(int Row, int Block)>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.HasPowerStart) blocks.Push(i);
            if (row.HasPowerEnd) blocks.Pop();
            if (!row.HasMetaData || (int)row.MetaData.Type != (int)MetaDataType.DAMAGE) continue;
            Check(row.MetaData.Data == 3 && row.MetaData.Info.SequenceEqual(new[] { targetId }) && blocks.Count > 0,
                "Scorching Winds sends a 3-damage impact on the chosen hero");
            var block = rows[blocks.Peek()].PowerStart;
            Check((int)block.Type == (int)BlockType.POWER && block.Source == sourceId && block.Target == targetId,
                "Scorching Winds impact belongs to a targeted spell POWER block");
            impacts.Add((i, blocks.Peek()));
        }
        int discard = rows.FindIndex(row => IsZone(row, discardedId, EngineZone.GRAVEYARD)
            || row.HasShowEntity && row.ShowEntity.Entity == discardedId && SnapshotTag(row, GameTag.ZONE) == (int)EngineZone.GRAVEYARD);
        Check(impacts.Count == 2 && impacts[0].Row < discard && discard < impacts[1].Block
            && rows[impacts[1].Block].PowerStart.HasEffectIndex
            && rows[impacts[1].Block].PowerStart.EffectIndex == 0,
            "Scorching Winds opens a separate damage effect after the Fire spell discard");
    }
}
