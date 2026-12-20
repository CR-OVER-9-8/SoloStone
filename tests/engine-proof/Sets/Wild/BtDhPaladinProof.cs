using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) and Demon Hunter Initiate (DHI)
/// Demon Hunter and Paladin modules, plus six edge proofs for the mechanics that only show up across
/// turns, deaths or returns-to-hand. Registered through <c>BlackTempleCards</c>; the orchestrator wires
/// <c>BtDhPaladinProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtDhPaladinProof
{
    // Private controller tag written by Aldor Attendant / Aldor Truthseeker (BtPaladinCards.LibramDiscount).
    private const GameTag LibramDiscount = (GameTag)34801;

    private static bool OnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Any(m => m.Card.Id == id);

    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        DemonHunterCases();
        InteriorOutcastsAndFelfin();
        PaladinCases();
        LibramDiscountSurvivesReturnedWisdom();
        BlurSuppressesWithoutImmune();
        FlamereaperCleave();
        HulkingOverfiendChainAttacks();
        NethrandamusCostTracksFriendlyDeaths();
        DormantSleepersAwaken();
        Console.WriteLine("PASS Black Temple Demon Hunter & Paladin Wild Wave 7");
    }

    private static void InteriorOutcastsAndFelfin()
    {
        foreach (var (id, draws) in new[] { ("BT_480", 0), ("BT_491", 1), ("BT_801", 0) })
        {
            var game = NewGame(CardClass.DEMONHUNTER);
            var p = game.Player1;
            AddToHand(p, "CS2_182");
            var middle = AddToHand(p, id);
            AddToHand(p, "CS2_182");
            game.AuraUpdate();
            if (id == "BT_801") Check(middle.Cost == middle.Card.Cost && middle.Cost > 1, "interior Eye Beam costs full price");
            Play(game, middle, id == "BT_801" ? Summon(p.Opponent, "CS2_182") : null);
            Check(p.HandZone.Count == 2 + draws, id + " has no Outcast bonus in the middle");
        }
        var attack = NewGame(CardClass.DEMONHUNTER);
        var owner = attack.Player1;
        var fish = (Minion)AddToHand(owner, "BT_496");
        Play(attack, AddToHand(owner, "BT_175"));
        Check(attack.Process(HeroAttackTask.Any(owner, owner.Opponent.Hero)), "hero attacks before Felfin");
        Play(attack, fish);
        Check(fish.Card.ConsumesHistory && fish.IsRush && fish.AttackDamage == fish.Card.ATK + 1,
            "Felfin consumes attack history and gains Rush and one Attack");
    }

    private static void DemonHunterCases()
    {
        // Flamereaper — equip the Cleave weapon.
        Case("BT_271", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.Hero.Weapon != null && p.Hero.AttackDamage == 5, "Flamereaper equipped at 5 Attack");
        });

        // Netherwalker — Discover a Demon; the battlecry recipe resolves its own choice.
        Case("BT_321", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.Choice != null && p.Choice.Choices.Count > 0, "Netherwalker offers a choice");
            int chosen = p.Choice.Choices[0];
            PlayerDecisionProof.Answer(game, chosen);
            Check(p.HandZone.Single().Id == chosen && p.HandZone.Single().Card.IsRace(Race.DEMON),
                "Netherwalker delivers the selected Demon");
            Check(p.Choice == null && OnBoard(p, "BT_321"), "Netherwalker resolves its Discover and lands");
        });

        // Battlefiend — grows after the hero attacks; the hero-attack listener itself is proven in CORE.
        Case("BT_351", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_351"), "Battlefiend lands as a Demon");
        });

        // Blade Dance — hero-Attack damage to 3 random enemy minions.
        Case("BT_354", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, AddToHand(p, "BT_175"));
            var enemies = Enumerable.Range(0, 4).Select(_ => Summon(game.Player2, "CS2_182")).ToArray();
            Play(game, staged);
            Check(enemies.Count(m => m.Damage == 2) == 3 && enemies.Count(m => m.Damage == 0) == 1,
                "Blade Dance hits three distinct enemies for the hero's Attack");
        });

        // Wrathscale Naga — a friendly death snipes a random enemy for 3.
        Case("BT_355", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            var fodder = Core2026Proof.Summon(p, "CS2_182");
            Core2026Proof.Kill(game, fodder);
            Check(game.Player2.Hero.Health == 27, "Wrathscale Naga deals 3 to the only enemy");
        });

        // Ur'zul Horror — Deathrattle adds a Lost Soul.
        Case("BT_407", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.Kill(game, p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_407"));
            Check(p.HandZone.Any(c => c.Card.Id == "BT_407t"), "Ur'zul Horror rattles a Lost Soul into hand");
        });

        // Raging Felscreamer — discounts the next Demon played.
        Case("BT_416", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_416"), "Raging Felscreamer lands");
        });

        // Ashtongue Battlelord — Taunt/Lifesteal body straight from card data.
        Case("BT_423", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_423"), "Ashtongue Battlelord lands");
        });

        // Crimson Sigil Runner — Outcast draw when played from the edge (it is the only card).
        Case("BT_480", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_480") && p.HandZone.Single().Card.Id == "CS2_182", "edge Runner draws one");
        });

        // Nethrandamus — summons two @-Cost minions; @ is proven in the edge section.
        Case("BT_481", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_481"), "Nethrandamus lands");
        });

        // Pit Commander — end-of-turn Demon recruit from the deck (empty deck here, trigger must be safe).
        Case("BT_486", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.End(game);
            Check(OnBoard(p, "BT_486"), "Pit Commander survives the end-of-turn trigger");
        });

        // Hulking Overfiend — Rush body; the kill-reset is proven in the edge section.
        Case("BT_487", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_487"), "Hulking Overfiend lands");
        });

        // Soul Split — copy a friendly Demon.
        Case("BT_488", CardClass.DEMONHUNTER, (game, p, staged) => {
            var demon = Core2026Proof.Summon(p, "BT_351");
            Play(game, staged, demon);
            Check(CountOnBoard(p, "BT_351") == 2, "Soul Split copies the Demon");
        });

        // Spectral Sight — draw (extra draw when Outcast).
        Case("BT_491", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.HandZone.Count == 2, "edge Spectral Sight draws two");
        });

        // Priestess of Fury — six missiles at the enemy side at turn end.
        Case("BT_493", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.End(game);
            Check(game.Player2.Hero.Health == 24, "Priestess of Fury deals 6 at end of turn");
        });

        // Furious Felfin — Battlecry buff gated on a hero attack (neutral state here).
        Case("BT_496", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            var fish = p.BoardZone.Single();
            Check(!fish.IsRush && fish.AttackDamage == staged.Card.ATK, "Felfin receives no bonus before an attack");
        });

        // Fel Summoner — Deathrattle pulls a Demon out of the hand.
        Case("BT_509", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            var demon = AddToHand(p, "BT_351");
            Core2026Proof.Kill(game, p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_509"));
            Check(OnBoard(p, "BT_351") && demon.Zone.Type != Zone.HAND, "Fel Summoner summons the hand Demon");
        });

        // Wrathspike Brute — retaliate body; the attacked trigger is proven in CORE.
        Case("BT_510", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(OnBoard(p, "BT_510"), "Wrathspike Brute lands");
        });

        // Immolation Aura — 1 damage to every minion, twice.
        Case("BT_514", CardClass.DEMONHUNTER, (game, p, staged) => {
            var friend = Core2026Proof.Summon(p, "CS2_182");
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            friend.Health = 10; enemy.Health = 10;
            Play(game, staged);
            Check(friend.Damage == 2 && enemy.Damage == 2, "Immolation Aura hits every minion twice");
        });

        // Blur — one-turn hero damage prevention; suppression is proven in the edge section.
        Case("BT_752", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(!p.HandZone.Any(c => c.Card.Id == "BT_752"), "Blur resolves onto the hero");
        });

        // Coilfang Warlord — Deathrattle summons a 5/9 Conchguard.
        Case("BT_761", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Core2026Proof.Kill(game, p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_761"));
            Check(OnBoard(p, "BT_761t"), "Coilfang Warlord rattles a Conchguard");
        });

        // Eye Beam — 3 damage to a minion (Lifesteal from card data).
        Case("BT_801", CardClass.DEMONHUNTER, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 10;
            p.Hero.Damage = 5;
            game.AuraUpdate();
            Check(staged.Cost == 1, "edge Eye Beam costs one");
            Play(game, staged, enemy);
            Check(enemy.Damage == 3 && p.Hero.Damage == 2 && p.UsedMana == 1, "Eye Beam damages and heals for three");
        });

        // Umberwing — weapon whose battlecry summons two Felwings.
        Case("BT_922", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.Hero.Weapon != null && CountOnBoard(p, "BT_922t") == 2, "Umberwing equips and summons two Felwings");
        });

        // Imprisoned Antaen — Dormant sleeper; awakening is proven in the edge section.
        Case("BT_934", CardClass.DEMONHUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_934").IsDormant,
                "Imprisoned Antaen enters dormant");
        });
    }

    private static void PaladinCases()
    {
        // Imprisoned Sungill — Dormant sleeper; awakening is proven in the edge section.
        Case("BT_009", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Slots.OfType<Minion>().Single(m => m.Card.Id == "BT_009").IsDormant,
                "Imprisoned Sungill enters dormant");
        });

        // Libram of Justice — equip a 1/4 weapon and flatten every enemy minion to 1 Health.
        Case("BT_011", CardClass.PALADIN, (game, p, staged) => {
            var left = Core2026Proof.Summon(game.Player2, "CS2_182");
            var right = Core2026Proof.Summon(game.Player2, "CS2_182");
            left.Health = 5; right.Health = 5;
            Play(game, staged);
            Check(p.Hero.Weapon != null && left.Health == 1 && right.Health == 1,
                "Libram of Justice equips and judges the enemy board to 1 Health");
        });

        // Underlight Angling Rod — hero-attack Murloc recruit; equip is the clone/snapshot surface here.
        Case("BT_018", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            Check(p.Hero.Weapon != null, "Underlight Angling Rod equipped");
        });

        // Aldor Attendant — +1 Libram cost reduction this game.
        Case("BT_020", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            Check(p[LibramDiscount] == 1, "Aldor Attendant reduces Librams by 1");
        });

        // Libram of Hope — restore 8 to target character and summon an 8/8 Guardian.
        Case("BT_024", CardClass.PALADIN, (game, p, staged) => {
            p.Hero.Damage = 10;
            Play(game, staged, p.Hero);
            Check(p.Hero.Damage == 2, "Libram of Hope heals chosen target for 8");
            Check(OnBoard(p, "BT_024t"), "Libram of Hope summons the Ancient Guardian");
        });

        // Libram of Wisdom — +1/+1 and a Deathrattle that returns the spell (return is proven in the edge section).
        Case("BT_025", CardClass.PALADIN, (game, p, staged) => {
            var vessel = Core2026Proof.Summon(p, "CS2_182");
            int atk = vessel.AttackDamage, hp = vessel.Health;
            Play(game, staged, vessel);
            Check(vessel.AttackDamage == atk + 1 && vessel.Health == hp + 1, "Libram of Wisdom grants +1/+1");
        });

        // Aldor Truthseeker — +2 Libram cost reduction this game.
        Case("BT_026", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            Check(p[LibramDiscount] == 2, "Aldor Truthseeker reduces Librams by 2");
        });

        // Hand of A'dal — +2/+1 and a draw.
        Case("BT_292", CardClass.PALADIN, (game, p, staged) => {
            var vessel = Core2026Proof.Summon(p, "CS2_182");
            int atk = vessel.AttackDamage, hp = vessel.Health;
            Play(game, staged, vessel);
            Check(vessel.AttackDamage == atk + 2 && vessel.Health == hp + 1, "Hand of A'dal grants +2/+1");
        });
    }

    // The Libram discount lives on the controller, so a Libram of Wisdom returned by its own Deathrattle
    // comes back already discounted and the reduction keeps counting.
    private static void LibramDiscountSurvivesReturnedWisdom()
    {
        var game = NewGame(CardClass.PALADIN, 7);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_026");
        Check(p[LibramDiscount] == 2, "Truthseeker grants +2");
        var vessel = Core2026Proof.Summon(p, "CS2_182");
        int atk = vessel.AttackDamage, hp = vessel.Health;
        Core2026Proof.Play(game, p, "BT_025", vessel);
        Check(vessel.AttackDamage == atk + 1 && vessel.Health == hp + 1, "Wisdom buffs +1/+1");
        Core2026Proof.Kill(game, vessel);
        var returned = p.HandZone.Single(c => c.Card.Id == "BT_025");
        Check(p[LibramDiscount] == 2, "Libram discount persists after the Deathrattle");
        Check(returned.Cost == 0, "the returned Libram of Wisdom is already discounted to 0");
    }

    // Blur prevents hero damage through the PREDAMAGE window without ever granting Immune. The prevention
    // rides on the one-turn enchantment actor, so it must hold with and without presentation history
    // (AI search and headless simulations run History = false).
    private static void BlurSuppressesWithoutImmune()
    {
        foreach (bool history in new[] { true, false })
        {
            var game = NewGame(CardClass.DEMONHUNTER, 11, history: history);
            var p = game.Player1;
            Check(!p.Hero.IsImmune, "hero starts without Immune");
            Core2026Proof.Play(game, p, "BT_752");
            Check(!p.Hero.IsImmune, "Blur never grants Immune");
            int before = p.Hero.Health;
            var source = Core2026Proof.Summon(game.Player2, "CS2_182");
            p.Hero.Armor = 3;
            p.Hero.TakeDamage(source, 2);
            p.Hero.TakeDamage(source, 5);
            Check(p.Hero.Health == before && p.Hero.Armor == 3, "Blur blocks both fully and partly absorbed hits");
            Core2026Proof.End(game);
            p.Hero.TakeDamage(source, 5);
            Check(p.Hero.Health == before - 2 && p.Hero.Armor == 0, "Blur expires at turn end");
        }
    }

    // Flamereaper's Cleave tag splashes the hero's Attack onto both neighbours of the attack target.
    private static void FlamereaperCleave()
    {
        var game = NewGame(CardClass.DEMONHUNTER, 13);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_271");
        Check(p.Hero.Weapon != null && p.Hero.AttackDamage == 5, "Flamereaper equipped at 5 Attack");
        var left = Core2026Proof.Summon(game.Player2, "CS2_182");
        var middle = Core2026Proof.Summon(game.Player2, "CS2_182");
        var right = Core2026Proof.Summon(game.Player2, "CS2_182");
        left.Health = 10; middle.Health = 10; right.Health = 10;
        Check(game.Process(HeroAttackTask.Any(p, middle)), "hero attack accepted");
        Check(middle.Health == 5, "the attack target takes the hero's Attack");
        Check(left.Health == 5 && right.Health == 5, "Cleave splashes both neighbours");
    }

    // Hulking Overfiend resets its own exhaustion after a kill, chaining into a second swing.
    private static void HulkingOverfiendChainAttacks()
    {
        var game = NewGame(CardClass.DEMONHUNTER, 17);
        var p = game.Player1;
        var overfiend = Core2026Proof.Summon(p, "BT_487");
        var first = Core2026Proof.Summon(game.Player2, "CS2_182"); first.Health = 1;
        var second = Core2026Proof.Summon(game.Player2, "CS2_182"); second.Health = 1;
        Core2026Proof.Attack(game, overfiend, first);
        Check(first.Zone.Type == Zone.GRAVEYARD, "the first kill lands");
        Check(!overfiend.IsExhausted, "the kill resets Overfiend's exhaustion");
        Core2026Proof.Attack(game, overfiend, second);
        Check(second.Zone.Type == Zone.GRAVEYARD, "the chain attack lands");
    }

    // Nethrandamus upgrades while in hand on friendly minion deaths and summons two @-Cost minions.
    private static void NethrandamusCostTracksFriendlyDeaths()
    {
        var game = NewGame(CardClass.DEMONHUNTER, 19);
        var p = game.Player1;
        var neth = AddToHand(p, "BT_481");
        var fodder1 = Core2026Proof.Summon(p, "CS2_182");
        var fodder2 = Core2026Proof.Summon(p, "CS2_182");
        Core2026Proof.Kill(game, fodder1);
        Core2026Proof.Kill(game, fodder2);
        Check(neth[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "Nethrandamus TAG_SCRIPT_DATA_NUM_1 increments to 2 in hand");
        Play(game, neth);
        Check(OnBoard(p, "BT_481"), "Nethrandamus lands");
        var summons = p.BoardZone.Interactable.Where(m => m.Card.Id != "BT_481").ToArray();
        Check(summons.Length == 2 && summons.All(m => m.Card.Cost == 2), "both summons match the in-hand friendly death count (2)");
    }

    // Both Imprisoned sleepers wake on schedule and fire their awaken task.
    private static void DormantSleepersAwaken()
    {
        var antaenGame = NewGame(CardClass.DEMONHUNTER, 23);
        var antaen = Core2026Proof.Summon(antaenGame.Player1, "BT_934");
        Check(antaen.IsDormant, "Antaen sleeps for 2 turns");
        DormantRules.Accelerate(antaen, 2);
        Check(!antaen.IsDormant, "Antaen awakens");
        Check(antaenGame.Player2.Hero.Health == 20, "awakened Antaen splits 10 damage among the enemies");

        var sungillGame = NewGame(CardClass.PALADIN, 29);
        var sungill = Core2026Proof.Summon(sungillGame.Player1, "BT_009");
        Check(sungill.IsDormant, "Sungill sleeps for 2 turns");
        DormantRules.Accelerate(sungill, 2);
        Check(!sungill.IsDormant, "Sungill awakens");
        Check(CountOnBoard(sungillGame.Player1, "BT_009t") == 2, "awakened Sungill summons two Streamrunners");
    }
}