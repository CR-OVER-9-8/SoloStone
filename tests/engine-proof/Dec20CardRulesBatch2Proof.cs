using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Kettle;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class Dec20CardRulesBatch2Proof
{
    [GroupProof("dec20-card-rules-batch2")]
    internal static void Run()
    {
        var failures = new List<string>();
        void Probe(string name, Action proof)
        {
            try { proof(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures.Add(name + " " + error.Message); }
        }

        foreach (string id in new[] { "ULD_616", "DAL_614", "DAL_615", "DAL_739", "DAL_741" })
            Probe(id, () => Lackey(id));
        foreach (string id in new[] { "BOT_216", "BOT_296", "BOT_299", "BOT_536", "BOT_543", "DAL_770" })
            foreach (int mana in new[] { 9, 10, 12 })
                Probe(id + " at " + mana, () => Omega(id, mana));
        Probe("Frost Elemental", Frost);
        Probe("Wild Soul of the Forest", Soul);
        Probe("Dyn-o-matic", Dynomatic);
        Probe("Witchwood Piper", Piper);
        Probe("Haunting Visions cast", () => Visions(cast: true));
        Probe("Haunting Visions turn end", () => Visions(cast: false));
        Probe("Copied Cursed Chains", Chains);
        Probe("Emergency Surgery", Surgery);
        Probe("Wizened Truthseeker", Truthseeker);
        Probe("Dreambound Raptor", Raptor);
        Probe("Hideous Husk", Husk);
        Core2026Proof.Check(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void Lackey(string id)
    {
        var game = ImbueProof.Make(CardClass.PRIEST);
        var p = game.Player1;
        var ally = Summon(p, "CS2_182");
        var lackey = LackeyProof.Generate(game, id);
        ICharacter target = id == "DAL_614" ? p.Opponent.Hero : id == "DAL_741" ? null : ally;
        PlayEntity(game, p, lackey, target);
        switch (id)
        {
            case "ULD_616":
                Core2026Proof.Check(ally.HasTaunt && ally.Health == 7, "Titanic grants +2 Health and Taunt");
                Core2026Proof.Check(CardDefs.Instance.Get[id].Power.PowerTask != null &&
                    CardDefs.Instance.Get["ULD_616e"].Power.Enchant != null, "base Uldum definitions also carry Titanic's Battlecry and buff");
                break;
            case "DAL_614": Core2026Proof.Check(p.Opponent.Hero.Damage == 2, "Kobold deals 2 damage"); break;
            case "DAL_615": Core2026Proof.Check(p.BoardZone.Any(m => m.Card.Cost == 5), "Witchy transforms a 4-Cost minion"); break;
            case "DAL_739": Core2026Proof.Check(ally.IsRush && ally.AttackDamage == 5, "Goblin grants +1 Attack and Rush"); break;
            case "DAL_741":
                Core2026Proof.Check(p.Choice?.Choices.Count == 3 && p.Choice.Choices.All(i => game.IdEntityDic[i] is Spell),
                    "Ethereal offers three spells");
                int selected = p.Choice.Choices.First();
                B18GeneratedProof.Answer(game, selected);
                Core2026Proof.Check(p.HandZone.Single().Id == selected, "Ethereal grants selected spell");
                break;
        }
    }

    private static void Omega(string id, int mana)
    {
        var game = ImbueProof.Make(Cards.FromId(id).Class == CardClass.NEUTRAL ? CardClass.WARRIOR : Cards.FromId(id).Class);
        var p = game.Player1;
        p.BaseMana = mana;
        p.Hero.Damage = 15;
        var victim = id == "DAL_770" ? Summon(p.Opponent, "CS2_182") : null;
        var card = Add(p, id);
        int targetId = mana >= 10 ? victim?.Id ?? 0 : 0;
        var play = p.Options().SingleOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD &&
            t.Source?.Id == card.Id && (t.Target?.Id ?? 0) == targetId);
        Core2026Proof.Check(play != null && game.Process(play), "legal Omega play");
        bool active = mana >= 10;
        switch (id)
        {
            case "BOT_216": Core2026Proof.Check(p.Hero.Damage == (active ? 5 : 15), "Medic healing"); break;
            case "BOT_296": Core2026Proof.Check(((Minion)card).AttackDamage == (active ? 12 : 2), "Defender attack"); break;
            case "BOT_299":
                Core2026Proof.Check(active ? p.Choice == null && p.HandZone.Count == 3 && p.HandZone.All(x => x.Card.IsRace(Race.MECHANICAL))
                    : p.Choice?.Choices.Count == 3 && p.HandZone.Count == 0, "Assembly discovers or keeps all three Mechs");
                break;
            case "BOT_536": Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == id) == (active ? 3 : 1), "Agent copies"); break;
            case "BOT_543":
                Play(game, p, "CS2_029", p.Opponent.Hero);
                Core2026Proof.Check(p.Hero.Damage == (active ? 9 : 15), "Mind grants spell Lifesteal");
                End(game); End(game);
                Play(game, p, "CS2_029", p.Opponent.Hero);
                Core2026Proof.Check(p.Hero.Damage == (active ? 9 : 15), "Mind expires at turn end");
                break;
            case "DAL_770": Core2026Proof.Check((victim.Zone == p.Opponent.GraveyardZone) == active, "Devastator damage"); break;
        }
    }

    private static void Frost()
    {
        var game = ImbueProof.Make(CardClass.MAGE);
        var p = game.Player1;
        var target = Summon(p.Opponent, "CS2_182");
        var frost = (Minion)Play(game, p, "EX1_283", target);
        Core2026Proof.Check(target.IsFrozen, "Battlecry freezes its target");
        End(game); End(game);
        Attack(game, frost, p.Opponent.Hero);
        Core2026Proof.Check(p.Opponent.Hero.Damage == 5 && !p.Opponent.Hero.IsFrozen, "combat damage does not freeze");
    }

    private static void Soul()
    {
        var game = ImbueProof.Make(CardClass.DRUID);
        var p = game.Player1;
        var ally = Summon(p, "CS2_182");
        Play(game, p, "EX1_158");
        Kill(game, ally);
        var treant = p.BoardZone.Single();
        End(game);
        Core2026Proof.Check(treant.Zone == p.BoardZone && treant.Card.Id == "EX1_158t"
            && treant.AttackDamage == 2 && treant.Health == 2 && !treant.HasCharge, "permanent plain 2/2");
    }

    private static void Dynomatic()
    {
        var game = ImbueProof.Make(CardClass.WARRIOR, seed: 1);
        var p = game.Player1;
        var nearDeath = Summon(p.Opponent, "CS2_182");
        nearDeath.Damage = 4;
        var other = Summon(p, "CS2_182");
        var mech = Summon(p, "BOT_537");
        var played = Play(game, p, "BOT_104");
        var hits = game.HistoryFacts.Query.Damage().Where(d => d.SourceId == played.Id).ToArray();
        Core2026Proof.Check(hits.Length == 5 && hits.All(d => d.Amount == 1) && nearDeath.Zone == p.Opponent.GraveyardZone
            && other.Damage == 4 && mech.Damage == 0, "five one-damage rolls across living non-Mechs");
    }

    private static void Piper()
    {
        foreach (bool hasMinion in new[] { true, false })
        {
            var game = ImbueProof.Make(CardClass.SHAMAN);
            var p = game.Player1;
            foreach (var card in p.DeckZone.ToArray()) p.SetasideZone.Add(p.DeckZone.Remove(card));
            if (hasMinion)
            {
                p.DeckZone.PutOnTop(Entity.FromCard(p, Cards.FromId("CS2_182")));
                p.DeckZone.PutOnTop(Entity.FromCard(p, Cards.FromId("CS2_172")));
            }
            var spell = Entity.FromCard(p, Cards.FromId("EX1_238"));
            p.DeckZone.PutOnTop(spell);
            Play(game, p, "GIL_584");
            Core2026Proof.Check(spell.Zone == p.DeckZone && (hasMinion ? p.HandZone.Single().Card.Id == "CS2_172" : p.HandZone.Count == 0),
                "draws lowest-Cost minion or nothing");
        }
    }

    private static void Visions(bool cast)
    {
        var game = ImbueProof.Make(CardClass.SHAMAN);
        var p = game.Player1;
        var minion = Add(p, "CS2_182");
        var spell = Add(p, "CS2_029");
        Play(game, p, "TRL_058");
        B18GeneratedProof.Answer(game, p.Choice.Choices.First());
        Core2026Proof.Check(minion.Cost == 4 && spell.Cost == 1, "only spells discounted");
        PlayEntity(game, p, minion);
        Core2026Proof.Check(spell.Cost == 1, "minion play preserves discount");
        var enemySpell = Add(p.Opponent, "CS2_029");
        game.TaskQueue.StartEvent();
        game.TriggerManager.OnCastSpellTrigger(enemySpell);
        game.ProcessTasks();
        game.TaskQueue.EndEvent();
        game.AuraUpdate();
        Core2026Proof.Check(spell.Cost == 1 && enemySpell.Cost == 4, "opponent's spell never consumes or receives the discount");
        if (cast)
        {
            var second = Add(p, "CS2_029");
            PlayEntity(game, p, spell, p.Opponent.Hero);
            Core2026Proof.Check(second.Cost == 4, "next spell consumes discount");
        }
        else
        {
            End(game);
            Core2026Proof.Check(spell.Cost == 4, "unused discount expires");
        }
    }

    private static void Chains()
    {
        var game = DeathKnightC1Proof.NewGame(1);
        var p = game.Player1;
        var horror = Summon(p.Opponent, "CORE_RLK_745");
        CorpseRules.Gain(p, 4);
        Play(game, p, "CATA_496", horror);
        End(game);
        var copy = p.BoardZone.Single(m => m != horror);
        Core2026Proof.Check(horror.Controller == p && copy.Controller == p, "copy appears on borrower's side");
        foreach (var next in new[] { game.CloneExact(history: true), Game.LoadSnapshot(game.SaveSnapshot()), game })
        {
            End(next);
            Core2026Proof.Check(next.IdEntityDic[horror.Id].Controller == next.Player2 && next.IdEntityDic[copy.Id].Controller == next.Player2,
                "original and copied lease return at owner's turn end");
        }
    }

    private static void Surgery()
    {
        var game = ImbueProof.Make(CardClass.DEATHKNIGHT);
        var p = game.Player1;
        var hourglass = Summon(p.Opponent, "TIME_050");
        while (p.BoardZone.FreeSpace > 2) Summon(p, "CS2_182");
        int historyStart = game.PowerHistory.Full.Count;
        Play(game, p, "JAIL_454", hourglass);
        Core2026Proof.Check(hourglass.AttackDamage == 1 && hourglass.Health == 6 && hourglass.Damage == 0,
            $"two forced attacks swap after each hit (got {hourglass.AttackDamage}/{hourglass.Health})");
        var swaps = game.PowerHistory.Full.Skip(historyStart).OfType<PowerHistoryTagChange>()
            .Where(change => change.EntityId == hourglass.Id && change.Tag == GameTag.ATK)
            .Select(change => change.Value);
        Core2026Proof.Check(swaps.SequenceEqual(new[] { 6, 1 }), "both swapped Attack values reach power history");
    }

    private static void Truthseeker()
    {
        var game = ImbueProof.Make(CardClass.PRIEST);
        var p = game.Player1;
        var unchanged = Add(p, "CS2_182");
        var changed = Add(p.Opponent, "CS2_182");
        Effects.ReduceCost(2).ApplyTo(changed);
        Play(game, p, "TIME_057");
        Core2026Proof.Check(unchanged.Cost == 4 && changed.Cost == 4 &&
            unchanged.AppliedEnchantments?.Any(e => e.Card.Id == "TIME_057e") != true &&
            changed.AppliedEnchantments?.Any(e => e.Card.Id == "TIME_057e") == true, "only changed costs get a marker");
    }

    private static void Raptor()
    {
        var game = ImbueProof.Make(CardClass.PRIEST);
        var p = game.Player1;
        Play(game, p, "EDR_849");
        var recipient = (Minion)Play(game, p, "CS2_182");
        Core2026Proof.Check(BonusEffects.Pool.Count(k => BonusEffects.Active(recipient, k)) == 1
            && recipient.AppliedEnchantments.Single()[GameTag.ENCHANTMENT_INVISIBLE] == 1,
            "one Bonus Effect with its reused actor hidden");
        var copy = Generic.Copy(p, p.Hero, recipient, Zone.PLAY);
        game.DeathProcessingAndAuraUpdate();
        var restored = Game.LoadSnapshot(game.SaveSnapshot());
        Core2026Proof.Check(restored.IdEntityDic[copy.Id].AppliedEnchantments.Single()[GameTag.ENCHANTMENT_INVISIBLE] == 1,
            "board copy and snapshot restore preserve the hidden actor");
    }

    private static void Husk()
    {
        var game = ImbueProof.Make(CardClass.DEATHKNIGHT);
        var p = game.Player1;
        var left = Summon(p, "CS2_182");
        var right = Summon(p, "CS2_182");
        var husk = Add(p, "EDR_810");
        Core2026Proof.Check(game.Process(PlayCardTask.Any(p, husk, zonePosition: 1)), "Husk plays between neighbors");
        Core2026Proof.Check(p.BoardZone.Select(m => m.Card.Id).SequenceEqual(new[] { left.Card.Id, "EDR_810t", husk.Card.Id, "EDR_810t", right.Card.Id }),
            "one Leech on each side of Husk");
    }
}
