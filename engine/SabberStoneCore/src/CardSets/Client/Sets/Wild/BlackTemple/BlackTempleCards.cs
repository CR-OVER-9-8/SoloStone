using System;
using SabberStoneCore.Actions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild.BlackTemple
{
    /// <summary>
    /// Ashes of Outland (BT, Set 1414) and Demon Hunter Initiate (DHI, Set 1463) Wild Wave 7 card modules.
    /// Registered via WildModules so they never enter StandardSets or legacy random pools.
    /// </summary>
    internal static class BlackTempleCards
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

            BtDemonHunterCards.Apply(Register);
            BtPaladinCards.Apply(Register);
            BtDruidCards.Apply(Register);
            BtHunterCards.Apply(Register);
            BtMageCards.Apply(Register);
            BtPriestCards.Apply(Register);
            BtRogueCards.Apply(Register);
            BtShamanCards.Apply(Register);
            BtWarlockCards.Apply(Register);
            BtWarriorCards.Apply(Register);
            BtNeutralCardsA.Apply(Register);
            BtNeutralCardsB.Apply(Register);
            BtPrimesCards.Apply(Register);
            BtLegendariesA.Apply(Register);
            BtLegendariesB.Apply(Register);
        }

        internal static void ConfigureEnchant(Card card, IEffect effect, bool oneTurn = false) =>
            card.Power = new Power { Enchant = new Enchant(effect) { IsOneTurnEffect = oneTurn } };

        internal static void ConfigureEnchant(Card card, bool oneTurn, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = oneTurn } };

        // Forced combat keeps normal attack allowance and events, but the swing must not eat the turn's option
        // counter; the pre-attack phase is skipped so summoned, exhausted or awakening minions can still attack.
        internal static void ForceAttack(Game game, Minion attacker, ICharacter defender)
        {
            var context = game.CurrentEventData;
            var owner = attacker.Controller;
            int before = owner.NumOptionsPlayedThisTurn;
            Generic.AttackBlock(owner, attacker, defender, true, false);
            owner.NumOptionsPlayedThisTurn = before;
            game.CurrentEventData = context;
        }

        internal static void ConfigureSummonSpell(Card card, ISimpleTask task)
        {
            card.SetPlayRequirements(new System.Collections.Generic.Dictionary<Enums.PlayReq, int> {
                { Enums.PlayReq.REQ_NUM_MINION_SLOTS, 1 }
            });
            card.Power = new Power { PowerTask = task };
        }
    }
}
