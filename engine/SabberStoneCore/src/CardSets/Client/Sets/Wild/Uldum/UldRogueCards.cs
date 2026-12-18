using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class UldRogueCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Add(int dbf, string id, Power power = null, params PlayReq[] requirements)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    if (power != null) card.Power = power;
                    if (requirements.Length != 0)
                        card.SetPlayRequirements(requirements.ToDictionary(r => r, r => r == PlayReq.REQ_NUM_MINION_SLOTS ? 1 : 0));
                });
            }

            Add(54261, "ULD_186", new Power { PowerTask = Generate(CardType.MINION, x => x[GameTag.REBORN] == 1) });
            Add(53627, "ULD_231", new Power { Trigger = new Trigger(TriggerType.PLAY_CARD) {
                TriggerSource = TriggerSource.FRIENDLY, Condition = new SelfCondition(p => p.Card[GameTag.COMBO] != 0),
                SingleTask = Generate(CardType.INVALID, x => x[GameTag.COMBO] != 0)
            } });
            register(54011, "ULD_280", SahketSapper.Configure);
            Add(54015, "ULD_285", new Power { ComboTask = new AddEnchantmentTask("ULD_285e", EntityType.SOURCE) });
            Add(54028, "ULD_285e", new Power { Enchant = new Enchant(Effects.Attack_N(2)) });
            Add(54016, "ULD_286", new Power { PowerTask = new CustomTask(Shadows) },
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            var summon = new CustomTask((g, c, s, t, stack) =>
            {
                var stored = PayloadRules.Entries(s, 1).FirstOrDefault();
                if (stored != null && !c.BoardZone.IsFull)
                    Generic.Copy(c, s, stored, Zone.PLAY, preserveCapturedState: true);
            });
            Add(54017, "ULD_286t", new Power { PowerTask = summon, TopdeckTask = ComplexTask.DrawAfter(summon) });
            Add(54020, "ULD_288", new Power { PowerTask = ComplexTask.Create(
                new IncludeTask(EntityType.HAND), new FilterStackTask(new SelfCondition(x => x is Minion && x[GameTag.DEATHRATTLE] > 0)),
                new AddEnchantmentTask("ULD_288e", EntityType.STACK)) });
            Add(55631, "ULD_288e", new Power { Enchant = new Enchant(Effects.SetAttack(1), Effects.SetMaxHealth(1), Effects.SetCost(1)) });
            Add(54314, "ULD_327", new Power { PowerTask = Generate(CardType.MINION, x => true, otherClass: true) });
            Add(54317, "ULD_328", new Power { PowerTask = Generate(CardType.SPELL, x => true, otherClass: true, count: 2) });
            Add(54426, "ULD_715", new Power { PowerTask = ComplexTask.Create(
                new WeaponTask("ULD_715t"), new WeaponTask("ULD_715t", opponent: true)) });
            Add(55244, "ULD_715t");
        }

        private static ISimpleTask Generate(CardType type, Func<Card, bool> predicate, bool otherClass = false, int count = 1) =>
            new CustomTask((g, c, s, t, stack) =>
            {
                var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c);
                var choices = pool.WithoutSource(pool.All.Where(x => (type == CardType.INVALID || x.Type == type) &&
                    (!otherClass || CardClassRules.IsFromAnotherClass(x, c.HeroClass)) && predicate(x)).ToArray(), s);
                if (choices.Count == 0) return;
                for (int i = 0; i < count && !c.HandZone.IsFull; i++)
                {
                    g.OnRandomHappened(true);
                    Generic.DrawCard(c, choices[g.Random.Next(choices.Count)]);
                }
            });

        private static void Shadows(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion) || c.DeckZone.IsFull) return;
            // Only the public definition is needed for card text. The original can change forms.
            var display = Entity.FromCard(c, t.Card);
            c.SetasideZone.Add(display);
            for (int i = 0; i < 3 && !c.DeckZone.IsFull; i++)
            {
                var shadow = Entity.FromCard(c, Cards.FromId("ULD_286t"));
                PayloadRules.Store(shadow, 1, t);
                shadow[GameTag.TAG_SCRIPT_DATA_NUM_1] = display.Id;
                if (!Generic.ShuffleIntoDeck(c, s, shadow, revealGenerated: true)) c.GraveyardZone.Add(shadow);
            }
        }
    }
}
