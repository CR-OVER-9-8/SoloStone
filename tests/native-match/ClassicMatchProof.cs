using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void ClassicMatchProof()
    {
        const int seed = 4242;
        const string key = LocalDecks.ClassicProofId;
        var deck = LocalDecks.Get(key);
        Check(deck.Build().Count == 30 && LocalDecks.OpponentFor(key, Array.Empty<string>()).Id == key,
            "fixed legal Classic mirror decks");
        NativeUIProjection.ValidateMatchDeckBinding(key, null);
        var standard = new NativeMatch((_, __) => { }, "mage", "priest", seed);
        standard.Start();
        Check(Cards.RandomPool(standard.Game).All.All(c => !Cards.IsFormatLegal(c, FormatType.FT_CLASSIC)),
            "installed Classic definitions stay out of Standard generation");
        var first = Play();
        Check(first.SequenceEqual(Play()), "repeat seed reproduces action trace and result");
        Console.WriteLine("Classic seed=" + seed + " " + string.Join(" ", first));

        List<string> Play()
        {
            var temp = Directory.CreateTempSubdirectory("classic-proof-");
            try { return PlayAt(temp.FullName); }
            finally { temp.Delete(true); }
        }

        List<string> PlayAt(string directory)
        {
            string path = Path.Combine(directory, "profile.xml");
            var trace = new List<string>();
            using (var profile = new LocalProfile(path))
            {
                var ranked = profile.Begin("mage", "priest", 17);
                profile.Settle(ranked.Id, "Won", 12, false);
                profile.AcknowledgeRewardPresentation(ranked.Id);
                var before = profile.Ladder;
                NativeMatch match = null;
                var record = profile.BeginLaunch(key, key, seed, null, null, null, null, CasualRules.ClassicMode, queued => {
                    match = new NativeMatch((_, __) => { }, key, key, seed) { StartingPlayer = queued.FirstPlayer };
                    match.Start();
                    profile.MarkStarted(queued.Id, match.FirstPlayer);
                });
                var game = match.Game;
                Check(game.FormatType == FormatType.FT_CLASSIC && Cards.RandomPool(game).All.Count == 382 &&
                    Cards.RandomPool(game).All.All(c => c.Set == CardSet.VANILLA), "Classic generation domain");
                foreach (var player in new[] { game.Player1, game.Player2 })
                    if (player.Choice != null) Check(game.Process(ChooseTask.Mulligan(player, new List<int>())), "keep opening hand");
                bool cast = false;
                while (game.State != State.COMPLETE && game.Turn < 90)
                {
                    var p = game.CurrentPlayer;
                    var options = p.Options();
                    var action = options.FirstOrDefault(t => !cast && t.PlayerTaskType == PlayerTaskType.PLAY_CARD &&
                        t.Source?.Card.Id == "VAN_EX1_571");
                    if (action != null) {
                        Check(action.Source.Cost == 6, "historical spell costs six mana");
                        Act(action);
                        var treants = p.BoardZone.Where(m => m.Card.Id == "VAN_EX1_tk9b").ToArray();
                        Check(treants.Length == 3 && treants.All(m => m.AttackDamage == 2 && m.Health == 2), "three Classic 2/2s");
                        int health = p.Opponent.Hero.Health;
                        foreach (var m in treants)
                            Act(p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK &&
                                t.Source.Id == m.Id && t.Target.Id == p.Opponent.Hero.Id));
                        Check(p.Opponent.Hero.Health == health - 6, "three immediate attacks dealt six damage");
                        Act(EndTurnTask.Any(p));
                        Check(treants.All(m => m.Zone.Type == SabberStoneCore.Enums.Zone.GRAVEYARD), "all Classic Treants died at end of turn");
                        cast = true;
                        continue;
                    }
                    Act(options.FirstOrDefault(t => cast && t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Target == p.Opponent.Hero)
                        ?? options.FirstOrDefault(t => cast && t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source.Card.Type == CardType.MINION)
                        ?? EndTurnTask.Any(p));
                }
                Check(cast && game.State == State.COMPLETE, "completed historical match");
                string result = game.Player1.PlayState == PlayState.WON ? "Won" : game.Player1.PlayState == PlayState.LOST ? "Lost" : "Tied";
                var receipt = profile.Settle(record.Id, result, game.Turn, false);
                Check(receipt.Mode == CasualRules.ClassicMode && receipt.Ladder == null && receipt.Casual != null &&
                    profile.Ladder.StarIndex == before.StarIndex && profile.Ladder.Rating == before.Rating &&
                    profile.RankedHistory.Single().Id == ranked.Id && profile.CasualHistory.Count == 0 && profile.FeatsSnapshot().CasualRating == null &&
                    profile.FeatsSnapshot().ClassicCasualRating == receipt.Casual.RatingAfter, "isolated Classic settlement");
                var retry = profile.Settle(record.Id, result, game.Turn, false);
                Check(retry.Casual.RatingAfter == receipt.Casual.RatingAfter && profile.History.Count == 2, "idempotent settlement");
                trace.Add(result + "@" + game.Turn);
                void Act(PlayerTask task)
                {
                    trace.Add(game.Turn + "/" + game.CurrentPlayer.PlayerId + "/" + task.PlayerTaskType + "/" +
                        task.Source?.Card.Id + "/" + task.Source?.Id + "/" + task.Target?.Id);
                    Check(game.Process(task), "engine accepted " + trace.Last());
                }
            }
            using (var reopened = new LocalProfile(path))
                Check(reopened.Pending == null && reopened.History.Last().Mode == CasualRules.ClassicMode &&
                    reopened.History.Last().Casual != null && reopened.RankedHistory.Count == 1 &&
                    reopened.FeatsSnapshot().ClassicCasualRating == reopened.History.Last().Casual.RatingAfter &&
                    reopened.FeatsSnapshot().CasualRating == null, "Classic receipt survived restart");
            return trace;
        }
    }
}
