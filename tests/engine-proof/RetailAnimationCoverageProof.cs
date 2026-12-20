using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Every row added or upgraded for retail animation coverage (2024-2026 retail XML traces) must fire from its real
// runtime block: each check below drives the card's actual implementation and asserts the pinned retail prefab inside
// the matching history block (block type, effect index, sub-option and trigger keyword). Rows whose retail key the
// engine can never open (never-emitted trigger keywords, combat-only damage, Armor outside the Warchief site) stay
// out of the table instead of being added dead.
internal static class RetailAnimationCoverageProof
{
    [GroupProof("retail-animation-coverage")]
    internal static void Run()
    {
        UpgradedPowerDamage();
        PowerSummonCues();
        DeathrattleSummonCues();
        HandEntryCues();
        DeathrattleHandEntries();
        DrawCues();
        BoardBuffCues();
        SourcePolicyUpgrades();
        Console.WriteLine("PASS retail animation coverage: every upgraded and added recipe fires from its real block");
    }

    private static void Verify(bool condition, string message) => Core2026Proof.Check(condition, "Retail coverage: " + message);

    // The retail prefab a resolved cue carried, matched inside the block with the exact recipe key fields.
    private static PowerHistorySubSpellStart Cue(Game g, string card, string prefab, BlockType block = BlockType.POWER,
        int subOption = -1, int keyword = 0, int effectIndex = 0)
    {
        PowerHistorySubSpellStart hit = null;
        var blocks = new Stack<PowerHistoryBlockStart>();
        foreach (var entry in g.PowerHistory.Full)
        {
            if (entry is PowerHistoryBlockStart start) blocks.Push(start);
            else if (entry is PowerHistoryBlockEnd) { if (blocks.Count > 0) blocks.Pop(); }
            else if (entry is PowerHistorySubSpellStart cue && blocks.TryPeek(out var current)
                && current.BlockType == block && current.EffectIndex.GetValueOrDefault() == effectIndex
                && current.Index == subOption && current.TriggerKeyword.GetValueOrDefault() == keyword)
            {
                string effectCard = string.IsNullOrEmpty(current.EffectCardId)
                    ? g.IdEntityDic[current.Source].Card.Id : current.EffectCardId;
                if (effectCard == card && cue.SpellPrefabGuid == prefab) { hit = cue; break; }
            }
        }
        Verify(hit != null, card + " fired " + prefab + " inside its " + block + " block (keyword " + keyword
            + ", effect index " + effectIndex + ", sub-option " + subOption + ")");
        return hit;
    }

    // 2025+ retail mismatches: cards whose generic placeholder prefab is replaced by their authored retail one.
    // (Upgraded rows asserted by tests/native-match/ModernSubSpellHistory.cs keep their pinned 37.x recipes here.)
    private static void UpgradedPowerDamage()
    {
        // BE_223 (no resolved targets, from the hero) and BE_258 (one cue per split hit).
        var game = New("BE_223"); var player = game.Player1;
        Play(game, player, "BE_223");
        Cue(game, "BE_223", "ReuseFX_Shadow_Missile_Beam_Small_Super_WithIdle:bb238d677697d26428f69dcf9697992a");

        game = New("BE_258"); player = game.Player1;
        Summon(player.Opponent, "CS2_182");
        Summon(player.Opponent, "CS2_182");
        Play(game, player, "BE_258");
        Cue(game, "BE_258", "ReuseFX_Arcane_Missile_PurpleLightning_Super_Simultaneous:a40e6c32f4253314db432d7808a092de");
    }

