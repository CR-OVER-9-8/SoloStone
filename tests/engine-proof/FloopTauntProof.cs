using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class FloopTauntProof
{
    private static Game WildGame()
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = 7,
            StartPlayer = 1,
            SkipMulligan = true,
            History = true,
            Logging = false,
            FormatType = FormatType.FT_WILD
        });
        game.StartGame();
        return game;
    }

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
            Core2026Proof.Check(!floop.HasTaunt && !floop.HasStealth, "Floop initially has no Taunt or Stealth (read before changing card)");
            if (bounced)
            {
                PlayEntity(game, player, floop);
                Core2026Proof.Check(Generic.ReturnToHandBlock(player, floop)
                    && player.HandZone.Contains(floop) && floop.Card.Id == "BOT_434" && !floop.HasTaunt && !floop.HasStealth,
                    "Played Floop bounces to hand without Taunt or Stealth");
            }

            // Printed Taunt follows new form after reads/bounce.
            Play(game, player, "JAIL_942");
            Core2026Proof.Check(floop.Card.Id == "JAIL_942" && floop.AttackDamage == 3 && floop.BaseHealth == 4 && floop.Cost == 4,
                "Floop becomes a 4-mana 3/4 Specter of Despair");
            Core2026Proof.Check(floop[GameTag.SHIFTING_MINION] == 1,
                "Floop carries SHIFTING_MINION while transformed in hand");
            Core2026Proof.Check(floop.HasTaunt && floop[GameTag.TAUNT] == 1,
                $"Floop gains Specter's printed Taunt after its previous non-Taunt state was read (bounced={bounced}, history={history})");

            // Spells and opponent minions do not transform Floop.
            Play(game, player, "GAME_005");
            Core2026Proof.Check(floop.Card.Id == "JAIL_942",
                "Playing a friendly spell does not transform Floop");
            End(game);
            Play(game, game.Player2, "CS2_231");
            Core2026Proof.Check(floop.Card.Id == "JAIL_942",
                "Opponent playing a minion does not transform Floop");
            End(game);

            // Printed Stealth follows new form after cached non-Stealth read.
            Play(game, player, "EX1_028");
            Core2026Proof.Check(floop.Card.Id == "EX1_028" && floop.HasStealth && !floop.HasTaunt && floop.Cost == 4,
                $"Floop gains Stranglethorn Tiger's printed Stealth and clears prior Taunt (bounced={bounced}, history={history})");

            // Switching to a non-Stealth, non-Taunt minion clears stale keywords and keeps 4-mana 3/4.
            Play(game, player, "CS2_231");
            Core2026Proof.Check(floop.Card.Id == "CS2_231" && !floop.HasTaunt && !floop.HasStealth && floop.Cost == 4 && floop.AttackDamage == 3 && floop.BaseHealth == 4,
                "Floop loses previous printed Stealth/Taunt and keeps 4-mana 3/4 stats when copying Wisp");

            // Stale external Taunt and an enchantment-bound temporary cost discount are cleared by HandProgressRules.TransformHeld.
            floop.HasTaunt = true;
            var discountActor = Enchantment.GetInstance(player, floop, floop, Cards.FromId("EDR_950e"));
            CostRules.AddModifier(floop, EffectOperator.SUB, 1, game.Turn, discountActor.Id);
            Core2026Proof.Check(floop.Cost == 3,
                $"Floop's enchantment-bound cost discount applies while in hand (bounced={bounced}, history={history}, cost={floop.Cost})");
            Play(game, player, "CS2_172");
            Core2026Proof.Check(floop.Card.Id == "CS2_172" && !floop.HasTaunt && floop.Cost == 4 && floop.AttackDamage == 3 && floop.BaseHealth == 4,
                $"Floop clears stale external Taunt and cost discount on hand transform (bounced={bounced}, history={history})");
            Core2026Proof.Check(floop.AppliedEnchantments == null || !floop.AppliedEnchantments.Any(e => e.Card?.Id == "EDR_950e"),
                $"Floop keeps no EDR_950e enchantment after hand transform (bounced={bounced}, history={history})");

            int expectedE2 = history ? 1 : 0;
            int e2Count = floop.AppliedEnchantments.Count(e => e.Card?.Id == "BOT_434e2");
            Core2026Proof.Check(e2Count == expectedE2,
                $"Floop carries expected BOT_434e2 count across repeated transforms (history={history}, expected={expectedE2}, actual={e2Count})");
        }

        // Faceless Manipulator copies the original played card definition, not the Battlecry target.
        var facelessGame = WildGame();
        var pf = facelessGame.Player1;
        var floopF = (Minion)Add(pf, "BOT_434");
        var wispTarget = Summon(pf, "CS2_231");
        Play(facelessGame, pf, "EX1_564", wispTarget);
        Core2026Proof.Check(floopF.Card.Id == "EX1_564" && floopF.Cost == 4 && floopF.AttackDamage == 3 && floopF.BaseHealth == 4,
            $"Floop copies Faceless Manipulator (EX1_564), not its Battlecry target Wisp (got {floopF.Card.Id})");

        // Transforming Choose One minion copies the original card definition, not the token.
        var chooseGame = WildGame();
        var pc = chooseGame.Player1;
        var floopC = (Minion)Add(pc, "BOT_434");
        var druidOfTheClaw = Add(pc, "EX1_165");
        pc.BaseMana = 10;
        pc.UsedMana = 0;
        Core2026Proof.Check(chooseGame.Process(PlayCardTask.Any(pc, druidOfTheClaw, zonePosition: 0, chooseOne: 1)),
            "Druid of the Claw play accepted");
        Core2026Proof.Check(floopC.Card.Id == "EX1_165" && floopC.Cost == 4 && floopC.AttackDamage == 3 && floopC.BaseHealth == 4,
            $"Floop copies Druid of the Claw (EX1_165), not its transformed token (got {floopC.Card.Id})");

        // Friendly minion played onto the opponent's board still transforms Floop.
        var eitherGame = WildGame();
        var pe = eitherGame.Player1;
        var floopE = (Minion)Add(pe, "BOT_434");
        var detective = Add(pe, "JAIL_452");
        pe.BaseMana = 10;
        pe.UsedMana = 0;
        Core2026Proof.Check(eitherGame.Process(PlayCardTask.Any(pe, detective, zonePosition: 0, chooseOne: 2)),
            "Disguised Detective play onto opponent board accepted");
        Core2026Proof.Check(eitherGame.Player2.BoardZone.Any(m => m.Card.Id == "JAIL_452"),
            "Disguised Detective landed on the opponent's board");
        Core2026Proof.Check(floopE.Card.Id == "JAIL_452" && floopE.Cost == 4 && floopE.AttackDamage == 3 && floopE.BaseHealth == 4,
            $"Floop transforms into friendly minion played onto opponent's board (got {floopE.Card.Id})");

        Console.WriteLine("PASS Floop Taunt: TransformHeld clears stale enchants/discounts/caches; copies original played card including Faceless, Choose One, and enemy-side placement");
    }
}
