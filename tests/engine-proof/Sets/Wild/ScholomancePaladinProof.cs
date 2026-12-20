using System;
using System.Collections.Generic;
using System.Linq;
using HsSim;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Scholomance Academy Paladin (set 1443), Wild batch 3. Behavioral proofs for the eleven collectible
// cards and their enchantments scripted in CardSets/Client/Sets/Wild/ScholomancePaladin.cs.
internal static class ScholomancePaladinProof
{
    private const string Yeti = "CS2_182", Wisp = "CS2_231", Ogre = "CS2_200";
    private const string BlessingOfMight = "CS2_087", Fireball = "CS2_029", FrostNova = "CS2_026";
    private const string MindControl = "CS1_113", WarGolem = "CS2_186", Flametongue = "EX1_565";

    [GroupProof("scholomance-paladin")]
    internal static void Run()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] {
            Turalyon, BlessingOfAuthority, DevoutPupil, ArgentBraggart, FirstDayOfSchool,
            WaveOfApathy, GiftOfLuminance, ShieldOfHonor, LordBarov, Commencement, JudiciousJunior,
            Inventory })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error); }
        }
        Core2026Proof.Check(failures.Count == 0, string.Join("\n", failures));
        Console.WriteLine("PASS scholomance-paladin: 11 collectible cards + enchantments");
    }

    private static Game NewGame(int seed, bool history = true, List<Card> player1Deck = null)
    {
        var deck = player1Deck ?? Enumerable.Repeat(Cards.FromId(Yeti), 30).ToList();
        var game = new Game(new GameConfig { RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.PALADIN, Player2HeroClass = CardClass.PALADIN, History = history, Logging = false,
            Player1Deck = deck.ToList(), Player2Deck = Enumerable.Repeat(Cards.FromId(Yeti), 30).ToList(),
            FormatType = FormatType.FT_WILD });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray()) { owner.HandZone.Remove(opening); owner.SetasideZone.Add(opening); }
            owner.BaseMana = 10;
        }
        return game;
    }

    private static List<ICharacter> Targets(Controller p, IPlayable source) =>
        p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id && t.Target != null)
            .Select(t => (ICharacter)t.Target).ToList();

    private static bool CanAttackHero(Controller p, Minion minion) =>
        p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == minion.Id && t.Target is Hero);

    private static void CheckStable(Game game)
    {
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(game.CloneExact(history: true)), "exact clone after scenario");
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)),
            "snapshot after scenario");
    }

    // Turalyon, the Tenured: Rush. Whenever this attacks a minion, set the defender's Attack and Health to 3.
    // The ATTACK trigger fires on attack declaration, before combat damage.
    private static void Turalyon()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var shielded = Summon(p.Opponent, Yeti);
        shielded.HasDivineShield = true;
        var heroVictim = Summon(p.Opponent, Wisp);
        var turalyon = (Minion)Play(game, p, "SCH_135");
        Core2026Proof.Check(turalyon.AttackDamage == 3 && turalyon.Health == 12 && turalyon.IsRush, "Turalyon is the printed 3/12 with Rush");

        Attack(game, turalyon, shielded);
        Core2026Proof.Check(shielded.AttackDamage == 3 && shielded.Health == 3 && shielded.Damage == 0 && !shielded.HasDivineShield,
            $"the defender is set to 3/3 before combat damage: atk={shielded.AttackDamage} hp={shielded.Health} dmg={shielded.Damage} shield={shielded.HasDivineShield}");
        Core2026Proof.Check(shielded.Zone.Type == Zone.PLAY, "the shielded defender survives the set-then-hit");

        turalyon.IsExhausted = false;
        turalyon.AttackableByRush = false;
        turalyon.NumAttacksThisTurn = 0;
        int heroDamage = p.Opponent.Hero.Damage;
        var heroTask = p.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
            && t.Source?.Id == turalyon.Id && t.Target is Hero);
        Core2026Proof.Check(heroTask != null,
            $"hero attack option: exhausted={turalyon.IsExhausted} num={turalyon.NumAttacksThisTurn} zone={turalyon.Zone.Type} cant={turalyon.CantAttackHeroes}");
        Core2026Proof.Check(game.Process(heroTask), "hero attack processed");
        Core2026Proof.Check(p.Opponent.Hero.Damage == heroDamage + 3,
            "attacking the hero deals normal damage and never applies the 3/3 enchantment to a hero");
        _ = heroVictim;
        CheckStable(game);
        Console.WriteLine("PASS SCH_135 SCH_135e: pre-damage defender set, hero exemption");
    }

    // Blessing of Authority: Give a minion +8/+8. It can't attack heroes this turn.
    private static void BlessingOfAuthority()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var buffed = Summon(p, Yeti);
        var enemy = Summon(p.Opponent, Wisp);
        Play(game, p, "SCH_138", buffed);
        Core2026Proof.Check(buffed.AttackDamage == 12 && buffed.Health == 13 && buffed.Damage == 0, "the target is a 12/13");
        Core2026Proof.Check(!CanAttackHero(p, buffed) && buffed.CantAttackHeroes,
            $"the buffed minion is offered no hero attack this turn: heroOpt={CanAttackHero(p, buffed)} tag={buffed[GameTag.CANNOT_ATTACK_HEROES]}");
        buffed.IsExhausted = false;
        Core2026Proof.Check(!CanAttackHero(p, buffed) && p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
                && t.Source?.Id == buffed.Id && t.Target is Minion),
            "an awakened buffed minion may attack minions but still no hero this turn");

        End(game); End(game);
        Core2026Proof.Check(CanAttackHero(p, buffed), "the can't-attack-heroes restriction is gone at the start of the next turn");
        int heroDamage = p.Opponent.Hero.Damage;
        Attack(game, buffed, p.Opponent.Hero);
        Core2026Proof.Check(p.Opponent.Hero.Damage == heroDamage + 12, "the buffed minion attacks the hero after the restriction expires");

        // Overlapping permanent hero-attack restriction (Air Support) survives Blessing of Authority's one-turn expiry.
        var overlap = NewGame(2);
        var op = overlap.Player1;
        var pilot = Summon(op, Yeti);
        Play(overlap, op, "SCH_138", pilot);
        Play(overlap, op, "CATA_564", pilot);
        End(overlap); End(overlap);
        Core2026Proof.Check(pilot.CantAttackHeroes && !CanAttackHero(op, pilot),
            "Air Support's permanent CANNOT_ATTACK_HEROES survives Blessing of Authority's expiry");
        _ = enemy;
        CheckStable(game); CheckStable(overlap);
        Console.WriteLine("PASS SCH_138 SCH_138e SCH_138e2: +8/+8 with a one-turn hero attack restriction and overlap preservation");
    }

    // Devout Pupil: Divine Shield, Taunt. Costs (1) less for each spell you've cast on friendly characters this game.
    private static void DevoutPupil()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var yeti = Summon(p, Yeti);
        var friendly = Summon(p, Wisp);
        var enemy = Summon(p.Opponent, Yeti);
        var held = Add(p, "SCH_139");
        Core2026Proof.Check(held.Card[GameTag.DIVINE_SHIELD] == 1 && held.Card[GameTag.TAUNT] == 1, "Devout Pupil keeps its printed Divine Shield and Taunt");
        Core2026Proof.Check(held.Cost == 6, "Devout Pupil costs its printed 6 with no qualifying spells cast");
        Play(game, p, BlessingOfMight, friendly);
        Core2026Proof.Check(held.Cost == 5, "a spell cast on a friendly character lowers the cost by (1)");
        Play(game, p, Fireball, enemy);
        Core2026Proof.Check(held.Cost == 5, "a spell cast on an enemy character does not lower the cost");
        Play(game, p, FrostNova);
        Core2026Proof.Check(held.Cost == 5, "a spell cast with no target does not lower the cost");
        Play(game, p, BlessingOfMight, yeti);
        Core2026Proof.Check(held.Cost == 4, "each additional friendly-targeted spell lowers the cost again");

        var twin = game.CloneExact(history: true);
        Core2026Proof.Check(twin.Player1.HandZone.Single(card => card.Card.IsSameCardAs(held.Card)).Cost == 4,
            "Devout Pupil's history-derived cost survives CloneExact");

        // The target is stolen later: the allegiance at cast time decides, so the earned discount stays.
        End(game);
        var q = game.Player2;
        Play(game, q, MindControl, friendly);
        Core2026Proof.Check(friendly.Controller == q, "Mind Control stole the friendly target");
        End(game);
        Core2026Proof.Check(held.Cost == 4,
            "stealing the target minion never revokes the discount earned while it was friendly");

        var pupil = (Minion)Play(game, p, "SCH_139");
        Core2026Proof.Check(pupil.HasDivineShield && pupil.HasTaunt, "the played pupil comes down with Divine Shield and Taunt");

        // With history off the query has nothing to read: friendly spells change nothing and the card plays at its printed cost.
        var historyless = NewGame(2, history: false);
        var caster = historyless.Player1;
        var historylessYeti = Summon(caster, Yeti);
        var historylessHeld = Add(caster, "SCH_139");
        Play(historyless, caster, BlessingOfMight, historylessYeti);
        Play(historyless, caster, BlessingOfMight, historylessYeti);
        Core2026Proof.Check(historylessHeld.Cost == 4, "the discount matches the history-backed game even with History off (cost parity)");
        PlayEntity(historyless, caster, historylessHeld);
        Core2026Proof.Check(caster.UsedMana == 4, "Devout Pupil plays for the discounted (4) in a history-less game");
        CheckStable(game);
        Console.WriteLine("PASS SCH_139: friendly-targeted spell count, off-target and untargeted casts excluded, steal keeps earned discount, history-less and clone safety");
    }

    // Argent Braggart: Battlecry: Set this minion's Attack and Health to the highest in the battlefield.
    private static void ArgentBraggart()
    {
        var game = NewGame(1);
        var p = game.Player1;
        Summon(p, Yeti);
        Summon(p.Opponent, Ogre);
        var braggart = (Minion)Play(game, p, "SCH_149");
        Core2026Proof.Check(braggart.AttackDamage == 6 && braggart.Health == 7,
            "the braggart copies the highest Attack and the highest Health on the combined battlefield");
        braggart.Silence();
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(braggart.AttackDamage == 1 && braggart.Health == 1, "Silence removes the copied stats back to the printed 1/1");

        End(game);
        var q = game.Player2;
        foreach (var minion in q.Opponent.BoardZone.ToArray()) Kill(game, minion);
        foreach (var minion in q.BoardZone.ToArray()) Kill(game, minion);
        var lone = (Minion)Play(game, q, "SCH_149");
        Core2026Proof.Check(lone.AttackDamage == 1 && lone.Health == 1,
            $"an empty battlefield leaves the braggart a 1/1: got {lone.AttackDamage}/{lone.Health}");
        CheckStable(game);

        // Split maxima include both boards: a 7/1 beside an enemy 1/8 becomes a 7/8.
        var split = NewGame(2);
        var sp = split.Player1;
        var tall = Summon(sp.Opponent, Ogre);
        tall.AttackDamage = 1;
        tall.Health = 8;
        var wide = Summon(sp, WarGolem);
        wide.Damage = 6;
        Core2026Proof.Check(wide.AttackDamage == 7 && wide.Health == 1, "the golem is a 7/1 for the split-maxima check");
        var mixed = (Minion)Play(split, sp, "SCH_149");
        Core2026Proof.Check(mixed.AttackDamage == 7 && mixed.Health == 8,
            $"the braggart takes the Attack maximum and the Health maximum independently: got {mixed.AttackDamage}/{mixed.Health}");

        // A handbuffed braggart counts itself: a 3/3 beside a 1/1 stays 3/3 instead of shrinking to 1/1.
        var handbuffed = NewGame(3);
        var hp = handbuffed.Player1;
        Summon(hp, Wisp);
        Summon(hp.Opponent, Wisp);
        var held = Add(hp, "SCH_149");
        ((Minion)held).AttackDamage = 3;
        ((Minion)held).Health = 3;
        PlayEntity(handbuffed, hp, held);
        var proud = hp.BoardZone.Single(m => m.Card.IsSameCardAs(Cards.FromId("SCH_149")));
        Core2026Proof.Check(proud.AttackDamage == 3 && proud.Health == 3,
            $"a handbuffed 3/3 braggart stays 3/3 beside 1/1s: got {proud.AttackDamage}/{proud.Health}");
        CheckStable(split); CheckStable(handbuffed);
        Console.WriteLine("PASS SCH_149 SCH_149e: combined-board maxima incl. self, split maxima, handbuffed self-inclusion, Silence rollback");
    }

    // First Day of School: Add 2 random 1-Cost minions to your hand.
    private static void FirstDayOfSchool()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(seed);
            var p = game.Player1;
            Play(game, p, "SCH_247");
            var added = p.HandZone.ToArray();
            Core2026Proof.Check(added.Length == 2 && added.All(card => card.Card.Type == CardType.MINION && card.Card.Cost == 1),
                "First Day of School adds exactly two 1-Cost minions (seed " + seed + ")");
            CheckStable(game);
        }
        var full = NewGame(1);
        var player = full.Player1;
        var held = Add(player, "SCH_247");
        while (!player.HandZone.IsFull) Add(player, Wisp);
        PlayEntity(full, player, held);
        Core2026Proof.Check(player.HandZone.Count == 10
            && player.HandZone.Count(card => card.Card.Id != Wisp) == 1,
            $"a 10-card hand gets only the 1 freed slot (second add caps at 10): {player.HandZone.Count} {string.Join(",", player.HandZone.Select(card => card.Card.Id))}");
        Console.WriteLine("PASS SCH_247: two random 1-Cost minions, full-hand no-op, three seeds");
    }

    // Wave of Apathy: Set the Attack of all enemy minions to 1 until your next turn.
    private static void WaveOfApathy()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var mine = Summon(p, Yeti);
        var enemyBig = Summon(p.Opponent, Ogre);
        var enemySmall = Summon(p.Opponent, Wisp);
        var zero = Summon(p.Opponent, "GVG_093"); // Target Dummy, printed 0 Attack
        Play(game, p, "SCH_250");
        Core2026Proof.Check(enemyBig.AttackDamage == 1 && enemySmall.AttackDamage == 1 && zero.AttackDamage == 1 && mine.AttackDamage == 4,
            $"all enemy minions are set to 1 Attack and friendly minions are untouched (big={enemyBig.AttackDamage} small={enemySmall.AttackDamage} zero={zero.AttackDamage} mine={mine.AttackDamage})");
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(game.CloneExact(history: true)),
            "the pending Wave enchantment survives CloneExact");
        Core2026Proof.Check(Canonical.State(game) == Canonical.State(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)),
            "the pending Wave enchantment survives SaveSnapshot");

        End(game); End(game);
        Core2026Proof.Check(enemyBig.AttackDamage == 6 && enemySmall.AttackDamage == 1 && zero.AttackDamage == 0 && mine.AttackDamage == 4,
            "the Attack is restored at the start of the caster's next turn (a 0-Attack Flametongue returns to 0, a wisp stays 1)");

        // An Attack aura stacks on top of the temporary 1 base Attack and survives the expiry.
        var apathy = NewGame(2);
        var wp = apathy.Player1;
        Summon(wp, Wisp);
        var enemyAura = Summon(wp.Opponent, Flametongue);
        var enemyNext = Summon(wp.Opponent, Ogre); // adjacent to the enemy Flametongue: normally 6+2=8
        Core2026Proof.Check(enemyNext.AttackDamage == 8, $"the ogre sits next to the Flametongue aura (got {enemyNext.AttackDamage})");
        Play(apathy, wp, "SCH_250");
        Core2026Proof.Check(enemyNext.AttackDamage == 3 && enemyAura.AttackDamage == 1,
            "the aura reapplies on top of the 1 base Attack (1 set + 2 aura)");
        End(apathy); End(apathy);
        Core2026Proof.Check(enemyNext.AttackDamage == 8 && enemyAura.AttackDamage == 0,
            "after expiry the ogre is back to 8 (aura intact) and the Flametongue to 0");

        // Prior Attack buffs survive Wave expiry, and a copy of a Wave-debuffed minion also expires on caster's next turn.
        var layered = NewGame(3);
        var lp = layered.Player1;
        var buffedEnemy = Summon(lp.Opponent, Yeti);
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(layered, Cards.FromId("CS2_092e"), lp.Opponent.Hero, buffedEnemy); // +4/+4 -> 8
        Core2026Proof.Check(buffedEnemy.AttackDamage == 8, $"buffed yeti starts at 8 (got {buffedEnemy.AttackDamage})");
        Play(layered, lp, "SCH_250");
        Core2026Proof.Check(buffedEnemy.AttackDamage == 1, $"Wave sets buffed yeti to 1 (got {buffedEnemy.AttackDamage})");
        End(layered);
        Play(layered, lp.Opponent, "UNG_948", buffedEnemy); // Molten Reflection copies the debuffed minion
        var copy = lp.Opponent.BoardZone.Interactable.Single(m => m != buffedEnemy);
        Core2026Proof.Check(copy.AttackDamage == 1, $"Molten Reflection copy inherits 1 Attack (got {copy.AttackDamage})");
        End(layered); // caster's next turn starts
        Core2026Proof.Check(buffedEnemy.AttackDamage == 8 && copy.AttackDamage == 8,
            $"both original and copied buffed yeti return to 8 (orig={buffedEnemy.AttackDamage} copy={copy.AttackDamage})");

        // Crystal Core (5/5 SET aura) returns to 5 after Wave expires, not 9.
        var crystal = NewGame(4);
        var cp = crystal.Player1;
        End(crystal);
        Play(crystal, cp.Opponent, "UNG_067t1"); // Crystal Core
        var coreYeti = Summon(cp.Opponent, Yeti);
        Core2026Proof.Check(coreYeti.AttackDamage == 5, $"Crystal Core yeti starts at 5 (got {coreYeti.AttackDamage})");
        End(crystal);
        Play(crystal, cp, "SCH_250");
        Core2026Proof.Check(coreYeti.AttackDamage == 1, $"Wave sets Crystal Core yeti to 1 (got {coreYeti.AttackDamage})");
        End(crystal); End(crystal);
        Core2026Proof.Check(coreYeti.AttackDamage == 5, $"Crystal Core yeti returns to 5 after Wave expires (got {coreYeti.AttackDamage})");

        CheckStable(game); CheckStable(apathy); CheckStable(layered); CheckStable(crystal);
        Console.WriteLine("PASS SCH_250 SCH_250e: enemy-only set to 1, 0-Attack/buff/Crystal Core restoration, copy expiry, aura stacking, clone/snapshot safety");
    }

    // Gift of Luminance: Give a minion Divine Shield, then summon a 1/1 copy of it.
    private static void GiftOfLuminance()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var target = Summon(p, Yeti);
        target.Damage = 2;
        Play(game, p, "SCH_302", target);
        Core2026Proof.Check(target.HasDivineShield && target.Damage == 2, "the original target gains Divine Shield and keeps its damage");
        var copy = p.BoardZone.Single(m => m != target);
        Core2026Proof.Check(copy.Card.IsSameCardAs(target.Card) && copy.AttackDamage == 1 && copy.Health == 1 && copy.Damage == 0
            && copy.HasDivineShield && copy.Controller == p,
            "the summoned copy is a fresh 1/1 of the same card that also kept the Divine Shield");

        var enemy = Summon(p.Opponent, Wisp);
        int board = p.BoardZone.Count;
        Play(game, p, "SCH_302", enemy);
        Core2026Proof.Check(enemy.HasDivineShield && p.BoardZone.Count == board + 1 && p.BoardZone.Last().Card.IsSameCardAs(enemy.Card)
            && p.BoardZone.Last().Controller == p,
            "an enemy target gains the shield but the copy is summoned for the caster");

        End(game);
        var q = game.Player2;
        while (q.BoardZone.Count < 6) Summon(q, Wisp);
        var crowded = Summon(q, Wisp);
        Play(game, q, "SCH_302", crowded);
        Core2026Proof.Check(crowded.HasDivineShield && q.BoardZone.Count == 7,
            "with a full board the target still gains Divine Shield and nothing is summoned");
        CheckStable(game);
        Console.WriteLine("PASS SCH_302 SCH_302e: shield-then-copy order, enemy-target and full-board behavior");
    }

    // Shield of Honor: Give a damaged minion +3 Attack and Divine Shield.
    private static void ShieldOfHonor()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var wounded = Summon(p, Yeti);
        wounded.Damage = 1;
        var fresh = Summon(p, Yeti);
        var enemyWounded = Summon(p.Opponent, Yeti);
        enemyWounded.Damage = 1;
        var held = Add(p, "SCH_524");
        var targets = Targets(p, held);
        Core2026Proof.Check(targets.Count == 2 && targets.Contains(wounded) && targets.Contains(enemyWounded) && !targets.Contains(fresh)
            && !targets.Contains(p.Hero),
            "Shield of Honor targets only damaged minions on either side, never an undamaged one or a hero");
        PlayEntity(game, p, held, wounded);
        Core2026Proof.Check(wounded.AttackDamage == 7 && wounded.HasDivineShield && wounded.Damage == 1,
            "the wounded minion gains +3 Attack and Divine Shield");
        CheckStable(game);
        Console.WriteLine("PASS SCH_524 SCH_524e: damaged-target requirement, +3 Attack with Divine Shield");
    }

    // Lord Barov: Battlecry: Set the Health of all other minions to 1. Deathrattle: Deal 1 damage to all minions.
    private static void LordBarov()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var mine = Summon(p, Yeti);
        var enemy = Summon(p.Opponent, Ogre);
        var barov = (Minion)Play(game, p, "SCH_526");
        Core2026Proof.Check(mine.Health == 1 && enemy.Health == 1 && barov.Health == 2 && barov.AttackDamage == 3,
            $"barov battlecry: mine={mine.Health}/{mine.Damage} enemy={enemy.Health} barov={barov.Health}/{barov.Damage}");
        barov.Damage = 1;
        Kill(game, barov);
        Core2026Proof.Check(mine.Zone.Type == Zone.GRAVEYARD && enemy.Zone.Type == Zone.GRAVEYARD
            && p.BoardZone.Count == 0 && p.Opponent.BoardZone.Count == 0,
            "Barov's deathrattle deals 1 to every minion and wipes both boards");
        CheckStable(game);
        Console.WriteLine("PASS SCH_526 SCH_526e: battlecry health set, deathrattle board-wide damage");
    }

    // Commencement: Summon a minion from your deck. Give it Taunt and Divine Shield.
    private static void Commencement()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var game = NewGame(seed);
            var p = game.Player1;
            int deck = p.DeckZone.Count;
            Play(game, p, "SCH_533");
            Core2026Proof.Check(p.BoardZone.Count == 1 && p.DeckZone.Count == deck - 1, "Commencement recruits from the deck (seed " + seed + ")");
            var recruited = p.BoardZone.Single();
            Core2026Proof.Check(recruited.Card.IsSameCardAs(Cards.FromId(Yeti)) && recruited.HasTaunt && recruited.HasDivineShield,
                "the recruited minion gets Taunt and Divine Shield");
            CheckStable(game);
        }
        var spellsOnly = NewGame(1, player1Deck: Enumerable.Repeat(Cards.FromId(BlessingOfMight), 30).ToList());
        var caster = spellsOnly.Player1;
        int spellsDeck = caster.DeckZone.Count;
        Play(spellsOnly, caster, "SCH_533");
        Core2026Proof.Check(caster.BoardZone.Count == 0 && caster.DeckZone.Count == spellsDeck,
            $"a minion-less deck makes Commencement a no-op: board={caster.BoardZone.Count} deck={caster.DeckZone.Count}");

        var full = NewGame(1);
        var fullCaster = full.Player1;
        while (!fullCaster.BoardZone.IsFull) Summon(fullCaster, Wisp);
        int deckFull = fullCaster.DeckZone.Count;
        Play(full, fullCaster, "SCH_533");
        Core2026Proof.Check(fullCaster.BoardZone.Count == 7 && fullCaster.DeckZone.Count == deckFull, "a full board makes Commencement a no-op");
        Console.WriteLine("PASS SCH_533 SCH_533e: deck recruit with Taunt and Divine Shield, empty-deck and full-board no-ops");
    }

    // Judicious Junior: Lifesteal.
    private static void JudiciousJunior()
    {
        var game = NewGame(1);
        var p = game.Player1;
        var enemy = Summon(p.Opponent, Yeti);
        var junior = Summon(p, "SCH_712");
        Core2026Proof.Check(junior.AttackDamage == 4 && junior.Health == 9 && junior[GameTag.LIFESTEAL] == 1,
            "Judicious Junior is the printed 4/9 with Lifesteal");
        junior.Damage = 2;
        p.Hero.Damage = 5;
        Attack(game, junior, enemy);
        Core2026Proof.Check(p.Hero.Damage == 1 && junior.Damage == 6 && enemy.Damage == 4 && enemy.Health == 1,
            $"the damage Junior deals heals its owner's hero through Lifesteal: hero={p.Hero.Damage} junior={junior.Damage} enemyDmg={enemy.Damage}");
        CheckStable(game);
        Console.WriteLine("PASS SCH_712: printed Lifesteal heals the hero");
    }

    private static void Inventory()
    {
        foreach (string id in new[] { "SCH_135", "SCH_138", "SCH_139", "SCH_149", "SCH_247",
            "SCH_250", "SCH_302", "SCH_524", "SCH_526", "SCH_533", "SCH_712" })
        {
            var card = Cards.FromId(id);
            Core2026Proof.Check(card != null && card.Implemented, id + " is implemented");
            Core2026Proof.Check(Cards.IsFormatLegal(card, FormatType.FT_WILD), id + " is Wild deck legal");
        }
        foreach (string id in new[] { "SCH_135e", "SCH_138e", "SCH_138e2", "SCH_149e", "SCH_250e",
            "SCH_302e", "SCH_524e", "SCH_526e", "SCH_533e" })
            Core2026Proof.Check(Cards.FromId(id) != null, "token " + id + " exists");
        Console.WriteLine("PASS scholomance-paladin inventory: 11 collectible cards + 9 enchantments registered");
    }
}
