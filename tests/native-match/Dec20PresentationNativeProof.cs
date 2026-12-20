using System;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    [GroupProof("dec20-draw-summon-native", ProofKind.Native)]
    private static void DrawSummonPresentation()
    {
        foreach (bool opponent in new[] { false, true })
        {
            var game = DrawFixture();
            var owner = opponent ? game.Player2 : game.Player1;
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            var card = EngineEntity.FromCard(owner, Cards.FromId("EDR_260t"), zone: owner.DeckZone);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Generic.Draw(owner, card);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToArray();
            Check(card.Zone == owner.BoardZone && rows.Any(row => row.PowerStart?.Source == card.Id
                && row.PowerStart.TriggerKeyword == 3128), "Summoned When Drawn uses its native trigger");
            Check(!rows.Any(row => row.TagChange?.Entity == card.Id && row.TagChange.Tag == (int)GameTag.ZONE
                && row.TagChange.Value == (int)EngineZone.HAND
                || row.ShowEntity?.Entity == card.Id && row.ShowEntity.Tags.Any(tag =>
                    tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)), "drawn summon bypasses the hand on the wire");
        }
    }

    [GroupProof("dec20-dirty-rat-native", ProofKind.Native)]
    private static void DirtyRatPresentation()
    {
        var game = DrawFixture();
        Check(game.Process(EndTurnTask.Any(game.Player1)), "pass to opponent");
        foreach (var card in game.Player1.HandZone.ToArray()) game.Player1.SetasideZone.Add(game.Player1.HandZone.Remove(card));
        var target = EngineEntity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.HandZone);
        var rat = EngineEntity.FromCard(game.Player2, Cards.FromId("CORE_CFM_790"), zone: game.Player2.HandZone);
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
        send.Invoke(match, new object[] { game.PowerHistory.Last });
        game.PowerHistory.Last.Clear();
        int before = DrawRows(capture).Count();
        Check(game.Process(PlayCardTask.Any(game.Player2, rat)), "opponent plays Dirty Rat");
        send.Invoke(match, new object[] { game.PowerHistory.Last });
        var rows = DrawRows(capture).Skip(before).ToArray();
        Check(target.Zone == game.Player1.BoardZone, "Dirty Rat pulls the same original");
        Check(!rows.Any(row => row.ShowEntity?.Entity == target.Id && row.ShowEntity.Tags.Any(tag =>
            tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)
            || row.TagChange?.Entity == target.Id && row.TagChange.Tag == (int)GameTag.ZONE
            && row.TagChange.Value == (int)EngineZone.SETASIDE), "Dirty Rat has no separate hand reveal or intermediate zone");
        Check(rows.Any(row => row.ShowEntity?.Entity == target.Id && row.ShowEntity.Tags.Any(tag =>
            tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.PLAY)), "Dirty Rat publishes one board-entry snapshot");
    }
    [GroupProof("dec20-hero-death-native", ProofKind.Native)]
    private static void DefeatedHeroPresentation()
    {
        foreach (bool lethal in new[] { false, true })
        {
            var game = DrawFixture();
            var enemy = game.Player2;
            var fireball = Generic.DrawCard(game.Player1, Cards.FromId("CS2_029"));
            enemy.Hero.Damage = 29;
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Check(game.Process(lethal ? PlayCardTask.Any(game.Player1, fireball, enemy.Hero) : ConcedeTask.Any(enemy)),
                "match settles from the requested ending");
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToList();
            int death = rows.FindIndex(row => row.TagChange?.Entity == enemy.Hero.Id && row.TagChange.Tag == (int)GameTag.ZONE
                && row.TagChange.Value == (int)EngineZone.GRAVEYARD);
            int result = rows.FindIndex(row => row.TagChange?.Entity == game.Player1.Id
                && row.TagChange.Tag == (int)GameTag.PLAYSTATE && row.TagChange.Value == (int)PlayState.WON);
            Check(result >= 0 && (lethal ? death >= 0 && death < result : death < 0),
                "only lethal damage sends the hero death transition before the winning result");
        }
    }
}
