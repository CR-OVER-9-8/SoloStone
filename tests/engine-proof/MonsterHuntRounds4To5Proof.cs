using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static MonsterHuntRounds2To3Proof;

internal static class MonsterHuntRounds4To5Proof
{
    [GroupProof("monster-hunt-rounds-four-to-five")]
    internal static void Run()
    {
        Mechanics();
        MonsterHuntRound1Proof.VerifyBossPairings(4, 5, 64);
    }

    // #551: Axe Around / Brushwood Centurion shuffles which boss minion attacks next instead of fixed left-to-right.
    // A defender with zero Attack cannot take the first swing and obscure the boss's attacker order.
    private static void SurvivalOrderVaries()
    {
        int leftFirst = 0, rightFirst = 0;
        for (long seed = 1; seed <= 40; seed++)
        {
            var fight = Fight("41h", humanBoard: new[] { "EX1_405" }, bossBoard: new[] { "CS2_127", "CS2_200" }, seed: seed);
            int left = fight.Player2.BoardZone[0].Id, right = fight.Player2.BoardZone[1].Id;
            var defender = fight.Player1.BoardZone.Single();
            Check(defender.AttackDamage == 0, "the defender cannot attack");
            Use(fight);
            var first = fight.HistoryFacts.Query.CombatStarts().First();
            Check((first.AttackerId == left || first.AttackerId == right) && first.TargetId == defender.Id,
                "first recorded combat is a boss minion attacking the defender");
            if (first.AttackerId == left) leftFirst++;
            else rightFirst++;
        }
        Check(leftFirst > 0 && rightFirst > 0,
            $"GILA_BOSS_41p attack order varies across seeds (leftFirst={leftFirst}, rightFirst={rightFirst})");
        Console.WriteLine($"PASS M7 mechanic GILA_BOSS_41p: attack order varies across seeds (leftFirst={leftFirst}, rightFirst={rightFirst})");
    }

    [GroupProof("monster-hunt-rounds-four-to-five-mechanics")]
    internal static void Mechanics()
    {
        Powers();
        Pete();
    }

