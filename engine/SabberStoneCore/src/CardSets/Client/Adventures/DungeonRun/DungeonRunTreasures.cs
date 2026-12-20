using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.DungeonRun
{
    // Dungeon Run's passive treasures (https://hearthstone.wiki.gg/wiki/Dungeon_Run): a run's loadout, set aside at the start
    // of each fight and resolved as Start of Game after the mulligans (GameConfig.PlayerNLoadout). The cost treasures are
    // persistent hand-and-deck auras on the set-aside treasure, so cards that arrive later (drawn, generated, returned) are
    // adjusted too (#376). The board-wide ones (Captured Flag, Cloak of Invisibility) are the client's player enchantments
    // (an aura, a summon trigger); Battle Totem and Totem of the Dead, which have no enchantment card, keep their aura on
    // the set-aside treasure itself.
    internal static class DungeonRunTreasures
    {
        private const string PlayerEnchantFlag = "LOOTA_828e2", PlayerEnchantCloak = "LOOTA_832e2";

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // Battle Totem: Your Battlecries trigger twice. Totem of the Dead: Your Deathrattles trigger twice.
            register(47300, "LOOTA_846", card => OwnAura(card, GameTag.EXTRA_BATTLECRIES_BASE));
            register(47299, "LOOTA_845", card => OwnAura(card, GameTag.EXTRA_DEATHRATTLES_BASE));

            // Captured Flag: Your minions have +1/+1 (the player enchantment's aura, minions in play).
            register(46439, "LOOTA_828", card => Passive(card, s => PlayerEnchant(s, PlayerEnchantFlag)));
            register(47622, PlayerEnchantFlag, card => {
                card.Power = new Power { Aura = new Aura(AuraType.BOARD, "LOOTA_828e") };
                DungeonRunCards.Plain(card);
            });
            register(46438, "LOOTA_828e", card => Enchantment(card, Effects.AttackHealth_N(1)));

            // Cloak of Invisibility: Your minions have permanent Stealth (minions only: its spells were fixed in patch 11.0).
            register(47020, "LOOTA_832", card => Passive(card, s => PlayerEnchant(s, PlayerEnchantCloak)));
            // The player enchantment is a continuous friendly-board Stealth aura, like Captured Flag's shape: minions that
            // arrive later (a transform's result) are covered too, and a minion stolen to the other board loses the Stealth
            // with the board it left (#552).
            register(47623, PlayerEnchantCloak, card => {
                card.Power = new Power { Aura = new Aura(AuraType.BOARD, Effects.StealthAuraEff) };
                PermanentStealthRules.Mark(card);
                DungeonRunCards.Plain(card);
            });
            register(47019, "LOOTA_832e", card => Enchantment(card, Effects.StealthEff));

            // Crystal Gem: Start with an extra Mana Crystal (an empty one; the first turn fills it with the turn's own).
            register(46407, "LOOTA_801", card => Passive(card, s => Generic.ChangeManaCrystal(s.Controller, 1, true)));

            // Glyph of Warding: enemy minions cost (1) more — a persistent aura over the opponent's hand and deck,
            // so enemy minions drawn, generated or returned later cost (1) more too (#376).
            register(46925, "LOOTA_831", card => CostAura(card, Effects.AddCost(1), SelfCondition.IsMinion, opponent: true));
            register(46926, "LOOTA_831e", card => Enchantment(card, Effects.AddCost(1)));

            // Grommash's Armguards: your weapons cost (1), also the ones drawn, generated or returned later (#376).
            register(46923, "LOOTA_818", card => CostAura(card, Effects.SetCost(1), SelfCondition.IsWeapon));
            register(46924, "LOOTA_818e", card => Enchantment(card, Effects.SetCost(1)));

            // Justicar's Ring: Your Hero Power is upgraded and costs (1) (Genn's Worgen shape: the class power upgrades, then
            // the current power costs (1)).
            register(46408, "LOOTA_802", card => Passive(card, JusticarsRing));
            register(47443, "LOOTA_802e", card => Enchantment(card, Effects.SetCost(1)));

            // Khadgar's Scrying Orb: your spells cost (1) less — a persistent hand-and-deck aura, so spells drawn,
            // generated or returned later are discounted too, not only the ones present at the start (#376).
            register(46428, "LOOTA_824", card => CostAura(card, Effects.AddCost(-1), SelfCondition.IsSpell));
            register(46427, "LOOTA_824e", card => Enchantment(card, Effects.AddCost(-1)));

            // Mysterious Tome: At the start of the game, play 3 random Secrets (distinct ones, of any class).
            register(47021, "LOOTA_833", card => Passive(card, MysteriousTome));

            // Potion of Vitality: Double your starting Health (maximum Health too).
            register(46405, "LOOTA_800", card => Passive(card, s => s.Controller.Hero.BaseHealth *= 2));

            // Robe of the Magi: Spell Damage +3 (the player's own Spell Damage).
            register(46430, "LOOTA_825", card => Passive(card, s => PlayerEnchant(s, "LOOTA_825e")));
            register(46429, "LOOTA_825e", card => Enchantment(card, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 3)));

            // Scepter of Summoning: your minions that cost (5) or more cost (5), whenever they arrive (#376).
            register(46410, "LOOTA_803", card => CostAura(card, new Effect(GameTag.COST, EffectOperator.CAP, 5),
                SelfCondition.IsMinion));
            register(46409, "LOOTA_803e", card => Enchantment(card, Effects.SetCost(5)));

            // Small Backpacks: At the start of the game, draw 2 cards.
            register(46411, "LOOTA_804", card => Passive(card, s => { Generic.Draw(s.Controller); Generic.Draw(s.Controller); }));
        }

        // A passive treasure: no card effect of its own, a Start of Game effect from the loadout.
        private static void Passive(Card card, Action<IPlayable> effect)
        {
            card.Power = new Power();
            StartOfGameRules.Declare(card, effect);
            DungeonRunCards.Plain(card);
        }

        private static void OwnAura(Card card, GameTag tag)
        {
            Passive(card, s => s.Card.Power.Aura.Activate(s));
            card.Power.Aura = new Aura(AuraType.CONTROLLER, new Effect(tag, EffectOperator.SET, 1));
        }

        private static void PlayerEnchant(IPlayable source, string id) =>
            Generic.AddEnchantmentBlock(source.Game, Cards.FromId(id), source, source.Controller);

        private static void CostAura(Card card, IEffect effect, SelfCondition which, bool opponent = false)
        {
            Passive(card, s => s.Card.Power.Aura.Activate(s));
            card.Power.Aura = new Aura(opponent ? AuraType.OP_HAND_AND_DECK : AuraType.HAND_AND_DECK,
                effect) { Condition = which };
        }

        // The basic powers the client's data gives no upgrade for (tag 1086) map like Justicar Trueheart's.
        private static readonly Dictionary<string, string> Upgrades = new Dictionary<string, string> {
            { "HERO_01bp", "AT_132_WARRIOR" }, { "HERO_08bp", "AT_132_MAGE" }
        };

        private static void JusticarsRing(IPlayable source)
        {
            var c = source.Controller;
            var power = c.Hero.HeroPower;
            int upgradeDbf = power.Card[(GameTag)1086];
            Card upgraded = upgradeDbf != 0 ? Cards.FromAssetId(upgradeDbf)
                : Upgrades.TryGetValue(power.Card.Id, out string id) ? Cards.FromId(id) : null;
            if (upgraded != null)
                new ReplaceHeroPower(upgraded).Process(c.Game, c, source, null);
            Generic.AddEnchantmentBlock(c.Game, Cards.FromId("LOOTA_802e"), source, c.Hero.HeroPower);
        }

        internal static bool IsTomeSecret(Card card) =>
            card.IsSecret && card.Collectible && card.Implemented && !card.ExcludeFromLegacyRandomPools
            && OfflinePoolPolicy.Load().AllowsCard(card);

        private static void MysteriousTome(IPlayable source)
        {
            var c = source.Controller; var game = c.Game;
            // One entry per card: a Secret and its reprint are one card (the first printing by id stands for both).
            var pool = Cards.All.Where(IsTomeSecret)
                .GroupBy(card => card, CardIdentity.Comparer).Select(group => group.Select(card => card.Id).OrderBy(id => id, StringComparer.Ordinal).First())
                .OrderBy(id => id, StringComparer.Ordinal).ToList();
            for (int i = 0; i < 3 && pool.Count > 0 && !c.SecretZone.IsFull; i++)
            {
                var candidates = pool.Where(id => c.SecretZone.All(s => !s.Card.IsSameCardAs(Cards.FromId(id)))).ToList();
                if (candidates.Count == 0) break;
                string pick = candidates[DungeonRunCards.Pick(game, candidates.Count)];
                var secret = (Spell)Entity.FromCard(c, Cards.FromId(pick));
                secret.Power.Trigger?.Activate(secret);
                c.SecretZone.Add(secret);
            }
        }

        private static void Enchantment(Card card, params IEffect[] effects)
        {
            card.Power = new Power { Enchant = new Enchant(effects) };
            DungeonRunCards.Plain(card);
        }
    }
}
