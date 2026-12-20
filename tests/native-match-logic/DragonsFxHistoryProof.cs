using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Engine-level history proofs for Descent of Dragons & Galakrond's Awakening (client-free).
internal static class DragonsFxHistoryProof
{
    internal static void Run()
    {
        var failures = new List<string>();
        foreach (var proof in new (string Name, Action Run)[] {
            ("Galakrond invoke, tier upgrade and play history", GalakrondInvokeAndUpgrade),
            ("Rolling Fireball intro and roll sub-spells", RollingFireballSubSpells),
            ("Flik Skyshiv primary and secondary battlecry sub-spells", FlikSkyshivSubSpells),
            ("Sidequest TRIGGER keyword 1192 and parallel Sidequests", SidequestTriggerAndParallel),
            ("Deathwing Mad Aspect and Ramming Speed ATTACK sub-blocks", ForcedAttackSubBlocks),
            ("Chaos Gazer TARGET metadata and Twin Tyrant snowball sub-spell", ChaosGazerAndTwinTyrant),
            ("Murozond EffectIndex=1 continuous spell and single Intro sub-spell", MurozondContinuousSpell),
            ("Sathrovarr missile, hand, deck and board copy sub-spells", SathrovarrSubSpells),
            ("Kronx Dragonhoof Devastation sub-spells", KronxDevastationSubSpells),
            ("Awaken! Invoke and BothSides whirlwind sub-spell", AwakenWhirlwindSubSpell),
            ("Ysera Dream Portal and Waxadred Candle shuffle histories", ShuffleAndCastWhenDrawn),
            ("Dwarven Sharpshooter STEADY_SHOT_CAN_TARGET tag changes", SharpshooterSteadyShotTag),
        })
        {
            try { proof.Run(); Console.WriteLine("PASS " + proof.Name); }
            catch (Exception error) { failures.Add(proof.Name + ": " + error.Message); Console.WriteLine("FAIL " + failures[^1]); }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }

    private static Game Fixture(CardClass p1Class, CardClass p2Class = CardClass.MAGE, List<Card> p1Deck = null)
    {
        var deck1 = p1Deck ?? Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = 11, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = p1Class, Player2HeroClass = p2Class, History = true, Logging = false,
            Player1Deck = deck1,
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    private static IPlayable Play(Game game, string id, ICharacter target = null)
    {
        var card = Entity.FromCard(game.Player1, Cards.FromId(id), zone: game.Player1.HandZone);
        Check(game.Process(PlayCardTask.Any(game.Player1, card, target)), "play " + id);
        return card;
    }

    private static void GalakrondInvokeAndUpgrade()
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 29).Append(Cards.FromId("DRG_650")).ToList();
        var game = Fixture(CardClass.WARRIOR, p1Deck: deck);
        var p = game.Player1;
        // Move Galakrond into hand so we can verify TAG_SCRIPT_DATA_NUM_1 and CHANGE_ENTITY preserving Id.
        var gala = p.DeckZone.First(e => e.Card.Id == "DRG_650");
        Generic.Draw(p, gala);
        int galaId = gala.Id;

        int firstCursor = game.PowerHistory.Full.Count;
        var firstInvoke = Play(game, "DRG_242");
        Check(p[GameTag.INVOKE_COUNTER] == 1, "INVOKE_COUNTER == 1 after first Invoke");
        Check(gala[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "Galakrond TAG_SCRIPT_DATA_NUM_1 == 1 after 1 Invoke");
        int proxyId = p[GameTag.PROXY_GALAKROND];
        IPlayable proxy = null;
        Check(proxyId > 0 && game.IdEntityDic.TryGetValue(proxyId, out proxy) && proxy.Card.Id == "DRG_650",
            "PROXY_GALAKROND created on first Invoke pointing to DRG_650 proxy");
        Check(proxy[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "Proxy Galakrond TAG_SCRIPT_DATA_NUM_1 == 1 after 1 Invoke");
        var firstSlice = game.PowerHistory.Full.Skip(firstCursor).ToList();
        int proxyTagIdx = firstSlice.FindIndex(e => e is PowerHistoryTagChange tc && tc.EntityId == p.Id && tc.Tag == GameTag.PROXY_GALAKROND && tc.Value == proxyId);
        int powerBlockIdx = firstSlice.FindIndex(e => e is PowerHistoryBlockStart b && b.BlockType == BlockType.POWER && b.Source == firstInvoke.Id);
        Check(proxyTagIdx >= 0 && powerBlockIdx > proxyTagIdx,
            "PROXY_GALAKROND tag is published before the Invoke card's POWER block opens");

        p.UsedMana = 0;
        int secondCursor = game.PowerHistory.Full.Count;
        Play(game, "DRG_242");
        Check(p[GameTag.INVOKE_COUNTER] == 2, "INVOKE_COUNTER == 2 after second Invoke");
        var tier2 = game.IdEntityDic[galaId];
        Check(tier2.Card.Id == "DRG_650t2" && tier2[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0,
            "Galakrond upgrades in place to DRG_650t2 preserving EntityId and resetting progress");
        Check(game.PowerHistory.Full.OfType<PowerHistoryChangeEntity>()
            .Any(e => e.Entity.Id == galaId && e.CardId == "DRG_650t2"),
            "PowerHistory emits CHANGE_ENTITY to DRG_650t2");
        var secondSlice = game.PowerHistory.Full.Skip(secondCursor).ToList();
        Check(secondSlice.OfType<PowerHistoryBlockStart>().Any(b => b.BlockType == BlockType.TRIGGER && b.Source == proxyId && b.EffectIndex == 0),
            "Proxy upgrade emits TRIGGER block sourced from PROXY_GALAKROND with EffectIndex=0");
        Check(secondSlice.OfType<PowerHistoryChangeEntity>().Any(e => e.Entity.Id == proxyId && e.CardId == "DRG_650t2"),
            "Proxy upgrade emits CHANGE_ENTITY upgrading proxy to DRG_650t2");

        p.UsedMana = 0;
        Play(game, "DRG_242");
        p.UsedMana = 0;
        Play(game, "DRG_242");
        var tier3 = game.IdEntityDic[galaId];
        Check(tier3.Card.Id == "DRG_650t3", "Galakrond upgrades to tier-3 DRG_650t3 after 4 Invokes");

        p.UsedMana = 0;
        Check(game.Process(PlayCardTask.Any(p, (IPlayable)tier3)), "play tier-3 Galakrond");
        Check(p.Hero.Card.Id == "DRG_650t3", "Warrior hero becomes DRG_650t3");
        Check(p.Hero.HeroPower.Card.Id == "DRG_238p", "Hero Power becomes Galakrond's Might (DRG_238p)");
        Check(p.Hero.Weapon?.Card.Id == "DRG_238ht", "Tier-3 Galakrond equips 5/2 Dragon Claw");
        Check(p[GameTag.GALAKROND_IN_PLAY] == 1, "GALAKROND_IN_PLAY set to 1");
    }

    private static void RollingFireballSubSpells()
    {
        var game = Fixture(CardClass.MAGE);
        var p = game.Player1;
        var m1 = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_120"), zone: p.Opponent.BoardZone); // 2/3
        var m2 = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_120"), zone: p.Opponent.BoardZone); // 2/3
        var m3 = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone); // 4/5

        int cursor = game.PowerHistory.Full.Count;
        Play(game, "DRG_321", m1); // 8 damage: 3 to m1, 3 to m2, 2 to m3
        var subs = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellStart>().ToArray();
        Check(subs.Length == 3, "Rolling Fireball emits 1 intro + 2 roll sub-spells, got " + subs.Length);
        Check(subs[0].SpellPrefabGuid.Contains("e356cb4871f4bc1408c3106661e79b65")
            && subs[0].Source == p.Hero.Id && subs[0].Targets.SequenceEqual(new[] { m1.Id }),
            "First hit emits RollingFireball_Intro_FX from caster hero to first target");
        Check(subs[1].SpellPrefabGuid.Contains("161d5760bd9de1e41baf4c5611e61eed")
            && subs[1].Source == m1.Id && subs[1].Targets.SequenceEqual(new[] { m2.Id }),
            "Second hit emits Fireball_NoIdle_FX rolling from m1 to m2");
        Check(subs[2].SpellPrefabGuid.Contains("161d5760bd9de1e41baf4c5611e61eed")
            && subs[2].Source == m2.Id && subs[2].Targets.SequenceEqual(new[] { m3.Id }),
            "Third hit emits Fireball_NoIdle_FX rolling from m2 to m3");
        Check(game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellEnd>().Count() == 3,
            "Every Rolling Fireball sub-spell closes with SUB_SPELL_END");
    }

    private static void FlikSkyshivSubSpells()
    {
        var game = Fixture(CardClass.ROGUE);
        var p = game.Player1;
        var primary = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_120"), zone: p.Opponent.BoardZone);
        var copyBoard = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_120"), zone: p.Opponent.BoardZone);
        var copyHand = Entity.FromCard(p, Cards.FromId("CS2_120"), zone: p.HandZone);

        int cursor = game.PowerHistory.Full.Count;
        var flik = Play(game, "DRG_037", primary);
        var subs = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellStart>().ToArray();
        Check(subs.Length >= 3, "Flik Skyshiv emits primary + board secondary + hand secondary sub-spells, got " + subs.Length);
        Check(subs[0].SpellPrefabGuid.Contains("de2d29bd758679f40ad4e4fdab58f9eb")
            && subs[0].Source == flik.Id && subs[0].Targets.SequenceEqual(new[] { primary.Id }),
            "Primary battlecry sub-spell uses FlikSkyshiv_Battlecry_Primary_FX from Flik to primary target");
        Check(subs[1].SpellPrefabGuid.Contains("5a7a446b3bd89494cae17a13e21630fe")
            && subs[1].Source == primary.Id && subs[1].Targets.SequenceEqual(new[] { copyBoard.Id }),
            "Board secondary sub-spell uses FlikSkyshiv_Battlecry_Secondary_FX from primary to board copy");
        Check(subs[2].SpellPrefabGuid.Contains("5a7a446b3bd89494cae17a13e21630fe")
            && subs[2].Source == primary.Id && subs[2].Targets.SequenceEqual(new[] { copyHand.Id }),
            "Hand secondary sub-spell uses FlikSkyshiv_Battlecry_Secondary_FX from primary to hand copy");
        Check(game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellEnd>().Count() == subs.Length,
            "Every Flik Skyshiv sub-spell closes with SUB_SPELL_END");
    }

    private static void SidequestTriggerAndParallel()
    {
        var game = Fixture(CardClass.HUNTER);
        var p = game.Player1;
        var q1 = Play(game, "DRG_251"); // Clear the Way (3 Rush minions)
        var q2 = Play(game, "DRG_255"); // Toxic Reinforcements (3 Hero Powers)
        Check(p.SecretZone.ModernQuests.Count == 2, "Two distinct Sidequests coexist in SecretZone");
        Check(!QuestRules.CanInstall(p, Cards.FromId("DRG_251")), "Duplicate active Sidequest is rejected");

        for (int i = 0; i < 3; i++)
        {
            p.UsedMana = 0;
            Play(game, "DRG_010"); // Diving Gryphon (Rush)
        }
        Check(q1.Zone.Type == Zone.GRAVEYARD, "Completed Sidequest moves to Graveyard");
        Check(q2.Zone.Type == Zone.SECRET, "Other Sidequest remains active in SecretZone");
        Check(p.BoardZone.Interactable.Any(m => m.Card.Id == "DRG_251t"), "Clear the Way summons 4/4 Rush Gryphon");
        var trigger = game.PowerHistory.Full.OfType<PowerHistoryBlockStart>()
            .LastOrDefault(b => b.BlockType == BlockType.TRIGGER && b.Source == q1.Id);
        Check(trigger != null && trigger.TriggerKeyword == (int)GameTag.SIDEQUEST,
            "Sidequest completion TRIGGER carries TriggerKeyword=1192 (SIDEQUEST), got " + trigger?.TriggerKeyword);
    }

    private static void ForcedAttackSubBlocks()
    {
        var game = Fixture(CardClass.WARRIOR);
        var p = game.Player1;
        Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        Entity.FromCard(p.Opponent, Cards.FromId("CS2_120"), zone: p.Opponent.BoardZone);
        int cursor = game.PowerHistory.Full.Count;
        var dw = Play(game, "DRG_026"); // Deathwing, Mad Aspect
        var slice = game.PowerHistory.Full.Skip(cursor).ToArray();
        Check(slice.OfType<PowerHistoryBlockStart>().Count(b => b.BlockType == BlockType.ATTACK) >= 2,
            "Deathwing Mad Aspect emits ATTACK sub-blocks for each fight");

        p.UsedMana = 0;
        var left = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        var right = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        cursor = game.PowerHistory.Full.Count;
        Play(game, "DRG_022", left); // Ramming Speed -> attacks right (Data=0)
        slice = game.PowerHistory.Full.Skip(cursor).ToArray();
        Check(slice.OfType<PowerHistoryBlockStart>().Any(b => b.BlockType == BlockType.ATTACK),
            "Ramming Speed emits ATTACK sub-block");
        Check(slice.OfType<PowerHistoryMetaData>().Any(m => m.Type == MetaDataType.EFFECT_SELECTION
            && m.Data == 0 && m.Info != null && m.Info.Contains(left.Id)),
            "Ramming Speed attacking right emits EFFECT_SELECTION Data=0");

        p.UsedMana = 0;
        cursor = game.PowerHistory.Full.Count;
        Play(game, "DRG_022", right); // Ramming Speed -> attacks left (Data=1)
        slice = game.PowerHistory.Full.Skip(cursor).ToArray();
        Check(slice.OfType<PowerHistoryMetaData>().Any(m => m.Type == MetaDataType.EFFECT_SELECTION
            && m.Data == 1 && m.Info != null && m.Info.Contains(right.Id)),
            "Ramming Speed attacking left emits EFFECT_SELECTION Data=1");
    }

    private static void ChaosGazerAndTwinTyrant()
    {
        var game = Fixture(CardClass.WARLOCK);
        var p = game.Player1;
        foreach (var h in p.Opponent.HandZone.ToArray()) p.Opponent.SetasideZone.Add(p.Opponent.HandZone.Remove(h));
        var oppCard = Entity.FromCard(p.Opponent, Cards.FromId("CS2_120"), zone: p.Opponent.HandZone);
        p.Opponent.BaseMana = 5;

        int cursor = game.PowerHistory.Full.Count;
        var gazer = Play(game, "YOD_027");
        var slice = game.PowerHistory.Full.Skip(cursor).ToArray();
        Check(slice.OfType<PowerHistoryMetaData>().Any(m => m.Type == MetaDataType.TARGET
            && m.Data == gazer.Id && m.Info != null && m.Info.Contains(oppCard.Id)),
            "Chaos Gazer emits TARGET metadata pointing at the cursed opponent hand card");

        p.UsedMana = 0;
        var e1 = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        var e2 = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        cursor = game.PowerHistory.Full.Count;
        var tyrant = Play(game, "DRG_213");
        var subs = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellStart>().ToArray();
        Check(subs.Length == 1 && subs[0].SpellPrefabGuid.Contains("d5fad6e8b721b1c4981a52b26f546955")
            && subs[0].Source == tyrant.Id && subs[0].Targets.Count == 2
            && subs[0].Targets.Contains(e1.Id) && subs[0].Targets.Contains(e2.Id),
            "Twin Tyrant emits ReuseFX_Missile_Ice_Snowball_Medium_Super targeting both enemy minions");
    }

    private static void MurozondContinuousSpell()
    {
        var game = Fixture(CardClass.PRIEST, CardClass.MAGE);
        var p1 = game.Player1;
        var p2 = game.Player2;
        game.Process(EndTurnTask.Any(p1));
        p2.BaseMana = 10;
        p2.UsedMana = 0;
        var c1 = Entity.FromCard(p2, Cards.FromId("CS2_231"), zone: p2.HandZone);
        var c2 = Entity.FromCard(p2, Cards.FromId("CS2_120"), zone: p2.HandZone);
        Check(game.Process(PlayCardTask.Any(p2, c1)), "opponent plays Wisp");
        Check(game.Process(PlayCardTask.Any(p2, c2)), "opponent plays River Crocolisk");
        game.Process(EndTurnTask.Any(p2));

        p1.BaseMana = 10;
        p1.UsedMana = 0;
        int cursor = game.PowerHistory.Full.Count;
        var murozond = Play(game, "DRG_090");
        var slice = game.PowerHistory.Full.Skip(cursor).ToArray();
        var powerStarts = slice.OfType<PowerHistoryBlockStart>()
            .Where(b => b.BlockType == BlockType.POWER && b.Source == murozond.Id).ToArray();
        Check(powerStarts.Length == 1 && powerStarts[0].EffectIndex == 1,
            "Murozond POWER block sets EffectIndex=1 (YoggSaronSpell continuous mist)");
        var introSubs = slice.OfType<PowerHistorySubSpellStart>()
            .Where(s => s.SpellPrefabGuid.Contains("8538a641470e384488c40c657a5d99eb")).ToArray();
        Check(introSubs.Length == 1 && introSubs[0].Source == murozond.Id,
            "Murozond emits Murozond_YoggSaron_Intro_FX exactly once across 2 replayed cards, got " + introSubs.Length);
    }

    private static void SathrovarrSubSpells()
    {
        var game = Fixture(CardClass.WARLOCK);
        var p = game.Player1;
        var ally = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);

        int cursor = game.PowerHistory.Full.Count;
        var sath = Play(game, "DRG_402", ally);
        var slice = game.PowerHistory.Full.Skip(cursor).ToArray();
        var subs = slice.OfType<PowerHistorySubSpellStart>().ToArray();
        Check(subs.Length == 4, "Sathrovarr emits 4 sub-spells (missile, hand, deck, board), got " + subs.Length);
        Check(subs[0].SpellPrefabGuid.Contains("51cbf380097c75a47add6cf1c139b541")
            && subs[0].Source == sath.Id && subs[0].Targets.SequenceEqual(new[] { ally.Id }),
            "Sathrovarr sub-spell 0 is Initial_Missile_FX from Sathrovarr to ally");
        Check(subs[1].SpellPrefabGuid.Contains("b70c4cf4d8055d84681117165357bb5e")
            && subs[1].Source == ally.Id && subs[1].Targets.Count == 0,
            "Sathrovarr sub-spell 1 is SpawnToHand from ally");
        Check(subs[2].SpellPrefabGuid.Contains("7a6bb1b985a5fab438e3cc65be215cfa")
            && subs[2].Source == ally.Id && subs[2].Targets.Count == 0,
            "Sathrovarr sub-spell 2 is SpawnToDeck_FX from ally");
        Check(subs[3].SpellPrefabGuid.Contains("9d08d8eb711ca2c4cbf78ff26e04446f")
            && subs[3].Source == ally.Id && subs[3].Targets.Count == 0,
            "Sathrovarr sub-spell 3 is OverrideSpawn from ally");
        Check(slice.OfType<PowerHistorySubSpellEnd>().Count() == 4, "All 4 Sathrovarr sub-spells close");
    }

    private static void KronxDevastationSubSpells()
    {
        var expected = new[] {
            ("DRG_099t1", new[] { "4addfbc638e7214418fb9487f6962363", "3a808d952a32c00498f36c041f42e798" }),
            ("DRG_099t2", new[] { "c58125b61431f974aadff07ac2eada4d" }),
            ("DRG_099t3", new[] { "e869d49a23d66e040925280509303402" }),
            ("DRG_099t4", new[] { "805d3d771e0f834479d640f41c4290ae" }),
        };
        foreach (var (choiceId, guids) in expected)
        {
            var game = Fixture(CardClass.WARRIOR);
            var p = game.Player1;
            Play(game, "DRG_650");
            p.UsedMana = 0;
            Entity.FromCard(p, Cards.FromId("CS2_120"), zone: p.BoardZone);
            Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
            int cursor = game.PowerHistory.Full.Count;
            Play(game, "DRG_099");
            var pick = p.Choice.Choices.First(id => game.IdEntityDic[id].Card.Id == choiceId);
            var view = game.GetPendingDecisions().Single();
            Check(game.TryAnswer(new DecisionAnswer(view.Id, view.ControllerId, new[] { pick }), out var err),
                "choose Kronx Devastation " + choiceId + ": " + err);
            var subs = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellStart>().ToArray();
            foreach (var guid in guids)
                Check(subs.Any(s => s.SpellPrefabGuid.Contains(guid)),
                    "Kronx " + choiceId + " emits sub-spell containing " + guid);
        }
    }

    private static void AwakenWhirlwindSubSpell()
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 29).Append(Cards.FromId("DRG_650")).ToList();
        var game = Fixture(CardClass.WARRIOR, p1Deck: deck);
        var p = game.Player1;
        Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        int cursor = game.PowerHistory.Full.Count;
        Play(game, "DRG_249");
        var subs = game.PowerHistory.Full.Skip(cursor).OfType<PowerHistorySubSpellStart>().ToArray();
        Check(subs.Any(s => s.SpellPrefabGuid.Contains("f1722cde2625d9c4daa22eb757ed698d")
            && s.Source == p.Hero.Id && s.Targets.Count == 0),
            "Awaken! emits ReuseFX_AE_Physical_Whirlwind_Small_BothSides from friendly hero");
    }

    private static void ShuffleAndCastWhenDrawn()
    {
        var game = Fixture(CardClass.DRUID);
        var p = game.Player1;
        // Empty deck first so we draw Dream Portal immediately
        foreach (var e in p.DeckZone.ToArray()) p.SetasideZone.Add(p.DeckZone.Remove(e));
        int cursor = game.PowerHistory.Full.Count;
        Play(game, "DRG_320"); // Ysera, Unleashed shuffles 7 Dream Portals
        Check(p.DeckZone.Count == 7 && p.DeckZone.All(e => e.Card.Id == "DRG_320t"),
            "Ysera shuffles 7 Dream Portals into deck");
        var portalIds = p.DeckZone.Select(e => e.Id).ToHashSet();
        Check(game.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryFullEntity>()
            .Count(f => portalIds.Contains(f.Entity.Id)
                && f.Entity.Tags.TryGetValue(GameTag.ZONE, out int z) && z == (int)Zone.DECK) == 7,
            "PowerHistory emits 7 FULL_ENTITY rows in Zone.DECK for Dream Portals");

        // Add a non-portal card at bottom then draw a portal to trigger Casts When Drawn
        Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
        Generic.Draw(p, p.DeckZone.First(e => e.Card.Id == "DRG_320t"));
        game.DeathProcessingAndAuraUpdate();
        Check(p.BoardZone.Interactable.Count(m => m.IsRace(Race.DRAGON)) >= 2,
            "Drawing Dream Portal auto-casts and summons a random Dragon");
    }

    private static void SharpshooterSteadyShotTag()
    {
        var game = Fixture(CardClass.HUNTER);
        var p = game.Player1;
        var enemy = (Minion)Entity.FromCard(p.Opponent, Cards.FromId("CS2_182"), zone: p.Opponent.BoardZone);
        int cursor = game.PowerHistory.Full.Count;
        var ss = (Minion)Play(game, "DRG_253");
        Check(p[GameTag.STEADY_SHOT_CAN_TARGET] == 1, "Controller STEADY_SHOT_CAN_TARGET == 1 while Dwarven Sharpshooter lives");
        Check(game.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryTagChange>()
            .Any(tc => tc.EntityId == p.Id && tc.Tag == GameTag.STEADY_SHOT_CAN_TARGET && tc.Value == 1),
            "PowerHistory emits STEADY_SHOT_CAN_TARGET=1 on Controller");
        Check(p.Options().Any(o => o.PlayerTaskType == PlayerTaskType.HERO_POWER && o.Target == enemy),
            "Steady Shot legal options include enemy minion");

        cursor = game.PowerHistory.Full.Count;
        ss.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(p[GameTag.STEADY_SHOT_CAN_TARGET] == 0, "Controller STEADY_SHOT_CAN_TARGET clears to 0 on death");
        Check(game.PowerHistory.Full.Skip(cursor).OfType<PowerHistoryTagChange>()
            .Any(tc => tc.EntityId == p.Id && tc.Tag == GameTag.STEADY_SHOT_CAN_TARGET && tc.Value == 0),
            "PowerHistory emits STEADY_SHOT_CAN_TARGET=0 when Sharpshooter dies");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("DragonsFxHistoryProof: " + message);
    }
}
