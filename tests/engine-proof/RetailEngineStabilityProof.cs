using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

// Crisp unit proofs for the retail engine stability rules: effects typed for characters must no-op on other
// entities (plain apply and auras alike), one-turn ATK must expire on weapons, reprint Choose One parents must
// resolve on their base ID through the full resolver, Locations must neither die in an AoE damage list nor
// consume its damage rolls, Silence must restore summoning sickness after losing Charge and shrink a spent
// Windfury back to the base attack limit, a Secret-killed Hero must abort combat and end the game, and combat
// must not rewind MAIN_END.
internal static class RetailEngineStabilityProof
{
    private static Game Fixture(bool history = false)
    {
        var game = new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, History = history, Logging = false, FormatType = FormatType.FT_WILD,
            UnversionedRandomPoolReplay = true,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        return game;
    }

    private static Card Renamed(string baseId, string printedId)
    {
        // Synthetic parent, same seam as CoreIdentityProof: borrow a real card body and give it a reprint ID.
        var parent = Cards.FromId(baseId).Clone();
        typeof(Card).GetProperty(nameof(Card.Id)).SetValue(parent, printedId);
        return parent;
    }

    [GroupProof("retail-engine-stability")]
    internal static void Run()
    {
        CharacterTypedEffectsNoOpOnOtherEntities();
        AtkAurasStayOnCharactersAndWeapons();
        OneTurnAtkExpiresOnWeapons();
        CanceledOuterAttackRestoresStep(Step.MAIN_END, Step.MAIN_CLEANUP);
        CanceledOuterAttackRestoresStep(Step.MAIN_ACTION, Step.MAIN_ACTION);
        WeaponExpiryUpdatesHistory();
        WeaponAuraSurvivesOneTurnBuffExpiry();
        ReprintChooseOneParentsResolveOnBaseId();
        LocationSurvivesAoeDamageList();
        MixedWaveKeepsArtificerMultiplier();
        SilenceEndsSpentWindfury();
        CombatAbortsWhenHeroDiesAndKeepsMainEnd();
        Console.WriteLine("PASS retail engine stability: effects, ATK auras and one-turn expiry, choose-one reprints, AoE locations, silence windfury/sickness, combat abort");
    }

    private static void CharacterTypedEffectsNoOpOnOtherEntities()
    {
        var g = Fixture(); var p = g.Player1;
        var spell = (Spell)Entity.FromCard(p, Cards.FromId("CS2_029"));
        IEntity spellEntity = spell;

        // Health (Character), Taunt (Minion) and Stealth (Character) effects must not throw on a Spell.
        IEffect health = Health.Effect(EffectOperator.ADD, 2);
        health.ApplyTo(spellEntity, false);
        health.RemoveFrom(spellEntity);
        IEffect taunt = Taunt.Effect();
        taunt.ApplyTo(spellEntity, false);
        taunt.RemoveFrom(spellEntity);
        IEffect stealth = Stealth.Effect();
        stealth.ApplyTo(spellEntity, false);
        stealth.RemoveFrom(spellEntity);
        // The ATK slot has no backing field on non-characters; removal reaching it must stay a no-op.
        IEffect atk = ATK.Effect(EffectOperator.ADD, 2);
        atk.ApplyTo(spellEntity, false);
        atk.RemoveFrom(spellEntity);
        Core2026Proof.Check(spell[GameTag.HEALTH] == 0 && spell[GameTag.TAUNT] == 0 && spell[GameTag.STEALTH] == 0,
            "character-typed effects leave no tags on a spell");

        // Positive control: the same effect still lands on and leaves a minion.
        var minion = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"));
        int baseHealth = minion.Health;
        health.ApplyTo(minion, false);
        Core2026Proof.Check(minion.Health == baseHealth + 2, "health effect still lands on a minion");
        health.RemoveFrom(minion);
        Core2026Proof.Check(minion.Health == baseHealth, "health effect still leaves a minion");
    }

