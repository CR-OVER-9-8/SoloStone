using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class PoweredUpGlowTests
{
    [GroupProof("wild-hooks", ProofKind.PoweredUp)]
    private static void WildHooks()
    {
        foreach (int first in new[] { 1, 2 })
        {
            PegasusGame.EntityChoices opening = null;
            var match = new NativeMatch((id, message) => {
                if (id == 17 && message is PegasusGame.EntityChoices choices && choices.PlayerId == 1) opening = choices;
            }) { StartingPlayer = first };
            var deck = new[] { "SW_028", "TLC_830", "SW_031", "UNG_942", "SW_322", "TLC_EVENT_400" }
                .Concat(Enumerable.Repeat("CS2_182", 24)).Select(Cards.FromId).ToList();
            typeof(NativeMatch).GetField("playerCards", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(match, deck);
            match.Start();
            var ids = opening.Entities.Select(id => match.Game.IdEntityDic[id].Card.Id).Where(id => id != "GAME_005").ToList();
            Check(ids.Count == (first == 1 ? 3 : 4) && ids.Take(2).All(id => id == "TLC_830" || id == "UNG_942")
                && ids.Skip(2).All(id => id.StartsWith("SW_")), "native mulligan orders quests before questlines");
        }

        var replay = new Fixture();
        var p = replay.Player;
        replay.Summon("CS2_182", p.Opponent);
        foreach (string id in new[] { "DS1_184", "CORE_DS1_184" })
        {
            replay.Process(PlayCardTask.Any(p, replay.Draw(id)));
            replay.Process(ChooseTask.Pick(p, p.Choice.Choices[0]));
            replay.Process(PlayCardTask.Any(p, replay.Draw("EX1_538")));
        }
        replay.Mana(10);
        int deckBefore = p.DeckZone.Count;
        int start = replay.Entries.Count();
        replay.Process(PlayCardTask.Any(p, replay.Draw("TRL_065")));
        var rows = replay.Entries.Skip(start).ToList();
        var plays = rows.Where(r => r.HasPowerStart && r.PowerStart.ForceShowBigCard).ToArray();
        Check(p.DeckZone.Count == deckBefore - 2 && p.BoardZone.Count == 4 && plays.Length == 4 && plays.All(r => replay.Game.IdEntityDic[r.PowerStart.Source].Zone == p.GraveyardZone)
            && p.Choice == null && rows.Count(r => r.HasPowerStart) == rows.Count(r => r.HasPowerEnd),
            "Zul'jin closes every replayed big card without prompting");
        Check(!NativeAdmission.ValidatePackets(replay.Packets.Select(packet => packet.List)).Any(f => f.Rule == "R7"),
            "Zul'jin replay admission");

        var craft = new Fixture();
        var owner = craft.Player;
        foreach (string id in new[] { "TLC_830", "TLC_EVENT_400", "CS2_171", "CS2_172", "EX1_028" })
        {
            craft.Mana(10);
            craft.Process(PlayCardTask.Any(owner, craft.Draw(id)));
        }
        int storm = owner.Choice.SourceId;
        Check(owner.SecretZone.ModernQuests.Single().QuestProgress == 3 && owner.Choice.NextChoice.SourceId == storm,
            "Food Chain progresses independently of Storm's two choices");
        var triggers = craft.Entries.Where(r => r.HasPowerStart && r.PowerStart.Source == storm
            && (int)r.PowerStart.Type == (int)BlockType.TRIGGER).ToList();
        Check(triggers.Count == 3 && triggers.All(r => r.PowerStart.EffectIndex == 1 && !r.PowerStart.HasTriggerKeyword),
            "Storm ticks without starting a Quest reward animation");
        for (int i = 0; i < 2; i++) craft.Process(ChooseTask.Pick(owner, owner.Choice.Choices[0]));
        Check(owner.Choice == null && owner.HandZone.Single().Card.Id == "ICC_828t", "craft delivered once");
        Check(!NativeAdmission.ValidatePackets(craft.Packets.Select(packet => packet.List)).Any(f => f.Rule == "R7"),
            "simultaneous quest admission");

        var glow = new Fixture();
        var player = glow.Player;
        foreach (var card in player.DeckZone.ToArray()) player.SetasideZone.Add(player.DeckZone.Remove(card));
        player.DeckCards.Clear();
        var reno = glow.Draw("LOE_011");
        var raza = glow.Draw("CFM_020");
        var ranger = glow.Draw("WW_0700");
        glow.Flush();
        glow.Expected(reno, 1, "Reno empty deck");
        glow.Expected(raza, 1, "Raza empty deck");
        SabberStoneCore.Model.Entities.Entity.FromCard(player, Cards.FromId("EX1_028"), zone: player.DeckZone);
        var duplicate = SabberStoneCore.Model.Entities.Entity.FromCard(player, Cards.FromId("CORE_EX1_028"), zone: player.DeckZone);
        glow.Flush();
        glow.Expected(reno, 0, "Reno duplicate reprint");
        glow.Expected(raza, 0, "Raza duplicate reprint");
        glow.Expected(ranger, 1, "Lone Ranger uses starting deck");
        player.SetasideZone.Add(player.DeckZone.Remove(duplicate));
        glow.Flush();
        glow.Expected(reno, 1, "Reno duplicate removed");
        player.Hero.Damage = 10;
        glow.Process(PlayCardTask.Minion(player, reno));
        Check(player.Hero.Damage == 0, "Reno's heal agrees with glow");
        var rush = new Fixture();
        var mage = rush.Player;
        rush.Process(PlayCardTask.Minion(mage, rush.Draw("CS2_033")));
        rush.Process(EndTurnTask.Any(mage));
        rush.Process(EndTurnTask.Any(mage.Opponent));
        rush.Mana(10);
        var target = rush.Summon("CS2_182", mage.Opponent);
        var brewer = rush.Draw("TLC_107");
        rush.Flush();
        rush.Expected(brewer, 1, "Kindred active");
        rush.Process(PlayCardTask.Minion(mage, brewer));
        Check(mage.Options().Single(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source == brewer).Target == target
            && rush.Entries.Any(e => e.HasTagChange && e.TagChange.Entity == brewer.Id
                && e.TagChange.Tag == (int)GameTag.ATTACKABLE_BY_RUSH && e.TagChange.Value == 1),
            "Kindred publishes Rush with a legal minion attack");
        Console.WriteLine("PASS Wild replay and Storm admission, dynamic Highlander hand glow");
    }
}
