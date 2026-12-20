using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static BlackTempleProof;

internal static class BtReviewProof
{
    private static void Check(bool condition, string message) => BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        DamageWaves();
        DrawAndCombat();
        CastTargets();
        RestoredHandlers();
        PoolsAndTransforms();
        ColossalDestinations();
    }

    private static void DamageWaves()
    {
        foreach (bool first in new[] { true, false })
        {
            var game = NewGame(CardClass.MAGE);
            var p = game.Player1;
            if (first) Summon(p.Opponent, "BT_733");
            var victim = Summon(p.Opponent, "CS2_182");
            victim.Health = 12;
            if (!first) Summon(p.Opponent, "BT_733");
            new DamageNumberTask(EntityType.OP_MINIONS, true).Process(game, p, AddToHand(p, "CS2_032"),
                null, new TaskStack { Number = 3 });
            Check(victim.Damage == 6, "variable damage freezes the wave in both board orders");
        }

        var bolt = NewGame(CardClass.WARLOCK);
        var friend = Summon(bolt.Player1, "CS2_182");
        friend.Health = 12;
        Play(bolt, AddToHand(bolt.Player1, "BT_199"), Summon(bolt.Player2, "BT_733"));
        Check(friend.Damage == 6, "Felbolt doubles both hits when the Artificer dies first");

        var original = Cards.FromId("BT_733");
        var tags = new Dictionary<GameTag, int>(original.Tags) { [GameTag.MODULAR_ENTITY_PART_1] = original.AssetId };
        tags.Remove(GameTag.COLLECTIBLE);
        var custom = new Card("JAIL_EVENT_100t", 133446,
            tags.Select(x => new Tag(x.Key, x.Value)).ToArray(), new Dictionary<PlayReq, int>(),
            original.Entourage.ToArray(), original.RefTags.Select(x => new Tag(x.Key, x.Value)).ToArray(), preserveText: true);
        custom.UseBehaviourFrom(original);
        var copy = (Minion)Entity.FromCard(bolt.Player1, custom, zone: bolt.Player1.BoardZone);
        var spell = AddToHand(bolt.Player1, "CS2_029");
        friend.TakeDamage(spell, 1);
        Check(friend.Damage == 8, "Watfin behaviour copy doubles spell damage");
        copy.Silence();
        friend.TakeDamage(spell, 1);
        Check(friend.Damage == 9, "silence removes the copied multiplier");
    }

    private static void DrawAndCombat()
    {
        var game = NewGame(CardClass.DRUID);
        var p = game.Player1;
        for (int i = 0; i < 9; i++) AddToHand(p, "CS2_182");
        Entity.FromCard(p, Cards.FromId("EX1_169"), zone: p.DeckZone);
        int before = p.DeckZone.Count;
        Play(game, AddToHand(p, "BT_128"));
        Check(p.HandZone.Count == 10 && p.DeckZone.Count == before - 3, "two burned minions skip discard");
        game = NewGame(CardClass.DRUID);
        p = game.Player1;
        var illusion = Entity.FromCard(p, Cards.FromId("EDR_260t"), zone: p.DeckZone);
        Play(game, AddToHand(p, "BT_128"));
        Check(illusion.Zone == p.BoardZone, "the auto-summoned Illusion survives Fungal Fortunes");

        Summon(p, "BT_727").TakeDamage(p.Opponent.Hero, 10);
        Check(p.Hero.Damage == 10, "Ashtongue reflects all overkill damage");
        game = NewGame(CardClass.MAGE);
        Core2026Proof.Attack(game, Summon(game.Player1, "CS2_182"), Summon(game.Player2, "BT_731"));
        Check(game.Player1.BoardZone.Single().Card.Id == "BT_731", "dying Sporeling transforms the attacker");

        game = NewGame(CardClass.PRIEST);
        p = game.Player1;
        Secret(p.Opponent, "EX1_611");
        Summon(p.Opponent, "CS2_182");
        before = p.NumOptionsPlayedThisTurn;
        Play(game, AddToHand(p, "BT_198"));
        Check(!p.Opponent.SecretZone.Any() && p.HandZone.Any(c => c.Card.Id == "CS2_182")
            && p.NumOptionsPlayedThisTurn == before + 1, "Freezing Trap cancels only the forced swing");
    }

    private static void Secret(Controller p, string id)
    {
        var secret = (Spell)Entity.FromCard(p, Cards.FromId(id));
        p.SecretZone.Add(secret);
        secret.Power.Trigger.Activate(secret);
    }

    private static void CastTargets()
    {
        var game = NewGame(CardClass.PALADIN);
        var p = game.Player1;
        Secret(p.Opponent, "tt_010");
        Play(game, AddToHand(p, "BT_025"), Summon(p, "CS2_182"));
        Check(p.Opponent.BoardZone.Single().Card.Id == "tt_010a", "Spellbender redirected the buff");
        Play(game, AddToHand(p, "BT_334"));
        Check(!p.HandZone.Any(c => c.Card.Id == "BT_025"), "Liadrin skips the redirected spell");
    }

    private static void RestoredHandlers()
    {
        var game = NewGame(CardClass.WARRIOR);
        var p = game.Player1;
        var made = Card.CreateZombeastCard(Cards.FromId("CS2_182"), Cards.FromId("CS2_120"));
        Entity.FromCard(p, made, zone: p.BoardZone);
        var soldier = Entity.FromCard(p, Cards.FromId("CATA_580t"));
        HeraldRules.ConfigureSummon(soldier, 2);
        Generic.SummonBlock(game, (Minion)soldier, -1, p.Hero);
        Play(game, AddToHand(p, "BT_126"));
        VerifyCloneAndSnapshot(game, "Teron captures", g => {
            var board = g.Player1.BoardZone;
            Core2026Proof.Kill(g, board.Single());
            var beast = board.Single(m => m.Card.Id == made.Id);
            Check(beast.AttackDamage == made.ATK + 1 && beast.Health == made.Health + 1
                && beast.Card[GameTag.MODULAR_ENTITY_PART_1] == made[GameTag.MODULAR_ENTITY_PART_1],
                "Teron retains the composed definition and buffs it");
            Check(HeraldRules.SoldierFactor(board.Single(m => HeraldRules.IsSoldier(m.Card))) == 4,
                "Teron retains the realized Soldier tier");
        });

        game = NewGame(CardClass.WARRIOR);
        p = game.Player1;
        Summon(p, "CS2_182");
        Play(game, AddToHand(p, "BT_850"));
        VerifyCloneAndSnapshot(game, "Warder deaths", g => {
            foreach (var warder in g.Player2.BoardZone.ToArray()) Core2026Proof.Kill(g, warder);
            Check(g.Player1.BoardZone.Single().Card.Id == "BT_850" && !g.Player1.BoardZone.Single().IsDormant,
                "third Warder frees Magtheridon and clears the board");
        });
        Play(game, AddToHand(p, "BT_737"), p.BoardZone.Single());
        VerifyCloneAndSnapshot(game, "Maiev timer", g => {
            for (int turn = 0; turn < 4; turn++) Core2026Proof.End(g);
            Check(g.Player1.BoardZone.Interactable.Count() == 2, "Maiev wakes Magtheridon without a second wipe");
        });

        game = NewGame(CardClass.DRUID);
        var fireball = AddToHand(game.Player1, "CS2_029");
        Play(game, AddToHand(game.Player1, "BT_131"));
        Check(fireball.Cost == 1, "Ysiel discount active before snapshot");
        VerifyCloneAndSnapshot(game, "Ysiel expiry", g => {
            Core2026Proof.End(g);
            Check(g.Player1.HandZone.Single().Cost == 4, "Ysiel discount expires");
        });
    }

    private static void ColossalDestinations()
    {
        var game = NewGame(CardClass.DRUID);
        var p = game.Player1;
        var hydra = Summon(p, "BT_133");
        var victim = Summon(p.Opponent, "CS2_182");
        var hand = Cards.RandomPool(game, PoolDestination.Hand, hydra, p);
        var eights = hand.WithoutSource(hand.MinionsOfCost(8), hydra);
        // Select a deterministic roll that distinguishes the Hand and Summon policies.
        static int ColossalSeed(IReadOnlyList<Card> cards) => Enumerable.Range(1, 10000)
            .First(seed => cards[new Util.DeepCloneableRandom(seed).Next(cards.Count)][(GameTag)2247] > 0);
        game.SetRandomSeed(ColossalSeed(eights));
        Core2026Proof.Attack(game, hydra, victim);
        Check(p.HandZone.Single().Card[(GameTag)2247] > 0, "Marsh Hydra can award an 8-Cost Colossal");

        game = NewGame(CardClass.PALADIN);
        p = game.Player1;
        var prime = AddToHand(p, "BT_019t");
        var wrongPool = RandomCardTask.GetCardList(prime, CardType.MINION, race: Race.MURLOC, controller: p)
            .Where(c => c.Implemented && !c.HideStat).ToArray();
        game.SetRandomSeed(ColossalSeed(wrongPool));
        Play(game, prime);
        Check(p.BoardZone.Count == 5 && p.BoardZone.All(m => m.Card[(GameTag)2247] == 0),
            "Murgurgle Prime excludes Colossals even when the hand pool would roll one");
    }

    private static void PoolsAndTransforms()
    {
        foreach (bool legacy in new[] { true, false })
        {
            var replay = new Game(new GameConfig { FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild,
                LegacyPoolReplay = legacy, UnversionedRandomPoolReplay = !legacy });
            var pool = Cards.RandomPool(replay);
            var dh = pool.ClassAndNeutral(CardClass.DEMONHUNTER).Where(c => c.Class == CardClass.DEMONHUNTER).ToArray();
            Check(pool.Legacy && dh.Length == 110 && dh.Any(c => c.Id == "BT_175") && !dh.Any(c => c.Id == "BT_922"),
                "both legacy replay modes retain pre-wave Demon Hunter membership");
        }
        var game = NewGame(CardClass.SHAMAN);
        Check(Cards.RandomPool(game, PoolDestination.Hand).ClassOnly(CardClass.DEMONHUNTER)
            .Any(c => c.Id == "BT_922"), "modern Wild still generates Umberwing");
        var p = game.Player1;
        var soldier = Entity.FromCard(p, Cards.FromId("CATA_565t"));
        HeraldRules.ConfigureSummon(soldier, 2);
        Generic.SummonBlock(game, (Minion)soldier, -1, p.Hero);
        Play(game, AddToHand(p, "BT_102"));
        Check(game.Process(HeroAttackTask.Any(p, p.Opponent.Hero)) && p.BoardZone.Single().Card.Cost == 5,
            "Boggspine Knuckles evolves a realized 4-Cost Soldier to 5");
    }
}
