using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Priest module, plus edge proofs for the
/// mechanics that only show up across turns or hand contents: Psyche Split's buff-then-copy (including on
/// enemy minions), Sethekk Veilweaver's minion-target-only after-cast trigger, Dragonmaw Overseer's
/// skip-itself-and-dormant end-of-turn buff, Imprisoned Homunculus' dormant awakening with Taunt,
/// Dragonmaw Sentinel's holding-a-Dragon Battlecry gate and Skeletal Dragon's end-of-turn Dragon add.
/// Registered through <c>BlackTempleCards</c>; the orchestrator wires <c>BtPriestProof.Run</c> into
/// <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtPriestProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.CountInteractable(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        PriestCases();
        PsycheSplitBuffsThenCopies();
        SethekkVeilweaverTriggersOnlyOnMinionTargetedSpells();
        DragonmawOverseerSkipsItselfAndDormant();
        ImprisonedHomunculusAwakensWithTaunt();
        DragonmawSentinelBuffsOnlyWithDragonInHand();
        SkeletalDragonAddsDragonAtEndOfTurn();
        Console.WriteLine("PASS Black Temple Priest Wild Wave 7");
    }

    private static void PriestCases()
    {
        // Renew — restore 3 Health on a damaged minion; the Discover opens as a choice of spells.
        Case("BT_252", CardClass.PRIEST, (game, p, staged) => {
            var minion = Core2026Proof.Summon(p, "CS2_182");
            minion.Damage = 3;
            Play(game, staged, minion);
            Check(minion.Damage == 0, "Renew restores 3 Health");
            Check(p.Choice != null && p.Choice.Choices.Count == 3 &&
                p.Choice.Choices.All(id => game.IdEntityDic[id].Card.Type == CardType.SPELL),
                "Renew discovers a spell");
            Check(game.Process(ChooseTask.Pick(p, p.Choice.Choices[0])) &&
                p.HandZone.Any(c => c.Card.Type == CardType.SPELL),
                "the discovered spell joins the hand");
        });

        // Psyche Split — the target is buffed and a copy lands; the copied stats are proven in the edge section.
        Case("BT_253", CardClass.PRIEST, (game, p, staged) => {
            var minion = Core2026Proof.Summon(p, "CS2_182");
            minion.Health = 10;
            Play(game, staged, minion);
            Check(minion.AttackDamage == 5 && minion.Health == 12, "Psyche Split buffs its target +1/+2");
            Check(CountOnBoard(p, "CS2_182") == 2, "Psyche Split summons a copy of its target");
        });

        // Sethekk Veilweaver — the body lands; the trigger conditions are proven in the edge section.
        Case("BT_254", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_254") == 1, "Sethekk Veilweaver lands");
        });

        // Dragonmaw Overseer — the body lands; the end-of-turn buff is proven in the edge section.
        Case("BT_256", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_256") == 1, "Dragonmaw Overseer lands");
        });

        // Apotheosis — +2/+3 and Lifesteal on a friendly minion.
        Case("BT_257", CardClass.PRIEST, (game, p, staged) => {
            var minion = Core2026Proof.Summon(p, "CS2_182");
            Play(game, staged, minion);
            Check(minion.AttackDamage == 6 && minion.Health == 8, "Apotheosis gives +2/+3");
            Check(minion[GameTag.LIFESTEAL] == 1, "Apotheosis grants Lifesteal");
        });

        // Imprisoned Homunculus — enters dormant; the awakening and Taunt are proven in the edge section.
        Case("BT_258", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_258").IsDormant,
                "Imprisoned Homunculus enters dormant");
        });

        // Dragonmaw Sentinel — the body lands (the default deck holds no Dragon); the Battlecry gate is
        // proven in the edge section.
        Case("BT_262", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_262") == 1, "Dragonmaw Sentinel lands");
        });

        // Skeletal Dragon — Taunt comes from the card data; the end-of-turn Dragon add is proven below.
        Case("BT_341", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_341").HasTaunt,
                "Skeletal Dragon has Taunt");
        });
    }

    // Psyche Split buffs the target first, then summons a copy that carries the same enchantment; it works
    // on enemy minions too, and the copy of an enemy minion lands on the friendly board.
    private static void PsycheSplitBuffsThenCopies()
    {
        var game = NewGame(CardClass.PRIEST, 79);
        var p = game.Player1;
        var friendly = Core2026Proof.Summon(p, "CS2_182");
        friendly.Health = 10;
        Play(game, AddToHand(p, "BT_253"), friendly);
        Check(friendly.AttackDamage == 5 && friendly.Health == 12, "the friendly target gets +1/+2");
        Check(CountOnBoard(p, "CS2_182") == 2 &&
            p.BoardZone.Interactable.Where(m => m.Card.Id == "CS2_182")
                .All(m => m.AttackDamage == 5 && m.Health == 12),
            "the copy of a friendly target lands buffed");

        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.Health = 10;
        Play(game, AddToHand(p, "BT_253"), enemy);
        Check(enemy.AttackDamage == 5 && enemy.Health == 12, "the enemy target gets +1/+2");
        Check(CountOnBoard(p, "CS2_182") == 3 && CountOnBoard(game.Player2, "CS2_182") == 1,
            "the copy of an enemy target lands on the friendly board");
    }

    // Sethekk Veilweaver: a friendly spell cast on a minion adds one Priest spell to the hand; an untargeted
    // spell and a hero-targeted spell stay quiet (the hand only ever holds the added spell).
    private static void SethekkVeilweaverTriggersOnlyOnMinionTargetedSpells()
    {
        var game = NewGame(CardClass.PRIEST, 83);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_254"));
        var minion = Core2026Proof.Summon(p, "CS2_182");

        Play(game, AddToHand(p, "CS2_236"), minion);   // Divine Spirit on a minion
        Check(p.HandZone.Count == 1 &&
            p.HandZone.Single().Card.Type == CardType.SPELL &&
            SabberStoneCore.Actions.CardClassRules.IsClassCard(p.HandZone.Single().Card, CardClass.PRIEST),
            "a minion-targeted spell adds a Priest spell to the hand");

        var before = p.HandZone.Count;
        Play(game, AddToHand(p, "DS1_233"));           // Mind Blast, untargeted
        Check(p.HandZone.Count == before,
            "an untargeted spell does not trigger Sethekk Veilweaver");

        before = p.HandZone.Count;
        Play(game, AddToHand(p, "CS2_029"), game.Player2.Hero);   // Fireball on the enemy hero
        Check(p.HandZone.Count == before,
            "a hero-targeted spell does not trigger Sethekk Veilweaver");
    }

    // Dragonmaw Overseer: exactly one OTHER friendly minion takes the +2/+2 at the end of the turn; the
    // Overseer never buffs itself and the Dormant Homunculus (Untouchable) is skipped.
    private static void DragonmawOverseerSkipsItselfAndDormant()
    {
        var game = NewGame(CardClass.PRIEST, 89);
        var p = game.Player1;
        var overseer = Core2026Proof.Summon(p, "BT_256");
        var left = Core2026Proof.Summon(p, "CS2_182");
        var right = Core2026Proof.Summon(p, "CS2_182");
        var sleeper = Core2026Proof.Summon(p, "BT_258");
        Check(sleeper.IsDormant, "the Imprisoned Homunculus sleeps");

        Check(game.Process(EndTurnTask.Any(p)), "the turn ends");
        Check(overseer.AttackDamage == overseer.Card.ATK,
            "the Overseer never buffs itself");
        Check(sleeper.IsDormant && sleeper.AttackDamage == sleeper.Card.ATK,
            "the Dormant Homunculus is skipped");
        Check(new[] { left, right }.Count(m =>
            m.AttackDamage == m.Card.ATK + 2 && m.Health == m.Card.Health + 2) == 1,
            "exactly one other friendly minion gets +2/+2");
    }

    // The Homunculus sleeps two turns, then awakens with its printed Taunt.
    private static void ImprisonedHomunculusAwakensWithTaunt()
    {
        var game = NewGame(CardClass.PRIEST, 97);
        var p = game.Player1;
        var homunculus = Core2026Proof.Summon(p, "BT_258");
        Check(homunculus.IsDormant, "Imprisoned Homunculus sleeps for 2 turns");
        DormantRules.Accelerate(homunculus, 2);
        Check(!homunculus.IsDormant, "Imprisoned Homunculus awakens after 2 turns");
        Check(homunculus.HasTaunt, "the awakened Homunculus keeps its Taunt");
    }

    // Dragonmaw Sentinel: the Battlecry (and the powered-up glow) only fire with a Dragon in hand.
    private static void DragonmawSentinelBuffsOnlyWithDragonInHand()
    {
        var quiet = NewGame(CardClass.PRIEST, 101);
        var q = quiet.Player1;
        Play(quiet, AddToHand(q, "BT_262"));
        var plain = q.BoardZone.Interactable.Single(m => m.Card.Id == "BT_262");
        Check(plain.AttackDamage == plain.Card.ATK && plain[GameTag.LIFESTEAL] == 0,
            "no buff without a Dragon in hand");

        var game = NewGame(CardClass.PRIEST, 103);
        var p = game.Player1;
        AddToHand(p, "BT_341");   // Skeletal Dragon is a Dragon
        Play(game, AddToHand(p, "BT_262"));
        var buffed = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_262");
        Check(buffed.AttackDamage == buffed.Card.ATK + 1,
            "a Dragon in hand gives the Sentinel +1 Attack");
        Check(buffed[GameTag.LIFESTEAL] == 1,
            "a Dragon in hand gives the Sentinel Lifesteal");
    }

    // Skeletal Dragon: one random Dragon minion joins the hand at the end of the turn.
    private static void SkeletalDragonAddsDragonAtEndOfTurn()
    {
        var game = NewGame(CardClass.PRIEST, 107);
        var p = game.Player1;
        Core2026Proof.Summon(p, "BT_341");
        Check(p.HandZone.Count == 0, "the hand starts empty");

        Check(game.Process(EndTurnTask.Any(p)), "the turn ends");
        Check(p.HandZone.Count == 1 &&
            p.HandZone.Single().Card.Type == CardType.MINION &&
            p.HandZone.Single().Card.IsRace(Race.DRAGON),
            "a Dragon joins the hand at the end of the turn");
    }
}