    // Battlecry/played summons that retail authors with their own spawn prefabs.
    private static void PowerSummonCues()
    {
        foreach (var (card, prefab) in new[] {
            ("EDR_780", "ReuseFX_Arcane_OverrideSpawn_Hop_Super:344d741e42819844da4ea3e8f5087814"),
            ("JAIL_200", "ReuseFX_Generic_OverrideSpawn_Hop_Super:0b5c0fba1e5808f4481267e5a53279bf"),
            ("JAIL_735", "ReuseFX_Arcane_OverrideSpawn_Hop_Super:344d741e42819844da4ea3e8f5087814"),
            ("END_005", "ReuseFX_Shadow_OverrideSpawn_Hop_Super_Random:1547bcdb4ecbe114980d9a40c1e76635"),
            ("EDR_840", "ReuseFX_Fel_Fire_OverrideSpawn_RuneCircle_Hop_Super:1ba04d9e14391484ab6316323add5aa4"),
            ("DINO_433", "ReuseFX_Generic_OverrideSpawn_NobleSacrifice_Super_Random:d271d751dd8df004c998e7538a75198e"),
            ("CATA_499", "ReuseFX_Shadow_OverrideSpawn_Hop_Super:03d579b8816edaa43bc7466c3c88911d"),
            ("TIME_059", "ReuseFX_Generic_OverrideSpawn_Hop_Super:0b5c0fba1e5808f4481267e5a53279bf"),
            ("EDR_817", "DALFX_EchoingOoze_OverrideSpawn_Red:4fb0853065cebe941b41e7d30bcd37f7") })
        {
            var g = New(card); var p = g.Player1;
            var before = p.BoardZone.Count;
            Play(g, p, card);
            Cue(g, card, prefab);
            Verify(p.BoardZone.Count > before, card + " summoned its minion(s)");
        }

        // Wildwood Circle (Shatter): give the combined spell to hand so its POWER summon fires directly.
        {
            var g = New("CATA_134"); var p = g.Player1;
            var before = p.BoardZone.Count;
            PlayEntity(g, p, ShatterRules.GiveCombined(p, "CATA_134", p.Hero));
            Cue(g, "CATA_134", "ReuseFX_Nature_OverrideSpawn_Treant_Super:f6fe5e797ddbe48428977b2e5044ea6c");
            Verify(p.BoardZone.Count > before, "CATA_134 summoned its Treants");
        }

        // Web of Deception returns its friendly target and spawns the spider.
        var game = New("EDR_523"); var player = game.Player1;
        var ally = Summon(player, "CS2_182");
        Play(game, player, "EDR_523", ally);
        Verify(ally.Zone == player.HandZone, "EDR_523 returned the target to hand");
        Cue(game, "EDR_523", "ReuseFX_Beast_OverrideSpawn_SpiderWebs_Super_Quick:16823eb365e445646ae66cdaf6ab1013");
    }

