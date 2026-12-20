using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class WildFxHistoryProof
{
    internal static void Run()
    {
        var failures = new List<string>();
        foreach (var proof in new (string Name, Action Run)[] {
            ("Inspire keyword", Inspire), ("Seeker self target", Seeker),
            ("Coliseum survivor targets", Coliseum), ("Confuse targets", Confuse),
            ("Brawl survivor targets", Brawl),
            ("Magtheridon dormant & awaken block", MagtheridonAwaken),
            ("Soul Mirror copy attack blocks", SoulMirrorAttacks),
            ("Boggspine Knuckles transform targets", BoggspineTargets),
            ("Leoroxx summons as a group", LeoroxxArrivals),
            ("Rocket readies Sporeling", RocketReadiness),
            ("Immolation pulses and Antaen beams", DemonHunterEffects),
            ("Rebirth, Totem and Libram effects", OtherOutlandEffects),
            ("Prime shuffle effects", PrimeShuffles),
            ("Bladestorm wave damage metadata", BladestormDamage),
            ("Lurker stream damage order", LurkerStream),
            ("Unstable Felbolt distinct targets", FelboltTargets),
            ("Unstable Felbolt flushed header", FelboltFlushedHeader),
            ("Subsequent TARGET is not a header", SubsequentTargetRange),
            ("Keli'dan conditional targeting", KelidanConditional) })
        {
            try { proof.Run(); Console.WriteLine("PASS " + proof.Name); }
            catch (Exception error) { failures.Add(proof.Name + ": " + error.Message); Console.WriteLine("FAIL " + failures[^1]); }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }

    private static Game Fixture()
    {
        var game = new Game(new GameConfig { RandomSeed = 9, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1HeroClass = CardClass.HUNTER, Player2HeroClass = CardClass.MAGE, History = true, Logging = false,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(), FormatType = FormatType.FT_WILD });
        game.StartGame();
        game.Player1.BaseMana = 10;
        return game;
    }

    private static Minion Summon(Controller owner, string id) => (Minion)Entity.FromCard(owner, Cards.FromId(id), zone: owner.BoardZone);

    private static IPlayable Play(Game game, string id)
    {
        var card = Entity.FromCard(game.Player1, Cards.FromId(id), zone: game.Player1.HandZone);
        Check(game.Process(PlayCardTask.Any(game.Player1, card)), "play " + id);
        return card;
    }

    private static List<IPowerHistoryEntry> Power(Game game, int source)
    {
        var result = new List<IPowerHistoryEntry>();
        int depth = 0;
        foreach (var entry in game.PowerHistory.Full)
        {
            if (depth == 0 && !(entry is PowerHistoryBlockStart start && start.BlockType == BlockType.POWER && start.Source == source)) continue;
            result.Add(entry);
            if (entry is PowerHistoryBlockStart) depth++;
            if (entry is PowerHistoryBlockEnd && --depth == 0) return result;
        }
        throw new Exception("missing complete POWER block for " + source);
    }

    private static void TargetsBeforeEffects(Game game, int source, params int[] targets)
    {
        var power = Power(game, source);
        var ranges = power.OfType<PowerHistoryMetaData>().Where(meta => meta.Type == MetaDataType.TARGET).ToArray();
        Check(ranges.Length == 1 && ranges[0].Info.SequenceEqual(targets), "expected one TARGET range [" + string.Join(",", targets) + "]");
        Check(power.IndexOf(ranges[0]) < power.FindIndex(entry => entry is PowerHistoryFullEntity || entry is PowerHistoryTagChange),
            "TARGET must precede enchantment/stat/destroy changes");
    }

    private static void Inspire()
    {
        var game = Fixture(); var squire = Summon(game.Player1, "AT_082");
        Check(game.Process(HeroPowerTask.Any(game.Player1)), "use hero power");
        var trigger = game.PowerHistory.Full.OfType<PowerHistoryBlockStart>()
            .Single(entry => entry.BlockType == BlockType.TRIGGER && entry.Source == squire.Id);
        Check(trigger.TriggerKeyword == 403, "AT_082 TRIGGER keyword expected 403, got " + trigger.TriggerKeyword);
        Check(squire.AttackDamage == 2, "Inspire still buffs Attack");
        Check(!game.PowerHistory.Full.OfType<PowerHistoryBlockStart>().Any(entry => entry.Source != squire.Id && entry.TriggerKeyword == 403),
            "unrelated blocks have no INSPIRE keyword");
    }

    private static void Seeker()
    {
        var game = Fixture();
        for (int i = 0; i < 6; i++) Summon(game.Player1, "CS2_182");
        var seeker = (Minion)Play(game, "LOE_116");
        TargetsBeforeEffects(game, seeker.Id, seeker.Id);
        Check(seeker.AttackDamage == 5 && seeker.Health == 5, "Seeker still gains +4/+4");
        var empty = Fixture(); var unbuffed = (Minion)Play(empty, "LOE_116");
        Check(!Power(empty, unbuffed.Id).OfType<PowerHistoryMetaData>().Any(meta => meta.Type == MetaDataType.TARGET), "failed condition has no TARGET");
    }

    private static void Coliseum()
    {
        var game = Fixture(); var keep = Summon(game.Player1, "CS2_182"); var dead = Summon(game.Player1, "CS2_120");
        var enemyKeep = Summon(game.Player2, "CS2_182"); var enemyDead = Summon(game.Player2, "CS2_120");
        var spell = Play(game, "AT_078");
        TargetsBeforeEffects(game, spell.Id, keep.Id, dead.Id, enemyKeep.Id, enemyDead.Id);
        Check(keep.Zone.Type == Zone.PLAY && enemyKeep.Zone.Type == Zone.PLAY && dead.Zone.Type == Zone.GRAVEYARD && enemyDead.Zone.Type == Zone.GRAVEYARD,
            "Coliseum keeps highest Attack minion on each side");
        var empty = Fixture(); var fizzled = Play(empty, "AT_078");
        Check(!Power(empty, fizzled.Id).OfType<PowerHistoryMetaData>().Any(meta => meta.Type == MetaDataType.TARGET), "empty board has no TARGET");
    }

    private static void Confuse()
    {
        var game = Fixture(); var friendly = Summon(game.Player1, "CS2_182"); var enemy = Summon(game.Player2, "CS2_120");
        var spell = Play(game, "AT_016");
        TargetsBeforeEffects(game, spell.Id, friendly.Id, enemy.Id);
        Check(friendly.AttackDamage == 5 && friendly.Health == 4 && enemy.AttackDamage == 3 && enemy.Health == 2, "Confuse still swaps both sides");
        var empty = Fixture(); var fizzled = Play(empty, "AT_016");
        Check(!Power(empty, fizzled.Id).OfType<PowerHistoryMetaData>().Any(meta => meta.Type == MetaDataType.TARGET), "empty board has no TARGET");
    }

    private static void Brawl()
    {
        var game = Fixture();
        var friendly = Summon(game.Player1, "CS2_182");
        var enemyA = Summon(game.Player2, "CS2_120");
        var enemyB = Summon(game.Player2, "CS2_182");
        var sleeper = Summon(game.Player1, "TIME_046");
        var spell = Play(game, "EX1_407");
        TargetsBeforeEffects(game, spell.Id, friendly.Id, enemyA.Id, enemyB.Id);
        var participants = new[] { friendly, enemyA, enemyB };
        var alive = participants.Where(m => m.Zone.Type == Zone.PLAY).ToArray();
        var dead = participants.Where(m => m.Zone.Type == Zone.GRAVEYARD).ToArray();
        Check(alive.Length == 1 && dead.Length == 2 && sleeper.Zone.Type == Zone.PLAY,
            "Brawl leaves one interactable survivor, destroys the rest, and leaves Dormant untouched");
        var power = Power(game, spell.Id);
        var targetMeta = power.OfType<PowerHistoryMetaData>().Single(meta => meta.Type == MetaDataType.TARGET);
        Check(targetMeta.Data == spell.Id, "Brawl TARGET Data identifies the Brawl spell");
        var destroyed = power.OfType<PowerHistoryTagChange>()
            .Where(tc => tc.Tag == GameTag.TO_BE_DESTROYED && tc.Value == 1)
            .Select(tc => tc.EntityId).ToHashSet();
        Check(destroyed.SetEquals(dead.Select(m => m.Id)) && !destroyed.Contains(alive[0].Id),
            "Brawl marks TO_BE_DESTROYED=1 only on losers so BrawlSpell.FindSurvivor() identifies the survivor");
        var foundSurvivor = targetMeta.Info.FirstOrDefault(id => !destroyed.Contains(id));
        Check(foundSurvivor == alive[0].Id, "BrawlSpell.FindSurvivor() resolves the exact surviving minion");
    }

    private static void MagtheridonAwaken()
    {
        var game = Fixture();
        var bystander = Summon(game.Player2, "CS2_182");
        var mag = (Minion)Play(game, "BT_850");
        var playPower = Power(game, mag.Id);
        Check(playPower.OfType<PowerHistoryTagChange>().Any(tc => tc.EntityId == mag.Id && tc.Tag == GameTag.DORMANT && tc.Value == 1),
            "Magtheridon POWER block sets DORMANT=1");
        var warders = game.Player2.BoardZone.Where(m => m.Card.Id == "BT_850t").ToArray();
        Check(warders.Length == 3, "Magtheridon summons 3 Warders");
        var helper = mag.AppliedEnchantments.Single(e => e.Card.Id == "BT_850e");
        Check(helper[GameTag.SCORE_VALUE_1] == 3 && helper[GameTag.SCORE_VALUE_2] == 0, "progress starts at 0/3");
        int cursor = game.PowerHistory.Full.Count;
        foreach (var w in warders)
        {
            w.Destroy();
            game.DeathProcessingAndAuraUpdate();
        }
        Check(!mag.IsDormant && bystander.Zone.Type == Zone.GRAVEYARD, "Magtheridon awakens and wipes bystander");
        var history = game.PowerHistory.Full.Skip(cursor).ToList();
        var ticks = history.OfType<PowerHistoryTagChange>().Where(t => t.EntityId == mag.Id && t.Tag == GameTag.TAG_SCRIPT_DATA_NUM_1).ToArray();
        Check(history.OfType<PowerHistoryTagChange>().Where(t => t.EntityId == helper.Id && t.Tag == GameTag.SCORE_VALUE_2)
            .Select(t => t.Value).SequenceEqual(new[] { 1, 2, 3 }), "progress updates once per Warder");
        Check(history.OfType<PowerHistoryCardSubSpell>().Any(s => s.CardId == "BT_850e" && s.Source == mag.Id),
            "Magtheridon casts the wipe");
        Check(ticks.Select(t => t.Value).SequenceEqual(new[] { 2, 1, 0 }), "Warders count down to zero");
        var awaken = history.OfType<PowerHistoryBlockStart>().Single(b => b.BlockType == BlockType.TRIGGER && b.Source == mag.Id);
        int wake = history.FindIndex(e => e is PowerHistoryTagChange t && t.EntityId == mag.Id && t.Tag == GameTag.DORMANT && t.Value == 0);
        int wipe = history.FindIndex(e => e is PowerHistoryTagChange t && t.EntityId == bystander.Id && t.Tag == GameTag.TO_BE_DESTROYED && t.Value == 1);
        Check(history.IndexOf(ticks.Last()) < history.IndexOf(awaken) && history.IndexOf(awaken) < wake && wake < wipe,
            "third Warder triggers awakening before destruction");
    }

    private static void BoggspineTargets()
    {
        var game = Fixture();
        var knuckles = Play(game, "BT_102");
        var left = Summon(game.Player1, "CS2_182");
        var right = Summon(game.Player1, "CS2_120");
        var enemy = Summon(game.Player2, "CS2_182");
        game.Player1.Hero.IsExhausted = false;
        int cursor = game.PowerHistory.Full.Count;
        Check(game.Process(HeroAttackTask.Any(game.Player1, enemy)), "hero attacks with Knuckles");
        var trigger = game.PowerHistory.Full.Skip(cursor).SkipWhile(e => !(e is PowerHistoryBlockStart b
            && b.BlockType == BlockType.TRIGGER && b.Source == knuckles.Id)).TakeWhile(e => !(e is PowerHistoryBlockEnd)).ToList();
        var targets = trigger.OfType<PowerHistoryMetaData>().Single(m => m.Type == MetaDataType.TARGET);
        Check(targets.Data == knuckles.Id && targets.Info.SequenceEqual(new[] { left.Id, right.Id }),
            "only original friendly minions receive spirit impacts");
        Check(trigger.IndexOf(targets) < trigger.FindIndex(e => e is PowerHistoryFullEntity),
            "impacts precede the evolved minions");
    }

    private static void SoulMirrorAttacks()
    {
        var game = Fixture();
        var originals = new[] { Summon(game.Player2, "CS2_182"), Summon(game.Player2, "CS2_120") };
        var spell = Play(game, "BT_198");
        var power = Power(game, spell.Id);
        var attacks = power.OfType<PowerHistoryBlockStart>().Where(b => b.BlockType == BlockType.ATTACK).ToArray();
        Check(power.OfType<PowerHistoryCardSubSpell>().Where(s => s.CardId == "BT_198")
            .Select(s => s.EffectIndex).SequenceEqual(new[] { 1, 0 }), "Soul Mirror board and copy effects");
        Check(attacks.Length == originals.Length, "one attack per copy");
        for (int i = 0; i < attacks.Length; i++)
        {
            var copy = game.IdEntityDic[attacks[i].Source];
            Check(copy.Controller == game.Player1 && copy.Card.Id == originals[i].Card.Id && attacks[i].Target == originals[i].Id,
                "each copy attacks its own original in board order");
        }
    }

    private static void LeoroxxArrivals()
    {
        var game = Fixture();
        for (int i = 0; i < 3; i++)
            Entity.FromCard(game.Player1, Cards.FromId("CS2_120"), zone: game.Player1.HandZone);
        var actor = Play(game, "BT_214");
        var power = Power(game, actor.Id);
        var group = power.OfType<PowerHistoryCardSubSpell>().Single(s => s.CardId == "BT_214");
        int start = power.IndexOf(group);
        int end = power.FindIndex(start, row => row is PowerHistorySubSpellEnd);
        var departures = power.Skip(start + 1).Take(end - start - 1).OfType<PowerHistoryHideEntity>()
            .Where(t => t.Zone == Zone.SETASIDE).Select(t => t.EntityID).ToArray();
        Check(departures.Length == 3 && departures.SequenceEqual(power.Skip(end + 1).OfType<PowerHistoryTagChange>()
            .Where(t => t.Tag == GameTag.ZONE && t.Value == (int)Zone.PLAY).Select(t => t.EntityId)),
            "one hand impact before three matching board arrivals");
    }

    private static void RocketReadiness()
    {
        var game = Fixture();
        var enemy = Summon(game.Player2, "CS2_182");
        var spore = (Minion)Play(game, "BT_731");
        spore.Health = 6;
        var rocket = Entity.FromCard(game.Player1, Cards.FromId("BT_723"), zone: game.Player1.HandZone);
        Check(game.Process(PlayCardTask.Any(game.Player1, rocket, spore)), "play Rocket");
        Check(spore.IsRush && spore.CanAttack && spore.AttackableByRush, "new Sporeling can attack minions");
        Check(game.Process(MinionAttackTask.Any(game.Player1, spore, enemy)), "rush attack accepted");
        Check(game.Player2.BoardZone.Single().Card.Id == "BT_731", "Sporeling transforms the Yeti");
    }

    private static void DemonHunterEffects()
    {
        var game = Fixture();
        var enemy = Summon(game.Player2, "CS2_182");
        var aura = Play(game, "BT_514");
        Check(Power(game, aura.Id).OfType<PowerHistoryCardSubSpell>().Count(s => s.CardId == "BT_514") == 2
            && enemy.Damage == 2, "two Immolation waves");
        var antaen = (Minion)Play(game, "BT_934");
        Check(SabberStoneCore.Actions.DormantRules.Awaken(antaen), "awaken Antaen");
        var effects = game.PowerHistory.Full.OfType<PowerHistoryCardSubSpell>().Where(s => s.CardId == "BT_934").ToArray();
        Check(effects.Length == 11 && effects[0].EffectIndex == 1
            && effects.Skip(1).All(s => s.EffectIndex == 0 && s.Source == antaen.Id && s.Targets.Count == 1),
            "one awakening followed by ten targeted beams");
    }

    private static void OtherOutlandEffects()
    {
        var game = Fixture();
        var ashes = Summon(game.Player1, "BT_735t");
        Check(game.Process(EndTurnTask.Any(game.Player1)) && game.Process(EndTurnTask.Any(game.Player2)), "reach rebirth");
        Check(game.PowerHistory.Full.OfType<PowerHistoryCardSubSpell>().Where(s => s.CardId == "BT_735" && s.Source == ashes.Id)
            .Select(s => s.EffectIndex).SequenceEqual(new[] { 1, 0 }), "rebirth then post-delay");

        var totem = Summon(game.Player1, "CS2_050");
        var reflection = Entity.FromCard(game.Player1, Cards.FromId("BT_113"), zone: game.Player1.HandZone);
        var wisdom = Entity.FromCard(game.Player1, Cards.FromId("BT_025"), zone: game.Player1.HandZone);
        Check(game.Process(PlayCardTask.Any(game.Player1, reflection, totem)), "copy Totem");
        Check(game.Process(PlayCardTask.Any(game.Player1, wisdom, totem)), "buff Totem");
        totem.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(game.PowerHistory.Full.OfType<PowerHistoryCardSubSpell>().Where(s => s.Source == game.Player1.Hero.Id)
            .Select(s => s.CardId).SequenceEqual(new[] { "BT_113", "BT_025" }), "copy and book return effects");
    }

    private static void PrimeShuffles()
    {
        foreach (string id in new[] { "BT_019", "BT_028", "BT_109", "BT_123", "BT_136", "BT_197", "BT_210", "BT_309", "BT_713" })
        {
            var game = Fixture();
            var minion = Summon(game.Player1, id);
            int cursor = game.PowerHistory.Full.Count;
            minion.Destroy();
            game.DeathProcessingAndAuraUpdate();
            var rows = game.PowerHistory.Full.Skip(cursor).ToArray();
            Check(game.Player1.DeckZone.Any(c => c.Card.Id == id + "t")
                && rows.OfType<PowerHistoryBlockStart>().Any(b => b.Source == minion.Id && b.TriggerKeyword == (int)GameTag.DEATHRATTLE)
                && !rows.OfType<PowerHistorySubSpellStart>().Any(s => s.SpellPrefabGuid == PowerHistory.GeneratedShufflePrefab),
                id + " uses its own shuffle effect");
        }
    }

    private static void LurkerStream()
    {
        var game = Fixture();
        var victims = new[] { Summon(game.Player2, "CS2_120"), Summon(game.Player2, "CS2_120"), Summon(game.Player2, "CS2_182") };
        var source = Entity.FromCard(game.Player1, Cards.FromId("BT_230"), zone: game.Player1.HandZone);
        Check(game.Process(PlayCardTask.Any(game.Player1, source, victims[0])), "play Lurker");
        var power = Power(game, source.Id);
        var stream = power.OfType<PowerHistoryCardSubSpell>().ToArray();
        Check(stream.Select(s => s.EffectIndex).SequenceEqual(new[] { 0, 1, 1, 1, 2 }), "one stream with three hits");
        int stop = power.FindIndex(power.IndexOf(stream.Last()), row => row is PowerHistorySubSpellEnd);
        var deaths = power.OfType<PowerHistoryBlockStart>().Where(b => b.BlockType == BlockType.DEATHS).ToArray();
        Check(stop >= 0 && deaths.Length == 1 && power.IndexOf(deaths[0]) > stop,
            "both lethal hits wait for one death batch after the stream ends");
        for (int i = 0; i < victims.Length; i++)
        {
            var hit = stream[i + 1];
            int start = power.IndexOf(hit);
            int end = power.FindIndex(start, row => row is PowerHistorySubSpellEnd);
            Check(hit.Targets.Single() == victims[i].Id && end > start && end < power.IndexOf(stream[i + 2])
                && power.Skip(start + 1).Take(end - start - 1).OfType<PowerHistoryMetaData>()
                    .Count(m => m.Type == MetaDataType.DAMAGE) == 1, "one hit per stream target in board order");
        }
    }

    private static void BladestormDamage()
    {
        var game = Fixture();
        var low = Summon(game.Player2, "CS2_120"); low.Health = 2;
        var high = Summon(game.Player2, "CS2_182");
        var spell = Play(game, "BT_117");
        var power = Power(game, spell.Id);
        var waves = power.OfType<PowerHistoryCardSubSpell>().ToArray();
        Check(waves.Length == 2, "one native Bladestorm effect per pulse");
        foreach (var wave in waves)
        {
            Check(wave.CardId == "BT_117" && wave.Source == game.Player1.Hero.Id && wave.Targets.Count == 0,
                "Bladestorm plays the board-wide effect from the caster");
            int start = power.IndexOf(wave);
            int end = power.FindIndex(start, row => row is PowerHistorySubSpellEnd);
            Check(end > start && power.Skip(start + 1).Take(end - start - 1).OfType<PowerHistoryMetaData>()
                .Count(m => m.Type == MetaDataType.DAMAGE) == 2, "each visual encloses exactly one wave");
        }
        var events = power.OfType<PowerHistoryMetaData>().Where(m => m.Type is MetaDataType.TARGET or MetaDataType.DAMAGE).ToArray();
        Check(events.Length == 6, "two waves of one range and two hits");
        for (int i = 0; i < events.Length; i += 3)
        {
            Check(events[i].Type == MetaDataType.TARGET && events[i].Data == spell.Id && events[i].Info.SequenceEqual(new[] { low.Id, high.Id })
                && events[i + 1].Type == MetaDataType.DAMAGE && events[i + 1].Info.Single() == low.Id
                && events[i + 2].Type == MetaDataType.DAMAGE && events[i + 2].Info.Single() == high.Id,
                "each wave targets both minions before dealing damage in order");
        }
        Check(low.Zone.Type == Zone.GRAVEYARD && high.Health == 3,
            "Bladestorm emits damage metadata per wave and stops on first death");
    }

    // Unstable Felbolt's play header aims at the enemy; the damage batch adds the random friendly. The
    // header coalesces into the batch range, so each distinct target is published exactly once.
    private static void FelboltTargets()
    {
        var game = Fixture();
        var enemy = Summon(game.Player2, "CS2_182");
        var friendlies = new[] { Summon(game.Player1, "CS2_182"), Summon(game.Player1, "CS2_182") };
        var source = Entity.FromCard(game.Player1, Cards.FromId("BT_199"), zone: game.Player1.HandZone);
        Check(game.Process(PlayCardTask.Any(game.Player1, source, enemy)), "play Felbolt");
        var friendly = friendlies.Single(m => m.Damage == 3);
        TargetsBeforeEffects(game, source.Id, enemy.Id, friendly.Id);
        var power = Power(game, source.Id);
        var range = power.OfType<PowerHistoryMetaData>().Single(m => m.Type == MetaDataType.TARGET);
        Check(game.PowerHistory.Last.Contains(range) && game.PowerHistory.RandomDrawsBefore(range) == 1,
            "coalesced TARGET in both histories carries the friendly selection draw");
        Check(power.OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.DAMAGE)
            .Select(m => m.Info.Single()).SequenceEqual(new[] { enemy.Id, friendly.Id }),
            "one DAMAGE metadata per distinct victim in batch order");
        Check(enemy.Damage == 3 && friendlies.Single(m => m != friendly).Damage == 0, "Felbolt only hits the chosen minions");
    }

    private static void FelboltFlushedHeader()
    {
        var game = Fixture();
        var enemy = Summon(game.Player2, "CS2_182");
        var friendlies = new[] { Summon(game.Player1, "CS2_182"), Summon(game.Player1, "CS2_182") };
        var source = Entity.FromCard(game.Player1, Cards.FromId("BT_199"), zone: game.Player1.HandZone);
        var history = game.PowerHistory;
        PowerHistoryMetaData flushed = null;
        game.RandomHappenedEvent += (_, _) => {
            flushed = history.Last.OfType<PowerHistoryMetaData>().Single(m => m.Type == MetaDataType.TARGET && m.Data == source.Id);
            history.Last.Clear();
        };

        Check(game.Process(PlayCardTask.Any(game.Player1, source, enemy)), "play Felbolt across a flush");
        var friendly = friendlies.Single(m => m.Damage == 3);
        var ranges = Power(game, source.Id).OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.TARGET).ToArray();
        Check(ranges.Length == 2 && ranges[0] == flushed && flushed.Info.SequenceEqual(new[] { enemy.Id }),
            "Full preserves the flushed header before the new batch TARGET");
        var batch = ranges[1];
        Check(history.Last.OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.TARGET).SequenceEqual(new[] { batch })
            && batch.Info.SequenceEqual(new[] { enemy.Id, friendly.Id }) && history.RandomDrawsBefore(batch) == 1,
            "the new packet contains the batch range and its random draw");
    }

    private static void SubsequentTargetRange()
    {
        var game = Fixture();
        var first = Summon(game.Player2, "CS2_182");
        var second = Summon(game.Player2, "CS2_182");
        var third = Summon(game.Player1, "CS2_182");
        var source = Entity.FromCard(game.Player1, Cards.FromId("BT_199"), zone: game.Player1.HandZone);
        var history = game.PowerHistory;
        var header = new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = source.Id, Info = new List<int> { first.Id } };
        var secondRange = new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = source.Id, Info = new List<int> { second.Id } };
        history.Add(new PowerHistoryBlockStart { BlockType = BlockType.POWER, Source = source.Id, Target = first.Id });
        history.Add(header);
        history.Add(secondRange);
        new EffectContext(game, game.Player1.Id, source.Id).DamageBatch(new[] { second.Id, third.Id }, 3, spellDamage: true);
        history.Add(PowerHistoryBuilder.BlockEnd());

        var ranges = Power(game, source.Id).OfType<PowerHistoryMetaData>().Where(m => m.Type == MetaDataType.TARGET).ToArray();
        Check(ranges.Length == 3 && ranges[0] == header && ranges[1] == secondRange
            && secondRange.Info.SequenceEqual(new[] { second.Id }) && ranges[2].Info.SequenceEqual(new[] { second.Id, third.Id }),
            "a later single-target range stays separate from batch TARGET");
    }

    private static void KelidanConditional()
    {
        var game = Fixture();
        var enemy = Summon(game.Player2, "CS2_182");
        var held = Entity.FromCard(game.Player1, Cards.FromId("BT_196"), zone: game.Player1.HandZone);
        var heldTask = game.Player1.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == held.Id && t.Target?.Id == enemy.Id);
        Check(heldTask != null && game.Process(heldTask) && enemy.Zone.Type == Zone.GRAVEYARD, "held Keli'dan targets and destroys one minion");

        Check(((PowerHistoryBlockStart)Power(game, held.Id)[0]).Target == enemy.Id, "held POWER targets the chosen minion");
        CheckKelidanEffect(game, held, enemy);
        var drawGame = Fixture();
        var friendly = Summon(drawGame.Player1, "CS2_182");
        var e1 = Summon(drawGame.Player2, "CS2_182");
        var e2 = Summon(drawGame.Player2, "CS2_120");
        var drawn = Entity.FromCard(drawGame.Player1, Cards.FromId("BT_196"), zone: drawGame.Player1.DeckZone);
        SabberStoneCore.Actions.Generic.Draw(drawGame.Player1, drawn);
        var untargeted = drawGame.Player1.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == drawn.Id && t.Target == null);
        Check(untargeted != null && drawGame.Process(untargeted), "drawn-this-turn Keli'dan plays untargeted");
        Check(((PowerHistoryBlockStart)Power(drawGame, drawn.Id)[0]).Target == 0, "drawn POWER has no single target");
        CheckKelidanEffect(drawGame, drawn, friendly, e1, e2);
        Check(e1.Zone.Type == Zone.GRAVEYARD && e2.Zone.Type == Zone.GRAVEYARD && drawn.Zone.Type == Zone.PLAY,
            "drawn-this-turn Keli'dan destroys all other minions");
    }

    private static void CheckKelidanEffect(Game game, IPlayable kelidan, params Minion[] victims)
    {
        var power = Power(game, kelidan.Id);
        var effect = power.OfType<PowerHistoryCardSubSpell>().Single();
        Check(effect.CardId == "BT_196" && effect.Source == kelidan.Id
            && effect.Targets.SequenceEqual(victims.Select(m => m.Id)), "one Keli'dan effect binds every victim");
        int start = power.IndexOf(effect);
        int end = power.FindIndex(start, row => row is PowerHistorySubSpellEnd);
        int deaths = power.FindIndex(row => row is PowerHistoryBlockStart block && block.BlockType == BlockType.DEATHS);
        Check(start < end && end < deaths && power.Skip(start + 1).Take(end - start - 1).OfType<PowerHistoryTagChange>()
            .Where(t => t.Tag == GameTag.TO_BE_DESTROYED && t.Value == 1).Select(t => t.EntityId).SequenceEqual(effect.Targets),
            "Keli'dan marks the victims inside the effect before death processing");
    }

    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
