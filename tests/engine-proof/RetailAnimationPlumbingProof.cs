using System.Collections.Generic;
using System.Reflection;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Presentation;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// The retail animation plumbing is data-driven: the pinned SubSpell recipes, the trigger-effect slots, the select-spell
// defaults and the weapon-durability cue all load from embedded tables and emit their retail entries. Each check below
// drives one of the data paths and asserts the exact retail shape (SubSpellStart source 0, BlockStart EffectIndex,
// MetaData DAMAGE on a durability loss, MetaData EFFECT_SELECTION at block close), and a clone resumes the suspended
// block context it was taken from.
internal static class RetailAnimationPlumbingProof
{
    private const int RecipeCount = 272; // Previous 267 rows plus five Dec 20 presentation recipes.

    [GroupProof("retail-animation-plumbing")]
    internal static void Run()
    {
        SubSpellTable();
        KindredPowerSummon();
        TriggerEffectSlots();
        RealTriggerSlots();
        FrostmourneSlot();
        ColossalAppendageSlot();
        WeaponDurabilityMetaData();
        SelectSpellDefaults();
        SelectEffectExplicit();
        CloneResumesSelection();
        Console.WriteLine("PASS retail animation plumbing: recipes, trigger slots, weapon durability and select spells all data-driven");
    }

    private static void Verify(bool condition, string message) => Core2026Proof.Check(condition, "Retail animation plumbing: " + message);

