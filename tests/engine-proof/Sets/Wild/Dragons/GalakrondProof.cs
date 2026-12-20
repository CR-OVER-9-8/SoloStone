using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class GalakrondProof
{
    internal static void Run()
    {
        InvokeWithoutGalakrondIsNoOp();
        InvokeUpgradesAcrossHandAndDeck();
        ReplacingGalakrondChangesInvoke();
        foreach (bool stolen in new[] { false, true })
        {
            var game = DragonsProof.NewGame(CardClass.WARLOCK);
            var p = game.Player1;
            var first = DragonsProof.AddToHand(p, "DRG_600");
            GalakrondRules.Invoke(game, p, p.Hero);
            int proxy = p[GameTag.PROXY_GALAKROND];
            if (stolen)
            {
                p.HandZone.Remove(first);
                first.Controller = p.Opponent;
                first[GameTag.CONTROLLER] = p.Opponent.PlayerId;
                p.Opponent.HandZone.Add(first);
            }
            else Generic.ChangeEntityBlock(p, first, Cards.FromId("CS2_182"), true);
            var replacement = DragonsProof.AddToHand(p, "DRG_620");
            GalakrondRules.Invoke(game, p, p.Hero);
            DragonsProof.Check(p[GameTag.MAIN_GALAKROND] == replacement.Id && p[GameTag.PROXY_GALAKROND] != proxy
                && game.IdEntityDic[p[GameTag.PROXY_GALAKROND]].Card.Id == "DRG_620"
                && p.BoardZone.Any(m => m.Card.Id == "DRG_238t14t3"), "Invoke follows the replacement after theft or transform");
        }
        AllFiveGalakrondsAndHeroPowers();
        KronxDrawAndDevastations();
        DraconicLackeyDiscoversDragon();
        Console.WriteLine("PASS Galakrond core & Kronx proofs");
    }

    private static void InvokeWithoutGalakrondIsNoOp()
    {
        var game = DragonsProof.NewGame(CardClass.WARLOCK);
        GalakrondRules.Invoke(game, game.Player1, game.Player1.Hero, 2);
        DragonsProof.Check(game.Player1[GameTag.INVOKE_COUNTER] == 0 && game.Player1.BoardZone.Count == 0,
            "Invoke without Galakrond does not increment counter or trigger hero power");
        DragonsProof.VerifyCloneAndSnapshot(game, "InvokeNoGala");
    }

    private static void InvokeUpgradesAcrossHandAndDeck()
    {
        var game = DragonsProof.NewGame(CardClass.WARLOCK, 7, deck: DragonsProof.Deck("CS2_182", "DRG_600"));
        var p = game.Player1;
        var gala = p.DeckZone.FirstOrDefault(e => e.Card.Id == "DRG_600") ?? p.SetasideZone.FirstOrDefault(e => e.Card.Id == "DRG_600");
        DragonsProof.Check(gala != null, "deck starts with Galakrond");
        // Move to hand to check live TAG_SCRIPT_DATA_NUM_1 and tier transitions.
        if (gala.Zone == p.SetasideZone) p.SetasideZone.Remove(gala);
        else if (gala.Zone == p.DeckZone) p.DeckZone.Remove(gala);
        p.HandZone.Add(gala);

        GalakrondRules.Invoke(game, p, p.Hero, 1);
        DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 1 && p.BoardZone.Count(m => m.Card.Id == "DRG_238t12t2") == 2,
            "1st Warlock Invoke summons two 1/1 Imps");
        DragonsProof.Check(gala.Card.Id == "DRG_600" && gala[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1,
            "1st Invoke advances TAG_SCRIPT_DATA_NUM_1 to 1");

        GalakrondRules.Invoke(game, p, p.Hero, 1);
        var tier2 = p.HandZone.First(e => e.Id == gala.Id);
        DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 2 && tier2.Card.Id == "DRG_600t2" && tier2[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0,
            "2nd Invoke upgrades Galakrond to Apocalypse and resets SDN1");

        GalakrondRules.Invoke(game, p, p.Hero, 2);
        game.DeathProcessingAndAuraUpdate();
        var tier3 = p.HandZone.First(e => e.Id == gala.Id);
        DragonsProof.Check(p[GameTag.INVOKE_COUNTER] == 4 && tier3.Card.Id == "DRG_600t3",
            "4th Invoke upgrades Galakrond to Azeroth's End");
        DragonsProof.VerifyCloneAndSnapshot(game, "GalakrondUpgradeChain");
    }

    private static void ReplacingGalakrondChangesInvoke()
    {
        DragonsProof.Case("DRG_650", CardClass.WARRIOR, (game, p, warrior) =>
        {
            DragonsProof.Play(game, warrior);
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_021"));
            int oldProxy = p[GameTag.PROXY_GALAKROND];
            DragonsProof.Check(oldProxy > 0 && game.IdEntityDic[oldProxy].Card.Id == "DRG_650", "Warrior proxy active");
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            var warlock = DragonsProof.AddToHand(p, "DRG_600");
            DragonsProof.Play(game, warlock);
            DragonsProof.Check(p[GameTag.MAIN_GALAKROND] == warlock.Id && p[GameTag.PROXY_GALAKROND] == 0,
                "Replacing Galakrond retires the previous Invoke proxy");
            DragonsProof.VerifyCloneAndSnapshot(game, "Galakrond replacement before Invoke");
            int imps = p.BoardZone.Count(m => m.Card.Id == "DRG_238t12t2");
            int attack = p.Hero.AttackDamage;
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_021"));
            int proxy = p[GameTag.PROXY_GALAKROND];
            DragonsProof.Check(proxy > 0 && proxy != oldProxy && game.IdEntityDic[proxy].Card.Id == "DRG_600"
                && p[GameTag.INVOKE_COUNTER] == 2 && p.Hero.AttackDamage == attack
                && p.BoardZone.Count(m => m.Card.Id == "DRG_238t12t2") == imps + 2,
                "Invoke keeps the total count but uses the new Warlock proxy and summons two Imps");
        });
    }

    private static void AllFiveGalakrondsAndHeroPowers()
    {
        // Warlock tier 3
        DragonsProof.Case("DRG_600t3", CardClass.WARLOCK, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Card.Id == "DRG_600t3" && p.Hero.Armor == 5, "Warlock Galakrond installed with 5 Armor");
            DragonsProof.Check(p.BoardZone.Count == 4 && p.BoardZone.All(m => m.IsRace(Race.DEMON)), "Warlock tier 3 summons 4 Demons");
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_238ht" && p.Hero.Weapon.AttackDamage == 5 && p.Hero.Weapon.Durability == 2,
                "Warlock tier 3 equips 5/2 Dragon Claw");
            DragonsProof.Check(p.Hero.HeroPower.Card.Id == "DRG_238p3" && GalakrondRules.IsGalakrondInPlay(p), "Warlock Hero Power & flag");
        });

        // Rogue tier 3
        DragonsProof.Case("DRG_610t3", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 4 && p.HandZone.All(c => c.Cost == 0), "Rogue tier 3 draws 4 zero-cost cards");
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_238ht" && p.Hero.HeroPower.Card.Id == "DRG_238p2", "Rogue Claw + HP");
        });

        // Shaman tier 1/2/3
        DragonsProof.Case("DRG_620t3", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_620t6" && m.AttackDamage == 8 && m.Health == 8 && m.IsRush) == 2,
                "Shaman tier 3 summons two 8/8 Rush Storms");
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_238ht" && p.Hero.HeroPower.Card.Id == "DRG_238p4", "Shaman Claw + HP");
        });

        foreach (int count in new[] { 6, 7 })
            DragonsProof.Case("DRG_620t3", CardClass.SHAMAN, (game, p, card) =>
            {
                for (int i = 0; i < count; i++) DragonsProof.Summon(p, "CS2_182");
                DragonsProof.Play(game, card);
                DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "DRG_620t6") == 7 - count
                    && p.Hero.Weapon?.Card.Id == "DRG_238ht", "Claw equips even when the board fills");
            });

        // Warrior tier 3
        DragonsProof.Case("DRG_650t3", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 4 && p.HandZone.All(c => c is Minion m && m.AttackDamage == 8 && m.Health == 9),
                "Warrior tier 3 draws 4 Chillwind Yetis buffed to 8/9");
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_238ht" && p.Hero.HeroPower.Card.Id == "DRG_238p", "Warrior Claw + HP");
        });

        // Priest tier 3
        DragonsProof.Case("DRG_660t3", CardClass.PRIEST, (game, p, card) =>
        {
            for (int i = 0; i < 5; i++) DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Opponent.BoardZone.Count == 1, "Priest tier 3 destroys 4 of 5 enemy minions");
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_238ht" && p.Hero.HeroPower.Card.Id == "DRG_238p5", "Priest Claw + HP");
            var hp = p.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER);
            DragonsProof.Check(game.Process(hp) && p.HandZone.Count == 1 && SabberStoneCore.Actions.CardClassRules.IsClassCard(p.HandZone[0].Card, CardClass.PRIEST) && p.HandZone[0] is Minion,
                "Priest Galakrond Hero Power adds random Priest minion");
        });
    }

    private static void KronxDrawAndDevastations()
    {
        // Not Galakrond -> draws Galakrond from deck.
        var g1 = DragonsProof.NewGame(CardClass.WARRIOR, 5, deck: DragonsProof.Deck("CS2_182", "DRG_650"));
        var p1 = g1.Player1;
        // Ensure DRG_650 is in DeckZone (not removed as opening hand).
        if (!p1.DeckZone.Any(e => e.Card.Id == "DRG_650"))
            Entity.FromCard(p1, Cards.FromId("DRG_650"), zone: p1.DeckZone);
        DragonsProof.Play(g1, DragonsProof.AddToHand(p1, "DRG_099"));
        DragonsProof.Check(p1.HandZone.Any(e => e.Card.Id == "DRG_650"), "Kronx draws Galakrond when not Galakrond");
        DragonsProof.VerifyCloneAndSnapshot(g1, "KronxDraw");

        // Already Galakrond -> offers 4 Devastations; test Decimation (0), Reanimation (1), Domination (2), Annihilation (3).
        for (int dev = 0; dev < 4; dev++)
        {
            var g = DragonsProof.NewGame(CardClass.WARRIOR, 11 + dev);
            var p = g.Player1;
            p.Hero.Damage = 10;
            var friend = DragonsProof.Summon(p, "CS2_182");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(g, DragonsProof.AddToHand(p, "DRG_650"));
            p.BaseMana = 10;
            p.UsedMana = 0;
            DragonsProof.Play(g, DragonsProof.AddToHand(p, "DRG_099"));
            DragonsProof.Choose(g, p, dev);
            if (dev == 0)
                DragonsProof.Check(p.Opponent.Hero.Damage == 5 && p.Hero.Damage == 5, "Kronx Decimation deals 5 and heals 5");
            else if (dev == 1)
                DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "DRG_099t2t" && m.AttackDamage == 8 && m.Health == 8 && m.HasTaunt),
                    "Kronx Reanimation summons 8/8 Taunt Dragon");
            else if (dev == 2)
                DragonsProof.Check(friend.AttackDamage == 6 && friend.Health == 7, "Kronx Domination buffs other friendly minions +2/+2");
            else
                DragonsProof.Check(enemy.Zone.Type == Zone.GRAVEYARD && friend.Zone.Type == Zone.GRAVEYARD, "Kronx Annihilation deals 5 to all other minions");
            DragonsProof.VerifyCloneAndSnapshot(g, $"KronxDevastation_{dev}");
        }
    }

    private static void DraconicLackeyDiscoversDragon()
    {
        DragonsProof.Case("DRG_052", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Check(p.HandZone.Count == 1 && p.HandZone[0] is Minion m && m.IsRace(Race.DRAGON),
                "Draconic Lackey discovers a Dragon");
        });
    }
}