    private static void AtkAurasStayOnCharactersAndWeapons()
    {
        var g = Fixture(); var p = g.Player1;
        IEffect atkAura = ATK.Effect(EffectOperator.ADD, 2);

        // Skip path: a two-slot Spell and a Location have no ATK aura index; apply and removal must no-op.
        var spell = (Spell)Entity.FromCard(p, Cards.FromId("CS2_029"));
        atkAura.ApplyAuraTo(spell);
        atkAura.RemoveAuraFrom(spell);
        Core2026Proof.Check(spell.AuraEffects == null || spell.AuraEffects.ATK == 0, "ATK aura leaves no trace on a spell");
        var location = (BoardObject)Entity.FromCard(p, Cards.FromId("CORE_REV_990"));
        atkAura.ApplyAuraTo(location);
        atkAura.RemoveAuraFrom(location);
        Core2026Proof.Check(location.AuraEffects == null || location.AuraEffects.ATK == 0, "ATK aura leaves no trace on a location");

        // Working path: the same aura lands on and leaves a weapon.
        var weapon = (Weapon)Entity.FromCard(p, Cards.FromId("CS2_106"));
        atkAura.ApplyAuraTo(weapon);
        Core2026Proof.Check(weapon.AuraEffects != null && weapon.AuraEffects.ATK == 2, "ATK aura lands on a weapon");
        atkAura.RemoveAuraFrom(weapon);
        Core2026Proof.Check(weapon.AuraEffects == null || weapon.AuraEffects.ATK == 0, "ATK aura leaves a weapon");
    }

    private static void OneTurnAtkExpiresOnWeapons()
    {
        var g = Fixture(); var p = g.Player1;
        var weapon = (Weapon)Entity.FromCard(p, Cards.FromId("CS2_106"));
        IEffect oneTurn = ATK.Effect(EffectOperator.ADD, 2);
        oneTurn.ApplyTo(weapon, true);
        Core2026Proof.Check(weapon[GameTag.ATK] == weapon.Card.ATK + 2, "one-turn ATK buff lands on the weapon");
        // Expire through the game's real cleanup, which inverts every registered one-turn effect.
        g.MainCleanUp();
        Core2026Proof.Check(g.OneTurnEffects.Count == 0 && weapon[GameTag.ATK] == weapon.Card.ATK,
            "one-turn ATK buff expires on the weapon through cleanup");
    }

    private static void WeaponExpiryUpdatesHistory()
    {
        var g = Fixture(history: true);
        var p = g.Player1;
        var weapon = (Weapon)Entity.FromCard(p, Cards.FromId("CS2_106"));
        p.Hero.AddWeapon(weapon);
        var buff = new Enchant(ATK.Effect(EffectOperator.ADD, 2)) { IsOneTurnEffect = true };
        buff.ActivateTo(weapon);
        int start = g.PowerHistory.Full.Count;
        g.MainCleanUp();
        Core2026Proof.Check(g.PowerHistory.Full.Skip(start).OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
            .Any(t => t.EntityId == weapon.Id && t.Tag == GameTag.ATK && t.Value == weapon.Card.ATK),
            "weapon expiry publishes restored Attack");
    }

    private static void CanceledOuterAttackRestoresStep(Step entry, Step next)
    {
        var g = Fixture();
        var p = g.Player1;
        var outer = Core2026Proof.Summon(p, "CS2_182");
        var inner = Core2026Proof.Summon(p, "CS2_182");
        var target = Core2026Proof.Summon(p.Opponent, "CS2_182");
        new Trigger(TriggerType.ATTACK) {
            RemoveAfterTriggered = true,
            SingleTask = new CustomTask((game, controller, source, _, stack) => {
                new AttackTask(EntityType.SOURCE, EntityType.OP_HERO).Process(game, controller, source, null);
                outer.ToBeDestroyed = true;
            })
        }.Activate(inner);
        g.Step = entry;
        g[GameTag.NEXT_STEP] = (int)next;
        Generic.AttackBlock(p, outer, target, true, true);
        Core2026Proof.Check(p.Opponent.Hero.Damage == inner.AttackDamage && target.Damage == 0,
            "nested attack resolves and outer attack is canceled");
        Core2026Proof.Check(g.Step == entry && (Step)g[GameTag.NEXT_STEP] == next,
            $"outer cancellation restores {entry} after nested combat");
        Generic.AttackBlock(p, inner, target, true, true);
        Core2026Proof.Check(target.Damage > 0 && g.Step == entry && (Step)g[GameTag.NEXT_STEP] == next,
            $"following forced attack preserves {next}");
    }

