using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class FloopTauntProof
{
    internal static void Run()
    {
        foreach (bool history in new[] { true, false })
        foreach (bool bounced in new[] { false, true })
        {
            var game = new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, SkipMulligan = true,
                History = history, Logging = false, FormatType = FormatType.FT_WILD });
            game.StartGame();
            var player = game.Player1;
            var floop = (Minion)Add(player, "BOT_434");
            Core2026Proof.Check(!floop.HasTaunt, "Floop initially has no Taunt (read before changing card)");
            if (bounced)
            {
                PlayEntity(game, player, floop);
                Core2026Proof.Check(Generic.ReturnToHandBlock(player, floop)
                    && player.HandZone.Contains(floop) && floop.Card.Id == "BOT_434" && !floop.HasTaunt,
                    "Played Floop bounces to hand without Taunt");
            }
            Play(game, player, "JAIL_942");
            Core2026Proof.Check(floop.Card.Id == "JAIL_942" && floop.AttackDamage == 3 && floop.BaseHealth == 4 && floop.Cost == 4,
                "Floop becomes a 4-mana 3/4 Specter of Despair");
            Core2026Proof.Check(floop[GameTag.SHIFTING_MINION] == 1,
                "Floop carries SHIFTING_MINION while transformed in hand");
            Core2026Proof.Check(floop.HasTaunt && floop[GameTag.TAUNT] == 1,
                $"Floop gains Specter's printed Taunt after its previous non-Taunt state was read (bounced={bounced}, history={history})");
            Play(game, player, "GAME_005");
            Core2026Proof.Check(floop.Card.Id == "JAIL_942",
                "Playing a friendly spell does not transform Floop");
            End(game);
            Play(game, game.Player2, "CS2_231");
            Core2026Proof.Check(floop.Card.Id == "JAIL_942",
                "Opponent playing a minion does not transform Floop");
            End(game);
            Play(game, player, "CS2_231");
            Core2026Proof.Check(floop.Card.Id == "CS2_231" && !floop.HasTaunt && floop.Cost == 4 && floop.AttackDamage == 3 && floop.BaseHealth == 4,
                "Floop loses previous printed Taunt and keeps 4-mana 3/4 stats when copying a 0-mana non-Taunt minion");
            int expectedE2 = history ? 1 : 0;
            int e2Count = floop.AppliedEnchantments.Count(e => e.Card?.Id == "BOT_434e2");
            Core2026Proof.Check(e2Count == expectedE2,
                $"Floop does not stack BOT_434e2 across repeated transforms (history={history}, expected={expectedE2}, actual={e2Count})");
            floop.HasTaunt = true;
            Play(game, player, "CS2_172");
            Core2026Proof.Check(floop.Card.Id == "CS2_172" && floop.HasTaunt && floop.Cost == 4,
                "Floop preserves explicitly granted Taunt and 4-mana cost across hand transforms");
        }
        Console.WriteLine("PASS Floop Taunt: printed keyword follows hand transforms after reads and bounce; explicit grant preserved; history on/off");
    }
}