    // Deathrattle and trigger summons, keyed by their block (DEATHRATTLE keyword or plain trigger, retail slot).
    private static void DeathrattleSummonCues()
    {
        // EDR_892 is verified below with its prerequisite graveyard death.
        foreach (var (card, prefab, keyword, effectIndex) in new[] {
            ("TIME_058", "ReuseFX_Undead_OverrideSpawn_Mist_Super_Random:dd649768ce34a5442a7e45f56d2db87c", (int)GameTag.DEATHRATTLE, 0),
            ("TIME_017", "ReuseFX_Mech_OverrideSpawn_Gears_Super:2de6273d2a3925f43930870213e133f7", (int)GameTag.DEATHRATTLE, 0),
            ("DINO_410", "DINOFX_TheEggofKhelos_Deathrattle_SpawntoHand:730f7f3f3bfbfc14b80aa628e8c02cc6", (int)GameTag.DEATHRATTLE, 0),
            ("TLC_468", "ReuseFX_Tar_OverrideSpawn_Super:39a9206ab5815bf4ea487188b3884df7", (int)GameTag.DEATHRATTLE, 2) })
        {
            var g = New(card); var p = g.Player1;
            int before = p.BoardZone.Count;
            Kill(g, Summon(p, card));
            Cue(g, card, prefab, BlockType.TRIGGER, keyword: keyword, effectIndex: effectIndex);
            Verify(p.BoardZone.Count > before, card + " summoned through its deathrattle");
        }

        // Longneck Egg: its token spawn and its FangRoar board buff on the surviving friendly minion.
        var game = New("DINO_130"); var player = game.Player1;
        Summon(player, "CS2_182");
        var egg = Summon(player, "DINO_130");
        int board = player.BoardZone.Count;
        Kill(game, egg);
        Cue(game, "DINO_130", "ReuseFX_Generic_OverrideSpawn_Egg_Super:d8a64384821071e488b065f82129fad9",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);
        Cue(game, "DINO_130", "ReuseFX_Beast_BuffImpact_FangRoar_Gold_Super:55bb2666d2ef8ac45869f7ae2f5259a5",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);
        Verify(player.BoardZone.Count == board, "DINO_130 replaced itself with the token");

        // EDR_891 (a 5 Cost body) revives a dead friendly (4)-or-less Cost deathrattle minion, Unstable Ghoul,
        // at retail slot 1.
        game = New("EDR_891"); player = game.Player1;
        Kill(game, Summon(player, "GVG_076"));
        var felhunter = Summon(player, "EDR_891");
        int felhunterBoard = player.BoardZone.Count;
        Kill(game, felhunter);
        Cue(game, "EDR_891", "ReuseFX_Fel_Fire_OverrideSpawn_RuneCircle_Hop_Super:1ba04d9e14391484ab6316323add5aa4",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE, effectIndex: 1);
        Verify(player.BoardZone.Count > felhunterBoard, "EDR_891 revived the dead (4)-or-less Cost deathrattle minion");

        // EDR_892 revives a friendly (5)+ Cost deathrattle death: Sneed's Old Shredder.
        game = New("EDR_892"); player = game.Player1;
        Kill(game, Summon(player, "CORE_GVG_114"));
        int felbats = player.BoardZone.Count;
        Kill(game, Summon(player, "EDR_892"));
        Cue(game, "EDR_892", "ReuseFX_Fel_DemonHunter_OverrideSpawn_FlyIn_Super:ce0af23fef2600d46a2edcb017c24197",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);
        Verify(player.BoardZone.Count > felbats, "EDR_892 revived the dead (5)+ Cost deathrattle minion");

        // Setesh's timer golem rises on the second owner turn start, at its retail TRIGGER_VISUAL slot 1.
        game = New("BE_557"); player = game.Player1;
        Play(game, player, "BE_557");
        End(game); End(game); End(game); End(game);
        Cue(game, "BE_557e2", "BE_557_Setesh_OverrideSpawn_Super:55424eb5b13b9074e997bcf3293d796d",
            BlockType.TRIGGER, effectIndex: 1);
        Verify(player.BoardZone.Any(m => m.Card.Id == "BE_561t"), "Setesh's golem is on the board");

        // Granted Deathrattles on a minion with a TriggerEffectSlots entry must stay at effectIndex 0 (never inherit
        // the host minion's own Deathrattle slot override).
        game = New("EDR_891"); player = game.Player1;
        Kill(game, Summon(player, "GVG_076"));
        var grantedHost = Summon(player, "EDR_891");
        Generic.AddEnchantmentBlock(game, Cards.FromId("CATA_134e"), grantedHost, grantedHost);
        int cursor = game.PowerHistory.Full.Count;
        Kill(game, grantedHost);
        var drBlocks = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryBlockStart>()
            .Where(b => b.BlockType == BlockType.TRIGGER && b.TriggerKeyword == (int)GameTag.DEATHRATTLE && b.Source == grantedHost.Id).ToArray();
        Verify(drBlocks.Any(b => b.Target == 0 && b.EffectIndex == 1), "EDR_891 own Deathrattle keeps slot 1");
        Verify(drBlocks.Any(b => b.Target != 0 && b.EffectIndex == 0), "granted Deathrattle on EDR_891 stays at slot 0");
    }

