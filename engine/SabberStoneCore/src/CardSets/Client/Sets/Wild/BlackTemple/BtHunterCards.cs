using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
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
    /// Ashes of Outland (BT) Hunter cards for Wild Wave 7 (the non-legendary prints; the legendaries land
    /// with a later phase). Nagrand Slam and Imprisoned Felmaw share the forced-attack path (the pre-attack
    /// phase is skipped, like the Monster Hunt hound treasure, so freshly summoned or awakened minions still
    /// swing); Mok'Nathal Lion rides the shared payload Deathrattle capture; Helboar and Scrap Shot buff one
    /// random hand Beast through the shared BlackTemple enchantment helper.
    /// </summary>
    internal static class BtHunterCards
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

            // Nagrand Slam — Summon four 3/5 Clefthoofs that attack random enemies.
            Register(56827, "BT_163", card => BlackTempleCards.ConfigureSummonSpell(card, new CustomTask(NagrandSlam)));
            Register(57965, "BT_163t");

            // Augmented Porcupine — the CORE reprint's Deathrattle: deal this minion's Attack randomly split among all enemies.
            Register(56398, "BT_201", AugmentedPorcupine.Configure);

            // Helboar — Deathrattle: give a random Beast in your hand +1/+1.
            Register(56483, "BT_202", card => card.Power = new Power { DeathrattleTask = new CustomTask(BuffOneHandBeast) });
            Register(56487, "BT_202e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(1), Effects.Health_N(1)));

            // Pack Tactics — Secret: when a friendly minion is attacked, summon a 3/3 copy of it.
            Register(56484, "BT_203", card => card.Power = new Power { Trigger = new Trigger(TriggerType.ATTACK) {
                TriggerSource = TriggerSource.ENEMY,
                OwnerCondition = new SelfCondition(p => !p.Controller.BoardZone.IsFull
                    && p.Game.CurrentEventData?.EventTarget is Minion defender && defender.Controller == p.Controller),
                SingleTask = ComplexTask.Secret(new CustomTask(SummonPackmateCopy))
            } });
            Register(61661, "BT_203e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.SetAttack(3), Effects.SetMaxHealth(3)));

            // Scrap Shot — Deal 3 damage. Give a random Beast in your hand +3/+3.
            Register(56697, "BT_205", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }
                });
                card.Power = new Power { PowerTask = ComplexTask.Create(
                    new DamageTask(3, EntityType.TARGET, spellDmg: true),
                    new CustomTask(BuffThreeHandBeast)) };
            });
            Register(58915, "BT_205e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(3), Effects.Health_N(3)));

            // Imprisoned Felmaw — Dormant for 2 turns; when this awakens, attack a random enemy.
            Register(56482, "BT_211", card => card.Dormant = new DormantDefinition(2, null, onAwaken: new CustomTask(AwakenAndAttack)));

            // Mok'Nathal Lion — Rush; Battlecry: choose a friendly minion and gain a copy of its Deathrattle.
            Register(56694, "BT_212", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_DEATHRATTLE, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(CopyDeathrattle) };
            });
            Register(59529, "BT_212e", card => card.Power = new Power());

            // Scavenger's Ingenuity — Draw a random Beast from your deck and give it +3/+3.
            Register(56703, "BT_213", card => card.Power = new Power { PowerTask = new CustomTask(DrawAndBuffBeast) });
            Register(57621, "BT_213e", card => BlackTempleCards.ConfigureEnchant(card, false,
                Effects.Attack_N(3), Effects.Health_N(3)));
        }

        // Nagrand Slam summons the Clefthooves one at a time so every summoned instance is captured, then forces
        // each survivor against a random living enemy; retaliation can still kill a Clefthoof mid-volley.
        private static void NagrandSlam(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var summoned = new List<Minion>();
            for (int i = 0; i < 4; i++)
            {
                if (c.BoardZone.IsFull) break;
                var summonStack = new TaskStack();
                new SummonTask(card: Cards.FromId("BT_163t"), addToStack: true).Process(game, c, source, target, summonStack);
                if (summonStack.Playables == null || summonStack.Playables.Count != 1) break;
                summoned.Add((Minion)summonStack.Playables[0]);
            }
            foreach (var clefthoof in summoned)
            {
                if (clefthoof.IsDead || clefthoof.Zone != c.BoardZone) continue;
                if (!PickRandomEnemy(game, c, out var enemy)) continue;
                BlackTempleCards.ForceAttack(game, clefthoof, enemy);
            }
        }

        // One random living enemy: an Interactable minion when any is alive, the hero otherwise; both in the pool
        // means a genuinely random pick. Returns false only when nothing alive is left to attack.
        private static bool PickRandomEnemy(Game game, Controller c, out ICharacter enemy)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>().ToList();
            if (!c.Opponent.Hero.IsDead) targets.Add(c.Opponent.Hero);
            if (targets.Count == 0) { enemy = null; return false; }
            enemy = targets.Count == 1 ? targets[0] : targets[game.Random.Next(targets.Count)];
            if (targets.Count > 1) game.OnRandomHappened(true);
            return true;
        }

        // Helboar and Scrap Shot both buff one random Beast in hand; the caller names the enchantment card.
        private static void BuffRandomHandBeast(Game game, Controller c, IEntity source, string enchantmentId)
        {
            var beasts = c.HandZone.OfType<Minion>().Where(m => m.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0) return;
            var chosen = beasts.Length == 1 ? beasts[0] : beasts[game.Random.Next(beasts.Length)];
            if (beasts.Length > 1) game.OnRandomHappened(true);
            Generic.AddEnchantmentBlock(game, Cards.FromId(enchantmentId), (IPlayable)source, chosen);
        }

        private static void BuffOneHandBeast(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            BuffRandomHandBeast(game, c, source, "BT_202e");

        private static void BuffThreeHandBeast(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            BuffRandomHandBeast(game, c, source, "BT_205e");

        // Pack Tactics: the attacked friendly minion is the event's target, not the task's, so the copy reads it
        // from the current event and rides the shared summon-copy task; the Packmate enchantment then sets it to 3/3.
        private static void SummonPackmateCopy(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (c.BoardZone.IsFull) return;
            if (game.CurrentEventData?.EventTarget is not Minion defender
                || defender.Controller != c || defender.Zone != c.BoardZone || defender.IsDead) return;
            var copyStack = new TaskStack();
            new SummonCopyTask(EntityType.TARGET, addToStack: true).Process(game, c, source, defender, copyStack);
            new AddEnchantmentTask("BT_203e", EntityType.STACK).Process(game, c, source, defender, copyStack);
        }

        // Imprisoned Felmaw's awakening: one random living enemy takes the swing (the awaken task only runs unsilenced).
        private static void AwakenAndAttack(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion felmaw || felmaw.Zone != c.BoardZone || felmaw.IsDead) return;
            if (!PickRandomEnemy(game, c, out var enemy)) return;
            BlackTempleCards.ForceAttack(game, felmaw, enemy);
        }

        // Mok'Nathal Lion's Battlecry: the shared payload capture grants the chosen minion's Deathrattle through a
        // BT_212e enchantment that fires when the Lion itself dies.
        private static void CopyDeathrattle(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is not Minion lion || lion.Zone != c.BoardZone) return;
            if (target is not Minion donor || donor.Controller != c || donor.Zone != c.BoardZone) return;
            PayloadRules.GainDeathrattles(lion, donor, "BT_212e");
        }

        // Scavenger's Ingenuity: one random Beast leaves the deck; the +3/+3 only lands when the draw reaches hand.
        private static void DrawAndBuffBeast(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var beasts = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.BEAST)).ToArray();
            if (beasts.Length == 0) return;
            var chosen = beasts.Length == 1 ? beasts[0] : beasts[game.Random.Next(beasts.Length)];
            if (beasts.Length > 1) game.OnRandomHappened(true);
            var drawn = Generic.Draw(c, chosen);
            if (drawn is Minion beast && beast.Zone == c.HandZone)
                Generic.AddEnchantmentBlock(game, Cards.FromId("BT_213e"), (IPlayable)source, beast);
        }
    }
}