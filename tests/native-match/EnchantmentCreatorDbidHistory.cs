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

internal static partial class Program
{
    private static void EnchantmentCreatorDbidHistory()
    {
        EnchantmentCreatorDbidVisibleAndZeroOverride();
        EnchantmentCreatorDbidHiddenCreators();
        EnchantmentCreatorDbidSameBatchTransform();
        EnchantmentCreatorDbidActivatedOpponentSecret();
        EnchantmentCreatorDbidResetSnapshot();
        Console.WriteLine("PASS enchantment CREATOR_DBID: visible, zero override, hidden, same-batch transform, activated secret, reset");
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
        var buff = CreateTestBuff(bot, secret, target, "AT_073e");
        game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, secret.Id, "", -1, 0));
        game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(buff));
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        var buffFull = rows.Last(e => e.HasFullEntity && e.FullEntity.Entity == buff.Id);
        Check(SnapshotTag(buffFull, GameTag.CREATOR_DBID) == secretCard.AssetId,
            "Activated opponent Secret must emit CREATOR_DBID after activation reveal");
        VerifySerialized(capture);
    }

    private static void EnchantmentCreatorDbidResetSnapshot()
    {
        var (match, capture) = AnimationMatch(botTurn: true);
        var game = match.Game;
        var bot = game.Player2;
        var target = SummonTestMinion(game, bot, "CS2_231");
        var visibleCreator = SummonTestMinion(game, bot, "CS2_182");
        var hiddenCreator = Generic.DrawCard(bot, Cards.FromId("CS2_200"));
        var visibleBuff = CreateTestBuff(bot, visibleCreator, target);
        var hiddenBuff = CreateTestBuff(bot, hiddenCreator, target);
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        game.PowerHistory.Add(PowerHistoryBuilder.ResetGame(game));
        foreach (IPlayable entity in game.IdEntityDic.Values.OrderBy(e => e.Id))
            game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(entity, reset: true));
        FlushFieldHistory(match);

        var rows = AllHistoryRows(capture, cursor);
        int resetIdx = rows.FindIndex(r => r.HasResetGame);
        Check(resetIdx >= 0, "GAME_RESET fixture emitted reset packet");
        var resetRows = rows.Skip(resetIdx + 1).ToList();
        var visibleReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == visibleBuff.Id);
        var hiddenReset = resetRows.Single(e => e.HasFullEntity && e.FullEntity.Entity == hiddenBuff.Id);
        Check(SnapshotTag(visibleReset, GameTag.CREATOR_DBID) == visibleCreator.Card.AssetId,
            "GAME_RESET preserves CREATOR_DBID for visible enchantment creators");
        Check(SnapshotTag(hiddenReset, GameTag.CREATOR_DBID) == 0,
            "GAME_RESET omits CREATOR_DBID for hidden enchantment creators");
        VerifySerialized(capture);
    }
}