    // Battlecry hand entries retail authors with a spawn-to-hand prefab.
    private static void HandEntryCues()
    {
        foreach (var (card, prefab) in new[] {
            ("CORE_EX1_193", "ReuseFX_SpawnToHand_Void_Magic:94e4bf03acd8eda41b868fcee5c41989"),
            ("JAIL_474", "ReuseFX_Generic_SpawnToHand_NoFX_Super:c61f30a3c08282d43ad7008c180d9e4c"),
            ("CATA_EVENT_000", "ReuseFX_Fire_SpawnToHand_Motes_Super:9380d9f26f72fce4f9f3ff33cd378f31"),
            ("EDR_846", "EDRFX_Shaladrassil_CardsInHand_OverrideSpawn_Corrupted:9c233ed458825a9438c90e15c5ea3332"),
            ("EDR_527", "EDR527_Ashamane_SpawnToHand:0ce4b5f17857f4d4789ace2bd95aec99"),
            ("MEND_046", "MENDFX_BashanaRunetotem_SpawntoHand:3f751435c692826459dc7859fd8fab02"),
            ("EDR_999", "ReuseFX_Water_SpawnToHand_Splash_Super:5bcc6fa141f56074a9317c7c44b82cea"),
            ("JAIL_504", "JAILFX_AyaLotusKingpin_SpawntoHand:cab49f3e699b5f3448c020c9247e6aad"),
            ("CATA_140", "CATAFX_MerithraoftheDream_SpawntoHand:c0087a4a5da5080458cf61c594d14159") })
        {
            var g = New(card); var p = g.Player1;
            int before = p.HandZone.Count;
            Play(g, p, card);
            if (p.Choice != null) PlayerDecisionProof.Answer(g, p.Choice.Choices[0]);
            Cue(g, card, prefab);
            Verify(p.HandZone.Count > before, card + " stocked the hand");
        }

        // Cold Snap freezes its enemy target and hands a frost spell.
        var game = New("JAIL_125"); var player = game.Player1;
        var frozen = Summon(player.Opponent, "CS2_182");
        Play(game, player, "JAIL_125", frozen);
        Cue(game, "JAIL_125", "ReuseFX_Frost_SpawnToHand_Super:8177fb30f35593a4fbab81b672aa1895");

        // Alter Time's collected discover picks enter hand with the retail shimmer.
        game = New("TIME_857"); player = game.Player1;
        Play(game, player, "TIME_857");
        Verify(player.Choice != null, "TIME_857 waits for its first pick");
        PlayerDecisionProof.Answer(game, player.Choice.Choices[0]);
        PlayerDecisionProof.Answer(game, player.Choice.Choices[0]);
        Cue(game, "TIME_857", "ReuseFX_Arcane_SpawnToHand_Shimmer_Super:aeec3b57b54c55f4c9443cb0f7a7ba8d");

        // Low Security Wing draws through its location activation.
        game = New("JAIL_987"); player = game.Player1;
        var wing = (BoardObject)Entity.FromCard(player, Cards.FromId("JAIL_987"), zone: player.BoardZone);
        wing[GameTag.EXHAUSTED] = 0;
        int hand = player.HandZone.Count;
        Verify(game.Process(player.Options().OfType<ActivateLocationTask>().Single(t => t.Source?.Id == wing.Id)),
            "JAIL_987 activation accepted");
        Cue(game, "JAIL_987", "ReuseFX_Generic_SpawnToHand_NoFX_Super:c61f30a3c08282d43ad7008c180d9e4c");
        Verify(player.HandZone.Count > hand, "JAIL_987 drew its minion");
    }

    // Deathrattle hand entries, keyed to the DEATHRATTLE TRIGGER block.
    private static void DeathrattleHandEntries()
    {
        foreach (var (card, prefab, effectIndex, deckCard) in new[] {
            ("BE_703", "BE_703_FAB_SpawnToHand_Super:a3e243ad62663344aa872b1549bca26b", 1, "BE_013"),
            ("JAIL_447", "ReuseFX_Sneaky_SpawnToHand_Super:6a3f8619ddd2b984f8d41ba4ea846181", 0, null),
            ("TIME_613", "ReuseFX_Frost_DeathKnight_SpawnToHand_Super:413b47febba1e9243b77f96fab87f0f9", 0, null),
            ("TLC_469", "ReuseFX_Fel_Fire_SpawnToHand_Super:5603461e63e5a95468639fa89d222c1e", 0, null),
            ("TLC_814", "ReuseFX_Holy_SpawnToHand_Minion_Super:aa68eb34b7762164f9c6fc82e2c6602d", 0, null),
            ("TIME_444", "ReuseFX_Fel_DemonHunter_SpawnToHand_Super:f4caefa1864caf445b6d3a95de5be954", 0, null) })
        {
            var g = New(card); var p = g.Player1;
            if (deckCard != null) Entity.FromCard(p, Cards.FromId(deckCard), zone: p.DeckZone);
            int before = p.HandZone.Count;
            if (Cards.FromId(card).Type == CardType.WEAPON)
            {
                // A weapon's deathrattle fires when it breaks off the equipped hero.
                var weapon = (Weapon)Play(g, p, card);
                weapon.Damage = weapon.Durability;
                g.DeathProcessingAndAuraUpdate();
            }
            else Kill(g, Summon(p, card));
            Cue(g, card, prefab, BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE, effectIndex: effectIndex);
            Verify(p.HandZone.Count > before, card + " stocked the hand on death");
        }

        // CAP_004's deathrattle draws for the opponent, from the dying minion's own block.
        var game = New("CAP_004"); var player = game.Player1;
        int opponentHand = player.Opponent.HandZone.Count;
        Kill(game, Summon(player, "CAP_004"));
        Cue(game, "CAP_004", "OGFX_NatPagle_AE_FX_Dark:e37d0537879b5d146a8a3fe5136cd994",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);
        Verify(player.Opponent.HandZone.Count == opponentHand + 2, "CAP_004 drew two for the opponent");

        // The Everburning Phoenix returns from its end-of-turn timer.
        game = New("FIR_919"); player = game.Player1;
        Kill(game, Summon(player, "FIR_919"));
        End(game);
        Cue(game, "FIR_919e", "ReuseFX_Sneaky_SpawnToHand_Super:6a3f8619ddd2b984f8d41ba4ea846181", BlockType.TRIGGER);
        Verify(player.HandZone.Any(c => c.Card.Id == "FIR_919"), "FIR_919 returned to hand");

        // Soldier of Sinestra stocks its Herald minion on arrival.
        game = New("CATA_158t"); player = game.Player1;
        Summon(player, "CATA_158t");
        Cue(game, "CATA_158t", "ReuseFX_Generic_SpawnToHand_NoFX_Super:c61f30a3c08282d43ad7008c180d9e4c",
            BlockType.TRIGGER);
        Verify(player.HandZone.Count > 0, "CATA_158t stocked a Herald minion");
    }