    private static void WeaponAuraSurvivesOneTurnBuffExpiry()
    {
        // A temporary ATK buff on a weapon with an active ATK aura must expire against the raw base tag: the
        // entity indexer folds the aura in (and floors at zero), so removal through it would bake the aura
        // into base ATK and double-count it afterwards.
        var g = Fixture(); var p = g.Player1;
        var weapon = (Weapon)Entity.FromCard(p, Cards.FromId("CS2_106"));
        IEffect atkAura = ATK.Effect(EffectOperator.ADD, 2);
        atkAura.ApplyAuraTo(weapon);
        IEffect oneTurn = ATK.Effect(EffectOperator.ADD, 3);
        oneTurn.ApplyTo(weapon, true);
        Core2026Proof.Check(weapon[GameTag.ATK] == weapon.Card.ATK + 2 + 3, "one-turn ATK buff stacks with the weapon aura");
        g.MainCleanUp();
        Core2026Proof.Check(weapon.AuraEffects != null && weapon.AuraEffects.ATK == 2, "the weapon aura survives the one-turn cleanup");
        Core2026Proof.Check(weapon.GetNativeGameTag(GameTag.ATK) == weapon.Card.ATK, "buff expiry leaves base ATK without the baked-in aura");
        Core2026Proof.Check(weapon[GameTag.ATK] == weapon.Card.ATK + 2, "the weapon still reads base plus its aura after expiry");

        // A buff that saturated at the int bound must expire by its realized amount, not its requested one.
        var g2 = Fixture(); var p2 = g2.Player1;
        var saturated = (Weapon)Entity.FromCard(p2, Cards.FromId("CS2_106"));
        IEffect huge = ATK.Effect(EffectOperator.ADD, int.MaxValue);
        huge.ApplyTo(saturated, true);
        g2.MainCleanUp();
        Core2026Proof.Check(saturated.GetNativeGameTag(GameTag.ATK) == saturated.Card.ATK,
            "a saturated one-turn ATK buff expires by its realized amount");
    }

    private static void ReprintChooseOneParentsResolveOnBaseId()
    {
        // A CORE_ reprint parent has no option prints of its own; Resolve must strip the prefix and use the base.
        Card[] core = ChooseOneOptions.Resolve(Renamed("EX1_154", "CORE_EX1_164"));
        Core2026Proof.Check(core[0].Id == "EX1_164a" && core[1].Id == "EX1_164b", "CORE_ reprint parent resolves on base options");
        Card[] van = ChooseOneOptions.Resolve(Renamed("EX1_154", "VAN_EX1_154"));
        Core2026Proof.Check(van[0].Id == "EX1_154a" && van[1].Id == "EX1_154b", "VAN_ reprint parent resolves on base options");
        // A reprint of a mapped base must run the full resolver on the stripped base ID: EDR_525's options are
        // uppercase A/B, which the lowercase default never finds.
        Card[] mapped = ChooseOneOptions.Resolve(Renamed("EDR_525", "CORE_EDR_525"));
        Core2026Proof.Check(mapped[0].Id == "EDR_525A" && mapped[1].Id == "EDR_525B",
            "reprint of a mapped base resolves on the base mapping");
        // The default path for an unmapped plain parent is unchanged.
        Card[] plain = ChooseOneOptions.Resolve(Cards.FromId("EX1_160"));
        Core2026Proof.Check(plain[0].Id == "EX1_160a" && plain[1].Id == "EX1_160b", "unmapped plain parent keeps direct option IDs");
    }

