using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class YodClassProof
{
    internal static void Run()
    {
        // YOD_001 Rising Winds (Twinspell + Choose One)
        DragonsProof.Case("YOD_001", CardClass.DRUID, (game, p, card) =>
        {
            DragonsProof.Play(game, card, chooseOneIndex: 2);
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "YOD_001t") && p.HandZone.Any(e => e.Card.Id == "YOD_001ts"),
                "Rising Winds summons 3/2 Eagle and adds Twinspell copy");
            var ts = p.HandZone.First(e => e.Card.Id == "YOD_001ts");
            int handBefore = p.HandZone.Count;
            DragonsProof.Play(game, ts, chooseOneIndex: 1);
            DragonsProof.Check(p.HandZone.Count == handBefore && !p.HandZone.Any(e => e.Card.Id == "YOD_001ts"),
                "Rising Winds copy draws a card and does not recreate Twinspell");
        });

        // YOD_003 Winged Guardian
        DragonsProof.Case("YOD_003", CardClass.DRUID, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var wg = p.BoardZone.First(m => m.Card.Id == "YOD_003");
            DragonsProof.Check(wg.HasTaunt && wg[GameTag.REBORN] != 0 && wg.CantBeTargetedBySpells, "Winged Guardian keywords");
        });

        // YOD_040 Steel Beetle
        DragonsProof.Case("YOD_040", CardClass.DRUID, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "CS2_032"); // 7-cost Flamestrike
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.Hero.Armor == 5, "Steel Beetle gains 5 Armor while holding 5+ Cost spell");
        });

        // YOD_004 Chopshop Copter
        DragonsProof.Case("YOD_004", CardClass.HUNTER, (game, p, card) =>
        {
            var mech = DragonsProof.Summon(p, "DRG_057");
            DragonsProof.Play(game, card);
            Core2026Proof.Kill(game, mech);
            DragonsProof.Check(p.HandZone.Count == 1 && p.HandZone[0] is Minion m && m.IsRace(Race.MECHANICAL),
                "Chopshop Copter adds random Mech after friendly Mech dies");
        });

        // YOD_005 Fresh Scent
        DragonsProof.Case("YOD_005", CardClass.HUNTER, (game, p, card) =>
        {
            var beast = DragonsProof.Summon(p, "CS2_120");
            DragonsProof.Play(game, card, beast);
            DragonsProof.Check(beast.AttackDamage == 4 && beast.Health == 5 && p.HandZone.Any(e => e.Card.Id == "YOD_005ts"),
                "Fresh Scent buffs Beast +2/+2 and adds Twinspell copy");
        });

        // YOD_036 Rotnest Drake
        DragonsProof.Case("YOD_036", CardClass.HUNTER, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_073");
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(enemy.Zone.Type == Zone.GRAVEYARD, "Rotnest Drake destroys random enemy minion");
        });

        // YOD_007 Animated Avalanche
        DragonsProof.Case("YOD_007", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "DRG_068")); // Elemental
            Core2026Proof.End(game);
            Core2026Proof.End(game);
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "YOD_007") == 2,
                "Animated Avalanche summons copy after Elemental played last turn");
        });

        // YOD_008 Arcane Amplifier
        DragonsProof.Case("YOD_008", CardClass.MAGE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var hp = p.Options().First(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target == p.Opponent.Hero);
            DragonsProof.Check(game.Process(hp) && p.Opponent.Hero.Damage == 3, "Arcane Amplifier boosts Fireblast to 3 damage");
        });

        // YOD_012 Air Raid
        DragonsProof.Case("YOD_012", CardClass.PALADIN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "CS2_101t" && m.HasTaunt) == 2
                && p.HandZone.Any(e => e.Card.Id == "YOD_012ts"), "Air Raid summons two Taunt Recruits + Twinspell copy");
        });

        // YOD_043 Scalelord
        DragonsProof.Case("YOD_043", CardClass.PALADIN, (game, p, card) =>
        {
            var murloc = DragonsProof.Summon(p, "CS2_168");
            DragonsProof.Play(game, card);
            DragonsProof.Check(murloc.HasDivineShield, "Scalelord gives friendly Murlocs Divine Shield");
        });

        // YOD_013 Cleric of Scales
        DragonsProof.Case("YOD_013", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.AddToHand(p, "DRG_073");
            Entity.FromCard(p, Cards.FromId("CS2_029"), zone: p.DeckZone);
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Check(p.HandZone.Any(e => e.Card.Id == "CS2_029"), "Cleric of Scales discovers spell from deck");
        });

        // YOD_014 Aeon Reaver
        DragonsProof.Case("YOD_014", CardClass.PRIEST, (game, p, card) =>
        {
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182"); // 4/5
            DragonsProof.Play(game, card, enemy);
            DragonsProof.Check(enemy.Damage == 4, "Aeon Reaver deals damage equal to target Attack");
        });

        // YOD_015 Dark Prophecy
        DragonsProof.Case("YOD_015", CardClass.PRIEST, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Cost == 2
                && p.BoardZone[0].Health == p.BoardZone[0].Card.Health + 3, "Dark Prophecy summons 2-Cost minion with +3 Health");
        });

        // YOD_016 Skyvateer
        DragonsProof.Case("YOD_016", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            Core2026Proof.Kill(game, p.BoardZone.First(m => m.Card.Id == "YOD_016"));
            DragonsProof.Check(p.HandZone.Count == 1, "Skyvateer Deathrattle draws a card");
        });

        // YOD_017 Shadow Sculptor
        DragonsProof.Case("YOD_017", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_231"));
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_231"));
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 2, "Shadow Sculptor Combo draws 2 cards after 2 played this turn");
        });

        // YOD_018 Waxmancy
        DragonsProof.Case("YOD_018", CardClass.ROGUE, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Check(p.HandZone.Count == 1 && p.HandZone[0].Card[GameTag.BATTLECRY] != 0
                && p.HandZone[0].Cost == System.Math.Max(0, p.HandZone[0].Card.Cost - 2),
                "Waxmancy discovers Battlecry minion reduced by 2");
        });

        // YOD_020 Explosive Evolution
        DragonsProof.Case("YOD_020", CardClass.SHAMAN, (game, p, card) =>
        {
            var yeti = DragonsProof.Summon(p, "CS2_182"); // 4-cost
            DragonsProof.Play(game, card, yeti);
            DragonsProof.Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Cost == 7,
                "Explosive Evolution transforms 4-Cost minion into 7-Cost minion");
        });

        // YOD_041 Eye of the Storm
        DragonsProof.Case("YOD_041", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Check(p.BoardZone.Count(m => m.Card.Id == "YOD_041t" && m.HasTaunt) == 3 && p.OverloadOwed == 3,
                "Eye of the Storm summons three 5/6 Taunts and Overloads (3)");
        });

        // YOD_042 The Fist of Ra-den
        DragonsProof.Case("YOD_042", CardClass.SHAMAN, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var fireball = DragonsProof.AddToHand(p, "CS2_029");
            fireball.Cost = 3;
            DragonsProof.Play(game, fireball, p.Opponent.Hero);
            DragonsProof.Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Rarity == Rarity.LEGENDARY
                && p.BoardZone[0].Card.Cost == 3 && p.Hero.Weapon.Durability == 3,
                "The Fist of Ra-den uses discounted Fireball to summon a 3-Cost Legendary and loses 1 Durability");
        });

        // YOD_025 Twisted Knowledge
        DragonsProof.Case("YOD_025", CardClass.WARLOCK, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Check(p.HandZone.Count == 2 && p.HandZone.All(e => SabberStoneCore.Actions.CardClassRules.IsClassCard(e.Card, CardClass.WARLOCK)),
                "Twisted Knowledge discovers 2 Warlock cards");
        });

        // YOD_026 Fiendish Servant
        DragonsProof.Case("YOD_026", CardClass.WARLOCK, (game, p, card) =>
        {
            var friend = DragonsProof.Summon(p, "CS2_231");
            DragonsProof.Play(game, card);
            Core2026Proof.Kill(game, p.BoardZone.First(m => m.Card.Id == "YOD_026"));
            DragonsProof.Check(friend.AttackDamage == 3, "Fiendish Servant gives its Attack to friendly minion");
        });

        // YOD_027 Chaos Gazer
        DragonsProof.Case("YOD_027", CardClass.WARLOCK, (game, p, card) =>
        {
            var oppCard = DragonsProof.AddToHand(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Check(oppCard.AppliedEnchantments != null && oppCard.AppliedEnchantments.Any(e => e.Card.Id == "YOD_027e"),
                "Chaos Gazer curses playable card in opponent hand");
            Core2026Proof.End(game); // opponent turn starts
            Core2026Proof.End(game); // opponent ends turn without playing it -> discarded!
            DragonsProof.Check(oppCard.Zone != p.Opponent.HandZone, "Cursed card discards at end of opponent turn");
        });

        // YOD_022 Risky Skipper
        DragonsProof.Case("YOD_022", CardClass.WARRIOR, (game, p, card) =>
        {
            var enemy = DragonsProof.Summon(p.Opponent, "CS2_182");
            DragonsProof.Play(game, card);
            DragonsProof.Play(game, DragonsProof.AddToHand(p, "CS2_231"));
            DragonsProof.Check(enemy.Damage == 1, "Risky Skipper deals 1 to all minions after playing a minion");
        });

        // YOD_023 Boom Squad
        DragonsProof.Case("YOD_023", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            DragonsProof.Choose(game, p, 0);
            DragonsProof.Check(p.HandZone.Count == 1, "Boom Squad adds chosen Lackey/Mech/Dragon to hand");
        });

        // YOD_024 Bomb Wrangler
        DragonsProof.Case("YOD_024", CardClass.WARRIOR, (game, p, card) =>
        {
            DragonsProof.Play(game, card);
            var wrangler = p.BoardZone.First(m => m.Card.Id == "YOD_024");
            Generic.DamageCharFunc(p.Hero, wrangler, 1, false);
            game.DeathProcessingAndAuraUpdate();
            DragonsProof.Check(p.BoardZone.Any(m => m.Card.Id == "GVG_110t"), "Bomb Wrangler summons 1/1 Boom Bot on taking damage");
        });

        Console.WriteLine("PASS YOD Class proofs (25 cards)");
    }
}