    // Real deck draws retail authors with a draw-impact prefab.
    private static void DrawCues()
    {
        // EDR_251 is verified below with its specific deck stocking.
        foreach (var (card, prefab) in new[] {
            ("JAIL_377", "ReuseFX_Holy_BuffImpact_ManaGain_Hero_Super:9abe2b276b167a9459cc37d1d50b1660"),
            ("JAIL_514", "ReuseFX_Shadow_BuffImpact_ArcaneRunes_Super:3e8c05e55b3875c449b0e807a88a93cd"),
            ("TIME_715", "ReuseFX_Physical_AE_CommandingShout_Super_SourceHero:70adf23f3582c2448a02bd36c864f0aa"),
            ("TLC_236", "ReuseFX_Nature_BuffImpact_GrantMana_WildGrowth_Super_SourceHero:f055f89455165904eb15020dc9f6df51") })
        {
            var g = New(card); var p = g.Player1;
            int before = p.HandZone.Count;
            Play(g, p, card);
            Cue(g, card, prefab);
            Verify(p.HandZone.Count > before, card + " drew from the deck");
        }

        // EDR_251 and EDR_572 draw specific deck cards, so their decks are stocked first.
        var game = New("EDR_251"); var player = game.Player1;
        for (int i = 0; i < 5; i++) Entity.FromCard(player, Cards.FromId("CS2_029"), zone: player.DeckZone);
        int hand = player.HandZone.Count;
        Play(game, player, "EDR_251");
        Cue(game, "EDR_251", "ReuseFX_Holy_BuffImpact_Shield_Hero_Super:289141a353c617547893eda805d8bf1e");
        Verify(player.HandZone.Count == hand + 1, "EDR_251 drew its deck spell");

        game = New("EDR_572"); player = game.Player1;
        Entity.FromCard(player, Cards.FromId("BOT_066"), zone: player.DeckZone);
        Entity.FromCard(player, Cards.FromId("BOT_066"), zone: player.DeckZone);
        hand = player.HandZone.Count;
        Kill(game, Summon(player, "EDR_572"));
        Cue(game, "EDR_572", "ReuseFX_Generic_DrawAndHold_Purple_FriendlySide_Super:9d1d535697b02bd42ad1bcb52d8e3faf",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);
        Verify(player.HandZone.Count == hand + 2, "EDR_572 drew its dragons");

        game = New("JAIL_503"); player = game.Player1;
        hand = player.HandZone.Count;
        var whip = (Weapon)Play(game, player, "JAIL_503");
        whip.Damage = whip.Durability;
        game.DeathProcessingAndAuraUpdate();
        Cue(game, "JAIL_503", "ReuseFX_Generic_Impact_GoldCoins_Super:636e6c2d37fdf2945b2232ef7ba20145",
            BlockType.TRIGGER, keyword: (int)GameTag.DEATHRATTLE);
        Verify(player.HandZone.Count == hand + 1, "JAIL_503 drew on death");
    }

