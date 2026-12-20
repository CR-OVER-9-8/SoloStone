using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class Dec20PresentationProof
{
    [GroupProof("dec20-colossal-art")]
    internal static void ColossalArt()
    {
        var layouts = new (string Body, string Layout)[] {
            ("TSC_026", "TSC_026 TSC_026t"),
            ("TSC_029", "TSC_029t TSC_029 TSC_029t2"),
            ("TSC_030", "TSC_030 TSC_030t2"),
            ("TSC_216", "TSC_216t TSC_216"),
            ("TSC_219", "TSC_219t TSC_219t2 TSC_219 TSC_219t3 TSC_219t4"),
            ("TSC_639", "TSC_639 TSC_639t TSC_639t2 TSC_639t3"),
            ("TSC_660", "TSC_660 TSC_660t"),
            ("TSC_937", "TSC_937t TSC_937 TSC_937t3"),
            ("TSC_950", "TSC_950t TSC_950 TSC_950t2"),
            ("TSC_962", "TSC_962 TSC_962t"),
            ("TID_711", "TID_711t TID_711t2 TID_711t3 TID_711 TID_711t4 TID_711t5 TID_711t6"),
            ("TID_712", "TID_712t TID_712 TID_712t2"),
            ("NX2_037", "NX2_037t NX2_037 NX2_037t2"),
            ("CATA_139", "CATA_139t CATA_139t2 CATA_139 CATA_139t3 CATA_139t4"),
            ("CATA_150", "CATA_150t CATA_150 CATA_150t1"),
            ("CATA_151", "CATA_151t CATA_151 CATA_151t1"),
            ("CATA_153", "CATA_153t CATA_153 CATA_153t1"),
            ("CATA_154", "CATA_154t CATA_154 CATA_154t1"),
            ("CATA_155", "CATA_155t CATA_155 CATA_155t1"),
            ("CATA_300", "CATA_300t3 CATA_300t1 CATA_300 CATA_300t2"),
            ("CATA_432", "CATA_432t1 CATA_432t4 CATA_432 CATA_432t2 CATA_432t3"),
            ("CATA_488", "CATA_488t CATA_488 CATA_488t2"),
            ("CATA_550", "CATA_550 CATA_550t CATA_550t2 CATA_550t3 CATA_550t4 CATA_550t5 CATA_550t6"),
            ("CATA_726", "CATA_726t CATA_726 CATA_726t1")
        };
        Core2026Proof.Check(Cards.All.Where(card => card.ColossalAppendageIds != null).Select(card => card.Id)
            .ToHashSet().SetEquals(layouts.Select(row => row.Body)), "layout inventory covers every Colossal declaration");
        foreach (var (bodyId, layout) in layouts)
        {
            var expected = layout.Split(' ');
            var game = HeraldProof.New(CardClass.HUNTER);
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                var body = Summon(owner, bodyId);
                var actual = owner.BoardZone.Select(m => m.Card.Id).ToArray();
                Core2026Proof.Check(actual.SequenceEqual(expected), bodyId + " left-to-right art: " + string.Join(", ", actual));
                foreach (var limb in ColossalRules.AppendagesOf(body))
                    Core2026Proof.Check(game.PowerHistory.Full.OfType<PowerHistoryFullEntity>().Any(row =>
                        row.Entity.Id == limb.Id && row.Entity.Name == limb.Card.Id), limb.Card.Id + " published with its own identity");
                var created = ColossalRules.AppendagesOf(body).OrderBy(limb => limb.Id).Select(limb => limb.Card.Id).ToArray();
                var retailOrder = bodyId switch
                {
                    "TSC_639" => new[] { "TSC_639t3", "TSC_639t2", "TSC_639t" },
                    "CATA_139" => new[] { "CATA_139t3", "CATA_139t2", "CATA_139t4", "CATA_139t" },
                    "CATA_432" => new[] { "CATA_432t2", "CATA_432t4", "CATA_432t3", "CATA_432t1" },
                    "CATA_150" or "CATA_154" or "CATA_488" or "CATA_726" => new[] { expected[2], expected[0] },
                    _ => null
                };
                if (retailOrder != null)
                    Core2026Proof.Check(created.SequenceEqual(retailOrder), bodyId + " summons in observed order");
                if (bodyId == "CATA_550")
                {
                    var middle = owner.BoardZone.Single(limb => limb.Card.Id == "CATA_550t4");
                    Kill(game, middle);
                    Core2026Proof.Check(owner.BoardZone.Select(m => m.Card.Id).SequenceEqual(expected)
                        && owner.BoardZone.GetSlot(4).Id != middle.Id && body[GameTag.TAG_SCRIPT_DATA_NUM_1] == 92,
                        "Magmaw refills the missing middle segment with matching artwork");
                }
            }
        }
        Console.WriteLine("PASS Dec 20 Colossal art and placement");
    }

    [GroupProof("dec20-hero-death")]
    internal static void HeroDeath()
    {
        var game = HeraldProof.New(CardClass.MAGE);
        var owner = game.Player1;
        var enemy = owner.Opponent;
        enemy.Hero.Damage = enemy.Hero.BaseHealth - 1;
        game.PowerHistory.Last.Clear();
        Play(game, owner, "CS2_029", enemy.Hero);
        var rows = game.PowerHistory.Last;
        int deaths = rows.FindIndex(row => row is PowerHistoryBlockStart block && block.BlockType == BlockType.DEATHS);
        int graveyard = rows.FindIndex(row => row is PowerHistoryTagChange tag && tag.EntityId == enemy.Hero.Id
            && tag.Tag == GameTag.ZONE && tag.Value == (int)Zone.GRAVEYARD);
        int won = rows.FindIndex(row => row is PowerHistoryTagChange tag && tag.EntityId == owner.Id
            && tag.Tag == GameTag.PLAYSTATE && tag.Value == (int)PlayState.WON);
        Core2026Proof.Check(deaths >= 0 && graveyard > deaths && won > graveyard,
            "lethal hit publishes the defeated hero's death before terminal PLAYSTATE");
    }

    [GroupProof("dec20-shadowflame")]
    internal static void Shadowflame()
    {
        foreach (string id in new[] { "EX1_303", "VAN_EX1_303" })
        {
            var game = HeraldProof.New(CardClass.WARLOCK);
            var owner = game.Player1;
            var sacrifice = Summon(owner, "CS2_182");
            var victims = Enumerable.Range(0, 3).Select(_ => Summon(owner.Opponent, "CS2_182")).ToArray();
            game.PowerHistory.Last.Clear();
            if (!Cards.TryFromId(id, out _))
            {
                var history = game.PowerHistory;
                history.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, owner.Hero.Id, "", -1, sacrifice.Id, sourceCardId: id));
                history.TargetRange(new[] { sacrifice.Id }, isHeader: true);
                history.TargetRange(victims.Select(victim => victim.Id));
                Core2026Proof.Check(history.Last.OfType<PowerHistoryMetaData>().Where(row => row.Type == MetaDataType.TARGET)
                    .SelectMany(row => row.Info).SequenceEqual(new[] { sacrifice.Id }), id + " retains only the sacrifice target");
                history.Add(PowerHistoryBuilder.BlockEnd());
                continue;
            }
            var spell = Play(game, owner, id, sacrifice);
            var rows = game.PowerHistory.Last;
            Core2026Proof.Check(rows.OfType<PowerHistoryMetaData>().Where(row => row.Type == MetaDataType.TARGET && row.Data == spell.Id)
                .SelectMany(row => row.Info).SequenceEqual(new[] { sacrifice.Id }), id + " plays its board-wide cue once at the sacrifice");
            Core2026Proof.Check(sacrifice.Zone.Type == Zone.GRAVEYARD && victims.All(victim => victim.Damage == 4),
                id + " still hits every enemy minion");
        }
    }

    [GroupProof("dec20-aviana-moon")]
    internal static void AvianaMoon()
    {
        var game = HeraldProof.New(CardClass.DRUID);
        var owner = game.Player1;
        Play(game, owner, "EDR_895");
        game.PowerHistory.Last.Clear();
        for (int i = 0; i < 3; i++)
        {
            game.Process(EndTurnTask.Any(owner));
            game.Process(EndTurnTask.Any(owner.Opponent));
        }
        var cues = game.PowerHistory.Full.OfType<PowerHistorySubSpellStart>().Select(row => row.SpellPrefabGuid.Split(':')[0]);
        Core2026Proof.Check(cues.Where(name => name.StartsWith("EDRFX_AvianaElunesChosen_", StringComparison.Ordinal)).SequenceEqual(new[] {
            "EDRFX_AvianaElunesChosen_StartOfTurn", "EDRFX_AvianaElunesChosen_StartOfTurn",
            "EDRFX_AvianaElunesChosen_StartOfTurnComplete", "EDRFX_AvianaElunesChosen_DeckBuff_Super",
            "EDRFX_AvianaElunesChosen_BuffImpactAE_Super" }), "Aviana emits two moon transitions and three full moon cues");
    }
    [GroupProof("dec20-replay-effects")]
    internal static void Shudderwock()
    {
        var game = HeraldProof.New(CardClass.SHAMAN);
        var owner = game.Player1;
        var enemy = Summon(owner.Opponent, "CS2_182");
        Play(game, owner, "CS2_189", enemy);
        game.PowerHistory.Last.Clear();
        var shudderwock = Play(game, owner, "GIL_820");
        Core2026Proof.Check(game.PowerHistory.Last.OfType<PowerHistoryBlockStart>().Any(row =>
            row.Source == shudderwock.Id && row.BlockType == BlockType.POWER && row.EffectCardId == "CS2_189"),
            "Shudderwock's replay uses its live actor and the repeated Battlecry's effect identity");
    }

    [GroupProof("dec20-secret-defender")]
    internal static void NobleSacrifice()
    {
        foreach (string id in new[] { "EX1_130", "VAN_EX1_130" })
        {
            var game = HeraldProof.New(CardClass.PALADIN);
            var owner = game.Player1;
            if (!Cards.TryFromId(id, out _))
            {
                var block = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, 1, "", -1, 0,
                    effectIndex: 0, triggerKeyword: (int)GameTag.SECRET, sourceCardId: id);
                Core2026Proof.Check(SabberStoneCore.Presentation.SubSpellRecipes.Find(block, id,
                    SabberStoneCore.Presentation.VisualPhase.Summon)?.Prefab.StartsWith("NobleSacrifice_DeathOverrideSpawn:") == true,
                    id + " uses the same authored spawn without the optional Classic catalog");
                continue;
            }
            var secret = Play(game, owner, id);
            End(game);
            var attacker = Summon(owner.Opponent, "CS2_182");
            game.PowerHistory.Last.Clear();
            Attack(game, attacker, owner.Hero);
            var rows = game.PowerHistory.Last;
            Core2026Proof.Check(rows.OfType<PowerHistoryBlockStart>().Any(row =>
                row.Source == secret.Id && row.BlockType == BlockType.TRIGGER && row.TriggerKeyword == (int)GameTag.SECRET
                && row.EffectIndex == 0), id + " retains its retail Secret trigger");
            Core2026Proof.Check(rows.OfType<PowerHistorySubSpellStart>().Any(row =>
                row.SpellPrefabGuid.StartsWith("NobleSacrifice_DeathOverrideSpawn:")), id + " plays its authored Defender spawn effect");
            Core2026Proof.Check(rows.OfType<PowerHistoryFullEntity>().Any(row =>
                row.Entity.Name.EndsWith("EX1_130a", StringComparison.Ordinal)
                && row.Entity.Tags.TryGetValue(GameTag.ZONE, out int zone) && zone == (int)Zone.PLAY),
                id + " creates the Defender directly in play");
        }
    }

    [GroupProof("dec20-corpse-effects")]
    internal static void CorpseEffects()
    {
        var game = DeathKnightC1Proof.NewGame(1);
        var owner = game.Player1;
        CorpseRules.Gain(owner, 5);
        Play(game, owner, "RLK_060");
        Core2026Proof.Check(game.PowerHistory.Last.OfType<PowerHistorySubSpellStart>().Any(row =>
            row.SpellPrefabGuid.StartsWith("ReuseFX_Necrotic_DeathKnight_OverrideSpawn_FromCorpse_Super_Random:")),
            "Army of the Dead has its corpse summon cue");
        StandardSetsProof.ParkBoard(owner);
        Summon(owner, "CORE_RLK_745");
        CorpseRules.Gain(owner, 4);
        End(game);
        Core2026Proof.Check(game.PowerHistory.Last.OfType<PowerHistorySubSpellStart>().Any(row =>
            row.SpellPrefabGuid.StartsWith("ReuseFX_Necrotic_DeathKnight_OverrideSpawn_FromCorpse_Super:")),
            "Malignant Horror has its corpse summon cue");
    }
    [GroupProof("dec20-securitybot-effects")]
    internal static void Securitybot()
    {
        var game = HeraldProof.New(CardClass.SHAMAN);
        var owner = game.Player1;
        Summon(owner, "CS2_182");
        var bot = Play(game, owner, "JAIL_457");
        Core2026Proof.Check(game.PowerHistory.Last.OfType<PowerHistoryBlockStart>().Any(row =>
            row.Source == bot.Id && row.BlockType == BlockType.TRIGGER && row.TriggerKeyword == 4533),
            "Securitybot's buff uses its retail Battlecry trigger");
        Core2026Proof.Check(game.PowerHistory.Last.OfType<PowerHistorySubSpellStart>().Any(row =>
            row.SpellPrefabGuid.StartsWith("ReuseFX_Mech_BuffImpact_Gears_Sparks_Super:")), "Securitybot plays its sparks cue");
    }

    [GroupProof("dec20-egghatch-effects")]
    internal static void EggHatch()
    {
        var game = HeraldProof.New(CardClass.MAGE);
        var egg = Summon(game.Player1, "TLC_831");
        Summon(game.Player2, "CS2_182");
        game.PowerHistory.Last.Clear();
        Kill(game, egg);
        var rows = game.PowerHistory.Last;
        int hatch = rows.FindIndex(row => row is PowerHistoryFullEntity full && full.Entity.Name == "TLC_831t");
        int timing = rows.FindIndex(row => row is PowerHistoryMetaData meta && meta.Type == MetaDataType.EFFECT_TIMING);
        Core2026Proof.Check(hatch >= 0 && timing > hatch, "Pterrordax Egg carries retail effect timing after the hatch");
    }
}