    private static void LocationSurvivesAoeDamageList()
    {
        var g = Fixture(); var p = g.Player1;
        var location = (BoardObject)Entity.FromCard(p, Cards.FromId("CORE_REV_990"));
        p.BoardZone.Add(location);
        var minion = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"));
        p.BoardZone.Add(minion);
        int durability = location.Durability;

        var task = new DamageTask(2, EntityType.STACK);
        TaskState state = task.Process(g, p, p.Hero, null,
            new TaskStack { Playables = new[] { (IPlayable)minion, (IPlayable)location } });
        Core2026Proof.Check(state == TaskState.COMPLETE, "mixed AoE list completes");
        Core2026Proof.Check(minion.Damage == 2, "AoE still damages the characters beside the location");
        Core2026Proof.Check(location.Durability == durability && location.Zone == p.BoardZone && location.ToBeDestroyed == false,
            "location survives an AoE damage list untouched");

        // Random damage waves must roll only for characters: the location ahead of the minion must not consume
        // the roll the minion receives in a pure list (same seed, same setup, location first).
        var mixed = Fixture(); var mixedP = mixed.Player1;
        var mixedLocation = (BoardObject)Entity.FromCard(mixedP, Cards.FromId("CORE_REV_990"));
        mixedP.BoardZone.Add(mixedLocation);
        var mixedMinion = (Minion)Entity.FromCard(mixedP, Cards.FromId("CS2_182"));
        mixedP.BoardZone.Add(mixedMinion);
        new DamageTask(0, 3, EntityType.STACK).Process(mixed, mixedP, mixedP.Hero, null,
            new TaskStack { Playables = new[] { (IPlayable)mixedLocation, (IPlayable)mixedMinion } });

        var pure = Fixture(); var pureP = pure.Player1;
        var pureMinion = (Minion)Entity.FromCard(pureP, Cards.FromId("CS2_182"));
        pureP.BoardZone.Add(pureMinion);
        new DamageTask(0, 3, EntityType.STACK).Process(pure, pureP, pureP.Hero, null,
            new TaskStack { Playables = new[] { (IPlayable)pureMinion } });

        // The damage roll is not proof enough on its own, so compare the next raw draw too: identical damage
        // with a shifted RNG state would still desync every later random effect in the game.
        int mixedNextRoll = mixed.Random.Next();
        int pureNextRoll = pure.Random.Next();
        Core2026Proof.Check(mixedMinion.Damage == pureMinion.Damage, "a skipped location consumes no damage roll");
        Core2026Proof.Check(mixedNextRoll == pureNextRoll, "a skipped location leaves the RNG state exactly where the pure run's is");
    }

    private static void MixedWaveKeepsArtificerMultiplier()
    {
        var g = Fixture();
        var p = g.Player1;
        var location = (BoardObject)Entity.FromCard(p, Cards.FromId("CORE_REV_990"));
        p.BoardZone.Add(location);
        int durability = location.Durability;
        var artificer = Core2026Proof.Summon(p, "BT_733");
        var yeti = Core2026Proof.Summon(p, "CS2_182");
        var spell = (Spell)Entity.FromCard(p, Cards.FromId("CS2_025"));

        new DamageTask(2, EntityType.STACK).Process(g, p, spell, null,
            new TaskStack { Playables = new IPlayable[] { location, artificer, yeti } });

        Core2026Proof.Check(location.Durability == durability, "the wave skips the Location");
        Core2026Proof.Check(artificer.IsDead, "the first hit kills the Artificer");
        Core2026Proof.Check(yeti.Damage == 4, "later hits in the same wave retain the Artificer multiplier");
    }

    private static void SilenceEndsSpentWindfury()
    {
        var g = Fixture(); var p1 = g.Player1; var p2 = g.Player2;

        var spent = Core2026Proof.Summon(p1, "CS2_182");
        spent.HasWindfury = true;
        spent.NumAttacksThisTurn = 1;
        spent.IsExhausted = false;
        spent.Silence();
        Core2026Proof.Check(!spent.HasWindfury && spent.IsExhausted, "silencing a minion that spent its Windfury attack ends its turn");

        var mega = Core2026Proof.Summon(p1, "CS2_182");
        mega[GameTag.MEGA_WINDFURY] = 1;
        mega.NumAttacksThisTurn = 2;
        mega.IsExhausted = false;
        mega.Silence();
        Core2026Proof.Check(mega.IsExhausted, "silencing a Mega-Windfury minion that attacked twice ends its turn");

        // An unspent minion still keeps one attack after Silence; silence it on the opposing side, because a
        // fresh own-side minion is summoning-sick regardless of Silence.
        var fresh = Core2026Proof.Summon(p2, "CS2_182");
        fresh.HasWindfury = true;
        fresh.NumAttacksThisTurn = 0;
        fresh.IsExhausted = false;
        fresh.Silence();
        Core2026Proof.Check(!fresh.IsExhausted, "silencing an unspent Windfury minion leaves it able to attack once");

        // Losing Charge must revive the summoning sickness it cleared, even while an external Windfury aura
        // (attack limit 2) still leaves one attack available.
        var sick = Core2026Proof.Summon(p1, "CS2_182");
        sick.HasCharge = true;
        IEffect windfuryAura = new Effect(GameTag.WINDFURY, EffectOperator.ADD, 1);
        windfuryAura.ApplyAuraTo(sick);
        sick.NumAttacksThisTurn = 1;
        sick.IsExhausted = false;
        sick.Silence();
        Core2026Proof.Check(sick.IsExhausted, "silencing a sick Charge minion restores its summoning sickness");
    }

