using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineEnchantment = SabberStoneCore.Model.Entities.Enchantment;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    private static void EnchantmentCreatorDbidHistory()
    {
        EnchantmentCreatorDbidVisibleAndZeroOverride();
        EnchantmentCreatorDbidHiddenCreators();
        EnchantmentCreatorDbidSameBatchTransform();
        EnchantmentCreatorDbidBouncedOpponentCreator();
        EnchantmentCreatorDbidActivatedOpponentSecret();
        EnchantmentCreatorDbidResetSnapshot();
        Console.WriteLine("PASS enchantment CREATOR_DBID: visible, zero override, hidden, same-batch transform, bounced creator, activated secret, reset");
    }

    private static void VerifySerialized(Capture capture)
    {
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase))
            capture.SerializeAll();
    }

    private static List<PegasusGame.PowerHistoryData> AllHistoryRows(Capture capture, int cursor) =>
        capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();

    private static List<PegasusGame.Tag> SnapshotTags(PegasusGame.PowerHistoryData entry) =>
        entry.HasFullEntity ? entry.FullEntity.Tags
        : entry.HasShowEntity ? entry.ShowEntity.Tags
        : entry.HasChangeEntity ? entry.ChangeEntity.Tags
        : null;

    private static Minion SummonTestMinion(SabberStoneCore.Model.Game game, Controller owner, string cardId)
    {
        var minion = (Minion)EngineEntity.FromCard(owner, Cards.FromId(cardId));
        Generic.SummonBlock(game, minion, -1, null);
        return minion;
    }

    private static EngineEnchantment CreateTestBuff(Controller owner, IPlayable creator, IEntity target, string cardId = "AT_073e")
    {
        var buff = EngineEnchantment.GetInstance(owner, creator, target, Cards.FromId(cardId));
        buff[GameTag.CARDTYPE] = (int)CardType.ENCHANTMENT;
        buff[GameTag.ATTACHED] = target.Id;
        buff[GameTag.CREATOR] = creator.Id;
        return buff;
    }

    private static void EnchantmentCreatorDbidVisibleAndZeroOverride()
    {
        var (match, capture) = AnimationMatch();
        var game = match.Game;
        var owner = game.Player1;
        var target = SummonTestMinion(game, owner, "CS2_231");
        var creator = SummonTestMinion(game, owner, "CS2_182");
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        var visibleBuff = CreateTestBuff(owner, creator, target);
        game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(visibleBuff));
        FlushFieldHistory(match);
        var visibleRows = AllHistoryRows(capture, cursor);
        var visibleFull = visibleRows.Last(e => e.HasFullEntity && e.FullEntity.Entity == visibleBuff.Id);
        Check(SnapshotTag(visibleFull, GameTag.CREATOR_DBID) == creator.Card.AssetId,
            "Visible enchantment emits CREATOR_DBID from its creator");
        var visibleShow = visibleRows.Last(e => e.HasShowEntity && e.ShowEntity.Entity == visibleBuff.Id);
        Check(SnapshotTag(visibleShow, GameTag.CREATOR_DBID) == creator.Card.AssetId,
            "Visible enchantment SHOW emits CREATOR_DBID from its creator");

        cursor = capture.Packets.Count;
        var zeroBuff = CreateTestBuff(owner, creator, target);
        var zeroOverride = PowerHistoryBuilder.FullEntity(zeroBuff);
        zeroOverride.Entity.Tags[GameTag.CREATOR_DBID] = 0;
        game.PowerHistory.Add(zeroOverride);
        FlushFieldHistory(match);
        var zeroRows = AllHistoryRows(capture, cursor);
        var zeroFull = zeroRows.Last(e => e.HasFullEntity && e.FullEntity.Entity == zeroBuff.Id);
        var dbidTags = SnapshotTags(zeroFull).Where(t => t.Name == (int)GameTag.CREATOR_DBID).ToList();
        Check(dbidTags.Count == 1 && dbidTags[0].Value == creator.Card.AssetId,
            "Existing CREATOR_DBID=0 is replaced with the resolved creator DBID");
        VerifySerialized(capture);
    }

    private static void EnchantmentCreatorDbidHiddenCreators()
    {
        var (match, capture) = AnimationMatch(botTurn: true);
        var game = match.Game;
        var bot = game.Player2;
        var target = SummonTestMinion(game, bot, "CS2_231");
        var hiddenHandCard = Generic.DrawCard(bot, Cards.FromId("CS2_182"));
        var hiddenSecret = (IPlayable)EngineEntity.FromCard(bot, Cards.FromId("AT_073"), zone: bot.SecretZone);
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        var handBuff = CreateTestBuff(bot, hiddenHandCard, target);
        var secretBuff = CreateTestBuff(bot, hiddenSecret, target, "AT_073e");
        game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(handBuff));
        game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(secretBuff));
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        var handFull = rows.Last(e => e.HasFullEntity && e.FullEntity.Entity == handBuff.Id);
        var secretFull = rows.Last(e => e.HasFullEntity && e.FullEntity.Entity == secretBuff.Id);
        Check(SnapshotTag(handFull, GameTag.CREATOR_DBID) == 0,
            "Hidden opponent hand card must not emit CREATOR_DBID");
        Check(SnapshotTag(secretFull, GameTag.CREATOR_DBID) == 0,
            "Untriggered opponent Secret must not emit CREATOR_DBID");
        var handShow = rows.Last(e => e.HasShowEntity && e.ShowEntity.Entity == handBuff.Id);
        Check(SnapshotTag(handShow, GameTag.CREATOR_DBID) == 0,
            "Hidden opponent hand card must not emit CREATOR_DBID on its SHOW");
        var secretShow = rows.Last(e => e.HasShowEntity && e.ShowEntity.Entity == secretBuff.Id);
        Check(SnapshotTag(secretShow, GameTag.CREATOR_DBID) == 0,
            "Untriggered opponent Secret must not emit CREATOR_DBID on its SHOW");
        VerifySerialized(capture);
    }

    private static void EnchantmentCreatorDbidSameBatchTransform()
    {
        var (match, capture) = AnimationMatch();
        var game = match.Game;
        var owner = game.Player1;
        var target = SummonTestMinion(game, owner, "CS2_231");
        var creatorCard = Cards.FromId("CS2_182");
        var replacementCard = Cards.FromId("CS2_200");
        var creator = SummonTestMinion(game, owner, creatorCard.Id);
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        var buff = CreateTestBuff(owner, creator, target);
        game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(buff));
        Generic.ChangeEntityBlock(owner, creator, replacementCard, true);
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        var buffFull = rows.Last(e => e.HasFullEntity && e.FullEntity.Entity == buff.Id);
        int dbid = SnapshotTag(buffFull, GameTag.CREATOR_DBID);
        Check(dbid == creatorCard.AssetId && dbid != replacementCard.AssetId,
            $"Same-batch creator transform must emit pre-transform DBID ({creatorCard.AssetId}), got {dbid}");
        var buffShow = rows.Last(e => e.HasShowEntity && e.ShowEntity.Entity == buff.Id);
        int showDbid = SnapshotTag(buffShow, GameTag.CREATOR_DBID);
        Check(showDbid == creatorCard.AssetId && showDbid != replacementCard.AssetId,
            $"Same-batch creator transform must emit pre-transform DBID on its SHOW ({creatorCard.AssetId}), got {showDbid}");
        VerifySerialized(capture);
    }

    private static void EnchantmentCreatorDbidBouncedOpponentCreator()
    {
        var (match, capture) = AnimationMatch(botTurn: true);
        var game = match.Game;
        var bot = game.Player2;
        var bounced = SummonTestMinion(game, bot, "CS2_182");
        var target = SummonTestMinion(game, bot, "CS2_231");
        FlushFieldHistory(match);

        // Bounce the revealed opponent minion back to its hand with a zone-only tag change (no HideEntity).
        int bounceCursor = capture.Packets.Count;
        game.PowerHistory.Add(PowerHistoryBuilder.TagChange(bounced.Id, GameTag.ZONE, (int)EngineZone.HAND));
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        var buff = CreateTestBuff(bot, bounced, target);
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        var buffShow = rows.Last(e => e.HasShowEntity && e.ShowEntity.Entity == buff.Id);
        Check(SnapshotTag(buffShow, GameTag.CREATOR_DBID) == 0,
            "Bounced opponent creator stays hidden: buff SHOW must omit CREATOR_DBID");
        VerifySerialized(capture);
    }

    private static void EnchantmentCreatorDbidActivatedOpponentSecret()
    {
        var (match, capture) = AnimationMatch(botTurn: true);
        var game = match.Game;
        var bot = game.Player2;
        var target = SummonTestMinion(game, bot, "CS2_231");
        var secretCard = Cards.FromId("AT_073");
        var secret = (IPlayable)EngineEntity.FromCard(bot, secretCard, zone: bot.SecretZone);
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, secret.Id, "", -1, 0));
        var buff = CreateTestBuff(bot, secret, target, "AT_073e");
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        var reveals = rows.Where(e => e.HasShowEntity && e.ShowEntity.Entity == secret.Id).ToList();
        Check(reveals.Count == 1 && reveals[0].ShowEntity.Name == secretCard.Id,
            "Trigger block reveals the activated Secret by name");
        var buffShows = rows.Where(e => e.HasShowEntity && e.ShowEntity.Entity == buff.Id).ToList();
        Check(buffShows.Count == 1, "Triggered buff emits exactly one SHOW");
        Check(rows.IndexOf(reveals[0]) < rows.IndexOf(buffShows[0]),
            "Secret reveal SHOW must precede the buff's SHOW");
        Check(SnapshotTag(buffShows[0], GameTag.CREATOR_DBID) == secretCard.AssetId,
            "Activated opponent Secret must emit CREATOR_DBID on the buff's real SHOW");
        VerifySerialized(capture);
    }

    private static void EnchantmentCreatorDbidResetSnapshot()
    {
        var (match, capture) = AnimationMatch(botTurn: true);
        var game = match.Game;
        var bot = game.Player2;
        var target = SummonTestMinion(game, bot, "CS2_231");
        var creatorCard = Cards.FromId("CS2_182");
        var replacementCard = Cards.FromId("CS2_200");
        var visibleCreator = SummonTestMinion(game, bot, creatorCard.Id);
        var hiddenCreator = Generic.DrawCard(bot, Cards.FromId("CS2_200"));
        var secretCard = Cards.FromId("AT_073");
        var secret = (IPlayable)EngineEntity.FromCard(bot, secretCard, zone: bot.SecretZone);
        var visibleBuff = CreateTestBuff(bot, visibleCreator, target);
        var hiddenBuff = CreateTestBuff(bot, hiddenCreator, target);
        var secretBuff = CreateTestBuff(bot, secret, target, "AT_073e");
        FlushFieldHistory(match);

        // Reveal the Secret before the reset (trigger blocks auto-reveal bot Secrets); the restored checkpoint must still hold it face-down.
        int revealCursor = capture.Packets.Count;
        game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, secret.Id, "", -1, 0));
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        FlushFieldHistory(match);
        var revealRows = AllHistoryRows(capture, revealCursor);
        Check(revealRows.Any(e => e.HasShowEntity && e.ShowEntity.Entity == secret.Id && e.ShowEntity.Name == secretCard.Id),
            "Secret is revealed by name before the reset");

        int cursor = capture.Packets.Count;
        var resetFulls = game.IdEntityDic.Values.OrderBy(e => e.Id)
            .Select(e => PowerHistoryBuilder.FullEntity(e, reset: true)).ToList();
        // Diverge live state from the checkpoint snapshot: the creator transforms after the snapshot was taken.
        Generic.ChangeEntityBlock(bot, visibleCreator, replacementCard, true);
        game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.GAME_RESET, game.Player1.Id, "", -1, 0));
        game.PowerHistory.Add(PowerHistoryBuilder.ResetGame(game));
        foreach (PowerHistoryFullEntity full in resetFulls)
            game.PowerHistory.Add(full);
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        int resetIdx = rows.FindIndex(r => r.HasResetGame);
        Check(resetIdx >= 0, "GAME_RESET fixture emitted reset packet");
        var resetRows = rows.Skip(resetIdx + 1).ToList();
        var creatorReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == visibleCreator.Id);
        Check(SnapshotName(creatorReset) == creatorCard.Id && visibleCreator.Card.Id == replacementCard.Id,
            "Reset snapshot keeps the checkpoint creator identity while live state shows the replacement");
        var visibleReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == visibleBuff.Id);
        int visibleDbid = SnapshotTag(visibleReset, GameTag.CREATOR_DBID);
        Check(visibleDbid == creatorCard.AssetId && visibleDbid != replacementCard.AssetId,
            "GAME_RESET resolves CREATOR_DBID from resetEntities, not the transformed live creator");
        var hiddenReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == hiddenBuff.Id);
        Check(SnapshotTag(hiddenReset, GameTag.CREATOR_DBID) == 0,
            "GAME_RESET omits CREATOR_DBID for hidden enchantment creators");
        var secretReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == secret.Id);
        Check(SnapshotName(secretReset) == "",
            "Previously revealed opponent Secret is restored face-down by the reset snapshot");
        var secretBuffReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == secretBuff.Id);
        Check(SnapshotTag(secretBuffReset, GameTag.CREATOR_DBID) == 0,
            "GAME_RESET omits CREATOR_DBID for buffs of Secrets restored face-down");
        VerifySerialized(capture);
    }
}
