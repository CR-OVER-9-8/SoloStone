using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the nine Ashes of Outland (BT) Primes — the legendaries and
/// the Prime tokens their Deathrattles generate — plus the edge proofs for the mechanics that only
/// show up across cards or board states: every base Deathrattle shuffling its exact Prime token into
/// the deck, Msshi'fn Prime's Choose One (both options and the Fandral combined Gargantuan), Zixor
/// Prime preserving hand buffs on all three copies, Solarian Prime casting five Mage spells cleanly,
/// Murgurgle Prime shielding its four Murlocs, Reliquary Prime being Elusive only on the opponent's
/// turn, Akama Prime keeping its permanent Stealth after attacking, Vashj Prime drawing and discounting
/// three spells, Kanrethad discounting hand Demons while his Prime resummons three dead friendly
/// Demons, and Kargath Prime armoring on minion kills (including the mutual kill) but never on a face
/// attack or when defending. Registered through <c>BlackTempleCards</c>; the orchestrator wires
/// <c>BtPrimesProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtPrimesProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Interactable.Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        PrimeCases();
        AllNineDeathrattlesShuffleTheirPrime();
        MsshiFnPrimeChooseOneAndFandral();
        ZixorPrimePreservesHandBuffs();
        SolarianPrimeCastsFiveMageSpells();
        MurgurglePrimeSummonsShieldedMurlocs();
        ReliquaryPrimeIsElusiveOnTheOpponentTurn();
        AkamaPrimeKeepsStealthAfterAttacking();
        VashjPrimeDrawsAndDiscountsThreeSpells();
        KanrethadDiscountsHandDemons();
        KanrethadPrimeResummonsDeadDemons();
        KargathPrimeArmorsOnMinionKills();
        Console.WriteLine("PASS Black Temple Primes Wild Wave 7");
    }

    private static void PrimeCases()
    {
        // Archspore Msshi'fn — Taunt from the card data; the Deathrattle shuffles Msshi'fn Prime.
        Case("BT_136", CardClass.DRUID, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_136")[GameTag.TAUNT] == 1,
                "Archspore Msshi'fn lands with Taunt");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_136"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_136t") == 1,
                "the Deathrattle shuffles Msshi'fn Prime into the deck");
        });

        // Zixor, Apex Predator — Rush from the card data; the Deathrattle shuffles Zixor Prime.
        Case("BT_210", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_210").IsRush,
                "Zixor lands with Rush");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_210"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_210t") == 1,
                "the Deathrattle shuffles Zixor Prime into the deck");
        });

        // Astromancer Solarian — Spell Damage +1 from the card data; the Deathrattle shuffles Solarian Prime.
        Case("BT_028", CardClass.MAGE, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_028")[GameTag.SPELLPOWER] == 1,
                "Astromancer Solarian lands with Spell Damage +1");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_028"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_028t") == 1,
                "the Deathrattle shuffles Solarian Prime into the deck");
        });

        // Murgur Murgurgle — Divine Shield from the card data; the Deathrattle shuffles Murgurgle Prime.
        Case("BT_019", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_019")[GameTag.DIVINE_SHIELD] == 1,
                "Murgur Murgurgle lands with Divine Shield");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_019"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_019t") == 1,
                "the Deathrattle shuffles Murgurgle Prime into the deck");
        });

        // Reliquary of Souls — Lifesteal from the card data; the Deathrattle shuffles Reliquary Prime.
        Case("BT_197", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_197")[GameTag.LIFESTEAL] == 1,
                "Reliquary of Souls lands with Lifesteal");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_197"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_197t") == 1,
                "the Deathrattle shuffles Reliquary Prime into the deck");
        });

        // Akama — Stealth from the card data; the Deathrattle shuffles Akama Prime.
        Case("BT_713", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_713").HasStealth,
                "Akama lands Stealthed");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_713"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_713t") == 1,
                "the Deathrattle shuffles Akama Prime into the deck");
        });

        // Lady Vashj — Spell Damage +1 from the card data; the Deathrattle shuffles Vashj Prime.
        Case("BT_109", CardClass.SHAMAN, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_109")[GameTag.SPELLPOWER] == 1,
                "Lady Vashj lands with Spell Damage +1");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_109"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_109t") == 1,
                "the Deathrattle shuffles Vashj Prime into the deck");
        });

        // Kanrethad Ebonlocke — the hand discount is proven in the edge section; here the Deathrattle
        // shuffles Kanrethad Prime.
        Case("BT_309", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_309") == 1, "Kanrethad Ebonlocke lands");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_309"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_309t") == 1,
                "the Deathrattle shuffles Kanrethad Prime into the deck");
        });

        // Kargath Bladefist — Rush from the card data; the Deathrattle shuffles Kargath Prime. The
        // Armor trigger is proven in the edge section.
        Case("BT_123", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_123").IsRush,
                "Kargath Bladefist lands with Rush");
            Core2026Proof.Kill(game, p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_123"));
            Check(p.DeckZone.Count(c => c.Card.Id == "BT_123t") == 1,
                "the Deathrattle shuffles Kargath Prime into the deck");
        });

        // Msshi'fn Prime — option A summons the Fungal Guardian; both options and the Fandral
        // combined result are proven in the edge section.
        Case("BT_136t", CardClass.DRUID, (game, p, staged) => {
            Play(game, staged, chooseOneIndex: 1);
            Check(CountOnBoard(p, "BT_136tt") == 1, "Msshi'fn Prime option A summons the Fungal Guardian");
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_136tt")[GameTag.TAUNT] == 1,
                "the Fungal Guardian has Taunt");
        });

        // Zixor Prime — the Battlecry summons three copies of itself.
        Case("BT_210t", CardClass.HUNTER, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_210t") == 4, "Zixor Prime summons three copies of itself");
        });

        // Solarian Prime — the Battlecry casts five Mage spells; the clean cast is proven in detail in
        // the edge section.
        Case("BT_028t", CardClass.MAGE, (game, p, staged) => {
            game.Player1.Hero.BaseHealth = 100;
            game.Player2.Hero.BaseHealth = 100;
            Play(game, staged);
            Check(staged.Zone != p.HandZone, "Solarian Prime leaves hand and resolves its Battlecry");
            Check(RetiredGeneratedSpells(p, staged) == 5, "the Battlecry casts five random Mage spells");
        });

        // Murgurgle Prime — the Battlecry summons four Divine Shield Murlocs.
        Case("BT_019t", CardClass.PALADIN, (game, p, staged) => {
            Play(game, staged);
            var murlocs = p.BoardZone.Interactable.Where(m => m.Card.Id != "BT_019t").ToArray();
            Check(murlocs.Length == 4, "Murgurgle Prime summons four Murlocs");
            Check(murlocs.All(m => m[GameTag.DIVINE_SHIELD] == 1), "every summoned Murloc has Divine Shield");
        });

        // Reliquary Prime — Taunt and Lifesteal from the card data; the turn-gated Elusive is proven
        // in the edge section.
        Case("BT_197t", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            var prime = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_197t");
            Check(prime[GameTag.TAUNT] == 1 && prime[GameTag.LIFESTEAL] == 1,
                "Reliquary Prime lands with Taunt and Lifesteal");
        });

        // Akama Prime — Stealth from the card data; the permanent Stealth after attacking is proven
        // in the edge section.
        Case("BT_713t", CardClass.ROGUE, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_713t").HasStealth,
                "Akama Prime lands Stealthed");
        });

        // Vashj Prime — the default deck holds no spells, so the Battlecry draws nothing and stays
        // silent; the draw and discount are proven in the edge section.
        Case("BT_109t", CardClass.SHAMAN, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_109t") == 1, "Vashj Prime lands");
            Check(!p.HandZone.OfType<Spell>().Any(), "the empty deck leaves the Battlecry silent");
        });

        // Kanrethad Prime — no Demon has died, so the Battlecry stays silent; the resummon is proven
        // in the edge section.
        Case("BT_309t", CardClass.WARLOCK, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_309t") == 1, "Kanrethad Prime lands");
            Check(CountOnBoard(p, "BT_160t") == 0, "an empty graveyard leaves the Battlecry silent");
        });

        // Kargath Prime — Rush from the card data; the Armor trigger is proven in the edge section.
        Case("BT_123t", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_123t").IsRush,
                "Kargath Prime lands with Rush");
        });
    }

    // Every base Prime shuffles its exact Prime token into the deck on death.
    private static void AllNineDeathrattlesShuffleTheirPrime()
    {
        foreach (var (hero, baseId, primeId) in new[] {
            (CardClass.DRUID, "BT_136", "BT_136t"),
            (CardClass.HUNTER, "BT_210", "BT_210t"),
            (CardClass.MAGE, "BT_028", "BT_028t"),
            (CardClass.PALADIN, "BT_019", "BT_019t"),
            (CardClass.PRIEST, "BT_197", "BT_197t"),
            (CardClass.ROGUE, "BT_713", "BT_713t"),
            (CardClass.SHAMAN, "BT_109", "BT_109t"),
            (CardClass.WARLOCK, "BT_309", "BT_309t"),
            (CardClass.WARRIOR, "BT_123", "BT_123t"),
        })
        {
            var game = NewGame(hero, 17);
            var p = game.Player1;
            Core2026Proof.Kill(game, Core2026Proof.Summon(p, baseId));
            Check(p.DeckZone.Count(c => c.Card.Id == primeId) == 1,
                $"{baseId}'s Deathrattle shuffles exactly one {primeId} into the deck");
        }
    }

    // Msshi'fn Prime: option A summons the Guardian, option B the Bruiser, and Fandral's Choose Both
    // resolves the pair into the single Fungal Gargantuan.
    private static void MsshiFnPrimeChooseOneAndFandral()
    {
        var gameA = NewGame(CardClass.DRUID, 31);
        Play(gameA, AddToHand(gameA.Player1, "BT_136t"), chooseOneIndex: 1);
        Check(CountOnBoard(gameA.Player1, "BT_136tt") == 1, "option A summons the Fungal Guardian");
        Check(gameA.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "BT_136tt")[GameTag.TAUNT] == 1,
            "the Fungal Guardian has Taunt");
        Check(CountOnBoard(gameA.Player1, "BT_136tt2") == 0 && CountOnBoard(gameA.Player1, "BT_136tt3") == 0,
            "option A leaves the Bruiser and the Gargantuan away");

        var gameB = NewGame(CardClass.DRUID, 37);
        Play(gameB, AddToHand(gameB.Player1, "BT_136t"), chooseOneIndex: 2);
        Check(CountOnBoard(gameB.Player1, "BT_136tt2") == 1, "option B summons the Fungal Bruiser");
        Check(gameB.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "BT_136tt2").IsRush,
            "the Fungal Bruiser has Rush");
        Check(CountOnBoard(gameB.Player1, "BT_136tt") == 0 && CountOnBoard(gameB.Player1, "BT_136tt3") == 0,
            "option B leaves the Guardian and the Gargantuan away");

        var gameC = NewGame(CardClass.DRUID, 41);
        var p = gameC.Player1;
        Core2026Proof.Summon(p, "CORE_OG_044");
        Check(p.ChooseBoth, "Fandral gives the Prime Choose Both");
        Play(gameC, AddToHand(p, "BT_136t"));
        Check(CountOnBoard(p, "BT_136tt3") == 1, "Choose Both summons the Fungal Gargantuan");
        Check(CountOnBoard(p, "BT_136tt") == 0 && CountOnBoard(p, "BT_136tt2") == 0,
            "the separate Guardian and Bruiser stay away");
        var gargantuan = p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_136tt3");
        Check(gargantuan[GameTag.TAUNT] == 1 && gargantuan.IsRush, "the Gargantuan has Taunt and Rush");
    }

    // Zixor Prime's copies keep the hand buff: the +1/+1 rides the summon-copy into all three copies.
    private static void ZixorPrimePreservesHandBuffs()
    {
        var game = NewGame(CardClass.HUNTER, 43);
        var p = game.Player1;
        var zixor = AddToHand(p, "BT_210t");
        Generic.AddEnchantmentBlock(game, Cards.FromId("BT_010e"), zixor, zixor);
        Play(game, zixor);
        Check(CountOnBoard(p, "BT_210t") == 4, "Zixor Prime summons three copies of itself");
        var copies = p.BoardZone.Interactable.Where(m => m.Card.Id == "BT_210t").ToArray();
        Check(copies.All(m => m.AttackDamage == Cards.FromId("BT_210t").ATK + 1),
            "every copy keeps the hand-buffed Attack");
        Check(copies.All(m => m.Health == Cards.FromId("BT_210t").Health + 1),
            "every copy keeps the hand-buffed health at full");
    }

    // Solarian Prime's Battlecry casts five random Mage spells from the match Wild pool and the game
    // keeps running cleanly afterwards.
    private static void SolarianPrimeCastsFiveMageSpells()
    {
        var game = NewGame(CardClass.MAGE, 47);
        var enemy = Summon(game.Player2, "CS2_182");
        enemy.Health = 100;
        var p = game.Player1;
        game.Player1.Hero.BaseHealth = 100;
        game.Player2.Hero.BaseHealth = 100;
        var solarian = AddToHand(p, "BT_028t");
        Play(game, solarian);
        var spells = game.IdEntityDic.Values.OfType<Spell>()
            .Where(s => s[GameTag.DISPLAYED_CREATOR] == solarian.Id).ToArray();
        var mage = Cards.RandomPool(game, PoolDestination.Hand, solarian, p).ClassOnly(CardClass.MAGE);
        Check(spells.Length == 5 && spells.All(s => mage.Contains(s.Card)), "all five rolls belong to the Mage pool");
        Check(solarian.Zone != p.HandZone, "Solarian Prime leaves hand and resolves its Battlecry");
        Check(RetiredGeneratedSpells(p, solarian) == 5, "the Battlecry casts five random Mage spells");
        Check(game.State == State.RUNNING, "the game keeps running after the five casts");
        // Verify enemy-target preference independent of Wild pool size by finding a targeted roll.
        int targetedEnemyChecks = 0;
        for (int seed = 1; seed <= 200 && targetedEnemyChecks < 2; seed++)
        {
            var g = NewGame(CardClass.MAGE, seed);
            var opp = Summon(g.Player2, "CS2_182");
            opp.Health = 100;
            g.Player1.Hero.BaseHealth = 100;
            g.Player2.Hero.BaseHealth = 100;
            var prime = AddToHand(g.Player1, "BT_028t");
            Play(g, prime);
            foreach (var cast in g.IdEntityDic.Values.OfType<Spell>()
                .Where(s => s[GameTag.DISPLAYED_CREATOR] == prime.Id && s.CardTarget != 0))
            {
                if (cast.Card.PlayRequirements.ContainsKey(PlayReq.REQ_FRIENDLY_TARGET)) continue;
                Check(cast.CardTarget == opp.Id || cast.CardTarget == g.Player2.Hero.Id,
                    cast.Card.Id + " prefers an opposing target when enemies are legal");
                targetedEnemyChecks++;
            }
        }
        Check(targetedEnemyChecks >= 2, "Solarian Prime enemy-target preference verified on targeted Mage spells");
    }

    private static int RetiredGeneratedSpells(Controller p, IPlayable generator) =>
        p.GraveyardZone.Count(c => c.Card.Type == CardType.SPELL && c[GameTag.DISPLAYED_CREATOR] == generator.Id)
        + p.SecretZone.Count(c => c.Card.Type == CardType.SPELL && c[GameTag.DISPLAYED_CREATOR] == generator.Id);

    // Murgurgle Prime's Battlecry summons four random Murlocs and shields every one of them.
    private static void MurgurglePrimeSummonsShieldedMurlocs()
    {
        var game = NewGame(CardClass.PALADIN, 53);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_019t"));
        var murlocs = p.BoardZone.Slots.OfType<Minion>().Where(m => m.Card.Id != "BT_019t").ToArray();
        Check(murlocs.Length >= 4, "Murgurgle Prime summons four Murlocs");
        Check(murlocs.Count(m => m.IsRace(Race.MURLOC)) >= 4, "at least four summons are Murlocs");
        Check(murlocs.Count(m => !m.Untouchable && m.IsRace(Race.MURLOC) && m[GameTag.DIVINE_SHIELD] == 1) >= 4,
            "all four summoned Murlocs have Divine Shield");
        Check(p.BoardZone.Interactable.Single(m => m.Card.Id == "BT_019t")[GameTag.DIVINE_SHIELD] == 1,
            "Murgurgle Prime keeps its own Divine Shield");
    }

    // Reliquary Prime is targetable on your own turn and Elusive on the opponent's turn.
    private static void ReliquaryPrimeIsElusiveOnTheOpponentTurn()
    {
        var game = NewGame(CardClass.PRIEST, 59);
        var p = game.Player1;
        var prime = Core2026Proof.Summon(p, "BT_197t");
        Check(prime[GameTag.TAUNT] == 1 && prime[GameTag.LIFESTEAL] == 1,
            "Reliquary Prime lands with Taunt and Lifesteal");
        Check(prime[GameTag.CANT_BE_TARGETED_BY_SPELLS] == 0, "on your own turn the Prime is targetable");
        var bolt = AddToHand(p, "CS2_029");
        Check(game.Process(PlayCardTask.SpellTarget(p, bolt, prime)),
            "your own Fireball can target the Prime on your turn");
        Core2026Proof.End(game);
        Check(prime[GameTag.CANT_BE_TARGETED_BY_SPELLS] == 1, "on the opponent's turn the Prime is Elusive");
        var foeBolt = AddToHand(game.Player2, "CS2_029");
        Check(!game.Process(PlayCardTask.SpellTarget(game.Player2, foeBolt, prime)),
            "the opponent's Fireball cannot target the Elusive Prime");
        Core2026Proof.End(game);
        Check(prime[GameTag.CANT_BE_TARGETED_BY_SPELLS] == 0,
            "back on your turn the Prime is targetable again");
    }

    // Akama Prime is Permanently Stealthed: the attack lands, and the after-attack trigger restores
    // the Stealth the moment the combat resolves.
    private static void AkamaPrimeKeepsStealthAfterAttacking()
    {
        var game = NewGame(CardClass.ROGUE, 61);
        var p = game.Player1;
        var prime = Core2026Proof.Summon(p, "BT_713t");
        Check(prime.HasStealth, "Akama Prime enters Stealthed");
        var target = Core2026Proof.Summon(game.Player2, "CS2_182");
        target.Health = 30;
        Core2026Proof.Attack(game, prime, target);
        Check(prime.HasStealth, "attacking never strips Akama Prime's Stealth");
        Check(target.Damage == 6 && !target.IsDead, "the attack still connects");
    }

    // Vashj Prime's Battlecry draws three random deck spells and discounts each one by (3).
    private static void VashjPrimeDrawsAndDiscountsThreeSpells()
    {
        var game = NewGame(CardClass.SHAMAN, 67);
        var p = game.Player1;
        for (int i = 0; i < 3; i++)
            Entity.FromCard(p, Cards.FromId("CS2_037"), zone: p.DeckZone);
        var printed = Cards.FromId("CS2_037").Cost;
        Play(game, AddToHand(p, "BT_109t"));
        var drawn = p.HandZone.OfType<Spell>().ToArray();
        Check(drawn.Length == 3, "Vashj Prime draws three spells");
        Check(drawn.All(s => s.Cost == Math.Max(0, printed - 3)), "each drawn spell costs (3) less");
        Check(drawn.All(s => s.AppliedEnchantments?.Any(e => e.Card.Id == "BT_109te") == true),
            "each drawn spell carries the Vashj Prime discount");
    }

    // Kanrethad discounts the hand Demons by (1); non-Demons keep their printed price.
    private static void KanrethadDiscountsHandDemons()
    {
        var game = NewGame(CardClass.WARLOCK, 71);
        var p = game.Player1;
        var devil = AddToHand(p, "BT_160t");
        AddToHand(p, "CS2_182");
        Play(game, AddToHand(p, "BT_309"));
        Check(devil.Cost == Math.Max(0, Cards.FromId("BT_160t").Cost - 1), "the hand Demon costs (1) less");
        Check(p.HandZone.Single(c => c.Card.Id == "CS2_182").Cost == Cards.FromId("CS2_182").Cost,
            "the Yeti keeps its printed Cost");
    }

    // Kanrethad Prime resummons three random friendly Demons that died this game.
    private static void KanrethadPrimeResummonsDeadDemons()
    {
        var game = NewGame(CardClass.WARLOCK, 73);
        var p = game.Player1;
        for (int i = 0; i < 4; i++)
            Core2026Proof.Kill(game, Core2026Proof.Summon(p, "BT_160t"));
        Play(game, AddToHand(p, "BT_309t"));
        Check(CountOnBoard(p, "BT_309t") == 1, "Kanrethad Prime lands");
        Check(CountOnBoard(p, "BT_160t") == 3, "Kanrethad Prime resummons three dead friendly Demons");
    }

    // Kargath Prime gains 10 Armor for a minion kill (even when the trade kills Kargath), never for a
    // face attack, and never when it is the one being attacked.
    private static void KargathPrimeArmorsOnMinionKills()
    {
        var game = NewGame(CardClass.WARRIOR, 79);
        var p = game.Player1;
        var kargath = Core2026Proof.Summon(p, "BT_123t");
        var weak = Core2026Proof.Summon(game.Player2, "CS2_182");
        weak.Health = 1;
        Core2026Proof.Attack(game, kargath, weak);
        Check(p.Hero.Armor == 10, "killing a minion grants 10 Armor");

        var faceGame = NewGame(CardClass.WARRIOR, 83);
        var facePlayer = faceGame.Player1;
        var faceKargath = Core2026Proof.Summon(facePlayer, "BT_123t");
        Core2026Proof.End(faceGame);
        Core2026Proof.End(faceGame);
        Core2026Proof.Attack(faceGame, faceKargath, faceGame.Player2.Hero);
        Check(facePlayer.Hero.Armor == 0, "a face attack grants no Armor");
        Check(faceKargath.Health == Cards.FromId("BT_123t").Health, "the face attack leaves Kargath untouched");

        var tradeGame = NewGame(CardClass.WARRIOR, 89);
        var tradePlayer = tradeGame.Player1;
        var tradeKargath = Core2026Proof.Summon(tradePlayer, "BT_123t");
        var big = Core2026Proof.Summon(tradeGame.Player2, "CS2_182");
        big.AttackDamage += 8;
        big.Health = 10;
        Core2026Proof.Attack(tradeGame, tradeKargath, big);
        Check(tradeKargath.IsDead && big.IsDead, "the trade kills both minions");
        Check(tradePlayer.Hero.Armor == 10, "the mutual kill still grants 10 Armor");

        var defendGame = NewGame(CardClass.WARRIOR, 97);
        var defendPlayer = defendGame.Player1;
        var defendKargath = Core2026Proof.Summon(defendPlayer, "BT_123t");
        var foe = Core2026Proof.Summon(defendGame.Player2, "CS2_182");
        Core2026Proof.End(defendGame);
        Core2026Proof.Attack(defendGame, foe, defendKargath);
        Check(defendPlayer.Hero.Armor == 0, "being attacked grants no Armor");
    }
}