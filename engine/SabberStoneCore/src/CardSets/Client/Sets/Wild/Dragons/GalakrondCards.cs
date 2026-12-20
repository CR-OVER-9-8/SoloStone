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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    /// <summary>
    /// All five Galakrond Hero cards (3 tiers each), their five Hero Powers, Dragon Claw,
    /// Kronx Dragonhoof + 4 Devastations, and Draconic Lackey (DRG_052).
    /// </summary>
    internal static class GalakrondCards
    {
        private static readonly string[] Devastations = { "DRG_099t1", "DRG_099t2", "DRG_099t3", "DRG_099t4" };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            GalakrondRules.RegisterProfile(new GalakrondRules.GalakrondInfo(
                CardClass.WARLOCK, "DRG_600", "DRG_600t2", "DRG_600t3", "DRG_238p3", 55807,
                (g, c, s) => GalakrondRules.SummonToken(g, c, s, "DRG_238t12t2", 2)));
            GalakrondRules.RegisterProfile(new GalakrondRules.GalakrondInfo(
                CardClass.ROGUE, "DRG_610", "DRG_610t2", "DRG_610t3", "DRG_238p2", 55806,
                (g, c, s) => new AddLackeyTask(1).Process(g, c, s, null)));
            GalakrondRules.RegisterProfile(new GalakrondRules.GalakrondInfo(
                CardClass.SHAMAN, "DRG_620", "DRG_620t2", "DRG_620t3", "DRG_238p4", 55808,
                (g, c, s) => GalakrondRules.SummonToken(g, c, s, "DRG_238t14t3", 1)));
            GalakrondRules.RegisterProfile(new GalakrondRules.GalakrondInfo(
                CardClass.WARRIOR, "DRG_650", "DRG_650t2", "DRG_650t3", "DRG_238p", 55805,
                (g, c, s) => Generic.AddEnchantmentBlock(g, Cards.FromId("DRG_238t10e"), s as IPlayable ?? c.Hero, c.Hero)));
            GalakrondRules.RegisterProfile(new GalakrondRules.GalakrondInfo(
                CardClass.PRIEST, "DRG_660", "DRG_660t2", "DRG_660t3", "DRG_238p5", 55810,
                GalakrondRules.AddRandomPriestMinion));

            // Shared Galakrond weapon & Hero Power tokens/enchantments.
            Register(55819, "DRG_238ht");
            Register(55556, "DRG_238t10e", card => DragonsModules.ConfigureEnchant(card, Effects.Attack_N(3), oneTurn: true));
            Register(55366, "DRG_238t12t2");
            Register(55809, "DRG_238t14t3");

            // Five Galakrond Hero Powers.
            Register(55805, "DRG_238p", card => card.Power = new Power
            {
                PowerTask = new AddEnchantmentTask("DRG_238t10e", EntityType.HERO)
            });
            Register(55806, "DRG_238p2", card => card.Power = new Power { PowerTask = new AddLackeyTask(1) });
            Register(55807, "DRG_238p3", card => DragonsModules.ConfigureSummonSpell(card, new SummonTask("DRG_238t12t2", 2)));
            Register(55808, "DRG_238p4", card => DragonsModules.ConfigureSummonSpell(card, new SummonTask("DRG_238t14t3", 1)));
            Register(55810, "DRG_238p5", card => card.Power = new Power { PowerTask = new CustomTask(PriestGalakrondPower) });

            // Warlock — Galakrond, the Wretched (1 / 2 / 4 random Demons + 5/2 Claw).
            Register(57329, "DRG_600",   card => Hero(card, 55807, new CustomTask(WarlockTier1)));
            Register(57330, "DRG_600t2", card => Hero(card, 55807, new CustomTask(WarlockTier2)));
            Register(57331, "DRG_600t3", card => Hero(card, 55807, new CustomTask(WarlockTier3)));

            // Rogue — Galakrond, the Nightmare (Draw 1 / 2 / 4 cards, they cost (0) + 5/2 Claw).
            Register(57422, "DRG_610e",  card => DragonsModules.ConfigureEnchant(card, Effects.SetCost(0)));
            Register(57419, "DRG_610",   card => Hero(card, 55806, new CustomTask(RogueTier1)));
            Register(57421, "DRG_610t2", card => Hero(card, 55806, new CustomTask(RogueTier2)));
            Register(57420, "DRG_610t3", card => Hero(card, 55806, new CustomTask(RogueTier3)));

            // Shaman — Galakrond, the Tempest (Summon two 2/2, 4/4, or 8/8 Storms with Rush + 5/2 Claw).
            Register(57434, "DRG_620t4");
            Register(57435, "DRG_620t5");
            Register(57436, "DRG_620t6");
            Register(57427, "DRG_620",   card => Hero(card, 55808, new SummonTask("DRG_620t4", 2)));
            Register(57432, "DRG_620t2", card => Hero(card, 55808, new SummonTask("DRG_620t5", 2)));
            Register(57433, "DRG_620t3", card => Hero(card, 55808, new CustomTask((game, c, source, target, stack) =>
            {
                new SummonTask("DRG_620t6", 2).Process(game, c, source, null);
                new WeaponTask("DRG_238ht").Process(game, c, source, null);
            })));

            // Warrior — Galakrond, the Unbreakable (Draw 1 / 2 / 4 minions, give them +4/+4 + 5/2 Claw).
            Register(57428, "DRG_650e",  card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(4)));
            Register(57429, "DRG_650e2", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(4)));
            Register(57430, "DRG_650e3", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(4)));
            Register(57413, "DRG_650",   card => Hero(card, 55805, new CustomTask(WarriorTier1)));
            Register(57414, "DRG_650t2", card => Hero(card, 55805, new CustomTask(WarriorTier2)));
            Register(57415, "DRG_650t3", card => Hero(card, 55805, new CustomTask(WarriorTier3)));

            // Priest — Galakrond, the Unspeakable (Destroy 1 / 2 / 4 random enemy minions + 5/2 Claw).
            Register(57416, "DRG_660",   card => Hero(card, 55810, new CustomTask(PriestTier1)));
            Register(57417, "DRG_660t2", card => Hero(card, 55810, new CustomTask(PriestTier2)));
            Register(57418, "DRG_660t3", card => Hero(card, 55810, new CustomTask(PriestTier3)));

            // Kronx Dragonhoof + 4 Devastations.
            Register(55907, "DRG_099", card =>
            {
                card.PoweredUpWhen(GalakrondRules.IsGalakrondInPlay);
                card.Power = new Power
                {
                    PowerTask = new DecisionBattlecryTask("wild/DRG_099/v1",
                        new DiscoverThenContinueTask(KronxOffers),
                        new CustomTask(KronxResolve))
                };
            });
            Register(57689, "DRG_099t1", card => card.Power = new Power { PowerTask = new CustomTask(KronxDecimation) });
            Register(57690, "DRG_099t2", card => DragonsModules.ConfigureSummonSpell(card, new CustomTask(KronxReanimation)));
            Register(57691, "DRG_099t2t");
            Register(57693, "DRG_099t3", card => card.Power = new Power { PowerTask = new CustomTask(KronxDomination) });
            Register(57719, "DRG_099t3e", card => DragonsModules.ConfigureEnchant(card, false, Effects.AttackHealth_N(2)));
            Register(57694, "DRG_099t4", card => card.Power = new Power { PowerTask = new CustomTask(KronxAnnihilation) });

            // Draconic Lackey — Battlecry: Discover a Dragon. (Already in LegacyGenerationV1 Lackeys pool.)
            Register(55378, "DRG_052", card => card.Power = new Power
            {
                PowerTask = new DiscoverTask(DiscoverType.DRAGON)
            });
        }

        private static void Hero(Card card, int powerDbfId, ISimpleTask task)
        {
            card.Tags[GameTag.HERO_POWER] = powerDbfId;
            card.Power = new Power { PowerTask = task };
        }

        private static void PriestGalakrondPower(Game game, Controller c, IEntity s, IPlayable t, TaskStack stack) =>
            GalakrondRules.AddRandomPriestMinion(game, c, s);

        private static void WarlockTier1(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => SummonRandomDemons(g, c, s, 1, false);
        private static void WarlockTier2(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => SummonRandomDemons(g, c, s, 2, false);
        private static void WarlockTier3(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => SummonRandomDemons(g, c, s, 4, true);

        private static void SummonRandomDemons(Game game, Controller c, IEntity source, int count, bool equipClaw)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Summon, source, c).All
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.DEMON))
                .ToArray();
            for (int i = 0; i < count && !c.BoardZone.IsFull && pool.Length > 0; i++)
            {
                var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
                if (pool.Length > 1) game.OnRandomHappened(true);
                var minion = (Minion)Entity.FromCard(c, pick);
                Generic.SummonBlock(game, minion, -1, source);
            }
            if (equipClaw) new WeaponTask("DRG_238ht").Process(game, c, source, null);
        }

        private static void RogueTier1(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DrawZeroCost(g, c, s, 1, false);
        private static void RogueTier2(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DrawZeroCost(g, c, s, 2, false);
        private static void RogueTier3(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DrawZeroCost(g, c, s, 4, true);

        private static void DrawZeroCost(Game game, Controller c, IEntity source, int count, bool equipClaw)
        {
            var enchant = Cards.FromId("DRG_610e");
            for (int i = 0; i < count && game.State == State.RUNNING; i++)
            {
                var drawn = Generic.Draw(c);
                if (drawn != null && drawn.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(game, enchant, source as IPlayable ?? c.Hero, drawn);
            }
            if (equipClaw) new WeaponTask("DRG_238ht").Process(game, c, source, null);
        }

        private static void WarriorTier1(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DrawBuffedMinions(g, c, s, 1, "DRG_650e", false);
        private static void WarriorTier2(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DrawBuffedMinions(g, c, s, 2, "DRG_650e2", false);
        private static void WarriorTier3(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DrawBuffedMinions(g, c, s, 4, "DRG_650e3", true);

        private static void DrawBuffedMinions(Game game, Controller c, IEntity source, int count, string enchantId, bool equipClaw)
        {
            var enchant = Cards.FromId(enchantId);
            for (int i = 0; i < count && game.State == State.RUNNING; i++)
            {
                var minions = c.DeckZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) break;
                var pick = minions.Length == 1 ? minions[0] : minions[game.Random.Next(minions.Length)];
                if (minions.Length > 1) game.OnRandomHappened(true);
                var drawn = Generic.Draw(c, pick);
                if (drawn != null && drawn.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(game, enchant, source as IPlayable ?? c.Hero, drawn);
            }
            if (equipClaw) new WeaponTask("DRG_238ht").Process(game, c, source, null);
        }

        private static void PriestTier1(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DestroyRandomEnemies(g, c, s, 1, false);
        private static void PriestTier2(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DestroyRandomEnemies(g, c, s, 2, false);
        private static void PriestTier3(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => DestroyRandomEnemies(g, c, s, 4, true);

        private static void DestroyRandomEnemies(Game game, Controller c, IEntity source, int count, bool equipClaw)
        {
            var candidates = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.ToBeDestroyed).ToList();
            for (int i = 0; i < count && candidates.Count > 0; i++)
            {
                int idx = candidates.Count == 1 ? 0 : game.Random.Next(candidates.Count);
                if (candidates.Count > 1) game.OnRandomHappened(true);
                var victim = candidates[idx];
                candidates.RemoveAt(idx);
                victim.ToBeDestroyed = true;
            }
            if (equipClaw) new WeaponTask("DRG_238ht").Process(game, c, source, null);
        }

        private static Card[] KronxOffers(Game game, Controller c, IEntity s, TaskStack stack) =>
            GalakrondRules.IsGalakrondInPlay(c) ? Devastations.Select(Cards.FromId).ToArray() : Array.Empty<Card>();

        private static void KronxResolve(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen == null)
            {
                var gala = c.DeckZone.FirstOrDefault(e => GalakrondRules.IsGalakrondCard(e.Card));
                if (gala != null) Generic.Draw(c, gala);
                return;
            }

            switch (chosen.Card.Id)
            {
                case "DRG_099t1":
                    KronxDecimation(game, c, source, null, stack);
                    break;
                case "DRG_099t2":
                    KronxReanimation(game, c, source, null, stack);
                    break;
                case "DRG_099t3":
                    KronxDomination(game, c, source, null, stack);
                    break;
                case "DRG_099t4":
                    KronxAnnihilation(game, c, source, null, stack);
                    break;
            }
        }

        private static void KronxDecimation(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            using (DragonsModules.SubSpell(game, source.Id, c.Opponent.Hero.Id,
                "Decimation_Primary_Slash_FX:4addfbc638e7214418fb9487f6962363"))
                new DamageTask(5, EntityType.OP_HERO).Process(game, c, source, null);
            using (DragonsModules.SubSpell(game, c.Opponent.Hero.Id, c.Hero.Id,
                "Decimation_Secondary_Heal_FX:3a808d952a32c00498f36c041f42e798"))
                new HealTask(5, EntityType.HERO).Process(game, c, source, null);
        }

        private static void KronxReanimation(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            using (DragonsModules.SubSpell(game, source.Id, new List<int>(),
                "Reanimation_OverrideSpawn_FX:c58125b61431f974aadff07ac2eada4d"))
                DragonsModules.SummonMinion(game, c, source, "DRG_099t2t", 1);
        }

        private static void KronxDomination(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var buff = Cards.FromId("DRG_099t3e");
            var minions = c.BoardZone.Interactable.Where(m => m != source && !m.IsDead).ToArray();
            var fxTargets = minions.Length > 0 ? minions.Select(m => m.Id).ToList() : new List<int> { source.Id };
            using (DragonsModules.SubSpell(game, source.Id, fxTargets,
                "Domination_FX:e869d49a23d66e040925280509303402"))
            {
                foreach (var minion in minions)
                    Generic.AddEnchantmentBlock(game, buff, source as IPlayable ?? c.Hero, minion);
            }
        }

        private static void KronxAnnihilation(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var targets = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != source && !m.IsDead)
                .ToArray();
            if (targets.Length == 0)
            {
                using (DragonsModules.SubSpell(game, source.Id, source.Id,
                    "Annihilation_AE_NoTargets_FX:2f5c2eae5132d0341bca62d0252b2257")) { }
                return;
            }
            using (DragonsModules.SubSpell(game, source.Id, targets.Select(m => m.Id).ToList(),
                "Annihilation_AE_FX:805d3d771e0f834479d640f41c4290ae"))
            {
                foreach (var minion in targets)
                    Generic.DamageCharFunc(source as IPlayable ?? c.Hero, minion, 5, false);
            }
        }
    }
}
