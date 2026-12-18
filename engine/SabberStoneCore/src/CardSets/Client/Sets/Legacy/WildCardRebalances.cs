using System.Collections.Generic;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.CardSets.Client.Sets.Legacy
{
    // Retail stat, tag, and English text alignments for legacy Wild cards whose scripts were updated
    // for Monster Hunt. facts/violet-hold-2026-09.json stays frozen until regenerated with its locale
    // files, so these overrides apply in code after base rows load (matching LOOT_392 / LOOT_137).
    internal static class WildCardRebalances
    {
        internal static void Apply(Dictionary<string, Card> cards)
        {
            // Anub'arak & Nerubian token
            var at036 = cards["AT_036"];
            at036.SetPrintedCost(8);
            at036.SetPrintedRaces(Race.UNDEAD);
            at036.Text = "<b>Deathrattle:</b> Summon a 4/4 Nerubian with \"<b>Deathrattle:</b> Summon Anub'arak.\"";

            var at036t = cards["AT_036t"];
            at036t.SetPrintedRaces(Race.UNDEAD);
            at036t.SetPrintedDeathrattle();
            at036t.Text = "<b>Deathrattle:</b> Summon Anub'arak.";

            // Knight of the Wild
            cards["AT_041"].Text = "Costs (1) less for each Beast you've summoned this game.";

            // Blackwing Corruptor
            cards["BRM_034"].Text = "<b>Battlecry:</b> If you're holding a Dragon, deal 5 damage.";

            // Jade Shuriken
            cards["CFM_690"].Text = "Deal $3 damage.\n<b>Combo:</b> Summon a{1} {0} <b>Jade Golem</b>.@Deal $3 damage.\n<b>Combo:</b> Summon a <b>Jade Golem</b>.";

            // Flamestrike
            cards["CS2_032"].Text = "Deal $5 damage to all enemy minions.";

            // Tracking
            var ds1184 = cards["DS1_184"];
            ds1184.Tags[GameTag.RARITY] = (int)Rarity.RARE;
            ds1184.Text = "<b>Discover</b> a card from your deck.";

            // Mind Control Tech
            var ex1085 = cards["EX1_085"];
            ex1085.SetPrintedCost(5);
            ex1085.Text = "<b>Battlecry:</b> If your opponent has 4 or more minions, take control of one.";

            // Catrina Muerte
            var dal721 = cards["DAL_721"];
            dal721.SetPrintedCost(7);
            dal721.SetPrintedRaces(Race.UNDEAD);

            // Defender of Argus
            var ex1093 = cards["EX1_093"];
            ex1093.SetPrintedStats(3, ex1093.Health);
            ex1093.SetPrintedRaces(Race.DRAENEI);

            // Azure Drake
            var ex1284 = cards["EX1_284"];
            ex1284.SetPrintedStats(ex1284.ATK, 5);

            // Bane of Doom
            cards["EX1_320"].Text = "Deal $3 damage to_a character. If that kills it, summon a random Demon.";

            // Sorcerer's Apprentice
            cards["EX1_608"].Text = "Your spells cost (1) less (but not less than 1).";

            // Snipe
            cards["EX1_609"].Text = "<b>Secret:</b> After your opponent plays a minion, deal $6 damage to it.";

            // Reincarnate
            var fp1025 = cards["FP1_025"];
            fp1025.SetPrintedCost(1);
            fp1025.Text = "Destroy a non-Legendary minion, then return it to life with full Health.";

            // Undertaker
            cards["FP1_028"].Text = "Whenever you summon a minion with <b>Deathrattle</b>, gain +1/+1.";

            // Malorne
            cards["GVG_035"].Text = "<b>Deathrattle:</b> Go <b>Dormant</b>. Revive after 2 friendly Beasts die.";

            // Iron Juggernaut
            var gvg056 = cards["GVG_056"];
            gvg056.SetPrintedDeathrattle();
            gvg056.Text = "<b>Battlecry and Deathrattle:</b> Shuffle a Mine into your opponent\u2019s deck. When drawn, it explodes for 10 damage.";

            // Firelands Portal
            cards["KAR_076"].Text = "Deal $6 damage. Summon a random\n6-Cost minion.";

            // Kobold Illusionist
            cards["LOOT_412"].Text = "<b>Deathrattle:</b> Summon a minion from your hand. Set its stats to 1/1.";

            // Spreading Madness
            cards["OG_116"].Text = "Deal $13 damage randomly split among ALL characters.";

            // Addled Grizzly
            var og313 = cards["OG_313"];
            og313.SetPrintedStats(og313.ATK, 3);
            og313.SetPrintedCost(2);
            og313.Text = "After you summon a Beast, give it +1/+1.";

            // Open the Waygate (Time Warp UNG_028t is rewritten by LostCityQuestRewards)
            var ung028 = cards["UNG_028"];
            ung028.Tags[GameTag.QUEST_PROGRESS_TOTAL] = 8;
            ung028.Text = "[x]<b>Quest:</b> Cast 8 spells that\ndidn't start in your deck.\n<b>Reward:</b> Time Warp.";

            // Obsidian Shard
            cards["UNG_061"].Text = "Costs (1) less for each non-Rogue class card you've added to your hand this game.";

            // Unite the Murlocs
            var ung942 = cards["UNG_942"];
            ung942.Tags[GameTag.QUEST_PROGRESS_TOTAL] = 8;
            ung942.Text = "[x]<b>Quest:</b> Summon\n8 Murlocs.\n<b>Reward:</b> Megafin.";

            // Meteor
            cards["UNG_955"].Text = "Deal $15 damage to a minion and $4 damage to adjacent ones.";
        }
    }
}
