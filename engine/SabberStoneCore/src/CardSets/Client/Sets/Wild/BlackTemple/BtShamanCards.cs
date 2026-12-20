using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT) Shaman cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). The two Evolve bodies share one (Cost+1) transform helper that rolls the match
    /// Wild pool — Boggspine Knuckles transforms the friendly board after a hero attack and Bogstrok Clacker
    /// transforms only its adjacent minions as a Battlecry. Vivid Spores and Totemic Reflection ride the
    /// shared BlackTemple enchant/copy helpers (Totemic Reflection copies a Totem target after the +2/+2
    /// lands, the Psyche Split shape), and Torrent, Shattered Rumbler and Marshspawn gate on the
    /// spell-cast-last-turn history check.
    /// </summary>
    internal static class BtShamanCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card => {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Serpentshrine Portal — deal 3 damage and summon a random 3-Cost minion. The Overload (1)
            // rides the card data tags.
            Register(56411, "BT_100", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new DamageTask(3, EntityType.TARGET, spellDmg: true),
                    ComplexTask.SummonRandomMinion(GameTag.COST, 3)) };
            });

            // Vivid Spores — give your minions "Deathrattle: Resummon this minion."
            Register(56412, "BT_101", card => card.Power = new Power { PowerTask = new CustomTask(VividSpores) });
            Register(57684, "BT_101e", card => card.Power = new Power {
                DeathrattleTask = new CopyTask(EntityType.SOURCE, Zone.PLAY)
            });

            // Boggspine Knuckles — after your hero attacks, transform your minions into random ones that
            // cost (1) more. The owner condition keeps the trigger on the weapon the hero still carries.
            Register(56413, "BT_102", card => card.Power = new Power { Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                TriggerSource = TriggerSource.HERO,
                OwnerCondition = new SelfCondition(p => p == p.Controller.Hero.Weapon),
                SingleTask = new CustomTask(BoggspineEvolve)
            } });

            // Bogstrok Clacker — Battlecry: transform adjacent minions into random ones that cost (1) more.
            Register(56417, "BT_106", card => card.Power = new Power { PowerTask = new CustomTask(BogstrokBattlecry) });

            // Torrent — deal 8 damage to a minion; costs (3) less if you cast a spell last turn.
            Register(56467, "BT_110", card => {
                card.ConsumesHistory = true;
                card.PoweredUpWhen(CastSpellLastTurn);
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new DamageTask(8, EntityType.TARGET, spellDmg: true),
                    Aura = new AdaptiveCostEffect(p => CastSpellLastTurn(p) ? 3 : 0)
                };
            });

            // Totemic Reflection — give a minion +2/+2; if it's a Totem, summon a copy of it. The
            // enchantment lands first, so the copy inherits the +2/+2 (the Psyche Split shape).
            Register(56470, "BT_113", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(TotemicReflection) };
            });
            Register(57525, "BT_113e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(2), Effects.Health_N(2)));

            // Shattered Rumbler — Battlecry: if you cast a spell last turn, deal 2 damage to all other
            // minions (every minion except the Rumbler itself).
            Register(56471, "BT_114", card => {
                card.ConsumesHistory = true;
                card.PoweredUpWhen(CastSpellLastTurn);
                card.Power = new Power { PowerTask = new CustomTask(ShatteredRumblerBattlecry) };
            });

            // Marshspawn — Battlecry: if you cast a spell last turn, Discover a spell.
            Register(56472, "BT_115", card => {
                card.ConsumesHistory = true;
                card.PoweredUpWhen(CastSpellLastTurn);
                card.Power = new Power { PowerTask = new CustomTask(MarshspawnBattlecry) };
            });
        }

        // Vivid Spores: every friendly interactable minion takes the resummon Deathrattle enchantment.
        private static void VividSpores(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var spores = Cards.FromId("BT_101e");
            foreach (var minion in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                Generic.AddEnchantmentBlock(game, spores, (IPlayable)source, minion);
        }

        // Boggspine Knuckles: the hero's attack transformed the whole friendly board.
        private static void BoggspineEvolve(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var minions = c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            // Anchor the spirit impacts to the original board actors before replacement.
            if (game.History) game.PowerHistory.TargetRange(minions.Select(m => m.Id), resolved: true);
            EvolveEach(game, c, source, minions);
        }

        // Bogstrok Clacker's Battlecry: only the minions adjacent to the Clacker evolve.
        private static void BogstrokBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion clacker || clacker.IsDead || clacker.Zone != c.BoardZone) return;
            EvolveEach(game, c, source, clacker.GetAdjacentMinions().Where(m => !m.Untouchable && !m.IsDead).ToArray());
        }

        // Evolve helper shared by Boggspine Knuckles and Bogstrok Clacker: each minion turns into a random
        // minion costing (1) more using the shared evolve bands.
        private static void EvolveEach(Game game, Controller c, IEntity source, Minion[] minions)
        {
            if (minions.Length == 0) return;
            var pool = Cards.RandomPool(game, PoolDestination.Transform, source, c);
            foreach (var minion in minions)
            {
                if (minion.IsDead || minion.Zone != c.BoardZone) continue;
                var candidates = TransformMinionTask.Candidates(pool, source, minion, 1);
                if (candidates.Count == 0) continue;
                var chosen = candidates.Count == 1 ? candidates[0] : candidates[game.Random.Next(candidates.Count)];
                if (candidates.Count > 1) game.OnRandomHappened(true);
                Generic.TransformBlock(c, chosen, minion);
            }
        }

        // Totemic Reflection: the target takes the +2/+2; a Totem target also summons a copy that
        // inherits the enchantment.
        private static void TotemicReflection(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is not Minion minion || minion.IsDead || minion.Zone != minion.Controller.BoardZone) return;
            Generic.AddEnchantmentBlock(game, Cards.FromId("BT_113e"), (IPlayable)source, minion);
            if (minion.IsRace(Race.TOTEM))
            {
                using (game.History ? game.PowerHistory.CardSubSpell("BT_113", c.Hero.Id) : null)
                    new SummonCopyTask(EntityType.TARGET).Process(game, c, source, target, stack);
            }
        }

        // Shattered Rumbler's Battlecry: 2 damage to every minion except the Rumbler itself.
        private static void ShatteredRumblerBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion rumbler || rumbler.IsDead || rumbler.Zone != c.BoardZone) return;
            if (!CastSpellLastTurn(rumbler)) return;
            new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE).Process(game, c, source, target, stack);
        }

        // Marshspawn's Battlecry: Discover a spell.
        private static void MarshspawnBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion marshspawn || marshspawn.IsDead || marshspawn.Zone != c.BoardZone) return;
            if (!CastSpellLastTurn(marshspawn)) return;
            new DiscoverTask(DiscoverType.SPELL).Process(game, c, source, target, stack);
        }

        // The spell-last-turn gate shared by Torrent's cost aura, its powered-up glow and the two
        // Battlecries: the controller cast a player spell on their own previous turn (named recipe —
        // lambdas throw at startup).
        private static bool CastSpellLastTurn(IPlayable source)
        {
            var q = source.Game.HistoryFacts.Query;
            return q.Casts(q.PreviousTurnOf(source.Controller.Id))
                .Any(f => f.ControllerId == source.Controller.Id && f.CasterKind == HistoryCastKind.Player
                    && f.Outcome == HistoryCastOutcome.Completed);
        }
    }
}
