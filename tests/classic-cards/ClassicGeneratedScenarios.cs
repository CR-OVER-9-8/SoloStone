using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void GeneratedCardsAndAuras()
    {
        Case("VAN_EX1_573-treant-keywords", () =>
        {
            var p = Match().Player1;
            var cenarius = Play(p, "EX1_573", choice: 2);
            var treants = p.BoardZone.Where(m => m != cenarius).ToArray();
            Check(treants.Length == 2 && treants.All(m => m.Card.Id.EndsWith("EX1_573t", StringComparison.Ordinal) &&
                m.AttackDamage == 2 && m.Health == 2 && m.HasTaunt), "two 2/2 Taunt Treants");
        });

        Case("VAN_EX1_554-snakes", () =>
        {
            var g = Match();
            var p = g.Player1;
            var friend = Summon(p, "CS2_200");
            var first = Summon(p.Opponent, "CS2_120");
            var second = Summon(p.Opponent, "CS2_120");
            Play(p, "EX1_554");
            End(g);
            Check(g.Process(MinionAttackTask.Any(p.Opponent, first, p.Hero)) && p.SecretZone.Count == 1, "hero attack leaves trap armed");
            Check(g.Process(MinionAttackTask.Any(p.Opponent, second, friend)), "minion attack rejected");
            var snakes = p.BoardZone.Where(m => m != friend).ToArray();
            Check(p.SecretZone.Count == 0 && snakes.Length == 3 && snakes.All(m =>
                m.Card.Id.EndsWith("EX1_554t", StringComparison.Ordinal) && m.AttackDamage == 1 && m.Health == 1), "three 1/1 snakes");
        });

        Case("VAN_NEW1_026-apprentice", () =>
        {
            var g = Match();
            var p = g.Player1;
            var teacher = Play(p, "NEW1_026");
            End(g);
            Play(p.Opponent, "CS2_008", p.Hero);
            Check(p.BoardZone.Count == 1, "opposing spell");
            End(g);
            Play(p, "CS2_008", p.Opponent.Hero);
            var token = p.BoardZone.Single(m => m != teacher);
            Check(token.Card.Id == "VAN_NEW1_026t" && token.AttackDamage == 1 && token.Health == 1, "1/1 Apprentice");
        });

        Case("VAN_NEW1_038-each-turn", () =>
        {
            var g = Match();
            var gruul = (Minion)Play(g.Player1, "NEW1_038");
            End(g);
            Check(gruul.AttackDamage == 8 && gruul.Health == 8, "friendly end");
            End(g);
            Check(gruul.AttackDamage == 9 && gruul.Health == 9, "opposing end");
        });

        Case("VAN_EX1_345-copied-minion", () =>
        {
            var p = Match().Player1;
            var deck = p.Opponent.DeckZone.ToArray();
            Play(p, "EX1_345");
            var summoned = p.BoardZone.Single();
            Check(deck.Any(c => c.Card == summoned.Card && c.Id != summoned.Id) &&
                p.Opponent.DeckZone.SequenceEqual(deck), "copied opposing minion without consuming it");
        });

        Case("VAN_EX1_301-battlecry", () =>
        {
            var p = Match().Player1;
            Summon(p, "EX1_301");
            Check(p.BaseMana == 10, "summoned Felguard consumed mana crystal");
            var guard = (Minion)Play(p, "EX1_301");
            Check(guard.HasTaunt && p.BaseMana == 9, "taunt and one crystal destroyed");
        });

        Case("VAN_EX1_131-bandit", () =>
        {
            foreach (bool combo in new[] { false, true })
            {
                var p = Match().Player1;
                if (combo) Play(p, "CS2_008", p.Opponent.Hero);
                Play(p, "EX1_131");
                var bandits = p.BoardZone.Where(m => m.Card.Id.EndsWith("EX1_131t", StringComparison.Ordinal)).ToArray();
                Check(bandits.Length == (combo ? 1 : 0) && bandits.All(m => m.AttackDamage == 2 && m.Health == 1),
                    "2/1 Bandit requires a prior play");
            }
        });

        Case("VAN_EX1_597-imp", () =>
        {
            var g = Match();
            var p = g.Player1;
            var master = (Minion)Play(p, "EX1_597");
            End(g);
            var imp = p.BoardZone.Single(m => m != master);
            Check(master.Damage == 1 && imp.Card.Id.EndsWith("EX1_598", StringComparison.Ordinal) &&
                imp.AttackDamage == 1 && imp.Health == 1, "self damage and 1/1 Imp");
            End(g);
            Check(master.Damage == 1 && p.BoardZone.Count == 2, "opposing turn end");
        });

        Case("VAN_NEW1_040-gnoll", () =>
        {
            var g = Match();
            var p = g.Player1;
            var hogger = (Minion)Play(p, "NEW1_040");
            End(g);
            var gnoll = p.BoardZone.Single(m => m != hogger);
            Check(gnoll.Card.Id.EndsWith("NEW1_040t", StringComparison.Ordinal) && gnoll.HasTaunt &&
                gnoll.AttackDamage == 2 && gnoll.Health == 2, "2/2 Taunt Gnoll");
            End(g);
            Check(p.BoardZone.Count == 2, "opposing turn end");
        });

        Case("VAN_EX1_538-hounds", () =>
        {
            var p = Match().Player1;
            var ally = Summon(p, "CS2_120");
            Summon(p.Opponent, "CS2_120");
            Summon(p.Opponent, "CS2_182");
            Play(p, "EX1_538");
            var hounds = p.BoardZone.Where(m => m != ally).ToArray();
            Check(hounds.Length == 2 && hounds.All(m => m.HasCharge && m.AttackDamage == 1 &&
                m.Health == 1 && m.Card.Id.EndsWith("EX1_538t", StringComparison.Ordinal)), "one charging Hound per enemy");
        });

        Case("VAN_NEW1_041-threshold", () =>
        {
            var p = Match().Player1;
            var ally = Summon(p, "CS2_120");
            var large = Summon(p.Opponent, "CS2_182");
            Play(p, "NEW1_041");
            Check(p.Opponent.BoardZone.Contains(large) && p.BoardZone.Contains(ally), "no qualifying enemies");
            var small = Summon(p.Opponent, "CS2_120");
            Play(p, "NEW1_041");
            Check(small.Zone.Type == Zone.GRAVEYARD && p.Opponent.BoardZone.Contains(large) &&
                p.BoardZone.Contains(ally), "only qualifying enemy destroyed");
        });

        Case("VAN_EX1_391-survival", () =>
        {
            foreach (bool survives in new[] { true, false })
            {
                var p = Match().Player1;
                var m = Summon(p.Opponent, survives ? "CS2_182" : "CS2_171");
                var top = p.DeckZone.TopCard;
                Play(p, "EX1_391", m);
                Check(survives ? m.Damage == 2 && p.HandZone.Contains(top) :
                    m.Zone.Type == Zone.GRAVEYARD && p.HandZone.Count == 0, "draw requires target survival");
            }
        });

        Case("VAN_EX1_014-bananas", () =>
        {
            var p = Match().Player1;
            Summon(p, "EX1_014");
            Check(p.Opponent.HandZone.Count == 0, "summoned Mukla gave bananas");
            Play(p, "EX1_014");
            Check(p.Opponent.HandZone.Count == 2 && p.Opponent.HandZone.All(c =>
                c.Card.Id.EndsWith("EX1_014t", StringComparison.Ordinal)), "two bananas to opponent");
        });

        Case("VAN_EX1_158-treants", () =>
        {
            var p = Match().Player1;
            var marked = Summon(p, "CS2_120");
            var second = Summon(p, "CS2_182");
            var enemy = Summon(p.Opponent, "CS2_120");
            Play(p, "EX1_158");
            var later = Summon(p, "CS2_120");
            foreach (var m in new[] { marked, second, enemy, later }) m.ToBeDestroyed = true;
            p.Game.DeathProcessingAndAuraUpdate();
            Check(p.Opponent.BoardZone.Count == 0 && p.BoardZone.Count == 2 && p.BoardZone.All(m =>
                m.Card.Id == "VAN_EX1_tk9" && !m.HasCharge &&
                m.AttackDamage == 2 && m.Health == 2), "only enchanted friendlies left 2/2 Treants: " + string.Join(", ", p.BoardZone.Select(m => $"{m.Card.Id} {m.AttackDamage}/{m.Health}")) + "; enemy board " + p.Opponent.BoardZone.Count);
        });

        Case("VAN_EX1_335-current-health", () =>
        {
            var p = Match().Player1;
            var m = (Minion)Play(p, "EX1_335");
            Check(m.AttackDamage == m.Health, "initial attack");
            Play(p, "CS2_008", m);
            Check(m.Health == 4 && m.AttackDamage == 4, "attack after damage");
            Play(p, "CS2_041", m);
            Check(m.Health == 5 && m.AttackDamage == 5, "attack after healing");
        });

        Case("VAN_EX1_339-copy-deck", () =>
        {
            var p = Match().Player1;
            var originals = p.Opponent.DeckZone.ToArray();
            Play(p, "EX1_339");
            Check(p.HandZone.Count == 2 && originals.SequenceEqual(p.Opponent.DeckZone) &&
                p.HandZone.All(c => originals.Any(original => original.Card == c.Card && original.Id != c.Id)),
                "two copies, opposing deck keeps its entities and order");
        });

        Case("VAN_EX1_341-friendly-start", () =>
        {
            var g = Match();
            var p = g.Player1;
            var ally = Summon(p, "CS2_200");
            var enemy = Summon(p.Opponent, "CS2_200");
            ally.Damage = enemy.Damage = 4;
            Play(p, "EX1_341");
            End(g);
            Check(ally.Damage == 4 && enemy.Damage == 4, "opposing turn start");
            End(g);
            Check(ally.Damage == 1 && enemy.Damage == 4, "three healing to damaged friendly");
        });

        Case("VAN_EX1_383-ashbringer", () =>
        {
            var p = Match().Player1;
            var tirion = (Minion)Play(p, "EX1_383");
            Check(tirion.HasDivineShield && tirion.HasTaunt && p.Hero.Weapon == null, "Tirion on board");
            tirion.ToBeDestroyed = true;
            p.Game.DeathProcessingAndAuraUpdate();
            var weapon = p.Hero.Weapon;
            Check(weapon != null && weapon.Card.Id.EndsWith("EX1_383t", StringComparison.Ordinal) &&
                weapon.AttackDamage == 5 && weapon.Durability == 3, "equipped Ashbringer");
        });

        Case("VAN_EX1_611-attacker-cost", () =>
        {
            var g = Match();
            var p = g.Player1;
            var enemy = p.Opponent;
            var attacker = Summon(enemy, "CS2_120");
            Play(p, "EX1_611");
            End(g);
            Play(enemy, "CS2_008", p.Hero);
            Check(p.SecretZone.Count == 1 && p.Hero.Damage == 1, "spell leaves trap armed");
            Check(g.Process(MinionAttackTask.Any(enemy, attacker, p.Hero)), "attack rejected");
            var returned = enemy.HandZone.Single(c => c.Card == attacker.Card);
            Check(returned.Cost == attacker.Card.Cost + 2 && !enemy.BoardZone.Contains(attacker) &&
                p.Hero.Damage == 1 && p.SecretZone.Count == 0, "attacker returned with surcharge before damage");
        });
    }
}
