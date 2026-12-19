using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void OutlandFxHistory()
    {
        var saved = NativeMatch.CardSubSpellPrefab;
        try
        {
            foreach (bool bot in new[] { false, true })
            foreach (bool available in new[] { true, false })
            {
                NativeMatch.CardSubSpellPrefab = (id, index) => available ? $"test-{id}-{index}" : null;
                var (match, capture) = AnimationMatch(botTurn: bot);
                var owner = match.Game.CurrentPlayer;
                owner.BaseMana = 10;
                owner.UsedMana = 0;
                for (int i = 0; i < 2; i++)
                    EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_182"), zone: owner.Opponent.BoardZone);
                var mirror = EngineEntity.FromCard(owner, Cards.FromId("BT_198"), zone: owner.HandZone);
                FlushFieldHistory(match);
                int cursor = capture.Packets.Count;
                InvokeProcess(match, PlayCardTask.Any(owner, mirror));
                FlushFieldHistory(match);
                var history = History(capture, cursor);
                var ids = owner.BoardZone.Where(m => m.Card.Id == "CS2_182").Select(m => m.Id).ToArray();
                Check(ids.Length == 2, "Soul Mirror copies survive their attacks");
                var effects = history.Where(r => r.HasSubSpellStart).ToArray();
                Check(effects.Length == (available ? 2 : 0), "Soul Mirror board and summon effects");
                if (available)
                {
                    Check(effects[0].SubSpellStart.SpellPrefabGuid == "test-BT_198-1"
                        && effects[1].SubSpellStart.SpellPrefabGuid == "test-BT_198-0"
                        && effects[1].SubSpellStart.TargetEntityIds.SequenceEqual(ids), "Soul Mirror glow targets the new copies");
                    Check(history.TakeWhile(r => !ReferenceEquals(r, effects[1]))
                        .Count(r => r.HasFullEntity && ids.Contains(r.FullEntity.Entity) && r.FullEntity.Name.Length > 0) == 2,
                        "both copy actors exist before the glow");
                    Check(history.SkipWhile(r => !ReferenceEquals(r, effects[1])).TakeWhile(r => !r.HasSubSpellEnd)
                        .Count(r => r.HasTagChange && ids.Contains(r.TagChange.Entity)
                            && r.TagChange.Tag == (int)SabberStoneCore.Enums.GameTag.ZONE
                            && r.TagChange.Value == (int)SabberStoneCore.Enums.Zone.PLAY) == 2,
                        "both copies enter play inside the glow");
                }
                Check(!NativeAdmission.Validate(History(capture, 0)).Any(f => f.Rule == "R7"),
                    "Soul Mirror preserves native drop prediction");
            }
            foreach (bool bot in new[] { false, true })
            foreach (bool available in new[] { true, false })
            {
                NativeMatch.CardSubSpellPrefab = (id, index) => available ? $"test-{id}-{index}" : null;
                var (match, capture) = AnimationMatch(botTurn: bot);
                var owner = match.Game.CurrentPlayer;
                owner.BaseMana = 10;
                owner.UsedMana = 0;
                foreach (var old in owner.HandZone.ToArray())
                    owner.SetasideZone.Add(owner.HandZone.Remove(old));
                var beasts = Enumerable.Range(0, 3).Select(_ =>
                    EngineEntity.FromCard(owner, Cards.FromId("CS2_120"), zone: owner.HandZone)).ToArray();
                // Odd Map leaves private offer provenance on the chosen Beast.
                beasts[0][Generic.PrivateDecisionOfferTag] = owner.PlayerId;
                var source = EngineEntity.FromCard(owner, Cards.FromId("BT_214"), zone: owner.HandZone);
                FlushFieldHistory(match);
                int cursor = capture.Packets.Count;
                InvokeProcess(match, PlayCardTask.Any(owner, source));
                FlushFieldHistory(match);
                var history = History(capture, cursor);
                Check(beasts.All(b => b.Zone == owner.BoardZone), "Leoroxx puts all three Beasts in play");
                if (bot) Check(history.Any(r => r.HasShowEntity && r.ShowEntity.Entity == beasts[0].Id
                    && r.ShowEntity.Name == beasts[0].Card.Id), "opposing discovered Beast is named");
                var ids = beasts.Select(b => b.Id).ToArray();
                var moves = history.Where(r => r.HasTagChange && ids.Contains(r.TagChange.Entity)
                    && r.TagChange.Tag == (int)SabberStoneCore.Enums.GameTag.ZONE
                    && r.TagChange.Value == (int)SabberStoneCore.Enums.Zone.PLAY).ToArray();
                Check(moves.Length == 3 && history.TakeWhile(r => !ReferenceEquals(r, moves[0]))
                    .Count(r => r.HasHideEntity && ids.Contains(r.HideEntity.Entity)) == 3,
                    "all three hand actors retire before the first Beast appears");
                Check(!history.SkipWhile(r => !ReferenceEquals(r, moves[0]))
                    .TakeWhile(r => !ReferenceEquals(r, moves[2]))
                    .Any(r => r.HasShowEntity && ids.Contains(r.ShowEntity.Entity)),
                    "no reveal interrupts the board summons");
                foreach (var beast in beasts)
                {
                    var slot = history.Last(r => r.HasTagChange && r.TagChange.Entity == beast.Id
                        && r.TagChange.Tag == (int)SabberStoneCore.Enums.GameTag.ZONE_POSITION);
                    Check(slot.TagChange.Value == beast.ZonePosition + 1, "Beast has its final board slot");
                }
                Check(history.Count(r => r.HasSubSpellStart && r.SubSpellStart.SpellPrefabGuid == "test-BT_214-0")
                    == (available ? 1 : 0), "Leoroxx hand effect for either seat");
                Check(!NativeAdmission.Validate(History(capture, 0)).Any(f => f.Rule is "R3" or "R7"),
                    "Leoroxx reveals discovered Beasts and preserves drop prediction");
            }
            foreach (bool bot in new[] { false, true })
            foreach (var (card, drawn) in new[] { ("BT_117", false), ("BT_196", true), ("BT_196", false), ("BT_230", false) })
            foreach (bool available in new[] { true, false })
            {
                NativeMatch.CardSubSpellPrefab = (id, index) => available ? $"test-{id}-{index}" : null;
                var (match, capture) = AnimationMatch(botTurn: bot);
                var owner = match.Game.CurrentPlayer;
                owner.BaseMana = 10;
                owner.UsedMana = 0;
                foreach (var seat in new[] { owner, owner.Opponent })
                    foreach (var old in seat.BoardZone.ToArray())
                        seat.SetasideZone.Add(seat.BoardZone.Remove(old));
                var friend = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
                var enemy = EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_120"), zone: owner.Opponent.BoardZone);
                bool lurker = card == "BT_230";
                var survivor = lurker ? EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_182"), zone: owner.Opponent.BoardZone) : null;
                var source = EngineEntity.FromCard(owner, Cards.FromId(card), zone: drawn ? owner.DeckZone : owner.HandZone);
                if (drawn) Generic.Draw(owner, source);
                FlushFieldHistory(match);
                int cursor = capture.Packets.Count;
                bool blade = card == "BT_117";
                InvokeProcess(match, PlayCardTask.Any(owner, source, drawn || blade ? null : enemy));
                FlushFieldHistory(match);
                var history = History(capture, cursor);
                var effects = history.Where(r => r.HasSubSpellStart).Select(r => r.SubSpellStart).ToArray();
                var targets = blade ? Array.Empty<int>() : drawn ? new[] { friend.Id, enemy.Id } : new[] { enemy.Id };
                Check(history.Count(r => r.HasSubSpellEnd) == effects.Length, card + " balanced effects");
                if (lurker)
                {
                    Check(effects.Length == (available ? 4 : 0)
                        && effects.All(e => e.SourceEntityId == source.Id)
                        && (!available || (effects.Select(e => e.SpellPrefabGuid).SequenceEqual(
                            new[] { 0, 1, 1, 2 }.Select(i => $"test-{card}-{i}"))
                            && effects[0].TargetEntityIds.Count == 0 && effects[3].TargetEntityIds.Count == 0
                            && effects[1].TargetEntityIds.Single() == enemy.Id
                            && effects[2].TargetEntityIds.Single() == survivor.Id)), "Lurker stream follows each victim then stops");
                }
                else Check(effects.Length == (available ? blade ? 3 : 1 : 0)
                    && effects.All(e => e.SpellPrefabGuid == $"test-{card}-0"
                        && e.SourceEntityId == (blade ? owner.Hero.Id : source.Id)
                        && e.TargetEntityIds.SequenceEqual(targets)), card + " native sub-spell actor, targets and count");
                Check(enemy.Zone == owner.Opponent.GraveyardZone && (friend.Zone == owner.GraveyardZone) == drawn,
                    card + " resolves even without the installed effect");
                Check(!NativeAdmission.Validate(History(capture, 0)).Any(f => f.Rule == "R7"),
                    card + " preserves native drop prediction");
            }
        }
        finally { NativeMatch.CardSubSpellPrefab = saved; }
        Console.WriteLine("PASS Outland sub-spells: both seats, missing effects and native drop prediction");
    }
}