    // Battlecry board buffs with their authored buff-impact prefabs.
    private static void BoardBuffCues()
    {
        foreach (var (card, prefab, friendly) in new[] {
            ("EDR_252", "ReuseFX_Holy_Impact_Debuff_Humility_Super:2bb2733dfe57c584291f7c50c5a24f97", false),
            ("JAIL_447t", "ReuseFX_Sneaky_BuffImpact_Conceal_Super_WithIdle:0c6778c2edae99645993a1c561a85ec6", true),
            ("JAIL_913", "ReuseFX_Holy_BuffImpact_Heal_Large_IntenseGlow_Super_WithIdle:28df1bb4444584d3191e40815ef99b9c", true) })
        {
            var g = New(card); var p = g.Player1;
            var target = Summon(friendly ? p : p.Opponent, "CS2_182");
            int before = target.AttackDamage;
            Play(g, p, card, target);
            Cue(g, card, prefab);
            Verify(target.AttackDamage != before, card + " changed the target's stats");
        }

        // Entropic Continuity buffs every friendly minion.
        var game = New("TIME_026"); var player = game.Player1;
        Summon(player, "CS2_182");
        Summon(player, "CS2_182");
        Play(game, player, "TIME_026");
        Cue(game, "TIME_026", "ReuseFX_Lightning_BuffImpact_Sparks_Small_Super:49ac4ae80b0713c40ab2a3b5c03a6308");

        // Dreamwarden buffs itself after its draw; its condition needs a non-original deck card.
        game = New("EDR_256"); player = game.Player1;
        Entity.FromCard(player, Cards.FromId("CS2_029"), zone: player.DeckZone);
        var warden = (Minion)Play(game, player, "EDR_256");
        Cue(game, "EDR_256", "ReuseFX_Arcane_BuffImpact_Shimmer_Super:a2e960b830e9d674a8ef16a644c6927f");
        Verify(warden.AttackDamage > 0, "EDR_256 buffed itself");

        // Spirit of the Kaldorei needs a used hero power, then buffs itself.
        game = New("FIR_777"); player = game.Player1;
        player.BaseMana = 10; player.UsedMana = 0;
        Verify(game.Process(HeroPowerTask.Any(player, player.Hero)), "hero power used");
        var spirit = (Minion)Play(game, player, "FIR_777");
        Cue(game, "FIR_777", "ReuseFX_Arcane_BuffImpact_Super_Quick:44764170a50b3484984807e51f67074e");
        Verify(spirit.AttackDamage >= 4, "FIR_777 buffed itself");
    }

    // Two pinned rows whose retail source policy is the played card, not the hero.
    private static void SourcePolicyUpgrades()
    {
        var g = New("EDR_810"); var p = g.Player1;
        var infestor = Play(g, p, "EDR_810");
        var cue = Cue(g, "EDR_810", "DALFX_EchoingOoze_OverrideSpawn_Red:4fb0853065cebe941b41e7d30bcd37f7");
        Verify(cue.Source == infestor.Id, "EDR_810's echo spawn starts at the played card");

        g = New(CardClass.DEATHKNIGHT, corpses: true); p = g.Player1;
        var undead = Summon(p, "HERO_11bpt");
        var sidekick = Play(g, p, "RLK_958", undead);
        cue = Cue(g, "RLK_958", "ReuseFX_Necrotic_DeathKnight_BuffImpact_Small_Super:826a514f97c88fd47bc3fb4b526660d2");
        Verify(cue.Source == sidekick.Id, "RLK_958's buff impact starts at the played spell");
        Verify(undead.AttackDamage > 0, "RLK_958 buffed the undead");
    }

    private static Game New(CardClass cls, bool corpses = false, CardClass opponent = CardClass.MAGE)
    {
        var game = new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, History = true, Logging = false, EnableCorpses = corpses,
            Player1HeroClass = cls, Player2HeroClass = opponent,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        foreach (var player in new[] { game.Player1, game.Player2 })
        {
            foreach (var card in player.HandZone.ToArray()) player.SetasideZone.Add(player.HandZone.Remove(card));
            player.BaseMana = 10;
        }
        return game;
    }

    private static Game New(string cardId, bool corpses = false) => New(PlayableClass(cardId), corpses);

    private static CardClass PlayableClass(string cardId)
    {
        var cls = Cards.FromId(cardId).Class;
        return cls == CardClass.NEUTRAL || cls == CardClass.INVALID ? CardClass.SHAMAN : cls;
    }
}
