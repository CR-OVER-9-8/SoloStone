using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class CardPowerWiringProof
{
    [GroupProof("card-power-wiring")]
    internal static void Run()
    {
        // These Battlecries install their Deathrattle only after they capture a target or payload.
        var attachments = new Dictionary<string, string> {
            ["BT_126"] = "BT_126e",
            ["CATA_563"] = "CATA_563e2",
            ["CATA_897"] = "CATA_897e3",
            ["DRG_308"] = "DRG_308e",
            ["GIL_614"] = "GIL_614e2",
            ["JAIL_303"] = "JAIL_303e",
            ["LOOT_161"] = "LOOT_161e",
            ["TLC_603"] = "TLC_603e",
            ["TRL_409"] = "TRL_409e"
        };
        var cards = Cards.All.ToArray();
        foreach (var (cardId, attachmentId) in attachments)
        {
            Core2026Proof.Check(Cards.FromId(cardId)[GameTag.BATTLECRY] == 1
                && Cards.FromId(attachmentId).Power?.DeathrattleTask != null, cardId + " has a payload Deathrattle");
            PayloadDeathrattle(cardId, attachmentId);
        }
        var mismatches = cards.Where(card => card[GameTag.DEATHRATTLE] == 1 && card.Power?.PowerTask != null
                && card.Power.DeathrattleTask == null && !attachments.ContainsKey(card.Id)
            || card[GameTag.BATTLECRY] == 1 && card.Power?.DeathrattleTask != null && card.Power.PowerTask == null)
            .Select(card => card.Id).OrderBy(id => id).ToArray();
        Core2026Proof.Check(mismatches.Length == 0, "Miswired Deathrattle or Battlecry: " + string.Join(", ", mismatches));

        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        int deckSize = p.DeckZone.Count;
        var malorne = (Minion)Play(game, p, "GVG_035");
        Core2026Proof.Check(p.DeckZone.Count == deckSize, "Malorne does not shuffle on play");
        Kill(game, malorne);
        Core2026Proof.Check(p.DeckZone.Count == deckSize + 1 && p.DeckZone.Contains(malorne)
            && p.GraveyardZone.IsEmpty && game.HistoryFacts.Query.Deaths().Single().EntityId == malorne.Id,
            "Malorne shuffles itself on death and remains the only recorded friendly death");
        var resurrect = Add(p, "BRM_017");
        Core2026Proof.Check(resurrect.IsPlayableByPlayer, "Malorne's death makes Resurrect playable with an empty graveyard");
        PlayEntity(game, p, resurrect);
        var resurrected = p.BoardZone.Single();
        Core2026Proof.Check(resurrected.Card == malorne.Card && resurrected.Id != malorne.Id
            && resurrected.AttackDamage == 9 && resurrected.Health == 7 && malorne.Zone == p.DeckZone,
            "Resurrect creates fresh Malorne and leaves the original in deck");
        Core2026Proof.Check(Generic.Draw(p, malorne) == malorne && malorne.Zone == p.HandZone,
            "original Malorne can be redrawn");
        PlayEntity(game, p, malorne);
        Kill(game, malorne);
        Core2026Proof.Check(p.DeckZone.Count == deckSize + 1 && malorne.Zone == p.DeckZone
            && game.HistoryFacts.Query.Deaths().Count(death => death.EntityId == malorne.Id) == 2,
            "redrawn Malorne dies and shuffles back again, recording a second death");

        var hero = p.Hero;
        var executus = (Minion)Play(game, p, "BRM_027");
        Core2026Proof.Check(p.Hero == hero, "Majordomo Executus leaves the hero intact on play");
        Kill(game, executus);
        Core2026Proof.Check(p.Hero.Card.Id == "BRM_027h" && p.Hero.HeroPower.Card.Id == "BRM_027p" && p.Hero.Health == 8,
            "Majordomo Executus replaces the hero on death");
        Console.WriteLine($"PASS card power wiring: {cards.Length} cards swept, {attachments.Count} payload Deathrattles and 2 play/death proofs");
    }

    private static void PayloadDeathrattle(string cardId, string attachmentId)
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        IPlayable payload = cardId switch
        {
            "BT_126" => Summon(p, "CS2_182"),
            "CATA_563" => Add(p, "GAME_005"),
            "CATA_897" => Add(p, "CS2_182"),
            "DRG_308" => Summon(p.Opponent, "CS2_182"),
            "GIL_614" => Summon(p.Opponent, "CS2_182"),
            "JAIL_303" => Add(p.Opponent, "CS2_182"),
            "LOOT_161" => Summon(p, "CS2_182"),
            "TLC_603" => p.DeckZone.TopCard,
            "TRL_409" => p.DeckZone.TopCard,
            _ => throw new ArgumentOutOfRangeException(nameof(cardId))
        };
        if (cardId == "TRL_409")
            foreach (var other in p.DeckZone.Where(card => card != payload).ToArray())
                p.SetasideZone.Add(p.DeckZone.Remove(other));

        var body = (Minion)Play(game, p, cardId, cardId is "DRG_308" or "GIL_614" or "LOOT_161" ? (Minion)payload : null);
        if (cardId is "CATA_563" or "CATA_897") PlayerDecisionProof.Answer(game, payload.Id);
        if (cardId == "JAIL_303") PlayerDecisionProof.Answer(game, p.Choice.Choices.Single());

        var attachment = game.IdEntityDic.Values.OfType<Enchantment>().Single(e => e.Card.Id == attachmentId);
        Core2026Proof.Check(attachment.Target == body && attachment.Creator == body && body.AppliedEnchantments.Contains(attachment),
            cardId + " attaches its payload Deathrattle to the Battlecry minion");
        bool installed = cardId switch
        {
            "BT_126" => payload.Zone == p.GraveyardZone && attachment.ScriptTag1 == payload.Card.AssetId,
            "CATA_563" => payload.Zone == p.SetasideZone && attachment.CapturedCard == payload.Card,
            "CATA_897" => payload.Zone == p.GraveyardZone && attachment.CapturedCard == payload.Card,
            "DRG_308" => payload.Zone == p.Opponent.BoardZone && attachment.CapturedCard == payload.Card
                && attachment[GameTag.TAG_SCRIPT_DATA_NUM_1] == payload.Card.AssetId,
            "GIL_614" => payload.Zone == p.Opponent.BoardZone && attachment.ScriptTag1 == payload.Id
                && payload.AppliedEnchantments.Single(e => e.Card.Id == "GIL_614e1").Target == payload,
            "JAIL_303" => payload.Zone == p.Opponent.HandZone && attachment[DiscoverRealRules.BoundEntity] == payload.Id,
            "LOOT_161" => payload.Zone == p.GraveyardZone && attachment.CapturedCard == payload.Card,
            "TLC_603" => payload.Zone == p.HandZone && attachment.ScriptTag1 == payload.Id,
            "TRL_409" => payload.Zone == p.SetasideZone && attachment.CapturedCard == payload.Card
                && body.AttackDamage == 6 && body.Health == 7,
            _ => false
        };
        Core2026Proof.Check(installed, cardId + " Battlecry captures the intended payload");
        int temporaryMana = p.TemporaryMana;

        Kill(game, body);
        bool resolved = cardId switch
        {
            "BT_126" => p.BoardZone.Count == 1 && p.BoardZone[0].Card == payload.Card && p.BoardZone[0].Id != payload.Id
                && p.BoardZone[0].AttackDamage == 5 && p.BoardZone[0].Health == 6,
            "CATA_563" => p.TemporaryMana == temporaryMana + 1,
            "CATA_897" => p.HandZone.Single() is var returned && returned.Id != payload.Id
                && returned.Card == payload.Card && returned.Cost == 3,
            "DRG_308" => p.BoardZone.Count == 1 && p.BoardZone[0].Card == payload.Card && p.BoardZone[0].Id != payload.Id,
            "GIL_614" or "JAIL_303" => payload.Zone == p.Opponent.GraveyardZone,
            "LOOT_161" => p.BoardZone.Count == 2 && p.BoardZone.All(m => m.Card == payload.Card && m.Id != payload.Id),
            "TLC_603" => payload.Zone == p.GraveyardZone,
            "TRL_409" => p.HandZone.Single() is var returned && returned.Card == payload.Card && returned.Id != payload.Id,
            _ => false
        };
        Core2026Proof.Check(resolved, cardId + " Deathrattle executes the installed payload");
    }
}