    private static void Powers()
    {
        var baran = Fight("42h", humanBoard: new[] { "CS2_182" });
        baran.Player2.Hero.Armor = 3;
        Use(baran);
        Check(baran.Player2.Hero.Armor == 0 && baran.Player1.BoardZone.Single().Damage == 3, "Bulldoze consumes armor");

        var gretta = Fight("30h");
        var witch = gretta.Player2;
        int health = witch.Hero.Health;
        int cards = witch.DeckZone.Count;
        witch.BaseMana = 0;
        Play(gretta, "GILA_BOSS_99t2");
        Check(witch.Hero.Health == health - 2 && witch.Hero.Armor == 8 && witch.RemainingMana == 0 &&
            witch.DeckZone.Count == cards - 2, "Blood Red Apple pays with Health and Witchwood's Touch draws two and gives armor");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_99t2: two draws and eight armor while Blood Red Apple pays with Health");

        var brushwood = Fight("41h", new[] { "CS2_182" }, new[] { "CS2_182" });
        Use(brushwood);
        Check(brushwood.Player1.BoardZone.IsEmpty && brushwood.Player2.BoardZone.IsEmpty,
            "Survival of the Fittest compels both sides to attack");
        brushwood = Fight("41h", new[] { "CS2_232" });
        brushwood.Player2.BaseMana = 10;
        Play(brushwood, "GILA_BOSS_41t", brushwood.Player1.BoardZone.Single());
        Check(brushwood.Player1.BoardZone.Single().Damage == 5, "Hack strikes an eligible minion five times");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_41t: five strikes against an eligible target");

        SurvivalOrderVaries();
        var chupacabran = Fight("35h", bossBoard: new[] { "CS2_182" });
        Use(chupacabran, chupacabran.Player2.BoardZone.Single());
        var hungry = chupacabran.Player2.BoardZone.Single();
        Check(hungry.HasLifeSteal && hungry.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_35e2"), "Bloodthirst grants Lifesteal");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_35e2: Bloodthirst grants Lifesteal to the chosen friendly minion");

        var garrow = Fight("51h", humanBoard: new[] { "CS2_182", "CS2_231", "GILA_601" });
        health = garrow.Player1.Hero.Health;
        Use(garrow);
        Check(garrow.Player1.Hero.Health == health - 2, "Death and Taxes counts interactable enemies");

        var grum = Fight("58h", new[] { "CS2_182" });
        var shuffled = grum.Player1.BoardZone.Single();
        Use(grum, shuffled);
        Check(shuffled.Zone == grum.Player1.DeckZone && shuffled.Cost == 0, "Terrify discounts the card in its owner's deck");
        Generic.Draw(grum.Player1, shuffled);
        Check(shuffled.Zone == grum.Player1.HandZone && shuffled.Cost == 0 && shuffled.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_58e"),
            "Terrify's discount survives the draw");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_58e: Terrify's discount follows the actor from deck to hand");

        var inquisitor = Fight("34h");
        inquisitor.Player1.Hero.Damage = 9;
        inquisitor.Player1.Hero.Armor = 3;
        health = inquisitor.Player1.Hero.Health;
        Use(inquisitor);
        Check(inquisitor.Player1.Hero.Health == health - health / 2 && inquisitor.Player1.Hero.Armor == 3, "Devour Soul halves current Health through armor");

        var ivan = Fight("25h");
        var trap = Entity.FromCard(ivan.Player2, Cards.FromId("EX1_610"), zone: ivan.Player2.DeckZone);
        Use(ivan);
        Check(trap.Zone == ivan.Player2.SecretZone && trap.ActivatedTrigger != null, "Trap Preparation recruits an active secret");

        var rancel = Fight("68h", new[] { "CS2_182" }, new[] { "GILA_BOSS_68t" });
        var quillflinger = rancel.Player2.BoardZone.Single();
        Use(rancel, quillflinger);
        Check(quillflinger.Poisonous && quillflinger.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_68e") &&
            rancel.Player1.BoardZone.Single().Damage == 1, "Poison Flask wounds Quillflinger and grants Poisonous");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_68t GILA_BOSS_68e: grants Poisonous and the Quillflinger's surviving damage triggers a hit");

        var ratcatcher = Fight("67h", humanBoard: new[] { "CS2_182", "CS2_231", "CS2_182" });
        ratcatcher.Player1.BoardZone[1].Destroy();
        ratcatcher.DeathProcessingAndAuraUpdate();
        Check(ratcatcher.Player1.BoardZone.Count == 2 && ratcatcher.Player1.BoardZone.All(m =>
            m.AttackDamage == 5 && m.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_67e")),
            "Cannibalism finds surviving neighbours on the side of the death");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_67e: both surviving neighbours gain one Attack on the side of the death");

        var sephira = Fight("63h", humanFirst: true);
        var bolt = Entity.FromCard(sephira.Player2, Cards.FromId("CS2_024"), zone: sephira.Player2.DeckZone);
        sephira.Player1.BaseMana = 10;
        Play(sephira, "CS2_023");
        Check(bolt.Zone == sephira.Player2.HandZone, "Tangled Wrath tutors a spell when the opponent casts");

        var shudderwock = Fight("47h", humanFirst: true);
        shudderwock.Player1.BaseMana = 10;
        int deck = shudderwock.Player1.DeckZone.Count;
        Play(shudderwock, "EX1_015");
        Check(shudderwock.Player1.DeckZone.Count == deck - 2
            && shudderwock.Player1.ExtraBattlecry && shudderwock.Player2.ExtraBattlecry,
            "Frumiousity repeats the Wild Novice Engineer Battlecry for the player");

        var splintergraft = Fight("40h", new[] { "CS2_182" });
        Use(splintergraft, splintergraft.Player1.BoardZone.Single());
        var graft = splintergraft.Player2.HandZone.OfType<Minion>().Last();
        Check(graft.Card.Id == "CS2_182" && graft.AttackDamage == 2 && graft.Health == 2 && graft.Cost == 2 &&
            graft.AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_40e"),
            "Grafted Bark changes only the copy");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_40e: Grafted Bark gives the hand copy its 2/2 stats and two-mana cost");

        var winslow = Fight("64h");
        int first = winslow.Player1.HandZone.Count, second = winslow.Player2.HandZone.Count;
        Use(winslow);
        Check(winslow.Player1.HandZone.Count == first && winslow.Player2.HandZone.Count == second,
            "Hypnotize replaces each hand at its own size");

        var gustave = Fight("62h", new[] { "CS2_182", "GILA_601" }, new[] { "CS2_231" });
        Use(gustave);
        Check(gustave.Player2.BoardZone.IsEmpty && gustave.Player1.BoardZone.Count == 2,
            "Cull the Meek can destroy a friendly minion and ignores Cannon");
    }

    private static void Pete()
    {
        var game = Fight("52h", bossBoard: new[] { "CS2_182" });
        var crowley = game.Player1;
        var pete = game.Player2;
        Use(game, pete.BoardZone.Single());
        Check(pete.BoardZone.Single().HasStealth && pete.BoardZone.Single().AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_52e2"),
            "Soot Up grants temporary Stealth");
        End(game);
        End(game);
        Check(!pete.BoardZone.Single().HasStealth && pete.Hero.Card.Id == "GILA_BOSS_52h", "Soot wears off above the transform threshold");
        End(game);
        pete.Hero.Damage = pete.Hero.BaseHealth - 25;
        string[] oldHand = pete.HandZone.Select(card => card.Card.Id).ToArray();
        Check(crowley == game.CurrentPlayer, "Pete must wait for his own turn");
        var resumed = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        foreach (var fight in new[] { game, resumed })
        {
            End(fight);
            var beast = fight.Player2;
            Check(beast.Hero.Card.Id == "GILA_BOSS_52h2" && beast.Hero.Health == 50 && beast.Hero.Armor == 15
                && beast.Hero.HeroPower.Card.Id == "GILA_BOSS_52p2" && fight[GameTag.MISSION_EVENT] == 101,
                "Beastly Pete replaces the hero and power exactly once");
            Check(beast.DeckZone.Count + beast.HandZone.Count == 30 && beast.HandZone.Count >= 6
                && !beast.HandZone.Any(card => oldHand.Contains(card.Card.Id)), "Pete exchanges his whole deck and opening hand");
            Use(fight);
            Check(beast.BoardZone.Single().AttackDamage == 5 && beast.BoardZone.Single().AppliedEnchantments.Any(e => e.Card.Id == "GILA_BOSS_52e"),
                "Beast Within buffs the existing board");
        }
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_52e GILA_BOSS_52e2: exact board modifiers across both of Pete's phases");
    }

    internal static void Play(Game game, string id, IPlayable target = null)
    {
        var player = game.CurrentPlayer;
        var held = Generic.DrawCard(player, Cards.FromId(id));
        game.AuraUpdate();
        var option = player.Options().FirstOrDefault(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && task.Source.Id == held.Id && task.Target?.Id == target?.Id);
        Check(option != null && game.Process(option), id + " accepted");
    }

    internal static void End(Game game) => Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn");

    internal static void Check(bool result, string details) => Core2026Proof.Check(result, "Monster Hunt later rounds: " + details);
}
