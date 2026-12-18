using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the Ashes of Outland (BT) Shaman module, plus edge proofs for the
/// mechanics that only show up across turns or board states: the Vivid Spores resummon Deathrattle, the
/// Boggspine Knuckles post-attack evolve, the Bogstrok Clacker adjacent-only evolve, the Totemic Reflection
/// Totem copy and the spell-last-turn gates of Torrent, Shattered Rumbler and Marshspawn. Registered through
/// the Shaman module; the orchestrator wires <c>BtShamanProof.Run</c> into <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtShamanProof
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Slots.OfType<Minion>().Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        ShamanCases();
        VividSporesResummonsOnDeath();
        BoggspineKnucklesEvolvesAfterHeroAttack();
        BogstrokClackerEvolvesOnlyAdjacent();
        TotemicReflectionCopiesOnlyTotems();
        TorrentSpellLastTurnGate();
        ShatteredRumblerSpellLastTurnGate();
        MarshspawnSpellLastTurnGate();
        Console.WriteLine("PASS Black Temple Shaman Wild Wave 7");
    }

    private static void ShamanCases()
    {
        // Serpentshrine Portal — 3 damage plus a random 3-Cost minion; the Overload rides the card data.
        Case("BT_100", CardClass.SHAMAN, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 30;
            Play(game, staged, enemy);
            Check(enemy.Damage == 3, "Serpentshrine Portal deals 3 to its target");
            var summoned = p.BoardZone.Slots.OfType<Minion>().ToArray();
            Check(summoned.Length == 1 && summoned[0].Card.Cost == 3,
                "Serpentshrine Portal summons a random 3-Cost minion");
        });

        // Vivid Spores — the enchantment settles; the resummon is proven in the edge section.
        Case("BT_101", CardClass.SHAMAN, (game, p, staged) => {
            var yeti = Core2026Proof.Summon(p, "CS2_182");
            Play(game, staged);
            Check(yeti.AppliedEnchantments.Any(e => e.Card.Id == "BT_101e"),
                "Vivid Spores grants the resummon Deathrattle");
        });

        // Boggspine Knuckles — the weapon equips; the post-attack evolve is proven in the edge section.
        Case("BT_102", CardClass.SHAMAN, (game, p, staged) => {
            Play(game, staged);
            Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == "BT_102", "Boggspine Knuckles equips");
        });

        // Bogstrok Clacker — the body lands and its Battlecry transforms the adjacent minion; the
        // adjacent-only behaviour is proven in the edge section.
        Case("BT_106", CardClass.SHAMAN, (game, p, staged) => {
            Core2026Proof.Summon(p, "CS2_182");
            Play(game, staged);
            Check(CountOnBoard(p, "BT_106") == 1, "Bogstrok Clacker lands");
            Check(CountOnBoard(p, "CS2_182") == 0, "the Battlecry transforms the adjacent Yeti");
        });

        // Torrent — 8 damage to a minion; the cost gate is proven in the edge section.
        Case("BT_110", CardClass.SHAMAN, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 30;
            Play(game, staged, enemy);
            Check(enemy.Damage == 8, "Torrent deals 8 to its target");
        });

        // Totemic Reflection — +2/+2 on a non-Totem and no copy; the Totem copy is proven in the edge section.
        Case("BT_113", CardClass.SHAMAN, (game, p, staged) => {
            var yeti = Core2026Proof.Summon(p, "CS2_182");
            int atk = yeti.AttackDamage, hp = yeti.Health;
            Play(game, staged, yeti);
            Check(yeti.AttackDamage == atk + 2 && yeti.Health == hp + 2, "Totemic Reflection grants +2/+2");
            Check(CountOnBoard(p, "CS2_182") == 1, "a non-Totem target is not copied");
        });

        // Shattered Rumbler — the body lands; the silent Battlecry without a spell last turn is proven
        // here and the active gate in the edge section.
        Case("BT_114", CardClass.SHAMAN, (game, p, staged) => {
            var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
            enemy.Health = 30;
            var friendly = Core2026Proof.Summon(p, "CS2_182");
            friendly.Health = 30;
            Play(game, staged);
            Check(CountOnBoard(p, "BT_114") == 1, "Shattered Rumbler lands");
            Check(friendly.Damage == 0 && enemy.Damage == 0,
                "the Battlecry stays silent without a spell last turn");
        });

        // Marshspawn — the body lands; the Discover is proven in the edge section.
        Case("BT_115", CardClass.SHAMAN, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_115") == 1, "Marshspawn lands");
            Check(!p.HandZone.Any(c => c.Card.Type == CardType.SPELL),
                "no Discover without a spell last turn");
        });
    }

    // Vivid Spores grants the resummon Deathrattle; the enchanted minion comes back when it dies.
    private static void VividSporesResummonsOnDeath()
    {
        var game = NewGame(CardClass.SHAMAN, 151);
        var p = game.Player1;
        var yeti = Core2026Proof.Summon(p, "CS2_182");
        Play(game, AddToHand(p, "BT_101"));
        Check(yeti.AppliedEnchantments.Any(e => e.Card.Id == "BT_101e"),
            "Vivid Spores grants the resummon Deathrattle");
        Core2026Proof.Kill(game, yeti);
        Check(CountOnBoard(p, "CS2_182") == 1, "the enchanted minion is resummoned after death");
    }

    // Boggspine Knuckles: after the hero attacks, every friendly minion turns into a (Cost+1) minion.
    private static void BoggspineKnucklesEvolvesAfterHeroAttack()
    {
        var game = NewGame(CardClass.SHAMAN, 157);
        var p = game.Player1;
        Play(game, AddToHand(p, "BT_102"));
        Check(p.Hero.Weapon != null, "Boggspine Knuckles equips");
        var yeti = Core2026Proof.Summon(p, "CS2_182");
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.Health = 30;
        p.Hero.IsExhausted = false;
        Check(game.Process(HeroAttackTask.Any(p, enemy)), "the hero attack is accepted");
        Check(yeti.Zone != p.BoardZone, "the Yeti was transformed away");
        var transformed = p.BoardZone.Slots.OfType<Minion>().ToArray();
        Check(transformed.Length == 1 && transformed[0].Card.Cost == 5,
            "the hero attack evolves the Yeti into a 5-Cost minion");
    }

    // Bogstrok Clacker: only the minions adjacent to the Clacker evolve.
    private static void BogstrokClackerEvolvesOnlyAdjacent()
    {
        var game = NewGame(CardClass.SHAMAN, 163);
        var p = game.Player1;
        var far = Core2026Proof.Summon(p, "CS2_182");
        var near = Core2026Proof.Summon(p, "CS2_182");
        Check(game.Process(PlayCardTask.Any(p, AddToHand(p, "BT_106"), zonePosition: 2)), "Bogstrok Clacker plays at right edge");
        Check(CountOnBoard(p, "BT_106") == 1, "Bogstrok Clacker lands");
        Check(far.Zone == p.BoardZone && far.Card.Id == "CS2_182", "the non-adjacent Yeti stays");
        Check(near.Zone != p.BoardZone, "the adjacent Yeti was transformed away");
        var evolved = p.BoardZone.Slots.OfType<Minion>().FirstOrDefault(m => m.ZonePosition == 1);
        Check(evolved != null && evolved.Card.Cost == 5,
            "the adjacent Yeti evolved into a 5-Cost minion");
    }

    // Totemic Reflection copies a Totem (and not a non-Totem); the +2/+2 always lands.
    private static void TotemicReflectionCopiesOnlyTotems()
    {
        var totemGame = NewGame(CardClass.SHAMAN, 167);
        var tp = totemGame.Player1;
        var totem = Core2026Proof.Summon(tp, "CS2_050");
        int atk = totem.AttackDamage, hp = totem.Health;
        Play(totemGame, AddToHand(tp, "BT_113"), totem);
        Check(totem.AttackDamage == atk + 2 && totem.Health == hp + 2,
            "Totemic Reflection grants the Totem +2/+2");
        Check(CountOnBoard(tp, "CS2_050") == 2, "the Totem is copied");

        var yetiGame = NewGame(CardClass.SHAMAN, 173);
        var yp = yetiGame.Player1;
        var yeti = Core2026Proof.Summon(yp, "CS2_182");
        Play(yetiGame, AddToHand(yp, "BT_113"), yeti);
        Check(CountOnBoard(yp, "CS2_182") == 1, "a non-Totem is not copied");
    }

    // Torrent's cost gate: (4) at the printed price, (1) after a spell last turn.
    private static void TorrentSpellLastTurnGate()
    {
        var idle = NewGame(CardClass.SHAMAN, 179).Player1;
        Check(AddToHand(idle, "BT_110").Cost == 4, "Torrent costs 4 without a spell last turn");

        var game = NewGame(CardClass.SHAMAN, 181);
        var p = game.Player1;
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.Health = 30;
        Play(game, AddToHand(p, "CS2_037"), enemy);
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Check(AddToHand(p, "BT_110").Cost == 1, "Torrent costs 1 after a spell last turn");
    }

    // Shattered Rumbler's gate: silent without a spell last turn, 2 damage to all other minions with one.
    private static void ShatteredRumblerSpellLastTurnGate()
    {
        var idle = NewGame(CardClass.SHAMAN, 191);
        var ip = idle.Player1;
        var iEnemy = Core2026Proof.Summon(idle.Player2, "CS2_182");
        var iFriendly = Core2026Proof.Summon(ip, "CS2_182");
        iEnemy.Health = 30;
        iFriendly.Health = 30;
        Play(idle, AddToHand(ip, "BT_114"));
        Check(iFriendly.Damage == 0 && iEnemy.Damage == 0,
            "Shattered Rumbler stays silent without a spell last turn");

        var game = NewGame(CardClass.SHAMAN, 193);
        var p = game.Player1;
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.Health = 30;
        Play(game, AddToHand(p, "CS2_037"), enemy);
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        var friendly = Core2026Proof.Summon(p, "CS2_182");
        friendly.Health = 30;
        Play(game, AddToHand(p, "BT_114"));
        Check(friendly.Damage == 2, "the Rumbler deals 2 to the friendly minion");
        Check(enemy.Damage == 3, "the Rumbler deals 2 more to the enemy minion (1 from Frost Shock)");
    }

    // Marshspawn's gate: no Discover without a spell last turn, three spell offers with one.
    private static void MarshspawnSpellLastTurnGate()
    {
        var idle = NewGame(CardClass.SHAMAN, 197);
        var ip = idle.Player1;
        Play(idle, AddToHand(ip, "BT_115"));
        Check(CountOnBoard(ip, "BT_115") == 1 && !ip.HandZone.Any(c => c.Card.Type == CardType.SPELL),
            "Marshspawn does not Discover without a spell last turn");

        var game = NewGame(CardClass.SHAMAN, 199);
        var p = game.Player1;
        var enemy = Core2026Proof.Summon(game.Player2, "CS2_182");
        enemy.Health = 30;
        Play(game, AddToHand(p, "CS2_037"), enemy);
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Play(game, AddToHand(p, "BT_115"));
        var offers = DiscoverRealProof.Offers(game, p);
        Check(offers.Length == 3 && offers.All(o => o.Card.Type == CardType.SPELL),
            "Marshspawn Discover offers three spells after a spell last turn");
        int handBefore = p.HandZone.Count;
        DiscoverRealProof.Answer(game, offers[0].Id, p);
        Check(p.HandZone.Count == handBefore + 1 && p.HandZone.Any(c => c.Card.Type == CardType.SPELL),
            "the discovered spell lands in hand");
    }
}