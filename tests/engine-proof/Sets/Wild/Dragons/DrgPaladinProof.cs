using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static DragonsProof;

internal static class DrgPaladinProof
{
    internal static void Run()
    {
        PaladinCase("DRG_008", (game, p, card) =>
        {
            var before = Summon(p, "CS2_231");
            Play(game, card);
            var opponent = Summon(p.Opponent, "CS2_231");
            DragonsProof.Check(((Spell)card).QuestProgress == 0, "Righteous Cause starts at zero");
            for (int i = 0; i < 4; i++) Play(game, AddToHand(p, "CS2_231"));
            DragonsProof.Check(((Spell)card).QuestProgress == 4 && before.AttackDamage == 1, "Righteous Cause awaits the fifth summon");
            VerifyCloneAndSnapshot(game, "Righteous Cause one summon from completion");
            Play(game, AddToHand(p, "CS2_231"));
            DragonsProof.Check(card.Zone.Type == Zone.GRAVEYARD && p.BoardZone.CountInteractable(m => m.Health == 2 && m.AttackDamage == 2) == 6
                && opponent.AttackDamage == 1 && opponent.Health == 1,
                "Righteous Cause buffs the fifth summon and existing friendly minions");
        });

        PaladinCase("DRG_226", (game, p, card) =>
        {
            p.Hero.Damage = 10;
            Play(game, card, p.Hero);
            DragonsProof.Check(p.Hero.Damage == 2, "Amber Watcher restores eight health to its target");
        });

        PaladinCase("DRG_229", (game, p, card) =>
        {
            Play(game, card);
            Choose(game, p);
            DragonsProof.Check(card[GameTag.LIFESTEAL] == 1 && p.HandZone.Single() is Minion dragon && dragon.IsRace(Race.DRAGON),
                "Bronze Explorer has Lifesteal and discovers a Dragon");
        });

        PaladinCase("DRG_231", (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.HandZone.Count == 5 && p.HandZone.All(e => SabberStoneCore.Actions.CardClassRules.IsClassCard(e.Card, CardClass.PALADIN)),
                "Pure Lightforged Crusader adds five Paladin cards");
        }, Deck("CS2_089"));
        PaladinCase("DRG_231", (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.HandZone.IsEmpty, "A Neutral card in deck prevents Crusader generation");
        });

        PaladinCase("DRG_232", (game, p, card) =>
        {
            p.Hero.Damage = 4;
            Play(game, card);
            DragonsProof.Check(p.Hero.Weapon?.Card.Id == "DRG_232t" && p.Hero.AttackDamage == 4 && p.Hero.Weapon.Durability == 2,
                "Pure Lightforged Zealot equips the 4/2 Truesilver Champion");
            var attack = p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_ATTACK && t.Target == p.Opponent.Hero);
            DragonsProof.Check(game.Process(attack) && p.Hero.Damage == 2 && p.Hero.Weapon.Durability == 1 && p.Opponent.Hero.Damage == 4,
                "Truesilver Champion restores two health when its hero attacks");
        }, Deck("CS2_089"));
        PaladinCase("DRG_232", (game, p, card) =>
        {
            Play(game, card);
            DragonsProof.Check(p.Hero.Weapon == null, "A Neutral card in deck prevents Zealot's weapon");
        });

        foreach (bool holdingDragon in new[] { false, true })
        {
            PaladinCase("DRG_233", (game, p, card) =>
            {
                if (holdingDragon) AddToHand(p, "DRG_226");
                var target = Summon(p, "CS2_231");
                Play(game, card, target);
                DragonsProof.Check(target.AttackDamage == 2 && target.Health == 3 && target.HasDivineShield == holdingDragon,
                    "Sand Breath buffs its target and grants Divine Shield only with a held Dragon");
            });
        }

        PaladinCase("DRG_233", (game, p, card) =>
        {
            var genie = Summon(p, "LOE_053");
            Summon(p, "GVG_122");
            Summon(p, "CS2_182");
            var target = Summon(p, "CS2_231");
            game.DeathProcessingAndAuraUpdate();
            int health = genie.Health;
            Play(game, card, target);
            DragonsProof.Check(target.Health == 3 && genie.Health == health, "Spellstopper invalidates Djinni's Sand Breath copy");
        });

        PaladinCase("DRG_235", (game, p, card) =>
        {
            var first = (Minion)AddToHand(p, "DRG_226");
            var decoy = (Minion)AddToHand(p, "CS2_231");
            Play(game, card);
            Core2026Proof.Kill(game, (Minion)card);
            DragonsProof.Check(first.AttackDamage == 7 && first.Health == 9 && first[GameTag.DEATHRATTLE] == 1 && decoy.Health == 1,
                "Talritha gives a Dragon in hand +3/+3 and her Deathrattle");
            VerifyCloneAndSnapshot(game, "Talritha enchantment in hand");

            var second = (Minion)AddToHand(p, "DRG_309");
            Play(game, first, p.Hero);
            Core2026Proof.Kill(game, first);
            DragonsProof.Check(second.AttackDamage == 11 && second.Health == 11 && second[GameTag.DEATHRATTLE] == 1,
                "Talritha's inherited Deathrattle passes to a second Dragon");
        });

        PaladinCase("DRG_258", (game, p, card) =>
        {
            p.Hero.Armor = 6;
            Play(game, card);
            DragonsProof.Check(game.Process(EndTurnTask.Any(p)), "Sanctuary waits through the opponent turn");
            Play(game, AddToHand(p.Opponent, "CS2_029"), p.Hero);
            DragonsProof.Check(p.Hero.Armor == 0 && p.Hero.Damage == 0, "Fireball dealt damage entirely to Armor");
            DragonsProof.Check(game.Process(EndTurnTask.Any(p.Opponent)), "return after the damaged turn");
            DragonsProof.Check(card.Zone.Type == Zone.SECRET && !p.BoardZone.AnyInteractable(m => m.Card.Id == "DRG_258t"),
                "Sanctuary stays active after hero damage");
            VerifyCloneAndSnapshot(game, "Sanctuary still active after damage");
            DragonsProof.Check(game.Process(EndTurnTask.Any(p)) && game.Process(EndTurnTask.Any(p.Opponent)), "advance through a clean turn");
            DragonsProof.Check(card.Zone.Type == Zone.GRAVEYARD && p.BoardZone.AnyInteractable(m =>
                m.Card.Id == "DRG_258t" && m.AttackDamage == 3 && m.Health == 6 && m[GameTag.TAUNT] == 1),
                "Sanctuary completes at the start of the next friendly turn and summons a 3/6 Taunt");
        });

        PaladinCase("DRG_309", (game, p, card) =>
        {
            p.BaseMana = 4;
            p.Opponent.BaseMana = 3;
            Play(game, card);
            DragonsProof.Check(p.BaseMana == 10 && p.Opponent.BaseMana == 10 && p.RemainingMana == 0
                && p.Opponent.RemainingMana == 3, "Nozdormu grants empty crystals on both sides");
            Core2026Proof.End(game);
            DragonsProof.Check(p.Opponent.RemainingMana == 10, "Opponent refills to ten on their turn");
        });
        PaladinCase("DRG_309", (game, p, card) =>
        {
            p.BaseMana = 7;
            p.OverloadLocked = 2;
            Play(game, card);
            DragonsProof.Check(p.BaseMana == 10 && p.RemainingMana == 1 && p.OverloadLocked == 2,
                "Nozdormu preserves unspent mana and counts locked crystals only once");
        });

        Console.WriteLine("PASS DRG Paladin proofs (9 cards)");
    }

    private static void PaladinCase(string id, Action<Game, Controller, IPlayable> scenario, List<Card> deck = null) =>
        Case(id, CardClass.PALADIN, scenario, deck);
}