    private static void CombatAbortsWhenHeroDiesAndKeepsMainEnd()
    {
        // (a) An attack trigger that kills a Hero during combat prep (the Secret seam) must abort combat, leave
        // both combatants undamaged, and still take the killed seat out of the game.
        foreach (bool ownHero in new[] { false, true })
        {
            var g = Fixture(); var p1 = g.Player1; var p2 = g.Player2;
            Controller doomedSide = ownHero ? p1 : p2;
            var carrier = Core2026Proof.Summon(doomedSide, "CS2_182");
            var killer = new Trigger(TriggerType.ATTACK) { SingleTask = new DamageTask(99, EntityType.HERO) };
            killer.Activate(carrier);

            var attacker = Core2026Proof.Summon(p1, "CS2_182");
            var defender = Core2026Proof.Summon(p2, "CS2_182");
            attacker.IsExhausted = false;
            bool result = Generic.AttackBlock(p1, attacker, defender, false, false);
            Core2026Proof.Check(result && attacker.Damage == 0 && defender.Damage == 0,
                "combat aborted after an attack trigger killed " + (ownHero ? "the attacker's" : "the defender's") + " hero, no combat damage");
            Hero doomed = doomedSide.Hero;
            Core2026Proof.Check(doomed.Damage >= doomed.BaseHealth && doomedSide.PlayState == PlayState.LOST,
                "the killed hero loses the game");
            Controller winningSide = ownHero ? p2 : p1;
            Core2026Proof.Check(winningSide.Hero[GameTag.ZONE] == (int)Zone.PLAY && winningSide.PlayState == PlayState.WON,
                "the other seat survives the aborted combat");
        }

        // (b) A forced end-of-turn attack must not rewind MAIN_END back into MAIN_ACTION. Seed the raw NEXT_STEP
        // tag: the NextStep property fires step events and would drive the launcher, which a proof must not do.
        var endGame = Fixture(); var endP1 = endGame.Player1; var endP2 = endGame.Player2;
        var endAttacker = Core2026Proof.Summon(endP1, "CS2_182");
        var endDefender = Core2026Proof.Summon(endP2, "CS2_182");
        endGame.Step = Step.MAIN_END;
        endGame[GameTag.NEXT_STEP] = (int)Step.MAIN_CLEANUP;
        Generic.AttackBlock(endP1, endAttacker, endDefender, true, true);
        Core2026Proof.Check(endDefender.Damage == endAttacker.AttackDamage, "end-of-turn combat dealt its damage");
        Core2026Proof.Check((Step)endGame[GameTag.NEXT_STEP] == Step.MAIN_CLEANUP,
            "end-of-turn attack keeps NEXT_STEP at MAIN_CLEANUP");
        Core2026Proof.Check((Step)endGame[GameTag.STEP] == Step.MAIN_END,
            "end-of-turn attack leaves STEP back at MAIN_END, not the MAIN_COMBAT it forced");

        // (c) A second consecutive end-turn attack must see the same MAIN_END entry step: the first attack left
        // STEP at MAIN_COMBAT, and a guard that only reads it would rewrite NEXT_STEP into MAIN_ACTION here.
        var endAttacker2 = Core2026Proof.Summon(endP1, "CS2_182");
        var endDefender2 = Core2026Proof.Summon(endP2, "CS2_182");
        Generic.AttackBlock(endP1, endAttacker2, endDefender2, true, true);
        Core2026Proof.Check(endDefender2.Damage == endAttacker2.AttackDamage, "second end-of-turn combat dealt its damage");
        Core2026Proof.Check((Step)endGame[GameTag.NEXT_STEP] == Step.MAIN_CLEANUP,
            "second consecutive end-of-turn attack also keeps NEXT_STEP at MAIN_CLEANUP");
        Core2026Proof.Check((Step)endGame[GameTag.STEP] == Step.MAIN_END,
            "second consecutive end-of-turn attack also leaves STEP at MAIN_END");

        var playAttacker = Core2026Proof.Summon(endP1, "CS2_182");
        var playDefender = Core2026Proof.Summon(endP2, "CS2_182");
        endGame.Step = Step.MAIN_READY;
        endGame[GameTag.NEXT_STEP] = (int)Step.MAIN_READY;
        Generic.AttackBlock(endP1, playAttacker, playDefender, true, true);
        Core2026Proof.Check((Step)endGame[GameTag.NEXT_STEP] == Step.MAIN_ACTION, "an ordinary attack still returns to MAIN_ACTION");
    }
}
