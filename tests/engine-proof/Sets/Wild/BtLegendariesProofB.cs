using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

/// <summary>
/// Wild Wave 7 clone/snapshot proofs for the seven Ashes of Outland (BT) standalone Legendaries of
/// batch 2, plus the edge proofs for the mechanics that only show up across a turn or a board state:
/// Soul Mirror summoning an exact gameplay copy of every enemy minion (buffs and enchantments included,
/// stopping at the board cap) and forcing each copy to swing at its own original with deaths resolved
/// between swings; Keli'dan the Breaker reading the shared hand-entry history so a drawn-this-turn print
/// lands untargeted and clears both boards while a staged print destroys only its chosen minion; Teron
/// Gorefiend recording each Battlecry victim as a Shadowy Construct enchantment and resummoning them with
/// Vengeful Spirit +1/+1 from the Deathrattle — a silenced Teron resummons nothing; Kael'thas Sunstrider's
/// restless hand aura making exactly the third, sixth, … spell of the turn cost (1) and restoring the cost
/// right after; Al'ar's Deathrattle summoning Ashes of Al'ar, whose start-of-turn trigger transforms it back
/// into a fresh exhausted 7/3; Maiev Shadowsong putting a chosen minion — friendly or enemy — Dormant and
/// Untouchable for two of its controller's turns and awakening it with its buffs intact; and Magtheridon
/// entering awake when summoned, sleeping behind the Imprisoned helper when played, counting the three
/// Hellfire Warder deaths and awakening to destroy every other minion at 12/12. Registered through
/// <c>BlackTempleCards</c>; the orchestrator wires <c>BtLegendariesProofB.Run</c> into
/// <c>BlackTempleProof.Run</c>.
/// </summary>
internal static class BtLegendariesProofB
{
    private static int CountOnBoard(Controller p, string id) =>
        p.BoardZone.Interactable.Count(m => m.Card.Id == id);

    // Program.cs declares a top-level local function `Check`; this class member shadows it so the
    // scenario lambdas below bind to the BlackTemple harness check ("BlackTemple: ..." prefix).
    private static void Check(bool condition, string message) =>
        BlackTempleProof.Check(condition, message);

    internal static void Run()
    {
        LegendaryCases();
        SoulMirrorCopiesAndAttacks();
        SoulMirrorFullBoardStaysSilent();
        KelidanDrawnThisTurnClearsBoards();
        KelidanStagedTargetStillSingle();
        TeronResummonsVictims();
        TeronSilenceWipesRecords();
        KaelthasThirdSpellCycle();
        AlarDeathrattleTransforms();
        MaievDormantsFriendlyVictim();
        MaievDormantsEnemyVictim();
        MagtheridonWarderCycle();
        MagtheridonSummonedAwake();
        Console.WriteLine("PASS Black Temple Legendaries B Wild Wave 7");
    }

    private static void LegendaryCases()
    {
        // Soul Mirror — the empty-board print is spent with no copies; the copy-and-swing behaviour is
        // proven in detail in the edge section.
        Case("BT_198", CardClass.PRIEST, (game, p, staged) => {
            Play(game, staged);
            Check(p.BoardZone.Count == 0, "an empty enemy board returns no copies");
            Check(p.GraveyardZone.Count(c => c.Card.Id == "BT_198") == 1, "Soul Mirror is spent");
        });

        // Keli'dan the Breaker — staged (not drawn this turn) he destroys exactly his chosen minion; the
        // drawn-this-turn board clear is proven in detail in the edge section.
        Case("BT_196", CardClass.WARLOCK, (game, p, staged) => {
            var target = Core2026Proof.Summon(game.Player2, "CS2_182");
            Play(game, staged, target);
            Check(target.IsDead, "the staged Battlecry destroys the chosen minion");
            Check(CountOnBoard(p, "BT_196") == 1, "Keli'dan the Breaker lands");
            Check(p.BoardZone.Count == 1, "nothing else dies");
        });

        // Teron Gorefiend — lands with no other friendly minions to record; the resummon is proven in the
        // edge section.
        Case("BT_126", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_126") == 1, "Teron Gorefiend lands");
        });

