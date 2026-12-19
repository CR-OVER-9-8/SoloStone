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
    /// Descent of Dragons (DRG) Priest cards (10 cards; DRG_660 Galakrond lives in GalakrondCards).
    /// </summary>
    internal static class DrgPriestCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // Murozond the Infinite — Battlecry: Play all cards your opponent played last turn.
            Register(55438, "DRG_090", card =>
            {
                card.ConsumesHistory = true;
                Power.RegisterEffectIndex(card.AssetId, 1);
                card.Power = new Power { PowerTask = new CustomTask(MurozondReplay) };
            });

            // Time Rip — Destroy a minion. Invoke Galakrond.
            Register(55245, "DRG_246", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new DestroyTask(EntityType.TARGET),
                        new CustomTask(InvokeOnce))
                };
            });

            // Fate Weaver — Battlecry: If you've Invoked twice, reduce the Cost of cards in your hand by (1).
            Register(54871, "DRG_300", card =>
            {
                card.PoweredUpWhen(GalakrondRules.HasInvokedTwice);
                card.Power = new Power { PowerTask = new CustomTask(FateWeaver) };
            });
            Register(57516, "DRG_300e", card => DragonsModules.ConfigureEnchant(card, Effects.ReduceCost(1)));

            // Whispers of EVIL — Add a Lackey to your hand.
            Register(54872, "DRG_301", card => card.Power = new Power { PowerTask = new AddLackeyTask(1) });

            // Grave Rune — Give a minion Deathrattle: Summon 2 copies of this.
            Register(54873, "DRG_302", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new AddEnchantmentTask("DRG_302e", EntityType.TARGET) };
            });
            Register(55938, "DRG_302e", card => card.Power = new Power
            {
                DeathrattleTask = new CopyTask(EntityType.SOURCE, Zone.PLAY, 2)
            });

            // Disciple of Galakrond — Battlecry: Invoke Galakrond.
            Register(54874, "DRG_303", card => card.Power = new Power { PowerTask = new CustomTask(InvokeOnce) });

            // Chronobreaker — Deathrattle: If you're holding a Dragon, deal 3 damage to all enemy minions.
            Register(54876, "DRG_304", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(Chronobreaker)
            });

            // Envoy of Lazul — Battlecry: Look at 3 cards. Guess which one is in your opponent's hand to get a copy of it.
            Register(54887, "DRG_306", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/DRG_306/v1",
                    new DiscoverThenContinueTask(EnvoyOffers),
                    new CustomTask(EnvoyResolve))
            });

            // Breath of the Infinite — Deal $2 damage to all minions. If you're holding a Dragon, only damage enemies.
            Register(54898, "DRG_307", card =>
            {
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(BreathOfTheInfinite) };
            });

            // Mindflayer Kaahrj — Battlecry: Choose an enemy minion. Deathrattle: Summon a new copy of it.
            Register(54917, "DRG_308", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(MindflayerBattlecry) };
            });
            Register(56160, "DRG_308e", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(MindflayerDeathrattle)
            });
        }

        private static void InvokeOnce(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 1);

        private static void MurozondReplay(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var history = game.HistoryFacts.Query;
            var plays = history.Plays(history.PreviousTurnOf(c.Opponent.Id))
                .Where(f => f.ControllerId == c.Opponent.Id && f.DefinitionKnown)
                .ToArray();
            if (plays.Length > 0)
            {
                using (DragonsModules.SubSpell(game, source.Id, source.Id,
                    "Murozond_YoggSaron_Intro_FX:8538a641470e384488c40c657a5d99eb")) { }
            }
            foreach (var fact in plays)
            {
                if (game.State != State.RUNNING) break;
                var card = fact.Definition.ReadDefinition();
                if (card == null) continue;
                AutoPlayRules.Play(Entity.FromCard(c, card, zone: c.SetasideZone), source);
            }
        }

        private static void FateWeaver(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!GalakrondRules.HasInvokedTwice(c)) return;
            var enchant = Cards.FromId("DRG_300e");
            foreach (var cardInHand in c.HandZone.ToArray())
                Generic.AddEnchantmentBlock(game, enchant, (IPlayable)source, cardInHand);
        }

        private static void Chronobreaker(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is IPlayable holder) || !LegacyPoweredUpRules.HoldingDragon(holder)) return;
            new DamageTask(3, EntityType.OP_MINIONS).Process(game, c, source, null, stack);
        }

        private static Card[] EnvoyOffers(Game game, Controller c, IEntity source, TaskStack stack)
        {
            var hand = c.Opponent.HandZone.ToArray();
            if (hand.Length == 0) return Array.Empty<Card>();
            var real = hand.Length == 1 ? hand[0] : hand[game.Random.Next(hand.Length)];
            if (hand.Length > 1) game.OnRandomHappened(true);
            var realCard = real.Card;

            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, c).ClassAndNeutral(c.Opponent.HeroClass)
                .Where(x => !x.IsSameCardAs(realCard))
                .ToList();
            var handIdentities = new HashSet<int>(hand.Select(h => h.Card.Identity));
            var preferred = pool.Where(x => !handIdentities.Contains(x.Identity)).ToList();
            if (preferred.Count >= 2) pool = preferred;
            var decoys = new List<Card>(2);
            while (decoys.Count < 2 && pool.Count > 0)
            {
                int idx = pool.Count == 1 ? 0 : game.Random.Next(pool.Count);
                if (pool.Count > 1) game.OnRandomHappened(true);
                decoys.Add(pool[idx]);
                pool.RemoveAt(idx);
            }

            var offers = new List<Card> { realCard };
            offers.AddRange(decoys);
            for (int i = offers.Count - 1; i > 0; i--)
            {
                int j = game.Random.Next(i + 1);
                (offers[i], offers[j]) = (offers[j], offers[i]);
            }
            if (offers.Count > 1) game.OnRandomHappened(true);
            return offers.ToArray();
        }

        private static void EnvoyResolve(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen?.Card == null) return;
            if (!c.Opponent.HandZone.Any(h => h.Card.IsSameCardAs(chosen.Card))) return;
            DragonsModules.AddCardToHand(c, source, chosen.Card);
        }

        private static void BreathOfTheInfinite(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            bool dragon = source is IPlayable spell && LegacyPoweredUpRules.HoldingDragon(spell);
            var task = dragon
                ? new DamageTask(2, EntityType.OP_MINIONS, spellDmg: true)
                : new DamageTask(2, EntityType.ALLMINIONS, spellDmg: true);
            task.Process(game, c, source, target, stack);
        }

        private static void MindflayerBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion chosen) || chosen.IsDead) return;
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_308e"), (IPlayable)source, source,
                chosen.Card.AssetId, capturedCard: chosen.Card);
        }

        private static void MindflayerDeathrattle(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var card = (target as Enchantment)?.CapturedCard;
            if (card == null || c.BoardZone.IsFull) return;
            var copy = (Minion)Entity.FromCard(c, card);
            Generic.SummonBlock(game, copy, -1, source);
        }
    }
}