    private static Dictionary<(string, BlockType, int, int, int, VisualPhase), SubSpellRecipe> Recipes =>
        (Dictionary<(string, BlockType, int, int, int, VisualPhase), SubSpellRecipe>)typeof(SubSpellRecipes)
            .GetField("Recipes", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    // The table loads into the same dictionary the recipes always used, keeps every pinned entry exact (sampled across
    // every field: phase, block, keyword, sub-option, effect index, source, targets, pulse and group) and keeps the
    // unfireable keys out: CS2_101t has no native trigger, hexfrog has no slot-1 route, Chillmaw never resolves a
    // POWER Create, Patches never resolves a POWER Damage, and Spirit Wolf has no deathrattle to key a row to.
    private static void SubSpellTable()
    {
        Verify(Recipes.Count == RecipeCount, $"recipe table loads {RecipeCount} rows (got {Recipes.Count})");
        Verify(!Recipes.ContainsKey(("CATA_471", BlockType.POWER, 0, -1, 0, VisualPhase.BoardBuff))
            && !Recipes.ContainsKey(("CATA_301", BlockType.POWER, 0, -1, 0, VisualPhase.Heal))
            && !Recipes.ContainsKey(("BE_287", BlockType.POWER, 0, -1, 0, VisualPhase.BoardBuff))
            && !Recipes.ContainsKey(("EDR_810t", BlockType.POWER, 0, -1, 0, VisualPhase.BoardBuff))
            && !Recipes.ContainsKey(("CS2_101t", BlockType.TRIGGER, 0, -1, 0, VisualPhase.Summon))
            && !Recipes.ContainsKey(("hexfrog", BlockType.TRIGGER, 1, -1, 217, VisualPhase.Armor))
            && !Recipes.ContainsKey(("AT_123", BlockType.POWER, 0, -1, 0, VisualPhase.Create))
            && !Recipes.ContainsKey(("CFM_637", BlockType.POWER, 0, -1, 0, VisualPhase.Damage))
            && !Recipes.ContainsKey(("EX1_tk11", BlockType.TRIGGER, 0, -1, 217, VisualPhase.Damage)),
            "unfireable keys stay out of the table");
        Recipes.TryGetValue(("FIR_902", BlockType.TRIGGER, 0, -1, 1749, VisualPhase.Damage), out var sigil);
        Verify(sigil != null && sigil.Prefab == "ReuseFX_Fel_Fire_Missile_Small_Super_Quick:c09acf66646f50c4f9396a863c1e8b90"
            && sigil.Source == VisualSource.Hero, "Sigil-keyed FIR_902 row keeps its keyword, prefab and source");
        Recipes.TryGetValue(("CAP_107t", BlockType.TRIGGER, -1, -1, 0, VisualPhase.Damage), out var effectIndex);
        Verify(effectIndex != null && effectIndex.Source == VisualSource.Effect,
            "CAP_107t keeps its second effectIndex -1 row");
        Recipes.TryGetValue(("JAIL_881t", BlockType.TRIGGER, 0, 0, 377, VisualPhase.Damage), out var topdeck);
        Verify(topdeck != null && topdeck.Prefab == "ReuseFX_Arcane_Missile_PurpleLightning_Super_Simultaneous:a40e6c32f4253314db432d7808a092de",
            "TOPDECK cast-when-drawn rows keep keyword 377 with sub-option 0");
        Recipes.TryGetValue(("CORE_BAR_310", BlockType.TRIGGER, 0, -1, 217, VisualPhase.Heal), out var dying);
        Verify(dying != null && dying.Source == VisualSource.Dying && dying.Prefab == "ReuseFX_BuffImpact_HolyLight_Heal_Large_Super_WithIdle:5cf69a120464ec246bc7e14056fc11bc",
            "Deathrattle rows default to the dying minion");
        Recipes.TryGetValue(("CATA_581", BlockType.POWER, 0, -1, 0, VisualPhase.DamageGroup), out var group);
        Verify(group != null && group.Group && group.Targets == VisualTargets.None && group.Source == VisualSource.Effect,
            "area rows keep group, no-target and effect source flags");
        Recipes.TryGetValue(("TIME_601", BlockType.POWER, 0, -1, 0, VisualPhase.Draw), out var pulse);
        Verify(pulse != null && pulse.Pulse && pulse.Targets == VisualTargets.None, "draw rows keep their pulse");

        // The clean retail-XML additions: provenance retail_xml, empty 37.0 census, 2024-2026 era, safe prefab names.
        // TLC_226's Kindred copy summons from its own play POWER block (its TRIGGER/4533 key could never fire).
        Recipes.TryGetValue(("TLC_226", BlockType.POWER, 0, -1, 0, VisualPhase.Summon), out var bookkeeper);
        Verify(bookkeeper != null && bookkeeper.Source == VisualSource.None
            && bookkeeper.Prefab == "ReuseFX_Arcane_OverrideSpawn_Hop_Super:344d741e42819844da4ea3e8f5087814",
            "TLC_226's Kindred row lands on its real POWER path with the world (None) source");
        Recipes.TryGetValue(("EX1_339", BlockType.POWER, 0, -1, 0, VisualPhase.Create), out var thoughtsteal);
        Verify(thoughtsteal != null && thoughtsteal.Source == VisualSource.Hero
            && thoughtsteal.Prefab == "ReuseFX_SpawnToHand_Void_Magic:94e4bf03acd8eda41b868fcee5c41989",
            "EX1_339 retail Create row lands from the hero");
    }

    // TLC_226's Kindred copy summons inside its own play POWER block, and the world (SubSpellStart Source 0) starts the
    // cue, as retail sends it for board-wide summon cues. Kindred matches a card played in the previous turn.
    private static void KindredPowerSummon()
    {
        var game = New(CardClass.MAGE);
        var p = game.Player1;
        Play(game, p, "CS2_033"); // a fellow Elemental (Water Elemental), played last turn, satisfies the Kindred clause
        End(game);
        End(game);
        Play(game, p, "TLC_226");
        Verify(p.BoardZone.Count(m => m.Card.Id == "TLC_226") == 2, "TLC_226 summons its Kindred copy in its play POWER block");
        var cue = Cue(game, "TLC_226", BlockType.POWER);
        Verify(cue != null && cue.Source == 0
            && cue.SpellPrefabGuid == "ReuseFX_Arcane_OverrideSpawn_Hop_Super:344d741e42819844da4ea3e8f5087814",
            "a None-source recipe starts its cue at Source 0");
    }

    // The trigger-slot table answers the retail EffectIndex for a card's own TRIGGER block, keyword by keyword, and
    // leaves StartOfGame (968) and unlisted cards at the plain 0. A plain keyword-0 trigger of a card whose only slot
    // row is its TRIGGER_VISUAL (32) trigger opens that slot: the native side adds the flag after the slot is chosen.
    private static void TriggerEffectSlots()
    {
        var frostmourne = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: (int)GameTag.DEATHRATTLE, sourceCardId: "ICC_314t1");
        Verify(frostmourne.EffectIndex == 1, "ICC_314t1 opens its Deathrattle at retail trigger slot 1");
        var skullExact = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: (int)GameTag.TRIGGER_VISUAL, sourceCardId: "LOOT_420");
        Verify(skullExact.EffectIndex == 1, "LOOT_420 opens its TRIGGER_VISUAL trigger at retail slot 1");
        var skullPlain = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: 0, sourceCardId: "LOOT_420");
        Verify(skullPlain.EffectIndex == 1, "LOOT_420's plain keyword-0 trigger falls back to its TRIGGER_VISUAL slot 1");
        var lynxPlain = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: 0, sourceCardId: "TRL_901");
        Verify(lynxPlain.EffectIndex == 1, "TRL_901's plain keyword-0 trigger falls back to its TRIGGER_VISUAL slot 1");
        var bothKeywords = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: 0, sourceCardId: "CATA_139");
        Verify(bothKeywords.EffectIndex == 5, "a card with both keyword rows keeps its exact keyword-0 slot (not the 32 one)");
        var startOfGame = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: (int)GameTag.START_OF_GAME, sourceCardId: "JAIL_384");
        Verify(startOfGame.EffectIndex == 0, "StartOfGame (968) blocks stay out of the slot table and open at 0");
        var unlisted = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
            triggerKeyword: (int)GameTag.DEATHRATTLE, sourceCardId: "CS2_182");
        Verify(unlisted.EffectIndex == 0, "unlisted cards keep the plain trigger slot 0");
        var power = PowerHistoryBuilder.BlockStart(BlockType.POWER, 1, "", -1, 0, sourceCardId: "ICC_314t1");
        Verify(power.EffectIndex == 0, "POWER blocks keep the plain index 0");
    }

    // Both TRIGGER_VISUAL-slot cards fire real triggers that open with the plain keyword 0 and still land on their
    // retail slot: Skull of the Man'ari's turn-start summon and Spirit of the Lynx's beast summon.
    private static void RealTriggerSlots()
    {
        var game = New(CardClass.WARRIOR);
        var p = game.Player1;
        Play(game, p, "LOOT_420");
        var skull = (Weapon)p.Hero.Weapon;
        Add(p, "CS2_065"); // a demon waits in the empty hand
        End(game);
        End(game);
        Verify(p.BoardZone.Any(m => m.Card.Id == "CS2_065"), "Skull of the Man'ari summons its demon at the turn start");
        var skullBlock = game.PowerHistory.Full.OfType<PowerHistoryBlockStart>().LastOrDefault(b =>
            b.BlockType == BlockType.TRIGGER && b.Source == skull.Id && b.TriggerKeyword.GetValueOrDefault() == 0);
        Verify(skullBlock != null && skullBlock.EffectIndex == 1,
            "LOOT_420's real turn-start trigger opens at retail slot 1 (got " + (skullBlock?.EffectIndex.ToString() ?? "none") + ")");

        game = New(CardClass.HUNTER);
        p = game.Player1;
        var lynx = Summon(p, "TRL_901");
        Summon(p, "CS2_171");
        var boar = (Minion)p.BoardZone.Last(m => m.Card.Id == "CS2_171");
        Verify(boar.AttackDamage == 2 && boar.Health == 2, "Spirit of the Lynx buffs its summoned Beast +1/+1");
        var lynxBlock = game.PowerHistory.Full.OfType<PowerHistoryBlockStart>().LastOrDefault(b =>
            b.BlockType == BlockType.TRIGGER && b.Source == lynx.Id && b.TriggerKeyword.GetValueOrDefault() == 0);
        Verify(lynxBlock != null && lynxBlock.EffectIndex == 1,
            "TRL_901's real summon trigger opens at retail slot 1" + $" (got {lynxBlock?.EffectIndex.ToString() ?? "none"})");
    }

    // Frostmourne's retail Deathrattle slot: breaking the weapon opens its keyword-217 block at EffectIndex 1.
    private static void FrostmourneSlot()
    {
        var game = New(CardClass.WARRIOR);
        var p = game.Player1;
        foreach (var _ in new[] { 1, 2, 3 }) Summon(p.Opponent, "CS2_171");
        var sword = (Weapon)Play(game, p, "ICC_314t1");
        Verify(p.Hero.Weapon == sword, "Frostmourne equips");
        for (int i = 0; i < 3 && p.Hero.Weapon == sword; i++)
        {
            p.Hero.IsExhausted = false;
            var victim = p.Opponent.BoardZone[0];
            var task = p.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target?.Id == victim.Id);
            Verify(task != null && game.Process(task), "hero swing " + i + " accepted");
            game.DeathProcessingAndAuraUpdate();
        }
        Verify(p.Hero.Weapon == null && sword.Zone?.Type == Zone.GRAVEYARD, "Frostmourne breaks after three swings");
        var death = game.PowerHistory.Full.OfType<PowerHistoryBlockStart>().FirstOrDefault(b =>
            b.BlockType == BlockType.TRIGGER && b.Source == sword.Id && b.TriggerKeyword == (int)GameTag.DEATHRATTLE);
        Verify(death != null && death.EffectIndex == 1, "Frostmourne's Deathrattle block opens at retail EffectIndex 1"
            + $" (got {death?.EffectIndex.ToString() ?? "none"})");
    }

    // A Cataclysm Colossal's appendage entry opens a body-sourced TRIGGER at the body card's retail trigger slot
    // (TriggerEffectSlots): Wickerfang's keyword-0 slot 5, with its card id naming the block. An unlisted refill
    // body (Magmaw, CATA_550) keeps the plain 0.
    private static void ColossalAppendageSlot()
    {
        var game = New(CardClass.SHAMAN);
        var p = game.Player1;
        var wickerfang = Summon(p, "CATA_139");
        Verify(p.BoardZone.Count(m => m.Card.Id.StartsWith("CATA_139t", StringComparison.Ordinal)) == 4,
            "Wickerfang enters with its four appendages");
        var appendage = game.PowerHistory.Full.OfType<PowerHistoryBlockStart>().FirstOrDefault(b =>
            b.BlockType == BlockType.TRIGGER && b.Source == wickerfang.Id && b.TriggerKeyword == null);
        Verify(appendage != null && appendage.EffectIndex == 5 && appendage.SourceCardId == "CATA_139",
            "Wickerfang's appendage block opens at its TSV trigger slot 5"
            + $" (got {(appendage?.EffectIndex.ToString() ?? "none")}, card {appendage?.SourceCardId ?? "none"})");
        var magmaw = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0, sourceCardId: "CATA_550");
        Verify(magmaw.EffectIndex == 0 && magmaw.SourceCardId == "CATA_550",
            "Magmaw is unlisted in TriggerEffectSlots and keeps the plain trigger slot 0");
    }

    // Weapon durability losses emit the retail DAMAGE MetaData with the delta (329/329 weapon XMLs), directly before
    // their TAG_CHANGE, and reaching durability breaks the weapon.
    private static void WeaponDurabilityMetaData()
    {
        var game = New(CardClass.WARRIOR);
        var p = game.Player1;
        var axe = (Weapon)Play(game, p, "CS2_106");
        int before = game.PowerHistory.Full.Count;
        axe.Damage += 1;
        DurabilityPair(game, before, axe.Id, tagValue: 1, "first durability loss");
        Verify(p.Hero.Weapon == axe, "the axe survives its first durability loss");
        int breakAt = game.PowerHistory.Full.Count;
        axe.Damage += 1;
        game.DeathProcessingAndAuraUpdate();
        DurabilityPair(game, breakAt, axe.Id, tagValue: 2, "final durability break");
        Verify(p.Hero.Weapon == null && axe.Zone?.Type == Zone.GRAVEYARD, "reaching durability breaks the weapon");
        int after = game.PowerHistory.Full.Count;
        axe.Damage += 0;
        Verify(game.PowerHistory.Full.Count == after, "a no-op Damage write publishes nothing");
    }

    private static void DurabilityPair(Game game, int from, int weapon, int tagValue, string what)
    {
        var entries = game.PowerHistory.Full.Skip(from).ToList();
        int at = entries.FindIndex(e => e is PowerHistoryMetaData meta && meta.Type == MetaDataType.DAMAGE
            && meta.Data == 1 && meta.Info.Single() == weapon);
        Verify(at >= 0 && at + 1 < entries.Count
            && entries[at + 1] is PowerHistoryTagChange tag && tag.EntityId == weapon
            && tag.Tag == GameTag.DAMAGE && tag.Value == tagValue,
            $"a {what} publishes one DAMAGE MetaData directly before its TAG_CHANGE");
    }

    // Retail select-spell cards close their resolving POWER block with the default EFFECT_SELECTION (type 15). Star
    // Aligner's battlecry block closes inside the play; Master's Call closes once its Discover pick resolves. A
    // multi-branch row ('0;1') carries no default: the branch depends on the resolution, so only an explicit
    // SelectEffect emits for it, and a row keys to its block type.
    private static void SelectSpellDefaults()
    {
        var game = New(CardClass.PRIEST);
        var p = game.Player1;
        foreach (var _ in new[] { 1, 2, 3, 4 }) Summon(p, "CS2_182");
        foreach (var _ in new[] { 1, 2, 3, 4 }) Summon(p.Opponent, "CS2_182");
        Play(game, p, "BOT_552");
        int silent = game.PowerHistory.Full.OfType<PowerHistoryMetaData>().Count(meta => meta.Type == MetaDataType.EFFECT_SELECTION);
        Verify(silent == 0, "an empty-shell battlecry block closes without a selection");

        game = New(CardClass.HUNTER);
        p = game.Player1;
        Play(game, p, "TRL_339");
        Verify(p.Choice != null, "TRL_339 waits for its Discover pick");
        PlayerDecisionProof.Answer(game, p.Choice.Choices[0]);
        int masters = game.PowerHistory.Full.OfType<PowerHistoryMetaData>().Count(meta =>
            meta.Type == MetaDataType.EFFECT_SELECTION && meta.Data == 0);
        Verify(masters == 1, $"TRL_339 closes with one EFFECT_SELECTION 0 (got {masters})");

        game = New(CardClass.MAGE);
        p = game.Player1;
        Play(game, p, "DAL_352");
        int crystalsong = game.PowerHistory.Full.OfType<PowerHistoryMetaData>().Count(meta =>
            meta.Type == MetaDataType.EFFECT_SELECTION && meta.Data == 1);
        Verify(crystalsong == 1, $"DAL_352 closes with one EFFECT_SELECTION 1 (got {crystalsong})");

        // The multi-branch rows (BAR_547 '0;1') never emit a first branch on their own.
        game = New(CardClass.PRIEST);
        ResolvingBlock(game, "BAR_547", BlockType.POWER);
        Verify(game.PowerHistory.Full.OfType<PowerHistoryMetaData>().All(meta => meta.Type != MetaDataType.EFFECT_SELECTION),
            "a multi-branch SelectSpells row closes without a default selection");

        // A row keys to its block type: DAL_352's POWER default does not leak into a TRIGGER block, while BOT_424's
        // single-branch TRIGGER row does fire from one.
        ResolvingBlock(game, "DAL_352", BlockType.TRIGGER);
        Verify(game.PowerHistory.Full.OfType<PowerHistoryMetaData>().All(meta => meta.Type != MetaDataType.EFFECT_SELECTION),
            "a POWER-keyed default does not fire from a TRIGGER block");
        ResolvingBlock(game, "BOT_424", BlockType.TRIGGER);
        Verify(game.PowerHistory.Full.OfType<PowerHistoryMetaData>().Count(meta =>
                meta.Type == MetaDataType.EFFECT_SELECTION && meta.Data == 0) == 1,
            "a TRIGGER-keyed single-branch row fires from its TRIGGER block");
    }

    // A resolving POWER block opens for a listed card and closes with one entry, so the closing default has a chance.
    private static void ResolvingBlock(Game game, string cardId, BlockType block)
    {
        var hero = game.Player1.Hero;
        game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(block, hero.Id, "", -1, 0, sourceCardId: cardId));
        game.PowerHistory.Add(PowerHistoryBuilder.TagChange(hero.Id, GameTag.ARMOR, hero.Armor));
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
    }

    // The explicit call inside a resolving POWER block emits the selection the caller chose, and the block close adds
    // no default next to it. Outside a resolving POWER/TRIGGER block the call is a no-op.
    private static void SelectEffectExplicit()
    {
        var game = New(CardClass.MAGE);
        var p = game.Player1;
        var start = PowerHistoryBuilder.BlockStart(BlockType.POWER, p.Hero.Id, "", -1, 0, sourceCardId: "SCH_350");
        game.PowerHistory.Add(start);
        p.Hero.Damage = 1; // an entry inside the block marks it resolving
        game.PowerHistory.SelectEffect(3, p.Hero);
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        var metas = game.PowerHistory.Full.OfType<PowerHistoryMetaData>().Where(meta => meta.Type == MetaDataType.EFFECT_SELECTION).ToList();
        Verify(metas.Count == 1 && metas[0].Data == 3 && metas[0].Info.Single() == p.Hero.Id,
            "SelectEffect publishes the chosen branch with its info entities");
        Verify(game.PowerHistory.Full.IndexOf(metas[0]) < game.PowerHistory.Full.IndexOf(
            game.PowerHistory.Full.OfType<PowerHistoryBlockEnd>().Last()), "the selection lands before its block closes");

        int count = game.PowerHistory.Full.Count;
        game.PowerHistory.SelectEffect(1, p.Hero); // no resolving block any more
        var attack = PowerHistoryBuilder.BlockStart(BlockType.ATTACK, p.Hero.Id, "", -1, p.Hero.Id);
        game.PowerHistory.Add(attack);
        game.PowerHistory.SelectEffect(2, p.Hero); // an ATTACK block is no resolving block
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        Verify(game.PowerHistory.Full.Count == count + 2
            && game.PowerHistory.Full.Skip(count).OfType<PowerHistoryMetaData>()
                .All(meta => meta.Type != MetaDataType.EFFECT_SELECTION),
            "SelectEffect outside a resolving POWER/TRIGGER block is a no-op");
    }

    // An exact clone resumes the suspended block's selection context. A clone's log starts fresh, so the observable
    // shape is the close: the original closes with exactly the explicit selection (no default next to it), the clone
    // closes silent (the cloned SawEffectSelection suppresses the default), and a block that saw no selection still
    // closes with its retail default in the clone (the cloned SawEntries and SourceCardId feed the default).
    private static void CloneResumesSelection()
    {
        var game = New(CardClass.MAGE);
        var p = game.Player1;
        var start = PowerHistoryBuilder.BlockStart(BlockType.POWER, p.Hero.Id, "", -1, 0, sourceCardId: "DAL_352");
        game.PowerHistory.Add(start);
        p.Hero.Damage = 1; // SawEntries
        game.PowerHistory.SelectEffect(2, p.Hero); // SawEffectSelection
        var clone = game.CloneExact(history: true);
        clone.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        var cloneSelections = clone.PowerHistory.Full.OfType<PowerHistoryMetaData>()
            .Where(meta => meta.Type == MetaDataType.EFFECT_SELECTION).ToList();
        Verify(cloneSelections.Count == 0,
            "a clone closes a suspended explicit selection silent, no default next to it"
            + $" (got {cloneSelections.Count}: {string.Join(",", cloneSelections.Select(s => s.Data))})");
        game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        var selections = game.PowerHistory.Full.OfType<PowerHistoryMetaData>()
            .Where(meta => meta.Type == MetaDataType.EFFECT_SELECTION).ToList();
        Verify(selections.Count == 1 && selections[0].Data == 2,
            "the original closes with its explicit selection and no default next to it"
            + $" (got {selections.Count}: {string.Join(",", selections.Select(s => s.Data))})");

        game = New(CardClass.MAGE);
        p = game.Player1;
        game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, p.Hero.Id, "", -1, 0, sourceCardId: "DAL_352"));
        p.Hero.Damage = 1;
        clone = game.CloneExact(history: true);
        clone.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
        cloneSelections = clone.PowerHistory.Full.OfType<PowerHistoryMetaData>()
            .Where(meta => meta.Type == MetaDataType.EFFECT_SELECTION).ToList();
        Verify(cloneSelections.Count == 1 && cloneSelections[0].Data == 1 && cloneSelections[0].Info.Single() == p.Hero.Id,
            "a clone resumes the suspended block's card and entries and closes with the retail default"
            + $" (got {cloneSelections.Count}: {string.Join(",", cloneSelections.Select(s => s.Data))})");
    }

    // The block a SubSpellStart fired in, matched by its source card (EffectCardId or the source entity's card).
    private static PowerHistorySubSpellStart Cue(Game game, string card, BlockType block)
    {
        var blocks = new Stack<PowerHistoryBlockStart>();
        foreach (var entry in game.PowerHistory.Full)
        {
            if (entry is PowerHistoryBlockStart start) blocks.Push(start);
            else if (entry is PowerHistoryBlockEnd) { if (blocks.Count > 0) blocks.Pop(); }
            else if (entry is PowerHistorySubSpellStart cue && blocks.Count > 0 && blocks.Peek().BlockType == block)
            {
                var current = blocks.Peek();
                string effectCard = string.IsNullOrEmpty(current.EffectCardId)
                    ? game.IdEntityDic[current.Source].Card.Id : current.EffectCardId;
                if (effectCard == card) return cue;
            }
        }
        return null;
    }

    private static Game New(CardClass cls)
    {
        var game = new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            History = true, Logging = false, Player1HeroClass = cls, Player2HeroClass = CardClass.MAGE,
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

    private static CardClass PlayableClass(string cardId)
    {
        var cls = Cards.FromId(cardId).Class;
        return cls == CardClass.NEUTRAL || cls == CardClass.INVALID ? CardClass.SHAMAN : cls;
    }
}
