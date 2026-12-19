using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    /// <summary>
    /// Descent of Dragons (DRG) Warrior cards (10 cards; DRG_650 Galakrond lives in GalakrondCards).
    /// </summary>
    internal static class DrgWarriorCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // Scion of Ruin — Rush. Battlecry: If you've Invoked twice, summon 2 copies of this.
            Register(55000, "DRG_019", card =>
            {
                card.PoweredUpWhen(GalakrondRules.HasInvokedTwice);
                card.Power = new Power { PowerTask = new CustomTask(ScionOfRuin) };
            });

            // EVIL Quartermaster — Battlecry: Add a Lackey to your hand. Gain 3 Armor.
            Register(55001, "DRG_020", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(new AddLackeyTask(1), new ArmorTask(3))
            });

            // Ritual Chopper — Battlecry: Invoke Galakrond.
            Register(55002, "DRG_021", card => card.Power = new Power { PowerTask = new CustomTask(InvokeOnce) });

            // Ramming Speed — Force a minion to attack one of its neighbors.
            Register(55003, "DRG_022", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(RammingSpeed) };
            });

            // Skybarge — After you summon a Pirate, deal 2 damage to a random enemy.
            Register(55004, "DRG_023", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_SUMMON)
                {
                    TriggerSource = TriggerSource.MINIONS_EXCEPT_SELF,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.PIRATE)),
                    SingleTask = new CustomTask(SkybargeShot)
                }
            });

            // Sky Raider — shares CORE_DRG_024 implementation verbatim.
            Register(55005, "DRG_024", SkyRaider.Configure);

            // Ancharrr — After your hero attacks, draw a Pirate from your deck.
            Register(55006, "DRG_025", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p == p.Controller.Hero),
                    SingleTask = new CustomTask(DrawPirateFromDeck)
                }
            });

            // Deathwing, Mad Aspect — Battlecry: Attack ALL other minions.
            Register(55007, "DRG_026", card => card.Power = new Power { PowerTask = new CustomTask(DeathwingMadAspect) });

            // Awaken! — Invoke Galakrond. Deal $1 damage to all minions.
            Register(55250, "DRG_249", card => card.Power = new Power
            {
                PowerTask = ComplexTask.Create(
                    new CustomTask(InvokeOnce),
                    new CustomTask(AwakenWhirlwind))
            });

            // Molten Breath — Deal $5 damage to a minion. If you're holding a Dragon, gain 5 Armor.
            Register(55935, "DRG_500", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(MoltenBreath) };
            });
        }

        private static void InvokeOnce(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 1);

        private static void AwakenWhirlwind(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            using (DragonsModules.SubSpell(game, c.Hero.Id, new List<int>(),
                "ReuseFX_AE_Physical_Whirlwind_Small_BothSides:f1722cde2625d9c4daa22eb757ed698d"))
            {
                new DamageTask(1, EntityType.ALLMINIONS, spellDmg: true).Process(game, c, source, target, stack);
            }
        }

        private static void SkybargeShot(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var targets = new List<ICharacter> { c.Opponent.Hero };
            foreach (var m in c.Opponent.BoardZone.Interactable)
                if (!m.IsDead && !m.ToBeDestroyed) targets.Add(m);
            var pick = targets.Count == 1 ? targets[0] : targets[game.Random.Next(targets.Count)];
            if (targets.Count > 1) game.OnRandomHappened(true);
            Generic.DamageCharFunc((IPlayable)source, pick, 2, false);
        }

        private static void ScionOfRuin(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is Minion self) || !GalakrondRules.HasInvokedTwice(c)) return;
            for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                DragonsModules.SummonExactCopy(game, c, source, self);
        }

        private static void RammingSpeed(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion attacker) || attacker.IsDead || attacker.Untouchable) return;
            if (attacker.Zone?.Type != Zone.PLAY) return;
            int pos = attacker.ZonePosition;
            var neighbors = new List<Minion>(2);
            foreach (var m in attacker.Controller.BoardZone.Interactable)
            {
                if (m != attacker && !m.IsDead && (m.ZonePosition == pos - 1 || m.ZonePosition == pos + 1))
                    neighbors.Add(m);
            }
            if (neighbors.Count == 0) return;
            var defender = neighbors.Count == 1 ? neighbors[0] : neighbors[game.Random.Next(neighbors.Count)];
            if (neighbors.Count > 1) game.OnRandomHappened(true);
            if (game.History)
            {
                game.PowerHistory.Add(new PowerHistoryMetaData
                {
                    Type = MetaDataType.EFFECT_SELECTION,
                    Data = defender.ZonePosition < attacker.ZonePosition ? 1 : 0,
                    Info = new List<int> { attacker.Id }
                });
            }
            new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(game, attacker.Controller, attacker, defender);
        }

        private static void DrawPirateFromDeck(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var pirates = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.PIRATE)).ToArray();
            if (pirates.Length == 0) return;
            var chosen = pirates.Length == 1 ? pirates[0] : pirates[game.Random.Next(pirates.Length)];
            if (pirates.Length > 1) game.OnRandomHappened(true);
            Generic.Draw(c, chosen);
        }

        private static void DeathwingMadAspect(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is Minion dw)) return;
            // Deathrattles can add new minions between attacks. Only the original board is eligible.
            var candidates = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != dw && !m.IsDead && !m.ToBeDestroyed).ToList();
            while (game.State == State.RUNNING && !dw.IsDead && dw.Zone == c.BoardZone && !dw.Untouchable)
            {
                candidates.RemoveAll(m => m.Zone != m.Controller.BoardZone || m.Untouchable || m.IsDead || m.ToBeDestroyed);
                if (candidates.Count == 0) break;
                int index = candidates.Count == 1 ? 0 : game.Random.Next(candidates.Count);
                if (candidates.Count > 1) game.OnRandomHappened(true);
                var victim = candidates[index];
                candidates.RemoveAt(index);
                new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(game, c, dw, victim);
                game.DeathProcessingAndAuraUpdate();
            }
        }

        private static void MoltenBreath(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            bool dragon = LegacyPoweredUpRules.HoldingDragon((IPlayable)source);
            new DamageTask(5, EntityType.TARGET, spellDmg: true).Process(game, c, source, target, stack);
            if (dragon) new ArmorTask(5).Process(game, c, source, target, stack);
        }
    }
}
