using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the seven Ashes of Outland (BT) standalone Class Legendaries of
/// batch 1, plus the edge proofs for the mechanics that only show up across a turn or a board state:
/// Evocation filling the hand with Temporary Mage spells and losing them at the controller's turn end,
/// Ysiel Windsinger binding a one-turn hand enchantment that sets every spell — including one drawn later
/// the same turn — to Cost (1) and restores normal costs after the turn, Beastmaster Leoroxx summoning the
/// three hand Beasts through the summon block so their Battlecries stay silent, Lady Liadrin returning one
/// copy of each spell cast on a friendly character this game (including a discounted Libram of Wisdom) while
/// ignoring casts aimed at enemies and the opponent's own casts, Shadowjeweler Hanar following a played
/// Secret with a three-option Discover of a different class that excludes the SecretZone, The Lurker Below's
/// 3-damage pulse chaining past deaths and stopping on the first survivor (or a Divine Shield, or the end of
/// the row), and Bulwark of Azzinoth spending one Durability per hit — however large, and on fatigue — until
/// it breaks. Registered through <c>BlackTempleCards</c>; the orchestrator wires
/// <c>BtLegendariesProofA.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtLegendariesProofA
{
    // The private controller tag BtPaladinCards writes for the Libram cost reduction (Aldor Attendant +1).
    private const GameTag LibramDiscount = (GameTag)34801;

    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Interactable.Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        LegendaryCases();
        EvocationFillsAndDiscards();
        YsielSetsSpellsToOneAndRestores();
        LeoroxxSummonsBeastsSilently();
        LiadrinCopiesFriendlyCasts();
        LiadrinIgnoresEnemyCasts();
        HanarDiscoversDifferentClassSecrets();
        HanarExcludesSecretZoneSecrets();
        LurkerChainContinuesPastADeath();
        LurkerChainEndsAndDivineShield();
        LurkerTwoNeighbourInvariant();
        BulwarkSpendsDurabilityInstead();
        Console.WriteLine("PASS Black Temple Legendaries A Wild Wave 7");
    }

    private static void LegendaryCases()
    {
        // Evocation — Fill your hand with random Mage spells; they are Temporary. The fill-and-discard
        // behaviour is proven in detail in the edge section.
        Case("BT_006", CardClass.MAGE, (game, p, staged) => {
            Play(game, staged);
            Check(p.HandZone.Count == 10 && p.HandZone.All(s => TemporaryRules.IsTemporary(s)),
                "Evocation fills the hand with ten Temporary spells");
        });

        // Ysiel Windsinger — lands; the one-turn hand discount is proven in detail in the edge section.
        Case("BT_131", CardClass.DRUID, (game, p, staged) => {
            AddToHand(p, "CS2_029");
            Play(game, staged);
            Check(CountOnBoard(p, "BT_131") == 1, "Ysiel Windsinger lands");
            Check(p.HandZone.Single(c => c.Card.Id == "CS2_029").Cost == 1, "her spells cost (1) this turn");
        });

        // Beastmaster Leoroxx — lands; the hand-Beast summon is proven in detail in the edge section.
        Case("BT_214", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_214") == 1, "Beastmaster Leoroxx lands");
        });

        // Lady Liadrin — lands; the friendly-cast copies are proven in detail in the edge section.
        Case("BT_334", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_334") == 1, "Lady Liadrin lands");
            Check(!p.HandZone.Any(c => c.Card.Type == CardType.SPELL), "an empty history returns no copies");
        });

        // Shadowjeweler Hanar — lands; the Secret-triggered Discover is proven in the edge section.
        Case("BT_188", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_188") == 1, "Shadowjeweler Hanar lands");
            Check(p.Choice == null, "playing no Secret leaves the Discover silent");
        });

        // The Lurker Below — lands with no enemy minion to pulse; the chain is proven in the edge section.
        Case("BT_230", CardClass.SHAMAN, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_230") == 1, "The Lurker Below lands");
        });

        // Bulwark of Azzinoth — equips; the Durability replacement is proven in the edge section.
        Case("BT_781", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.Hero.Weapon != null && p.Hero.Weapon.Durability == 4,
                "Bulwark of Azzinoth equips at four Durability");
        });
    }

    // Evocation fills every empty hand slot with a Temporary Mage spell from the match Wild pool and the
    // whole hand is discarded at the controller's turn end, so nothing lingers and nothing is burnt early.
    private static void EvocationFillsAndDiscards()
    {
        var game = NewGame(CardClass.MAGE, 151);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_006");
        Check(p.HandZone.Count == 10, "Evocation fills the hand to ten");
        Check(p.HandZone.OfType<Spell>().Count() == 10, "every generated card is a spell");
        Check(p.HandZone.All(s => TemporaryRules.IsTemporary(s)), "every generated spell is Temporary");
        Check(p.HandZone.All(s => SabberStoneCore.Actions.CardClassRules.IsClassCard(s.Card, CardClass.MAGE)), "every generated spell is a Mage spell");
        Check(p.GraveyardZone.Count(c => c.Card.Id == "BT_006") == 1, "Evocation itself is spent");
        Core2026Proof.End(game);
        Check(p.HandZone.Count == 0, "the Temporary spells are discarded at the controller's turn end");
    }

    // Ysiel Windsinger's Battlecry binds a controller-bound one-turn hand enchantment: the spells already in
    // hand cost (1), a spell that arrives later the same turn is covered too, minions keep their printed
    // cost, and everything restores after the turn ends.
    private static void YsielSetsSpellsToOneAndRestores()
    {
        var game = NewGame(CardClass.DRUID, 157);
        var p = game.Player1;
        AddToHand(p, "CS2_029");   // Fireball — a spell whose printed Cost is not (1)
        AddToHand(p, "CS2_182");   // Chillwind Yeti — a minion the aura must not touch
        var ysiel = AddToHand(p, "BT_131");
        Core2026Proof.PlayEntity(game, p, ysiel);
        Check(CountOnBoard(p, "BT_131") == 1, "Ysiel Windsinger lands");
        Check(p.HandZone.Single(c => c.Card.Id == "CS2_029").Cost == 1, "the spell already in hand costs (1)");
        Check(p.HandZone.Single(c => c.Card.Id == "CS2_182").Cost == Cards.FromId("CS2_182").Cost,
            "the minion keeps its printed Cost");
        AddToHand(p, "EX1_169");   // Innervate — printed Cost (0), arrives later this turn
        game.AuraUpdate();
        Check(p.HandZone.Single(c => c.Card.Id == "EX1_169").Cost == 1,
            "a spell that arrives later this turn also costs (1)");
        Core2026Proof.End(game);
        Check(p.HandZone.Single(c => c.Card.Id == "CS2_029").Cost == Cards.FromId("CS2_029").Cost,
            "the spell costs restore after the turn ends");
        Check(p.HandZone.Single(c => c.Card.Id == "EX1_169").Cost == Cards.FromId("EX1_169").Cost,
            "Innervate restores to its printed (0)");
    }

    // Beastmaster Leoroxx summons the three hand Beasts through the summon block, so Loose Specimen's
    // damaging Battlecry never fires: not one friendly minion takes damage.
    private static void LeoroxxSummonsBeastsSilently()
    {
        var game = NewGame(CardClass.HUNTER, 163);
        var p = game.Player1;
        Core2026Proof.Summon(p, "CS2_182");   // friendly non-Beast bystander
        AddToHand(p, "BOT_544");   // Loose Specimen — Beast, Battlecry: split 6 damage among other friendly minions
        AddToHand(p, "CS2_120");   // River Crocolisk — Beast
        AddToHand(p, "DS1_175");   // Timber Wolf — Beast
        Core2026Proof.PlayEntity(game, p, AddToHand(p, "BT_214"));
        Check(CountOnBoard(p, "BOT_544") == 1, "Leoroxx summons Loose Specimen");
        Check(CountOnBoard(p, "CS2_120") == 1, "Leoroxx summons River Crocolisk");
        Check(CountOnBoard(p, "DS1_175") == 1, "Leoroxx summons Timber Wolf");
        Check(p.BoardZone.Interactable.Count(m => m.IsRace(Race.BEAST)) == 3,
            "exactly the three hand Beasts landed");
        Check(p.BoardZone.Interactable.All(m => m.Damage == 0), "the summoned Battlecries stay silent");
        Check(!p.HandZone.OfType<Minion>().Any(m => m.IsRace(Race.BEAST)), "the Beasts left the hand");
    }

    // Lady Liadrin returns one copy of each spell cast on a friendly character this game. With the Libram
    // discount active (Aldor Attendant), the returned Libram of Wisdom copy is already discounted.
    private static void LiadrinCopiesFriendlyCasts()
    {
        var game = NewGame(CardClass.PALADIN, 167);
        var p = game.Player1;
        var vessel = Core2026Proof.Summon(p, "CS2_182");
        int atk = vessel.AttackDamage, hp = vessel.Health;
        Core2026Proof.Play(game, p, "BT_020");           // Aldor Attendant: Librams cost (1) less
        Check(p[LibramDiscount] == 1, "the Libram discount is active");
        Core2026Proof.Play(game, p, "BT_025", vessel);   // Libram of Wisdom on the friendly vessel
        Check(vessel.AttackDamage == atk + 1 && vessel.Health == hp + 1,
            "Libram of Wisdom resolved on the friendly minion");
        Core2026Proof.Play(game, p, "BT_334");           // Lady Liadrin
        var copies = p.HandZone.Where(c => c.Card.Id == "BT_025").ToArray();
        Check(copies.Length == 1, "Liadrin returns one copy of the friendly-cast Libram");
        Check(copies[0].Cost == Math.Max(0, Cards.FromId("BT_025").Cost - 1),
            "the copy keeps the active Libram discount");
        Check(!p.HandZone.Any(c => c.Card.Id == "CS2_182"), "no minion is copied");
    }

    // A spell cast on an enemy character is not returned, and the opponent's own cast on my minion is not
    // returned either (it lives in the opponent's history, behind a different source controller).
    private static void LiadrinIgnoresEnemyCasts()
    {
        var mine = NewGame(CardClass.PALADIN, 173);
        var p = mine.Player1;
        Core2026Proof.Play(mine, p, "CS2_029", mine.Player2.Hero);   // Fireball at the enemy hero
        Core2026Proof.Play(mine, p, "BT_334");
        Check(!p.HandZone.Any(c => c.Card.Type == CardType.SPELL),
            "a spell cast on an enemy character is not copied");

        var theirs = NewGame(CardClass.PALADIN, 179);
        var owner = theirs.Player1;
        var vessel = Core2026Proof.Summon(owner, "CS2_182");
        Core2026Proof.End(theirs);                                    // pass the turn to the opponent
        var foeFireball = AddToHand(theirs.Player2, "CS2_029");
        Check(theirs.Process(PlayCardTask.SpellTarget(theirs.Player2, foeFireball, vessel)),
            "the opponent casts Fireball on my minion");
        Core2026Proof.End(theirs);                                    // back to my turn
        Core2026Proof.Play(theirs, owner, "BT_334");
        Check(!owner.HandZone.Any(c => c.Card.Id == "CS2_029"), "the opponent's cast is not copied");
    }

    // After a Secret is played, Shadowjeweler Hanar Discover a Secret of a different class: three distinct
    // options, none of them a Rogue Secret, and the pick lands in hand.
    private static void HanarDiscoversDifferentClassSecrets()
    {
        var game = NewGame(CardClass.ROGUE, 181);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_188");   // Shadowjeweler Hanar
        Core2026Proof.Play(game, p, "BT_042");   // Bamboozle (Rogue Secret) triggers the Discover
        Check(p.Choice != null, "playing a Secret triggers Hanar's Discover");
        var offered = p.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Check(offered.Length == 3, "Hanar offers three choices");
        Check(offered.All(o => o.Card.IsSecret), "every choice is a Secret");
        Check(offered.Select(o => o.Card.Id).Distinct().Count() == 3, "the three choices are distinct");
        Check(offered.All(o => o.Card.Class != CardClass.ROGUE), "no choice is a Rogue Secret");
        Check(p.SecretZone.HasSameCard(Cards.FromId("BT_042")), "the played Secret is in the SecretZone");
        Check(game.Process(ChooseTask.Pick(p, p.Choice.Choices[0])), "the Discover pick resolves");
        var chosen = p.HandZone.OfType<Spell>().Single(s => s.IsSecret);
        Check(chosen.Card.Class != CardClass.ROGUE, "the chosen Secret lands in hand as a different class");
    }

    // Hanar's Discover excludes the Secrets already sitting in the SecretZone: a Bear Trap installed earlier
    // is never offered, even though the triggering Bamboozle is a different class.
    private static void HanarExcludesSecretZoneSecrets()
    {
        var game = NewGame(CardClass.ROGUE, 191);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_188");   // Shadowjeweler Hanar
        Entity.FromCard(p, Cards.FromId("AT_060"), zone: p.SecretZone);   // Bear Trap (Hunter Secret) installed
        Core2026Proof.Play(game, p, "BT_042");   // Bamboozle (Rogue) triggers the Discover
        var offered = p.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Check(!offered.Any(o => o.Card.Id == "AT_060"),
            "Hanar excludes the Secret already in the SecretZone");
        Check(offered.All(o => o.Card.Class != CardClass.ROGUE), "and still offers only different-class Secrets");
    }

    // The Lurker Below's pulse kills the target, keeps rolling in the chosen direction past the next death,
    // and stops on the first neighbour that survives.
    private static void LurkerChainContinuesPastADeath()
    {
        var game = NewGame(CardClass.SHAMAN, 193);
        var p = game.Player1;
        var foe = game.Player2;
        var survivor = Core2026Proof.Summon(foe, "CS2_182"); survivor.Health = 7;
        var doomed = Core2026Proof.Summon(foe, "CS2_182"); doomed.Health = 1;
        var target = Core2026Proof.Summon(foe, "CS2_182"); target.Health = 1;
        Core2026Proof.PlayEntity(game, p, AddToHand(p, "BT_230"), target);
        Check(target.IsDead, "the targeted minion dies to the first pulse");
        Check(doomed.IsDead, "the chain continues past the next death");
        Check(!survivor.IsDead && survivor.Health == 4, "the chain stops at the first survivor");
        Check(foe.BoardZone.Interactable.Length == 1, "only the survivor remains");
    }

    // A Divine Shield absorbs the first pulse and ends the chain before it can reach a neighbour; when the
    // target is the last minion, the chain simply runs out after the deaths; a target that survives the
    // pulse ends the Battlecry immediately.
    private static void LurkerChainEndsAndDivineShield()
    {
        var shield = NewGame(CardClass.SHAMAN, 197);
        var sp = shield.Player1;
        var sfoe = shield.Player2;
        var neighbour = Core2026Proof.Summon(sfoe, "CS2_182"); neighbour.Health = 5;
        var shielded = Core2026Proof.Summon(sfoe, "CS2_182"); shielded.Health = 1; shielded.HasDivineShield = true;
        Core2026Proof.PlayEntity(shield, sp, AddToHand(sp, "BT_230"), shielded);
        Check(!shielded.IsDead && shielded.Health == 1, "Divine Shield absorbs the pulse and the minion lives");
        Check(!shielded.HasDivineShield, "the shield is consumed");
        Check(!neighbour.IsDead && neighbour.Health == 5, "the chain never reaches the neighbour");

        var runOut = NewGame(CardClass.SHAMAN, 199);
        var rp = runOut.Player1;
        var rfoe = runOut.Player2;
        var left = Core2026Proof.Summon(rfoe, "CS2_182"); left.Health = 1;
        var tgt = Core2026Proof.Summon(rfoe, "CS2_182"); tgt.Health = 1;
        Core2026Proof.PlayEntity(runOut, rp, AddToHand(rp, "BT_230"), tgt);
        Check(tgt.IsDead && left.IsDead, "the chain runs out after the last death");
        Check(rfoe.BoardZone.Interactable.Length == 0, "the enemy board is cleared");

        var survive = NewGame(CardClass.SHAMAN, 211);
        var vp = survive.Player1;
        var tough = Core2026Proof.Summon(survive.Player2, "CS2_182"); tough.Health = 5;
        Core2026Proof.PlayEntity(survive, vp, AddToHand(vp, "BT_230"), tough);
        Check(!tough.IsDead && tough.Health == 2, "a surviving target takes the pulse and ends the Battlecry");
    }

    // With two living neighbours the chain picks one side at random; whichever side it picks, exactly one
    // neighbour takes the single chained pulse and both survive it.
    private static void LurkerTwoNeighbourInvariant()
    {
        var game = NewGame(CardClass.SHAMAN, 223);
        var p = game.Player1;
        var foe = game.Player2;
        var leftN = Core2026Proof.Summon(foe, "CS2_182"); leftN.Health = 5;
        var tgt = Core2026Proof.Summon(foe, "CS2_182"); tgt.Health = 1;
        var rightN = Core2026Proof.Summon(foe, "CS2_182"); rightN.Health = 5;
        Core2026Proof.PlayEntity(game, p, AddToHand(p, "BT_230"), tgt);
        Check(tgt.IsDead, "the targeted minion dies");
        Check(!leftN.IsDead && !rightN.IsDead, "both neighbours survive the single pulse");
        bool leftHit = leftN.Damage > 0, rightHit = rightN.Damage > 0;
        Check(leftHit ^ rightHit, "exactly one neighbour took the chained pulse");
        Check(foe.BoardZone.Interactable.Length == 2, "the two neighbours remain");
    }

    // Bulwark of Azzinoth replaces hero damage with one Durability per hit — however large the hit, and on
    // fatigue-style self-damage — until the weapon breaks, after which the hero takes damage again.
    private static void BulwarkSpendsDurabilityInstead()
    {
        var game = NewGame(CardClass.WARRIOR, 227);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_781");
        var weapon = p.Hero.Weapon;
        Check(weapon != null && weapon.Durability == 4, "Bulwark of Azzinoth equips at four Durability");
        int hp = p.Hero.Health;
        p.Hero.TakeDamage(game.Player2.Hero, 5);   // one heavy hit ...
        p.Hero.TakeDamage(game.Player2.Hero, 2);   // ... and one light hit
        Check(p.Hero.Health == hp && p.Hero.Damage == 0, "the hero takes no damage while Bulwark holds");
        Check(weapon.Damage == 2, "one Durability per hit, whatever the amount");
        Generic.DamageCharFunc(p.Hero, p.Hero, 1, false);   // fatigue-style self-damage
        Check(weapon.Damage == 3 && p.Hero.Health == hp, "fatigue also spends one Durability");
        p.Hero.TakeDamage(game.Player2.Hero, 4);
        Check(weapon.Damage == 4, "the fourth hit spends the weapon");
        game.DeathProcessingAndAuraUpdate();
        Check(p.Hero.Weapon == null, "the weapon breaks at zero Durability");
        p.Hero.TakeDamage(game.Player2.Hero, 3);
        Check(p.Hero.Health == hp - 3, "after the break the hero takes damage");
    }
}