        // Kael'thas Sunstrider — lands; the third-spell cycle is proven in detail in the edge section.
        Case("BT_255", CardClass.WARRIOR, (game, p, staged) => {
            AddToHand(p, "CS2_029");
            Play(game, staged);
            Check(CountOnBoard(p, "BT_255") == 1, "Kael'thas Sunstrider lands");
            Check(p.HandZone.Single(c => c.Card.Id == "CS2_029").Cost == Cards.FromId("CS2_029").Cost,
                "no spell is discounted before any cast");
        });

        // Al'ar — lands at 7/3; the deathrattle resurrection is proven in the edge section.
        Case("BT_735", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var alar = p.BoardZone.Single(m => m.Card.Id == "BT_735");
            Check(alar.AttackDamage == 7 && alar.Health == 3, "Al'ar lands at 7/3");
        });

        // Maiev Shadowsong — an empty board leaves the optional target empty and the Battlecry silent; the
        // dormant timer is proven in detail in the edge section.
        Case("BT_737", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            Check(CountOnBoard(p, "BT_737") == 1, "Maiev Shadowsong lands");
        });

        // Magtheridon — the played print sleeps behind its helper and summons the Warders; the warder
        // counting and the summoned-awake print are proven in detail in the edge section.
        Case("BT_850", CardClass.WARRIOR, (game, p, staged) => {
            Play(game, staged);
            var mag = p.BoardZone.Single(m => m.Card.Id == "BT_850");
            Check(!p.BoardZone.Interactable.Any(m => m.Card.Id == "BT_850"),
                "the sleeping Magtheridon is not Interactable");
            Check(mag.IsDormant && mag.Untouchable, "Magtheridon sleeps after his Battlecry");
            Check(mag[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3, "the warder counter starts at three");
            Check(game.Player2.BoardZone.Count(m => m.Card.Id == "BT_850t") == 3,
                "three enemy Hellfire Warders land");
        });
    }

    // Soul Mirror snapshots the enemy board, summons one exact gameplay copy per enemy minion — stats,
    // buffs and enchantments included — and forces each surviving copy to swing at its own original with
    // deaths resolved between swings. Divine Shield absorbs the first hit; a buffed original is copied with
    // its +1/+1 enchantment.
    private static void SoulMirrorCopiesAndAttacks()
    {
        var game = NewGame(CardClass.PRIEST, 101);
        var p = game.Player1;
        var foe = game.Player2;
        var plain = Core2026Proof.Summon(foe, "CS2_182");
        var shielded = Core2026Proof.Summon(foe, "CS2_182"); shielded.HasDivineShield = true;
        var buffed = Core2026Proof.Summon(foe, "CS2_182");
        Generic.AddEnchantmentBlock(game, Cards.FromId("BT_126e2"), buffed, buffed);
        Check(buffed.AttackDamage == 5 && buffed.Health == 6, "the buffed original is 5/6");
        Core2026Proof.Play(game, p, "BT_198");
        Check(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 3, "three copies land");
        Check(p.BoardZone.All(m => !m.IsDead), "every copy survives its swing");
        Check(p.BoardZone.Count(m => m.AttackDamage == 4 && m.Health == 1) == 1,
            "the plain copy traded damage to 4/1");
        Check(p.BoardZone.Count(m => m.AttackDamage == 4 && m.Health == 5 && !m.HasDivineShield) == 1,
            "the shielded copy kept Divine Shield and absorbed the return blow");
        Check(p.BoardZone.Single(m => m.AttackDamage == 5).Health == 1,
            "the buffed copy kept the +1/+1 and traded to 5/1");
        Check(!plain.IsDead && plain.AttackDamage == 4 && plain.Health == 1,
            "the plain original survived at 4/1");
        Check(!shielded.IsDead && shielded.Health == 5 && !shielded.HasDivineShield,
            "Divine Shield absorbed the copy's swing");
        Check(!buffed.IsDead && buffed.AttackDamage == 5 && buffed.Health == 1,
            "the buffed original survived at 5/1");
        Check(foe.BoardZone.Interactable.Length == 3, "the enemy board still holds its originals");
    }

    // A full friendly board stops the summon-copy task before the first copy: Soul Mirror is spent, no
    // minion is copied and no enemy original is touched.
    private static void SoulMirrorFullBoardStaysSilent()
    {
        var game = NewGame(CardClass.PRIEST, 103);
        var p = game.Player1;
        while (!p.BoardZone.IsFull) Core2026Proof.Summon(p, "CS2_182");
        var untouched = Core2026Proof.Summon(game.Player2, "CS2_182");
        Core2026Proof.Play(game, p, "BT_198");
        Check(p.BoardZone.Count == 7, "a full board summons no copies");
        Check(!untouched.IsDead && untouched.Health == 5, "no copy swings, the original is untouched");
        Check(p.GraveyardZone.Count(c => c.Card.Id == "BT_198") == 1, "Soul Mirror is still spent");
    }

    // Keli'dan drawn this turn: the hand-entry history empties the optional-target list, so he lands
    // untargeted and his Battlecry destroys every other interactable minion on both boards.
    private static void KelidanDrawnThisTurnClearsBoards()
    {
        var game = NewGame(CardClass.WARLOCK, 107);
        var p = game.Player1;
        var mine = Core2026Proof.Summon(p, "CS2_182");
        var theirs = Core2026Proof.Summon(game.Player2, "CS2_182");
        var keli = (Minion)Entity.FromCard(p, Cards.FromId("BT_196"), zone: p.DeckZone);
        Generic.Draw(p, keli);
        Check(keli.Zone == p.HandZone, "Keli'dan is drawn this turn");
        Core2026Proof.PlayEntity(game, p, keli);
        Check(mine.IsDead && theirs.IsDead, "the drawn Battlecry clears both boards");
        Check(!keli.IsDead && keli.Zone == p.BoardZone, "Keli'dan survives the clear");
        Check(p.BoardZone.Interactable.Length == 1, "only Keli'dan remains on the friendly board");
    }

    // Keli'dan staged into hand (no draw entry) destroys only his chosen minion: the friendly bystander and
    // the enemy bystander both live.
    private static void KelidanStagedTargetStillSingle()
    {
        var game = NewGame(CardClass.WARLOCK, 109);
        var p = game.Player1;
        var myBystander = Core2026Proof.Summon(p, "CS2_182");
        var target = Core2026Proof.Summon(game.Player2, "CS2_182");
        var foeBystander = Core2026Proof.Summon(game.Player2, "CS2_182");
        var keli = (Minion)AddToHand(p, "BT_196");
        Core2026Proof.PlayEntity(game, p, keli, target);
        Check(target.IsDead, "the chosen minion dies");
        Check(!myBystander.IsDead && !foeBystander.IsDead, "the bystanders survive when Keli'dan was not drawn");
        Check(!keli.IsDead && keli.Zone == p.BoardZone, "Keli'dan survives");
    }

    // Teron Gorefiend records each friendly minion his Battlecry destroys as a Shadowy Construct enchantment
    // carrying the victim's DbfId, then resummons a fresh copy of each with Vengeful Spirit +1/+1 when he
    // dies.
    private static void TeronResummonsVictims()
    {
        var game = NewGame(CardClass.WARRIOR, 113);
        var p = game.Player1;
        var left = Core2026Proof.Summon(p, "CS2_182");
        var right = Core2026Proof.Summon(p, "CS2_182");
        Core2026Proof.Play(game, p, "BT_126");
        Check(CountOnBoard(p, "BT_126") == 1, "Teron Gorefiend lands");
        Check(left.IsDead && right.IsDead, "the Battlecry destroys the other friendly minions");
        var teron = p.BoardZone.Single(m => m.Card.Id == "BT_126");
        Check(teron.AppliedEnchantments.Count(e => e.Card.Id == "BT_126e") == 2,
            "each victim is recorded as a Shadowy Construct");
        Check(teron.AppliedEnchantments
            .Count(e => e.Card.Id == "BT_126e" && e[GameTag.TAG_SCRIPT_DATA_NUM_1] == Cards.FromId("CS2_182").AssetId) == 2,
            "the records carry the victims' DbfIds");
        Core2026Proof.Kill(game, teron);
        Check(teron.IsDead, "Teron dies");
        Check(CountOnBoard(p, "CS2_182") == 2, "the Deathrattle resummons both victims");
        Check(p.BoardZone.All(m => m.Card.Id == "CS2_182" && m.AttackDamage == 5 && m.Health == 6),
            "the resummons carry Vengeful Spirit +1/+1");
    }

    // Silence strips the Shadowy Construct records (and the Deathrattle) off Teron, so a silenced Teron
    // resummons nothing.
    private static void TeronSilenceWipesRecords()
    {
        var game = NewGame(CardClass.WARRIOR, 127);
        var p = game.Player1;
        var left = Core2026Proof.Summon(p, "CS2_182");
        var right = Core2026Proof.Summon(p, "CS2_182");
        Core2026Proof.Play(game, p, "BT_126");
        var teron = p.BoardZone.Single(m => m.Card.Id == "BT_126");
        Check(left.IsDead && right.IsDead, "the Battlecry still destroys");
        teron.Silence();
        Check(teron.AppliedEnchantments.All(e => e.Card.Id != "BT_126e"),
            "Silence wipes the Shadowy Construct records");
        Core2026Proof.Kill(game, teron);
        Check(CountOnBoard(p, "CS2_182") == 0, "a silenced Teron resummons nothing");
    }

    // Kael'thas Sunstrider's restless hand aura discounts exactly the third, sixth, … spell of the turn:
    // after two completed casts the next spell costs (1), the cost restores right after the discounted cast,
    // and minions are never touched.
    private static void KaelthasThirdSpellCycle()
    {
        var game = NewGame(CardClass.WARRIOR, 131);
        var p = game.Player1;
        Core2026Proof.Play(game, p, "BT_255");
        Check(CountOnBoard(p, "BT_255") == 1, "Kael'thas Sunstrider lands");
        var s1 = AddToHand(p, "EX1_169"); s1.Cost = 3;
        var s2 = AddToHand(p, "EX1_169"); s2.Cost = 3;
        var s3 = AddToHand(p, "EX1_169"); s3.Cost = 3;
        Check(s1.Cost == 3 && s2.Cost == 3 && s3.Cost == 3, "no discount before any cast");
        Core2026Proof.PlayEntity(game, p, s1);
        Check(s2.Cost == 3 && s3.Cost == 3, "the first cast leaves the discount off");
        Core2026Proof.PlayEntity(game, p, s2);
        Check(s3.Cost == 1, "the third spell costs (1) after two casts");
        var yeti = AddToHand(p, "CS2_182");
        Check(yeti.Cost == Cards.FromId("CS2_182").Cost, "the discount never touches minions");
        Core2026Proof.PlayEntity(game, p, s3);
        var s4 = AddToHand(p, "EX1_169"); s4.Cost = 3;
        Check(s4.Cost == 3, "the cost restores after the discounted cast");
        Core2026Proof.PlayEntity(game, p, s4);
        var s5 = AddToHand(p, "EX1_169"); s5.Cost = 3;
        var s6 = AddToHand(p, "EX1_169"); s6.Cost = 3;
        Check(s5.Cost == 3 && s6.Cost == 3, "the fourth cast leaves the discount off");
        Core2026Proof.PlayEntity(game, p, s5);
        Check(s6.Cost == 1, "the sixth spell is discounted too");
        Core2026Proof.PlayEntity(game, p, s6);
    }

    // Al'ar's Deathrattle summons Ashes of Al'ar, which stays Ashes through the opponent's turn and
    // transforms back into a fresh, exhausted 7/3 Al'ar at the start of its controller's next turn.
    private static void AlarDeathrattleTransforms()
    {
        var game = NewGame(CardClass.WARRIOR, 137);
        var p = game.Player1;
        var alar = (Minion)Core2026Proof.Play(game, p, "BT_735");
        Check(alar.AttackDamage == 7 && alar.Health == 3, "Al'ar lands at 7/3");
        Core2026Proof.Kill(game, alar);
        Check(alar.IsDead, "Al'ar dies");
        var ashes = p.BoardZone.Single(m => m.Card.Id == "BT_735t");
        Check(ashes.AttackDamage == 0 && ashes.Health == 3, "Ashes of Al'ar is a 0/3");
        Core2026Proof.End(game);
        Check(p.BoardZone.Any(m => m.Card.Id == "BT_735t") && !p.BoardZone.Any(m => m.Card.Id == "BT_735"),
            "Ashes stays Ashes on the opponent's turn");
        Core2026Proof.End(game);
        var reborn = p.BoardZone.Single(m => m.Card.Id == "BT_735");
        Check(reborn.Id != alar.Id, "the resurrection is a distinct entity from the original Al'ar");
        Check(reborn.AttackDamage == 7 && reborn.Health == 3, "the resurrected Al'ar is a fresh 7/3");
        Check(reborn.IsExhausted, "the resurrected Al'ar is exhausted");
        Check(!p.BoardZone.Any(m => m.Card.Id == "BT_735t"), "Ashes is gone");
    }

    // Maiev puts a friendly minion Dormant and Untouchable for two of its controller's turns: the opponent's
    // turns never tick it, the owner's first start ticks it to one, and the owner's second start awakens it
    // with its prior +1/+1 enchantment intact.
    private static void MaievDormantsFriendlyVictim()
    {
        var game = NewGame(CardClass.WARRIOR, 139);
        var p = game.Player1;
        var victim = Core2026Proof.Summon(p, "CS2_182");
        Generic.AddEnchantmentBlock(game, Cards.FromId("BT_126e2"), victim, victim);
        Check(victim.AttackDamage == 5 && victim.Health == 6, "the buffed fixture is 5/6");
        Core2026Proof.Play(game, p, "BT_737", victim);
        Check(victim.IsDormant && victim.Untouchable, "the chosen minion goes Dormant and Untouchable");
        Check(DormantRules.TurnsRemaining(victim) == 2, "the timer starts at two");
        Check(!p.BoardZone.Interactable.Contains(victim), "Interactable skips the sleeper");
        Check(victim.AppliedEnchantments.Any(e => e.Card.Id == "BT_737e"),
            "the Imprisoned helper rides the sleeper");
        Core2026Proof.End(game);
        Check(victim.IsDormant && DormantRules.TurnsRemaining(victim) == 2,
            "the opponent's turn does not tick the sleeper");
        Core2026Proof.End(game);
        Check(victim.IsDormant && DormantRules.TurnsRemaining(victim) == 1,
            "the owner's first start ticks the sleeper to one");
        Core2026Proof.End(game);
        Check(victim.IsDormant && DormantRules.TurnsRemaining(victim) == 1,
            "the second opponent start does not tick");
        Core2026Proof.End(game);
        Check(!victim.IsDormant && !victim.Untouchable, "the sleeper awakens at the owner's second start");
        Check(victim.AttackDamage == 5 && victim.Health == 6, "the prior +1/+1 survives the sleep");
    }

    // The dormant timer follows the minion's controller, not the player who played Maiev: an enemy sleeper
    // is untouched by my turn starts and awakens on the enemy's second start.
    private static void MaievDormantsEnemyVictim()
    {
        var game = NewGame(CardClass.WARRIOR, 141);
        var p = game.Player1;
        var sleeper = Core2026Proof.Summon(game.Player2, "CS2_182");
        Core2026Proof.Play(game, p, "BT_737", sleeper);
        Check(sleeper.IsDormant && sleeper.Untouchable, "the enemy minion goes Dormant");
        Check(DormantRules.TurnsRemaining(sleeper) == 2, "the enemy timer starts at two");
        Check(!game.Player2.BoardZone.Interactable.Contains(sleeper), "the enemy board skips the sleeper");
        Core2026Proof.End(game);
        Check(sleeper.IsDormant && DormantRules.TurnsRemaining(sleeper) == 1,
            "the enemy's first start ticks the sleeper");
        Core2026Proof.End(game);
        Check(sleeper.IsDormant && DormantRules.TurnsRemaining(sleeper) == 1,
            "my start does not tick the enemy sleeper");
        Core2026Proof.End(game);
        Check(!sleeper.IsDormant, "the enemy sleeper awakens on the enemy's second start");
    }

    // Magtheridon's Battlecry summons three enemy 1/3 Warders and sleeps him behind the Imprisoned helper.
    // Only the third Warder's death awakens him: he destroys every other minion on both boards and survives
    // at 12/12.
    private static void MagtheridonWarderCycle()
    {
        var game = NewGame(CardClass.WARRIOR, 149);
        var p = game.Player1;
        var foe = game.Player2;
        var myBystander = Core2026Proof.Summon(p, "CS2_182");
        var foeBystander = Core2026Proof.Summon(foe, "CS2_182");
        Core2026Proof.Play(game, p, "BT_850");
        var mag = p.BoardZone.Single(m => m.Card.Id == "BT_850");
        Check(mag.IsDormant && mag.Untouchable, "Magtheridon sleeps after his Battlecry");
        Check(foe.BoardZone.Count(m => m.Card.Id == "BT_850t") == 3, "three enemy Warders land");
        Check(foe.BoardZone.All(m => m.Card.Id != "BT_850t" || (m.AttackDamage == 1 && m.Health == 3)),
            "the Warders are 1/3");
        Check(mag[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3, "the warder counter starts at three");
        var helper = mag.AppliedEnchantments.Single(e => e.Card.Id == "BT_850e");
        Check(helper[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3, "the Imprisoned helper shows three");
        var warders = foe.BoardZone.Where(m => m.Card.Id == "BT_850t").ToArray();
        Core2026Proof.Kill(game, warders[0]);
        Check(mag.IsDormant && mag[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "one Warder down, still dormant");
        Core2026Proof.Kill(game, warders[1]);
        Check(mag.IsDormant && mag[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "two Warders down, still dormant");
        Core2026Proof.Kill(game, warders[2]);
        Check(!mag.IsDormant && !mag.Untouchable, "the third Warder's death awakens Magtheridon");
        Check(mag.AttackDamage == 12 && mag.Health == 12, "Magtheridon survives at 12/12");
        Check(myBystander.IsDead && foeBystander.IsDead, "the awaken destroys every other minion");
        Check(foe.BoardZone.Count(m => m.Card.Id == "BT_850t") == 0, "no Warder remains");
        Check(p.BoardZone.Count(m => m.Card.Id == "BT_850") == 1, "Magtheridon remains");
        Check(mag.AppliedEnchantments.All(e => e.Card.Id != "BT_850e"), "the helper retires on awaken");
    }

    // Magtheridon summoned without his Battlecry (a zero-turn Dormant definition) enters awake: no helper,
    // no Warders, a live 12/12.
    private static void MagtheridonSummonedAwake()
    {
        var game = NewGame(CardClass.WARRIOR, 151);
        var p = game.Player1;
        var mag = Core2026Proof.Summon(p, "BT_850");
        Check(!mag.IsDormant && !mag.Untouchable, "a summoned Magtheridon enters awake");
        Check(mag.AttackDamage == 12 && mag.Health == 12, "the summoned Magtheridon is 12/12");
        Check(mag.AppliedEnchantments?.All(e => e.Card.Id != "BT_850e") ?? true,
            "no Imprisoned helper without the Battlecry");
        Check(game.Player2.BoardZone.Count(m => m.Card.Id == "BT_850t") == 0, "no Warders without the Battlecry");
    }
}