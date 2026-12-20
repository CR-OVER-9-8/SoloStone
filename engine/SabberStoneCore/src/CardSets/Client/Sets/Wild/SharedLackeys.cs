using System;
using System.Collections.Generic;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class SharedLackeys
    {
        internal static Power TitanicBattlecry() => new Power
        {
            InfoCardId = "ULD_616e",
            PowerTask = new AddEnchantmentTask("ULD_616e", EntityType.TARGET)
        };

        internal static Power TitanicBuff() => new Power
        {
            Enchant = new Enchant(Effects.Health_N(2), Effects.TauntEff)
        };

        // A generator can ship before the expansion that owns an individual Lackey.
        // Prefer that expansion's definition whenever it already registered the token.
        internal static void Apply(Action<int, string, Action<Card>> register, IReadOnlyDictionary<int, string> modules)
        {
            void Add(int dbf, string id, Power power, Action<Card> configure = null)
            {
                if (modules.TryGetValue(dbf, out var existing) && existing == id) return;
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    card.Power = power;
                    configure?.Invoke(card);
                });
            }

            // Sinister Deal, EVIL Totem and Livewire Lance share the seven Lackeys.
            Add(53160, "DAL_613", new Power
            {
                PowerTask = ComplexTask.Create(new RandomMinionTask(GameTag.COST, 2), new SummonTask())
            });
            Add(53163, "ULD_616", TitanicBattlecry(), card => card.SetPlayRequirements(new Dictionary<PlayReq, int>
            {
                [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                [PlayReq.REQ_MINION_TARGET] = 0,
                [PlayReq.REQ_FRIENDLY_TARGET] = 0
            }));
            Add(55642, "ULD_616e", TitanicBuff());
            Add(55378, "DRG_052", new Power { PowerTask = new DiscoverTask(DiscoverType.DRAGON) });
        }
    }
}
