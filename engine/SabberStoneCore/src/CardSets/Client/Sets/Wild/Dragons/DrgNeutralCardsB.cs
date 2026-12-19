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

namespace SabberStoneCore.CardSets.Client.Sets.Wild.Dragons
{
    /// <summary>
    /// Descent of Dragons (DRG) Neutral cards B (20 cards: DRG_076 through DRG_403; DRG_099 Kronx lives in GalakrondCards).
    /// </summary>
    internal static class DrgNeutralCardsB
    {
        private const int ChromaticEggPayloadKey = 55454;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null) => register(dbfId, id, configure);

            // Faceless Corruptor — Rush. Battlecry: Transform one of your minions into a copy of this.
            Register(55426, "DRG_076", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
                    { PlayReq.REQ_FRIENDLY_TARGET, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_NONSELF_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(FacelessCorruptor) };
            });

            // Utgarde Grapplesniper — Battlecry: Both players draw a card. If it's a Dragon, summon it.
            Register(55427, "DRG_077", card => card.Power = new Power { PowerTask = new CustomTask(UtgardeGrapplesniper) });

            // Depth Charge — At the start of your turn, deal 5 damage to ALL minions.
            Register(55428, "DRG_078", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new DamageTask(5, EntityType.ALLMINIONS)
                }
            });

            // Evasive Wyrm — shares CORE_DRG_079 implementation verbatim.
            Register(55429, "DRG_079", EvasiveWyrm.Configure);

            // Scalerider — Battlecry: If you're holding a Dragon, deal 2 damage.
            Register(55431, "DRG_081", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE_AND_DRAGON_IN_HAND, 0 }
                });
                card.PoweredUpWhen(LegacyPoweredUpRules.HoldingDragon);
                card.Power = new Power { PowerTask = new CustomTask(ScaleriderBattlecry) };
            });

            // Kobold Stickyfinger — Battlecry: Steal your opponent's weapon.
            Register(55432, "DRG_082", card => card.Power = new Power { PowerTask = new CustomTask(StealOpponentWeapon) });

            // Tentacled Menace — Battlecry: Each player draws a card. Swap their Costs.
            Register(55466, "DRG_084", card => card.Power = new Power { PowerTask = new CustomTask(TentacledMenace) });
            Register(55468, "DRG_084e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.SetCost(0)) { UseScriptTag = true }
            });

            // Chromatic Egg — Battlecry: Secretly Discover a Dragon to hatch into. Deathrattle: Hatch!
            Register(55454, "DRG_086", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/DRG_086/v1",
                    new DiscoverThenContinueTask(ChromaticEggOffers),
                    new CustomTask(ChromaticEggStore)),
                DeathrattleTask = new CustomTask(ChromaticEggHatch)
            });
            Register(59721, "DRG_086e", card => card.Power = new Power { Enchant = new Enchant() });

            // Dread Raven — Has +3 Attack for each other Dread Raven you control.
            Register(55446, "DRG_088", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD,
                    p => p.Controller.BoardZone.CountInteractable(m => m != p && !m.IsDead && m.Card.Id == "DRG_088") * 3)
            });
            Register(55447, "DRG_088e", card => DragonsModules.ConfigureEnchant(card, Effects.Attack_N(3)));

            // Dragonqueen Alexstrasza — Battlecry: If your deck has no duplicates, add 2 random Dragons to your hand. They cost (0).
            Register(55441, "DRG_089", card =>
            {
                card.PoweredUpWhen(DragonsModules.IsHighlanderDeck);
                card.Power = new Power { PowerTask = new CustomTask(DragonqueenAlexstrasza) };
            });
            Register(56230, "DRG_089e", card => DragonsModules.ConfigureEnchant(card, Effects.SetCost(0)));

            // Shu'ma — At the end of your turn, fill your board with 1/1 Tentacles.
            Register(55470, "DRG_091", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(ShumaFillBoard)
                }
            });
            Register(55471, "DRG_091t");

            // Transmogrifier — Whenever you draw a card, transform it into a random Legendary minion.
            Register(55436, "DRG_092", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(TransmogrifyDrawnCard)
                }
            });

            // Twin Tyrant — Battlecry: Deal 4 damage to two random enemy minions.
            Register(54960, "DRG_213", card => card.Power = new Power { PowerTask = new CustomTask(TwinTyrant) });

            // Blazing Battlemage — vanilla 1-mana 2/2.
            Register(55161, "DRG_239");

            // Shield of Galakrond — Taunt. Battlecry: Invoke Galakrond.
            Register(55166, "DRG_242", card => card.Power = new Power { PowerTask = new CustomTask(InvokeOnce) });

            // Frizz Kindleroost — Battlecry: Reduce the Cost of Dragons in your deck by (2).
            Register(55304, "DRG_257", card => card.Power = new Power { PowerTask = new CustomTask(FrizzKindleroost) });
            Register(55307, "DRG_257e3", card => DragonsModules.ConfigureEnchant(card, Effects.ReduceCost(2)));

            // Evasive Drakonid — Taunt, Elusive (card data).
            Register(54935, "DRG_310");

            // Grizzled Wizard — Battlecry: Swap Hero Powers with your opponent until your next turn.
            Register(55975, "DRG_401", card => card.Power = new Power { PowerTask = new CustomTask(GrizzledWizardSwap) });
            Register(59801, "DRG_401d");
            Register(55976, "DRG_401e", card => card.Power = new Power
            {
                Enchant = new Enchant(),
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(GrizzledWizardRevert)
                }
            });

            // Sathrovarr — Battlecry: Choose a friendly minion. Add a copy of it to your hand, deck, and battlefield.
            Register(56189, "DRG_402", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
                    { PlayReq.REQ_FRIENDLY_TARGET, 0 },
                    { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_NONSELF_TARGET, 0 }
                });
                card.Power = new Power { PowerTask = new CustomTask(SathrovarrBattlecry) };
            });

            // Wild sets a fixed cost. Core's separate registration adds two.
            Register(56226, "DRG_403", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => CostRules.AddNextHeroPowerRule(c.Opponent, setCost: 3))
            });
        }

        private static void InvokeOnce(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack) =>
            GalakrondRules.Invoke(game, c, source, 1);

        private static void FacelessCorruptor(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (source is Minion self && target is Minion friendly && friendly != self && friendly.Zone == c.BoardZone)
                new TransformCopyTask().ProcessBoardState(game, c, friendly, self, preserveBoardState: true);
        }

        private static void UtgardeGrapplesniper(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            DrawAndSummonIfDragon(game, c, source);
            DrawAndSummonIfDragon(game, c.Opponent, source);
        }

        private static void DrawAndSummonIfDragon(Game game, Controller owner, IEntity source)
        {
            var drawn = Generic.Draw(owner);
            if (drawn is Minion dragon && dragon.Zone == owner.HandZone && dragon.IsRace(Race.DRAGON) && !owner.BoardZone.IsFull)
            {
                owner.HandZone.Remove(dragon);
                Generic.SummonBlock(game, dragon, -1, source);
            }
        }

        private static void ScaleriderBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (target is ICharacter ch && LegacyPoweredUpRules.HoldingDragon((IPlayable)source))
                Generic.DamageCharFunc((IPlayable)source, ch, 2, false);
        }

        private static void StealOpponentWeapon(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var stolen = c.Opponent.Hero.Weapon;
            if (stolen == null) return;
            // Transfer the live weapon without firing its Deathrattle or stripping enchantments.
            c.Opponent.Hero.Weapon = null;
            c.Opponent.Hero.EquippedWeapon = 0;
            stolen.Controller = c;
            stolen[GameTag.CONTROLLER] = c.PlayerId;
            c.Hero.AddWeapon(stolen);
        }

        private static void TentacledMenace(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var mine = Generic.Draw(c);
            var theirs = Generic.Draw(c.Opponent);
            if (mine == null || theirs == null) return;
            if (mine.Zone != c.HandZone || theirs.Zone != c.Opponent.HandZone) return;
            int myCost = mine.Cost;
            int theirCost = theirs.Cost;
            var ench = Cards.FromId("DRG_084e");
            Generic.AddEnchantmentBlock(game, ench, (IPlayable)source, mine, theirCost);
            Generic.AddEnchantmentBlock(game, ench, (IPlayable)source, theirs, myCost);
        }

        private static Card[] ChromaticEggOffers(Game game, Controller c, IEntity s, TaskStack stack)
        {
            var pool = Cards.RandomPool(game, PoolDestination.Summon, s, c)
                .ClassAndNeutral(c.HeroClass)
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.DRAGON))
                .ToArray();
            if (pool.Length == 0) return Array.Empty<Card>();
            if (pool.Length > 3) game.OnRandomHappened(true);
            return pool.ChooseNElements(Math.Min(3, pool.Length), game.Random).ToArray();
        }

        private static void ChromaticEggStore(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var chosen = stack?.Playables?.FirstOrDefault();
            if (chosen == null || !(source is Minion egg)) return;
            PayloadRules.StoreCard(egg, ChromaticEggPayloadKey, chosen.Card, PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
            Generic.AddEnchantmentBlock(game, Cards.FromId("DRG_086e"), egg, egg);
        }

        private static void ChromaticEggHatch(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(source is IPlayable egg)) return;
            var stored = PayloadRules.Entries(egg, ChromaticEggPayloadKey);
            foreach (var entry in stored)
            {
                if (!c.BoardZone.IsFull)
                {
                    var dragon = (Minion)Entity.FromCard(c, entry.Card);
                    Generic.SummonBlock(game, dragon, -1, source);
                }
            }
        }

        private static void DragonqueenAlexstrasza(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!DragonsModules.IsHighlanderDeck((IPlayable)source)) return;
            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, c).All
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.DRAGON) && card.Id != "DRG_089")
                .ToArray();
            var discount = Cards.FromId("DRG_089e");
            for (int i = 0; i < 2 && !c.HandZone.IsFull && pool.Length > 0; i++)
            {
                var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
                if (pool.Length > 1) game.OnRandomHappened(true);
                var added = DragonsModules.AddCardToHand(c, source, pick);
                if (added != null && added.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(game, discount, (IPlayable)source, added);
            }
        }

        private static void ShumaFillBoard(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            while (!c.BoardZone.IsFull)
                DragonsModules.SummonMinion(game, c, source, "DRG_091t", 1);
        }

        private static void TransmogrifyDrawnCard(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var drawn = target ?? game.CurrentEventData?.EventSource as IPlayable;
            if (drawn == null || drawn.Zone != c.HandZone) return;
            var pool = Cards.RandomPool(game, PoolDestination.Hand, source, c).All
                .Where(card => card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY)
                .ToArray();
            if (pool.Length == 0) return;
            var pick = pool.Length == 1 ? pool[0] : pool[game.Random.Next(pool.Length)];
            if (pool.Length > 1) game.OnRandomHappened(true);
            Generic.ChangeEntityBlock(c, drawn, pick, true);
        }

        private static void TwinTyrant(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var candidates = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.ToBeDestroyed).ToList();
            var victims = new List<Minion>(2);
            for (int i = 0; i < 2 && candidates.Count > 0; i++)
            {
                int idx = candidates.Count == 1 ? 0 : game.Random.Next(candidates.Count);
                if (candidates.Count > 1) game.OnRandomHappened(true);
                victims.Add(candidates[idx]);
                candidates.RemoveAt(idx);
            }
            if (victims.Count == 0) return;
            using (DragonsModules.SubSpell(game, source.Id, victims.Select(v => v.Id).ToList(),
                "ReuseFX_Missile_Ice_Snowball_Medium_Super:d5fad6e8b721b1c4981a52b26f546955"))
            {
                foreach (var victim in victims)
                    Generic.DamageCharFunc((IPlayable)source, victim, 4, false);
            }
        }

        private static void FrizzKindleroost(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            var discount = Cards.FromId("DRG_257e3");
            foreach (var card in c.DeckZone.OfType<Minion>())
            {
                if (card.IsRace(Race.DRAGON))
                    Generic.AddEnchantmentBlock(game, discount, (IPlayable)source, card);
            }
        }

        private static void GrizzledWizardSwap(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            SwapHeroPowers(c, c.Opponent);
            var ench = Enchantment.GetInstance(c, (IPlayable)source, c, Cards.FromId("DRG_401e"));
            Cards.FromId("DRG_401e").Power.Trigger?.Activate(ench);
        }

        private static void GrizzledWizardRevert(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            SwapHeroPowers(c, c.Opponent);
            if (source is Enchantment ench) ench.Remove();
        }

        private static void SwapHeroPowers(Controller a, Controller b)
        {
            var hpA = a.Hero.HeroPower;
            var hpB = b.Hero.HeroPower;
            if (hpA == null || hpB == null) return;
            BasicHeroPowerRules.DetachPower(hpA);
            BasicHeroPowerRules.DetachPower(hpB);
            BasicHeroPowerRules.DetachPowerAuras(hpA);
            BasicHeroPowerRules.DetachPowerAuras(hpB);
            hpA.Controller = b;
            hpA[GameTag.CONTROLLER] = b.PlayerId;
            hpB.Controller = a;
            hpB[GameTag.CONTROLLER] = a.PlayerId;
            a.Hero.HeroPower = hpB;
            b.Hero.HeroPower = hpA;
            BasicHeroPowerRules.EnrollPowerAuras(a, hpB);
            BasicHeroPowerRules.EnrollPowerAuras(b, hpA);
        }

        private static void SathrovarrBattlecry(Game game, Controller c, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion friendly) || friendly == source) return;
            using (DragonsModules.SubSpell(game, source.Id, friendly.Id,
                "Sathrovarr_Initial_Missile_FX:51cbf380097c75a47add6cf1c139b541")) { }
            if (!c.HandZone.IsFull)
            {
                using (DragonsModules.SubSpell(game, friendly.Id, new List<int>(),
                    "Sathrovarr_SpawnToHand:b70c4cf4d8055d84681117165357bb5e"))
                    DragonsModules.AddCardToHand(c, source, friendly.Card);
            }
            if (!c.DeckZone.IsFull)
            {
                var deckCopy = Entity.FromCard(c, friendly.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
                Generic.ShuffleIntoDeck(c, source, deckCopy, revealGenerated: true,
                    shufflePrefab: "Sathrovarr_SpawnToDeck_FX:7a6bb1b985a5fab438e3cc65be215cfa",
                    shuffleSourceId: friendly.Id);
            }
            if (!c.BoardZone.IsFull)
            {
                using (DragonsModules.SubSpell(game, friendly.Id, new List<int>(),
                    "Sathrovarr_OverrideSpawn:9d08d8eb711ca2c4cbf78ff26e04446f"))
                    DragonsModules.SummonExactCopy(game, c, source, friendly);
            }
        }
    }
}
