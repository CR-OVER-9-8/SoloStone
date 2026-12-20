using System.Collections.Generic;
using System.Linq;
#if ENGINE_SOURCE
using SabberStoneCore.CardSets.Client;
#endif

// A run's next boss fight as the match to build: the player's run deck and hero at the run's Health with its passive
// treasures, the boss with its own hero and deck on the run mode's mission and board, under the mode's fight rules.
public static class RunEncounterSpec
{
    // #564: decklists and buckets name the cards a run stores, but the fight's deck entities play the cards' current
    // printings, so a Core 2026 rebalance (new numbers under a new client id) is the version the match plays.
    public static string CurrentPrinting(string id)
    {
#if ENGINE_SOURCE
        string current;
        return id != null && RebalancedCore2026.ByOriginalId.TryGetValue(id, out current) ? current : id;
#else
        // Historical prebuilt engines have no current-printing registry.
        return id;
#endif
    }

    private static List<string> Printed(IReadOnlyList<string> ids) => ids.Select(CurrentPrinting).ToList();

    public static EncounterSpec ToSpec(this RunEncounter encounter, RunDefinition definition) => new EncounterSpec {
        PlayerHero = encounter.Hero,
        PlayerDeck = Printed(encounter.Deck),
        PlayerStartingHealth = encounter.PlayerHealth,
        PlayerBossesDefeated = encounter.Round - 1,
        PlayerLoadout = encounter.Passives.Count == 0 ? null : Printed(encounter.Passives),
        PlayerBoard = encounter.PlayerBoard.Count == 0 ? null : Printed(encounter.PlayerBoard),
        PlayerHand = encounter.Boss.PlayerHand.Count == 0 ? null : Printed(encounter.Boss.PlayerHand),
        NpcHero = encounter.Boss.Hero,
        NpcDeck = Printed(encounter.Boss.Deck),
        NpcHasNoDeck = encounter.Boss.Deck.Count == 0,
        NpcBoard = encounter.Boss.Board.Count == 0 ? null : Printed(encounter.Boss.Board),
        NpcStartingWeapon = CurrentPrinting(encounter.Boss.StartingWeapon),
        NpcStartingMana = encounter.BossStartingMana,
        NpcCoin = definition.BossCoin,
        FirstPlayer = definition.PlayerFirst ? 1 : (int?)null,
        MissionId = definition.ScenarioFor(encounter.ChapterId),
        BoardId = definition.Client.Board,
        NpcCardBack = definition.Client.BossCardBack,
    };

    public static EncounterSpec ToBonusSpec(this RunBonusChallenge bonus, RunDefinition definition) => new EncounterSpec {
        PlayerHero = bonus.Hero,
        PlayerDeck = Printed(bonus.PlayerDeck),
        PlayerStartingHealth = bonus.PlayerStartingHealth,
        PlayerBoard = bonus.PlayerBoard.Count == 0 ? null : Printed(bonus.PlayerBoard),
        PlayerHand = bonus.PlayerHand.Count == 0 ? null : Printed(bonus.PlayerHand),
        NpcHero = bonus.BossHero,
        NpcDeck = Printed(bonus.BossDeck),
        NpcHasNoDeck = bonus.BossDeck.Count == 0,
        NpcStartingHealth = bonus.BossHealth,
        NpcStartingMana = bonus.BossStartingMana,
        NpcBoard = bonus.BossBoard.Count == 0 ? null : Printed(bonus.BossBoard),
        NpcStartingWeapon = CurrentPrinting(bonus.BossWeapon),
        NpcCoin = bonus.BossCoin,
        FirstPlayer = bonus.PlayerFirst ? 1 : (int?)null,
        MissionId = bonus.Scenario,
        BoardId = bonus.Board > 0 ? bonus.Board : definition.Client.Board,
        NpcCardBack = bonus.BossCardBack > 0 ? bonus.BossCardBack : definition.Client.BossCardBack,
    };
}
