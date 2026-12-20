using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// The Scholomance Academy Spellburst cards in Wild (Actions/SpellburstRules). Registered as effect modules like the
    /// other Wild scripts, not in the Standard stress corpus. Card data (stats, text, the SPELLBURST tag itself) comes
    /// from the frozen facts file; only the powers are scripted here. Every Spellburst is built with
    /// <see cref="SpellburstRules.AfterSpell"/>, so liveness, spending and the per-cast pin stay in the shared rules.
    /// </summary>
    internal static class ScholomanceSpellburst
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // [SCH_120] Cabal Acolyte — Taunt. Spellburst: Gain control of a random enemy minion with 2 or less Attack.
            // Dying minions are outside the pool. A full friendly board still steals: ControlTask destroys the stolen
            // minion on its original side (retail full-zone steal rule).
            Register(59619, "SCH_120", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    var weak = c.Opponent.BoardZone.Interactable
                        .Where(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0 && m.AttackDamage <= 2).ToArray();
                    if (weak.Length == 0) return;
                    g.OnRandomHappened(true);
                    new ControlTask(EntityType.TARGET).Process(g, c, s, weak[g.Random.Next(weak.Length)], stack);
                }))
            });

            // [SCH_141] High Abbess Alura — Spellburst: Cast a spell from your deck (targets this if possible).
            Register(59587, "SCH_141", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    var spells = c.DeckZone.OfType<Spell>().ToArray();
                    if (spells.Length == 0) return;
                    var chosen = spells[g.Random.Next(spells.Length)];
                    g.OnRandomHappened(true);
                    new PlayTask(PlayType.SPELL, randTarget: true, preferSource: true)
                        .Process(g, c, s, null, new TaskStack { Playables = new[] { (IPlayable)chosen } });
                }))
            });

            // [SCH_157] Enchanted Cauldron — Spellburst: Cast a random spell of the same Cost. The cost is the one the
            // triggering spell was paid at (TAG_LAST_KNOWN_COST_IN_HAND), so discounted casts summon cheaper brews.
            Register(59627, "SCH_157", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    int cost = t?[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] ?? 0;
                    new CastRandomSpellTask(candidate => candidate.Cost == cost).Process(g, c, s, null, stack);
                }))
            });

            // [SCH_182] Speaker Gidra — Rush, Windfury. Spellburst: Gain Attack and Health equal to the spell's Cost.
            // A zero-cost spell (The Coin) grants nothing: the enchantment block only runs for a positive cost.
            Register(59253, "SCH_182", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    int cost = t?[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] ?? 0;
                    if (cost > 0) Generic.AddEnchantmentBlock(g, Cards.FromId("SCH_182e"), (IPlayable)s, s, cost, cost);
                }))
            });
            Register(62032, "SCH_182e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(0)) { UseScriptTag = true }
            });

            // [SCH_224] Headmaster Kel'Thuzad — Spellburst: If the spell destroys any minions, summon them.
            // The deaths are read from history inside the triggering spell's cast window: everything that died after
            // the spell's body started, on both sides — deaths the spell dealt directly AND indirect ones it caused
            // (Mass Hysteria duels, lethal Attack/Health swaps), which carry no CastId of this cast. The window closes
            // when the Spellburst runs, so later turns cannot leak in. ConsumesHistory keeps the canonical state,
            // goldens and snapshots tracking the history facts the effect reads.
            Register(58931, "SCH_224", card =>
            {
                card.ConsumesHistory = true;
                card.Power = new Power
                {
                    Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t == null) return;
                        var body = g.HistoryFacts.Query.Events<SpellBodyStartedFact>()
                            .LastOrDefault(f => f.SpellEntityId == t.Id);
                        if (body == null) return;
                        foreach (var death in g.HistoryFacts.Query.Deaths()
                                     .Where(d => d.Sequence > body.Sequence && d.CardType == CardType.MINION).ToArray())
                        {
                            if (c.BoardZone.IsFull) break;
                            Generic.SummonBlock(g, (Minion)Entity.FromCard(c, death.Definition.ReadDefinition()), -1, s);
                        }
                    }))
                };
            });
            Register(62160, "SCH_224t");

            // [SCH_230] Onyx Magescribe — Spellburst: Add 2 random spells from your class to your hand.
            Register(58971, "SCH_230", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(ComplexTask.Create(
                    new RandomCardTask(EntityType.HERO, CardType.SPELL), new AddStackTo(EntityType.HAND),
                    new RandomCardTask(EntityType.HERO, CardType.SPELL), new AddStackTo(EntityType.HAND)))
            });

            // [SCH_231] Intrepid Initiate — Spellburst: Gain +2 Attack.
            Register(58972, "SCH_231", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new AddEnchantmentTask("SCH_231e", EntityType.SOURCE))
            });
            Register(58982, "SCH_231e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(2))
            });

            // [SCH_232] Crimson Hothead — Spellburst: Gain +1 Attack and Taunt.
            Register(58973, "SCH_232", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new AddEnchantmentTask("SCH_232e", EntityType.SOURCE))
            });
            Register(58983, "SCH_232e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(1), Effects.TauntEff)
            });

            // [SCH_234] Shifty Sophomore — Stealth. Spellburst: Add a Combo card to your hand.
            Register(58975, "SCH_234", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(ComplexTask.Create(
                    new RandomCardTask(CardType.INVALID, CardClass.INVALID,
                        gameTagFilter: new[] { GameTag.COMBO }),
                    new AddStackTo(EntityType.HAND)))
            });

            // [SCH_238] Reaper's Scythe — Weapon. Spellburst: Also damages adjacent minions this turn.
            // The enchant lands on the weapon itself; combat cleave reads the equipped weapon (CombatRules.Cleave) and
            // the one-turn enchant clears it at the end of the turn even if the weapon stays equipped.
            Register(58979, "SCH_238", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new AddEnchantmentTask("SCH_238e", EntityType.SOURCE))
            });
            Register(59588, "SCH_238e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(CombatRules.Cleave, EffectOperator.SET, 1)) { IsOneTurnEffect = true }
            });

            // [SCH_239] Krolusk Barkstripper — Spellburst: Destroy a random enemy minion. Dying minions are outside
            // the pool.
            Register(58980, "SCH_239", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    var enemies = c.Opponent.BoardZone.Interactable
                        .Where(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0).ToArray();
                    if (enemies.Length == 0) return;
                    g.OnRandomHappened(true);
                    new DestroyTask(EntityType.TARGET).Process(g, c, s, enemies[g.Random.Next(enemies.Length)], stack);
                }))
            });

            // [SCH_241] Firebrand — Spellburst: Deal 4 damage randomly split among all enemy minions.
            // Four independent 1-damage hits, each rolled over the enemies still alive when it lands: a dying minion
            // (killed or already rolled to 0 Health by an earlier hit) is out of the pool, so it never takes a second
            // ping and the remaining pings spread over the survivors (Divine Shield can still soak a hit).
            Register(59000, "SCH_241", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.Opponent.BoardZone.Interactable
                            .Any(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0)) return;
                    g.OnRandomHappened(true);
                    for (int i = 0; i < 4; i++)
                    {
                        var alive = c.Opponent.BoardZone.Interactable
                            .Where(m => !m.IsDead && !m.ToBeDestroyed && m.Health > 0).ToArray();
                        if (alive.Length == 0) break;
                        new DamageTask(1, EntityType.TARGET).Process(g, c, s, alive[g.Random.Next(alive.Length)], stack);
                    }
                }))
            });

            // [SCH_242] Gibberling — Spellburst: Summon a Gibberling.
            // The summoned Gibberling carries a fresh Spellburst but SpellburstRules pins the listener to the exact
            // cast that was validated, so it does not fire off the spell that summoned it.
            Register(59001, "SCH_242", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new SummonTask("SCH_242", SummonSide.RIGHT))
            });

            // [SCH_243] Wyrm Weaver — Spellburst: Summon two 1/3 Mana Wyrms.
            Register(59002, "SCH_243", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new SummonTask("NEW1_012", 2, SummonSide.RIGHT))
            });

            // [SCH_248] Pen Flinger — Battlecry: Deal 1 damage to a minion. Spellburst: Return this to your hand.
            // A replayed Pen Flinger is a new entity built from the card, so its Spellburst is fresh again.
            Register(59039, "SCH_248", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = new DamageTask(1, EntityType.TARGET),
                    Trigger = SpellburstRules.AfterSpell(new ReturnHandTask(EntityType.SOURCE))
                };
            });

            // [SCH_523] Ceremonial Maul — Weapon. Spellburst: Summon a Student with Taunt and stats equal to the
            // spell's Cost. The cost is the paid one (TAG_LAST_KNOWN_COST_IN_HAND); a zero-cost spell (The Coin)
            // summons a 0/0 Honor Student that dies immediately.
            Register(59408, "SCH_523", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    int cost = t?[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] ?? 0;
                    var student = (Minion)Entity.FromCard(c, Cards.FromId("SCH_523t"));
                    student.AttackDamage = cost;
                    student.BaseHealth = cost;
                    student.Cost = Math.Min(cost, 10);
                    Generic.SummonBlock(g, student, -1, s);
                    // A zero-Cost spell (The Coin) summons a 0/0 that settles its death immediately.
                    if (student.Health <= 0) student.ToBeDestroyed = true;
                }))
            });
            Register(59954, "SCH_523t");

            // [SCH_532] Goody Two-Shields — Divine Shield. Spellburst: Gain Divine Shield.
            Register(59594, "SCH_532", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(ComplexTask.DivineShield(EntityType.SOURCE))
            });

            // [SCH_614] Forest Warden Omu — Spellburst: Refresh your Mana Crystals.
            Register(59555, "SCH_614", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) => c.UsedMana = 0))
            });
        }
    }
}
