#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License.
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Rewind;
using SabberStoneCore.Model.Zones;
//using SabberStoneCore.Splits;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using System;
using SabberStoneCore.Model.Events;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SabberStoneCore.Auras;
using SabberStoneCore.Triggers;

// TODO check if event should be removed
// TODO ... spellbender phase ??? and spell text ? wtf .. did you forget them???
// TODO [DS1_188] Gladiator's Longbow, check should be on IMMUNE_WHILE_ATTACKING
// TODO cleanup the Enchant class
// TODO refactor and cleanup SelfCondition & RelaCondition class
namespace SabberStoneCore.Model
{
	/// <summary>
	/// Signature used for passing tag update information around.
	/// </summary>
	/// <param name="sender">The sender, which is probably an entity.</param>
	/// <param name="t">The gametag which changed.</param>
	/// <param name="oldValue">The old value.</param>
	/// <param name="newValue">The new value.</param>
	public delegate void EntityChangedEventHandler(object sender, GameTag t, int oldValue, int newValue);

	/// <summary>
	/// The state machine which processes the given input and generates results which can be interpreted 
	/// to create a new set of inputs.
	/// 
	/// This is THE MOST IMPORTANT type, since it provides a simple interface for handling/processing 
	/// game data.
	/// </summary>
	/// <seealso cref="Entity" />
	public partial class Game : Entity
	{
		/// <summary>
		/// The entityID of the game itself is always 1.
		/// </summary>
		public const int GAME_ENTITYID = 1;

		/// <summary>
		/// The maximum minions that are allowed on the board.
		/// </summary>
		public const int MAX_MINIONS_ON_BOARD = 7;

		private readonly GameConfig _gameConfig;

		private Controller _currentPlayer;

		/// <summary>
		/// List of activated auras.
		/// </summary>
		public readonly List<IAura> Auras;

		public readonly List<(int entityId, IEffect effect)> OneTurnEffects;
        internal Model.Costs.CostRuleState CostState = new Model.Costs.CostRuleState();

		/// <summary>
		/// Temporal container to store Enchantment entities of One_Turn_effects.
		/// </summary>
		public readonly List<Enchantment> OneTurnEffectEnchantments;

		/// <summary>
		/// List of activated triggers that should be validated in advance.
		/// </summary>
		public readonly List<Trigger> Triggers;

		/// <summary>
		/// List of Minions that ready to be destroyed and to be removed from the BoardZone.
		/// </summary>
		public readonly List<Minion> DeadMinions = new List<Minion>();
        public readonly List<BoardObject> DeadBoardObjects = new List<BoardObject>();

		/// <summary>
		/// List of Minions summoned in current event.
		/// </summary>
		public readonly List<Minion> SummonedMinions = new List<Minion>();

		/// <summary>
		/// List of entity ids of Minions in the state of 'AttackableByRush'.
		/// </summary>
		public readonly List<int> RushMinions = new List<int>();

		/// <summary>
		/// List of entity ids of 'Ghostly' entities created by Echo ability.
		/// </summary>
		public readonly List<int> GhostlyCards = new List<int>();

		/// <summary>
		/// Gets or sets the index value for identifying the N-th clone of a game. (0-indexed)
		/// </summary>
		/// <value>The index of the clone.</value>
		public string CloneIndex { get; set; } = "[0]";

		/// <summary>
		/// Gets or sets the index of the next clone.<seealso cref="CloneIndex"/>
		/// </summary>
		/// <value>The index of the next clone.</value>
		public int NextCloneIndex { get; set; } = 1;
		[field: NonSerialized]
		public OfflinePoolManifest OfflinePools { get; private set; }

		internal void RestoreOfflinePools(OfflinePoolManifest manifest) => OfflinePools = manifest;
		internal bool LegacyPoolReplay => _gameConfig.LegacyPoolReplay;
		internal bool UnversionedRandomPoolReplay => _gameConfig.UnversionedRandomPoolReplay;
		internal bool LegacyChoiceResolution => _gameConfig.LegacyChoiceResolution;
		internal bool LegacyMulliganOrder => _gameConfig.LegacyMulliganOrder;
		internal bool LegacyTwoBranchReplay => _gameConfig.LegacyTransformedOptionTags;
        internal bool HistoricalCardReplay => LegacyPoolReplay || UnversionedRandomPoolReplay;
        internal bool MonsterHunt => IsMonsterHuntHero(_gameConfig.Player1HeroCard) || IsMonsterHuntHero(_gameConfig.Player2HeroCard);

        private static bool IsMonsterHuntHero(Card card) => card?.Id.StartsWith("GILA_", StringComparison.Ordinal) == true;

        internal Card CardForHistoricalReplay(Card card)
        {
            if (!HistoricalCardReplay) return card;
            // These overrides preserve recorded replays. The replay fixtures do not require
            // the old printings of AT_036, FP1_025, or OG_313, so those use the loaded definitions.
            (int? Cost, int Attack, int Health, bool ClearRace)? printing = card.Id switch
            {
                "EX1_007" => (null, 1, 3, false),
                "EX1_093" => (null, 2, 3, true),
                "EX1_284" => (null, 4, 4, false),
                "EX1_085" => (3, 0, 0, false),
                _ => null
            };
            if (printing is not { } stats || !ReferenceEquals(card, Cards.FromId(card.Id))) return card;
            var historical = card.Clone();
            if (stats.Cost.HasValue) historical.SetPrintedCost(stats.Cost.Value);
            else historical.SetPrintedStats(stats.Attack, stats.Health);
            if (stats.ClearRace)
            {
                historical.SetPrintedRaces(Race.INVALID);
                historical.Tags.Remove(GameTag.CARDRACE);
            }
            return historical;
        }
		/// <summary>The match's random pool policy (see <see cref="GameConfig.PoolFormat"/>).</summary>
		public GenerationFormat PoolFormat => _gameConfig.EffectivePoolFormat;

		internal Util.DeepCloneableRandom Random { get; set; }

		/// <summary>
		/// Root seed used at construction; exact clones retain it and simulations use their derived seed.
		/// Legacy reset clones and later SetRandomSeed calls require their RNG state/reseed commands for replay.
		/// </summary>
		public long Seed { get; }

		public void SetRandomSeed(long seed) => Random.SetSeed(seed);

		///// <summary>
		///// Gets or sets the list of splitted (and fully resolved) games, derived from this game.
		///// The values hold the derived game instances and split meta information.
		///// </summary>
		///// <value><see cref="SplitNode"/></value>
		//public List<SplitNode> FinalSplits { get; set; }

		///// <summary>
		///// Gets or sets the list of splitted, but unresolved, game instances.
		///// These instances are derived from the current game instance but their TaskQueue
		///// still needs to process.
		///// </summary>
		///// <value><see cref="Game"/></value>
		//public List<Game> Splits { get; set; } = new List<Game>();

		/// <summary>
		/// Occurs when a TAG on an entity, which is hooked onto this game, changes.
		/// </summary>
		public event EntityChangedEventHandler EntityChangedEvent;

		/// <summary>Occurs when a random event was processed by this game.</summary>
		public event EventHandler<bool> RandomHappenedEvent;

		/// <summary>
		/// Gets the game event manager. This object delegates the state machine of
		/// the game.
		/// </summary>
		/// <value>The game event manager.</value>
		public GameEventManager GamesEventManager { get; }

		/// <summary>
		/// Holds all the controllers (== players) which are attached to this game.
		/// </summary>
		private readonly Controller[] _players = new Controller[2];

		/// <summary>
		/// Player with the first turn, alias Player 1.
		/// </summary>
		/// <value><see cref="Controller"/></value>
		public Controller Player1
		{
			get => _players[0];
			protected set => _players[0] = value;
		}

		/// <summary>
		/// Player starting at the second turn, alias Player 2.
		/// </summary>
		/// <value><see cref="Controller"/></value>
		public Controller Player2
		{
			get => _players[1];
			protected set => _players[1] = value;
		}

		/// <summary>
		/// Gets the format type of this game.
		/// </summary>
		/// <value><see cref="FormatType"/></value>
		public FormatType FormatType => _gameConfig.FormatType;

		///// <summary>Gets a value indicating whether this <see cref="Game"/> is intended to split.
		///// When TRUE, the game WILL SPLIT ITSELF when <see cref="Splits"/> contains games derived
		///// from this one with different random outcomes.
		///// </summary>
		///// <value><c>true</c> if splitting is intended; otherwise, <c>false</c>.</value>
		//public bool Splitting => _gameConfig.Splitting;

		/// <summary>Gets a value indicating whether this <see cref="Game"/> records debug logs.
		/// When TRUE, detailed information each process step will be saved in <see cref="Logs"/>
		/// in a form of <see cref="LogEntry"/>.
		/// </summary>
		public bool Logging => _gameConfig.Logging;

		/// <summary>Gets or sets the power history container. 
		/// This object facilitates building POWER blocks to send to the hearthstone client.
		/// </summary>
		/// <value><see cref="Kettle.PowerHistory"/></value>
		public PowerHistory PowerHistory { get; private set; }

		/// <summary>Gets a value indicating whether this <see cref="Game"/> has Power History 
		/// building enabled.
		/// </summary>
		/// <value><c>true</c> if history building is enabled; otherwise, <c>false</c>.</value>
		public bool History => _gameConfig.History;

		/// <summary>Immutable compatibility selection for this game.</summary>
		[field: NonSerialized] // Serialized explicitly by the versioned snapshot header.
		public bool EnableCorpses { get; private set; }

		/// <summary>
		/// Gets the task queue.
		/// </summary>
		/// <value>The task queue.</value>
		/// <autogeneratedoc />
		public readonly TaskQueue TaskQueue;

        public ResolutionScheduler Resolution { get; private set; } = new ResolutionScheduler();

		public readonly TriggerManager TriggerManager = new TriggerManager();

		internal EventMetaData CurrentEventData { get; set; }

		private int _idIndex = 4;
		/// <summary>Gets the next entity identifier.</summary>
		/// <value>The next entity id.</value>
		public int NextId => _idIndex++;

		private int _oopIndex;
		/// <summary>Gets the next order of play index.</summary>
		/// <value>The next oop index.</value>
		public int NextOop => _oopIndex++;

		/// <summary>Ovewrites the internal index (multiple) values.
		/// This method is relevant when cloning games.
		/// </summary>
		/// <param name="id">The nex entity ID.</param>
		/// <param name="oop">The next OOP index.</param>
		public void SetIndexer(int id, int oop)
		{
			_idIndex = id;
			_oopIndex = oop;
		}

		///// <summary>
		///// Gets the dictionary containing all generated entities for this game.
		///// </summary>
		///// <value><see cref="IPlayable"/></value>
		public EntityList IdEntityDic { get; private set; }

		/// <summary>
		/// Gets the dictionary containing all generated choice sets for this game.
		/// </summary>
		/// <value><see cref="PowerEntityChoices"/></value>
		public Dictionary<int, PowerEntityChoices> EntityChoicesMap { get; }

		/// <summary>
		/// Gets all the dictionary containing all generated option sets for this game.
		/// </summary>
		/// <value><see cref="PowerAllOptions"/></value>
		public Dictionary<int, PowerAllOptions> AllOptionsMap { get; }

		/// <summary>
		/// Gets or sets the collection of log entries.
		/// </summary>
		/// <value><see cref="LogEntry"/></value>
		public Queue<LogEntry> Logs { get; }

		/// <summary>Initializes a new instance of the <see cref="Game"/> class.</summary>
		/// <param name="gameConfig">The game configuration.</param>
		/// <param name="setupHeroes"></param>
		public Game(GameConfig gameConfig, bool setupHeroes = true)
			: base(null, Card.CardGame, new EntityData
			{
				[GameTag.ENTITY_ID] = GAME_ENTITYID,
				[GameTag.ZONE] = (int)Enums.Zone.PLAY,
				[GameTag.CARDTYPE] = (int)CardType.GAME
			})
		{
			Seed = gameConfig.RandomSeed ?? CreateSeed();
			Random = new Util.DeepCloneableRandom(Seed);
			IdEntityDic = new EntityList(75);
			_gameConfig = gameConfig;
			EnableCorpses = gameConfig.EnableCorpses;
			Game = this;
			Auras = new List<IAura>();
			Triggers = new List<Trigger>();
			GamesEventManager = new GameEventManager(this);

			bool history = gameConfig.History;
			if (gameConfig.Logging)
			{
				_logging = true;
				Logs = new Queue<LogEntry>();
			}

			if (history)
			{
				_history = true;
				EntityChoicesMap = new Dictionary<int, PowerEntityChoices>();
				AllOptionsMap = new Dictionary<int, PowerAllOptions>();
				PowerHistory = new PowerHistory();
				PowerHistory.TrackRandomDraws(() => Random.DrawCount);
			}

			EntityData p1Dict = history
				? new EntityData(64)
				{
					//[GameTag.HERO_ENTITY] = heroId,
					[GameTag.MAXHANDSIZE] = Controller.MaxHandSize,
					[GameTag.STARTHANDSIZE] = 4,
					[GameTag.PLAYER_ID] = 1,
					[GameTag.TEAM_ID] = 1,
					[GameTag.ZONE] = (int) SabberStoneCore.Enums.Zone.PLAY,
					[GameTag.CONTROLLER] = 1,
					[GameTag.MAXRESOURCES] = Controller.MaxResources,
					[GameTag.CARDTYPE] = (int) CardType.PLAYER
				}
				: new EntityData(64)
				{
					{GameTag.MAXRESOURCES, 10},
					{GameTag.MAXHANDSIZE, 10}
				};
			EntityData p2Dict = history
				? new EntityData(64)
				{
					//[GameTag.HERO_ENTITY] = heroId,
					[GameTag.MAXHANDSIZE] = 10,
					[GameTag.STARTHANDSIZE] = 4,
					[GameTag.PLAYER_ID] = 2,
					[GameTag.TEAM_ID] = 2,
					[GameTag.ZONE] = (int) SabberStoneCore.Enums.Zone.PLAY,
					[GameTag.CONTROLLER] = 2,
					[GameTag.MAXRESOURCES] = 10,
					[GameTag.CARDTYPE] = (int) CardType.PLAYER
				}
				: new EntityData(64)
				{
					{GameTag.MAXRESOURCES, 10},
					{GameTag.MAXHANDSIZE, 10}
				};
			_players[0] = new Controller(this, gameConfig.Player1Name, 1, 2, p1Dict);
			_players[1] = new Controller(this, gameConfig.Player2Name, 2, 3, p2Dict);

			// add power history create game
			if (history) PowerHistory.Add(PowerHistoryBuilder.CreateGame(this, _players));

			if (setupHeroes)
			{
				_players[0].AddHeroAndPower(gameConfig.Player1HeroCard ?? Cards.HeroCard(gameConfig.Player1HeroClass));
				_players[0].BaseClass = _players[0].HeroClass;
				ApplyStartingHealth(_players[0], gameConfig.Player1StartingHealth);

				_players[1].AddHeroAndPower(gameConfig.Player2HeroCard ?? Cards.HeroCard(gameConfig.Player2HeroClass));
				_players[1].BaseClass = _players[1].HeroClass;
				ApplyStartingHealth(_players[1], gameConfig.Player2StartingHealth);
			}

			TaskQueue = new TaskQueue(this);

			OneTurnEffects = new List<(int, IEffect)>();
			OneTurnEffectEnchantments = new List<Enchantment>();

			if (!gameConfig.Shuffle && !gameConfig.DrawWithRandom)
			{
				gameConfig.Player1Deck?.Reverse();
				gameConfig.Player2Deck?.Reverse();
			}

			// setting up the decks ...
			gameConfig.Player1Deck?.ForEach(p =>
			{
				Player1.DeckCards.Add(p);
				FromCard(Player1, p, null, Player1.DeckZone);
			});
			gameConfig.Player2Deck?.ForEach(p =>
			{
				Player2.DeckCards.Add(p);
				FromCard(Player2, p, null, Player2.DeckZone);
			});
            DeckbuildingRules.Bind(Player1, gameConfig.Player1Sideboards, gameConfig.FormatType, gameConfig.DraftedDecks);
            DeckbuildingRules.Bind(Player2, gameConfig.Player2Sideboards, gameConfig.FormatType, gameConfig.DraftedDecks);
			if (gameConfig.DrawWithRandom)
			{
				gameConfig.Shuffle = false;
				_players[0].DeckZone.DrawWithRandom = true;
				_players[1].DeckZone.DrawWithRandom = true;
			}
		}

		/// <summary> A copy constructor. </summary>
		private Game(Game game, bool logging, bool resetRandomSeed, bool history, long? derivedSeed = null, bool detached = false) : base(null, game)
		{
            if (!detached) game.Resolution.RequireQuiescent();
			//IdEntityDic = new Dictionary<int, IPlayable>(game.IdEntityDic.Count);
			IdEntityDic = new EntityList(game.IdEntityDic.Count);
			Game = this;

			if (logging)
			{
				_logging = true;
				Logs = new Queue<LogEntry>();	// Logs are not cloned.
			}

			if (history || game.History)
			{
				PowerHistory = new PowerHistory(history, game.PowerHistory);
				EntityChoicesMap = new Dictionary<int, PowerEntityChoices>();
				AllOptionsMap = new Dictionary<int, PowerAllOptions>();
			}

			Auras = new List<IAura>(game.Auras.Count);
			Triggers = new List<Trigger>(game.Triggers.Count);
			OneTurnEffects = new List<(int entityId, IEffect effect)>(game.OneTurnEffects);
            CostState = game.CostState.Clone();
			OneTurnEffectEnchantments = new List<Enchantment>(game.OneTurnEffectEnchantments.Count);
			RushMinions.AddRange(game.RushMinions);
			GhostlyCards.AddRange(game.GhostlyCards);
			
			GamesEventManager = new GameEventManager(this);

			OfflinePools = game.OfflinePools;
			_gameConfig = game._gameConfig.Clone();
			EnableCorpses = game.EnableCorpses;
			_gameConfig.EnableCorpses = EnableCorpses;
			_gameConfig.Logging = logging;
			// History also controls entity/tag materialization; only suppress the output.
			_gameConfig.History = game.History;

			CloneIndex = game.CloneIndex;
			NextCloneIndex = game.NextCloneIndex;
			_nextDecisionId = game._nextDecisionId;
			_optionsDecisionId = game._optionsDecisionId;
            SpellCompletion = detached ? null : game.SpellCompletion?.Clone();
            RewindDisabled = derivedSeed.HasValue || game.RewindDisabled;
            Rewind = RewindDisabled ? null : game.Rewind?.Clone();
            Model.Rewind.TimeResetRules.CopyState(game, this);
            ClearWeapons = game.ClearWeapons == null ? null : new List<int>(game.ClearWeapons);

			Seed = derivedSeed ?? game.Seed;
			Random = derivedSeed.HasValue ? new Util.DeepCloneableRandom(derivedSeed.Value) :
				resetRandomSeed ? new Util.DeepCloneableRandom() : game.Random.Clone();

			HistoryFacts = game.HistoryFacts.Fork();
			Player1 = game.Player1.Clone(this);
			Player2 = game.Player2.Clone(this);
			if (game._currentPlayer != null)
				CurrentPlayer = game.CurrentPlayer.Id == 2 ? _players[0] : _players[1];

			// Removed enchantments and other detached entities still belong to the registry.
			foreach (var pair in game.IdEntityDic)
				if (!IdEntityDic.ContainsKey(pair.Key))
					pair.Value.Clone(ControllerById(pair.Value.Controller.Id));

			// IsOneTurnActive survives removal; snapshot the actual pending list, including its order.
			OneTurnEffectEnchantments.Clear();
			foreach (Enchantment enchantment in game.OneTurnEffectEnchantments)
				OneTurnEffectEnchantments.Add((Enchantment)IdEntityDic[enchantment.Id]);

            if (Generic.HasDecisionPlay(game.Player1) || Generic.HasDecisionPlay(game.Player2) || game.SpellCompletion != null)
            {
                foreach (var minion in game.DeadMinions) DeadMinions.Add((Minion)IdEntityDic[minion.Id]);
                foreach (var minion in game.SummonedMinions) SummonedMinions.Add((Minion)IdEntityDic[minion.Id]);
            }

			foreach (BoardObject location in game.DeadBoardObjects)
                DeadBoardObjects.Add((BoardObject)IdEntityDic[location.Id]);
			CycleBudgetExhausted = game.CycleBudgetExhausted;

            // Resolve cross-entity references only after both controllers and the registry exist.
			foreach (var pair in IdEntityDic)
			{
				if (pair.Value is Enchantment enchantment)
					enchantment.ResolveCloneReferences((Enchantment)game.IdEntityDic[pair.Key]);
				IPlayable[] branches = pair.Value.ChooseOnePlayables;
				if (branches != null)
					for (int i = 0; i < branches.Length; i++) branches[i] = IdEntityDic[branches[i].Id];
			}

			// Clone auras lastly
			foreach (IAura aura in game.Auras)
			{
				aura.Clone(IdEntityDic[aura.Owner.Id]);
			}

			RestoreCloneSubscriptions(game);
            Resolution = detached ? new ResolutionScheduler() : game.Resolution.CloneBoundary();
            if (derivedSeed.HasValue && game.Rewind?.Stage == RewindStage.Offered)
                ControllerById(game.Rewind.ControllerId).Choice = null;

			TaskQueue = new TaskQueue(this);
            if (detached) Generic.ClearDecisionPlay(Player1, Player2);

			SetIndexer(game._idIndex, game._oopIndex);
		}

		private void RestoreCloneSubscriptions(Game source)
		{
			var copies = new Dictionary<object, object>();
			void Map(object original, object copy)
			{
				if (original == null || copy == null) return;
				copies[original] = copy;
				if (original is MultiTrigger triggers && copy is MultiTrigger clonedTriggers)
					for (int i = 0; i < triggers.Count; i++) Map(triggers[i], clonedTriggers[i]);
				if (original is MultiAura auras && copy is MultiAura clonedAuras)
					for (int i = 0; i < auras.Count; i++) Map(auras[i], clonedAuras[i]);
			}
			foreach (var pair in source.IdEntityDic)
				Map(pair.Value.ActivatedTrigger, IdEntityDic[pair.Key].ActivatedTrigger);
			for (int i = 0; i < source.Auras.Count; i++) Map(source.Auras[i], Auras[i]);
			// Ancillary triggers are registered independently of ActivatedTrigger.
			foreach (Trigger trigger in source.Triggers)
				if (!copies.ContainsKey(trigger)) Map(trigger, trigger.Clone(this));
			TriggerManager.RestoreCloneSubscriptions(source.TriggerManager, copies, this);
			foreach (var pair in source.IdEntityDic)
				if (pair.Value is Character character)
					((Character)IdEntityDic[pair.Key]).RestoreCloneSubscriptions(character, copies);
			Triggers.Clear();
			foreach (Trigger trigger in source.Triggers)
				if (copies.TryGetValue(trigger, out object copy)) Triggers.Add((Trigger)copy);
		}

		/// <summary>Method which is called when an entity wants to notify that one of it's tags changed value.</summary>
		/// <param name="entity">The entity which has changed.</param>
		/// <param name="t">The game tag which value changed.</param>
		/// <param name="oldValue">The old value.</param>
		/// <param name="newValue">The new value.</param>
		protected internal virtual void OnEntityChanged(Entity entity, GameTag t, int oldValue, int newValue)
		{
			EntityChangedEvent?.Invoke(entity, t, oldValue, newValue);
		}

		/// <summary>Call this method to invode the <see cref="RandomHappenedEvent"/>.</summary>
		/// <param name="isHappened">TODO</param>
		protected internal virtual void OnRandomHappened(bool isHappened)
		{
			RandomHappenedEvent?.Invoke(this, isHappened);
		}

		/// <summary>
		/// Gets the controller for the provided entityID.
		/// </summary>
		/// <param name="entityID">The entityID.</param>
		/// <returns></returns>
		public Controller ControllerById(int entityID)
		{
			//return _players.First(p => p.Id == entityID);
			return entityID == 2 ? _players[0] : _players[1];
		}

		/// <summary>Process the specified task.
		/// The game will execute the desired task and all effects coupled either
		/// directly or indirectly in synchronous manner.
		/// 
		/// Call <see cref="Controller.Options(Boolean)"/> on the <see cref="CurrentPlayer"/> 
		/// instance for tasks which are accepted as arguments.
		/// After this method returns, check <see cref="Controller.Options(Boolean)"/>
		/// again until only <see cref="EndTurnTask"/> remains, which will
		/// start the turn of <see cref="CurrentOpponent"/>. 
		/// </summary>
		/// <param name="gameTask">The game task to execute.</param>
		internal long OptionsDecisionId => _optionsDecisionId;

        internal bool ResolvingPlayerAction => _snapshotOperationDepth != 0;
        [NonSerialized] private bool _interruptedAction;

        public bool Process(PlayerTask gameTask)
        {
            if (AutonomousTurnRules.IsActive(this) && !(gameTask is ConcedeTask)) return false;
            bool result = Process(gameTask, preserveHistory: false);
            if (result) AutonomousTurnRules.Run(this);
            return result;
        }

        internal bool ProcessAutonomous(PlayerTask task) => Process(task, preserveHistory: true);

        private bool Process(PlayerTask gameTask, bool preserveHistory)
        {
            if (gameTask is ConcedeTask) Resolution.RequireQuiescent();
            if (Rewind?.Stage == RewindStage.Offered && !(gameTask is ConcedeTask))
            {
                bool answered = gameTask is ChooseTask choose && RewindRules.Answer(this, choose);
                if (answered) SettleTerminalState();
                return answered;
            }
            if (Model.Rewind.TimeResetRules.TryExecuteTemporalLoop(this, gameTask))
                return true;
            if (gameTask is ActivateOldGodTask godActivation &&
                (godActivation.Game != this || godActivation.DecisionId != _optionsDecisionId ||
                 !(godActivation.Source is Minion god) || !OldGodRules.CanActivate(godActivation.Controller, god))) return false;
            if (gameTask is ActivateLocationTask activation &&
                (activation.Game != this || activation.DecisionId != _optionsDecisionId ||
                 !LocationRules.CanActivate(activation.Controller, activation.Source, activation.ActionTarget))) return false;
			if (Resolution.HasSuspendedEffect && !(gameTask is ConcedeTask)) return false;
            if (SpellCompletion != null && !(gameTask is ChooseTask) && !(gameTask is ConcedeTask)) return false;
            // Rewind can settle summons left pending (after a choice) before its snapshot; keep that history with this action.
            bool prepareRewind = RewindRules.WouldBegin(this, gameTask) && !IsSnapshotBoundary;
            if (prepareRewind && !RewindRules.IsLegalTask(this, gameTask)) return false;
            bool preparedHistory = !preserveHistory && prepareRewind;
            if (preparedHistory) PowerHistory?.Last.Clear();
            bool beganRewind = RewindRules.TryBegin(this, gameTask, out bool settled);
            if (settled && (State != State.RUNNING || Player1.Choice != null || Player2.Choice != null ||
                Resolution.HasSuspendedEffect || SpellCompletion != null || !RewindRules.IsLegalTask(this, gameTask)))
            {
                _optionsDecisionId = NextDecisionId;
                SettleTerminalState();
                RefreshHistoryDisplays();
                return true;
            }
            bool result;
			_snapshotOperationDepth++;
			try
			{
                result = ProcessCore(gameTask, preserveHistory || preparedHistory);
                if (result)
                {
                    if (TaskQueue.IsQuiescent) _interruptedAction = false;
                    RefreshHistoryDisplays();
                }
                else if (beganRewind) Rewind = null;
			}
            catch { _interruptedAction = true; throw; }
			finally { _snapshotOperationDepth--; }
            if (_snapshotOperationDepth == 0)
            {
                if (Model.Rewind.TimeResetRules.TryRestartMatch(this, _gameConfig)) return result;
                DrawReplacementRules.DeliverBacklog(Player1);
                DrawReplacementRules.DeliverBacklog(Player2);
                RewindRules.TrySettle(this);
                Model.Rewind.TimeResetRules.MaybeCaptureTurnStart(this);
            }
            return result;
		}

		private bool ProcessCore(PlayerTask gameTask, bool preserveHistory)
		{
			_optionsDecisionId = NextDecisionId;
			//// start with no splits ...
			//Splits = new List<Game>();

			Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : gameTask.FullPrint());

			// clear last power history
			if (!preserveHistory) PowerHistory?.Last.Clear();

			// make sure that we only use task for this game ...
			if (gameTask.Game != this)
			{
				gameTask.Game = this;
				gameTask.Controller = ControllerById(gameTask.Controller.Id);
				if (gameTask.HasSource)
					gameTask.Source = IdEntityDic[gameTask.Source.Id];
				if (gameTask.HasTarget)
					gameTask.ActionTarget = IdEntityDic[gameTask.ActionTarget.Id];
			}
			using var historyAction = Facts.BeginPlayerAction(gameTask, !preserveHistory);
			bool result;
			try { result = gameTask.Process(); historyAction.Finish(result); }
			catch { historyAction.Abort(); throw; }
            Actions.AutoPlayRules.CompleteTurn(this);

            CheckDeadHeroes();
            SettleTerminalState();
            // A failed action can leave its queue stranded. A human concession still has a real terminal outcome;
            // keep the queue untouched and record only that outcome, with no further action or achievement execution.
            if (_interruptedAction && gameTask is ConcedeTask && gameTask.Controller == Player1 && State == State.COMPLETE
                && Resolution.IsQuiescent && !TaskQueue.IsQuiescent)
                Facts.Terminal();

			// add power and buff tag changes
			//if (false)
			//{
			//	OldEnchants.ForEach(p =>
			//		p.Effects.Keys.ToList().ForEach(t =>
			//			IdEntityDic.Values.ToList().ForEach(o =>
			//				PowerHistory.Add(PowerHistoryBuilder.TagChange(o.Id, t, o[t])))));

			//	foreach (Controller controller in _players)
			//	{
			//		controller.Hero.OldEnchants.ForEach(p =>
			//			p.Effects.Keys.ToList().ForEach(t =>
			//				PowerHistory.Add(PowerHistoryBuilder.TagChange(Game.CurrentPlayer.Hero.Id, t, Game.CurrentPlayer.Hero[t]))));

			//		//CurrentPlayer.Hero.Weapon?.Enchants.ForEach(p => p.IsEnabled());
			//		//CurrentPlayer.Hero.Weapon?.Triggers.ForEach(p => p.IsEnabled());
			//		//CurrentOpponent.Hero.Weapon?.Enchants.ForEach(p => p.IsEnabled());
			//		//CurrentOpponent.Hero.Weapon?.Triggers.ForEach(p => p.IsEnabled());

			//		controller.ControlledZones.Where(z => z != null).ToList().ForEach(z =>
			//			z.Enchants.ForEach(p =>
			//				p.Effects.Keys.ToList().ForEach(t =>
			//					z.GetAll.ForEach(o =>
			//						PowerHistory.Add(PowerHistoryBuilder.TagChange(o.Id, t, o[t]))))));

			//	}

			//	Characters.ForEach(c =>
			//		c.OldEnchants.ForEach(p =>
			//			p.Effects.Keys.ToList().ForEach(t =>
			//				PowerHistory.Add(PowerHistoryBuilder.TagChange(c.Id, t, c[t])))));
			//}

			//if (Splitting)
			//{
			//	List<SplitNode> finalSplits = SplitNode.GetSolutions(this, 10, 10000);
			//	Dump("Split", $"found {finalSplits.Count} final splits of {finalSplits.Sum(p => p.SameState)}!");
			//	finalSplits.GroupBy(p => p.SameState)
			//		.Select(i => new { Word = i.Key, Count = i.Count() })
			//		.ToList().ForEach(p => Dump("Split", $" {p.Count},  with {p.Word} same states"));
			//	Dump("Split", $"Finalsplits ordered by probability:");
			//	finalSplits.OrderByDescending(p => p.Probability).ToList()
			//		.ForEach(p => Dump("Split", $"{finalSplits.IndexOf(p)}. {p.Probability.ToString("0.00%")} "));
			//	FinalSplits = finalSplits;
			//}

			return result;
		}

        internal void SettleTerminalState()
        {
            if (State != State.COMPLETE) return;
            // Presentation must end even when an interrupted action leaves the task queue stranded.
            foreach (var player in _players)
                // Hero tag 4717 keeps the persistent deck-portal visual of Godfrey the Betrayer running in the
                // client. Clear it on both heroes when the match ends so the portal does not outlive the game.
                if (player.Hero[(GameTag)4717] != 0) player.Hero[(GameTag)4717] = 0;
            // FinalGameOver can run inside spell text or a death phase; settle after those scopes unwind.
            if (!Resolution.IsQuiescent || !TaskQueue.IsQuiescent) return;
            var spell = SpellCompletion == null ? null : (Spell)IdEntityDic[SpellCompletion.SourceId];
            if (spell != null)
            {
                Actions.Generic.CloseDecisionSpellPower(this);
                spell.NativeTags.Remove(Actions.Generic.FriendlyMinionSpellTarget);
                if (History) PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            }
            if (Resolution.HasSuspendedEffect) Resolution.CancelSuspendedEffect(this);
            SpellCompletion = null;
            Player1.Choice = null; Player2.Choice = null;
            CurrentEventData = null;
            // Abandon choices, not damage/deaths already committed by the resolving text.
            if (spell != null || DeadMinions.Count != 0 || DeadBoardObjects.Count != 0 || ClearWeapons != null || SummonedMinions.Count != 0)
                DeathProcessingAndAuraUpdate();
            if (Resolution.HasSuspendedEffect) Resolution.CancelSuspendedEffect(this);
            Actions.Generic.CancelDecisionPlay(Player1); Actions.Generic.CancelDecisionPlay(Player2);
            Player1.Choice = null; Player2.Choice = null;
            CurrentEventData = null;
            Rewind = null;
            if (spell != null && !spell.IsSecret && !spell.IsQuest && spell.Zone != spell.Controller.GraveyardZone)
                spell.Controller.GraveyardZone.Add(spell);
            Facts.Terminal();
        }

        internal void CheckDeadHeroes()
        {
            Actions.CorpseRules.ResurrectHeroes(this);
            Actions.BossRules.TagInPartners(this);
            CoopRules.CheckBoss(this);
			// check dead heroes here again (TODO)
			if (State != State.COMPLETE)
			{
                if (Model.Rewind.TimeResetRules.CanRestartAfterDeath(this)) return;
                bool first = Player1.Hero.ToBeDestroyed;
                bool second = Player2.Hero.ToBeDestroyed;
                if (!first && !second) return;
                bool publishDeath = History && this[GameTag.NEXT_STEP] != (int)Step.FINAL_WRAPUP;

                // Retail sends a hero's PLAY -> GRAVEYARD transition inside DEATHS, before the
                // result. That transition plays the hero's death effects. PLAYSTATE drives the explosion.
                if (publishDeath)
                {
                    PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.DEATHS, Id, "", 0, 0));
                    if (first) PowerHistory.Add(PowerHistoryBuilder.TagChange(Player1.Hero.Id, GameTag.ZONE, (int)Enums.Zone.GRAVEYARD));
                    if (second) PowerHistory.Add(PowerHistoryBuilder.TagChange(Player2.Hero.Id, GameTag.ZONE, (int)Enums.Zone.GRAVEYARD));
                }
                if (first && second)
                {
                    Player1.PlayState = PlayState.TIED;
                    Player2.PlayState = PlayState.TIED;
                }
                else (first ? Player1 : Player2).PlayState = PlayState.LOSING;

                if (publishDeath) PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
                NextStep = Step.FINAL_WRAPUP;
			}
        }

		#region STATE_MACHINE

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING.
		/// First player is determined here.
		/// For true <paramref name="stopBeforeShuffling"/> the order of cards in decks
		/// and the first hands of both players are determined too.
		/// </summary>
		/// <param name="stopBeforeShuffling">true if you want to start shuffling
		/// and drawing cards later.</param>
		public void StartGame(bool stopBeforeShuffling = false)
		{
			if (OfflinePools == null)
			{
				OfflinePools = _gameConfig.ReplayPools ?? (FormatType == FormatType.FT_CLASSIC ? OfflinePoolManifest.Classic : OfflinePoolManifest.Installed);
				// Filling consumes RNG; pin first, preserving player 1/player 2/start draw order.
				if (_gameConfig.FillDecks)
				{
					Player1.DeckZone.Fill(_gameConfig.FillDecksPredictably ? GameConfig.UnPredictableCardIDs : null);
					Player2.DeckZone.Fill(_gameConfig.FillDecksPredictably ? GameConfig.UnPredictableCardIDs : null);
				}
			}
			Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : "Starting new game now!");

			// set gamestats
			State = State.RUNNING;
			_players.ToList().ForEach(p => p.PlayState = PlayState.PLAYING);

			// starting mulligan draw block
			PowerHistoryBlockStart opening = null;
			if (History)
				PowerHistory.Add(opening = PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, Id, "", -1, 0, effectIndex: -1));

			// getting first player
			// Assign once: the FirstPlayer setter never clears the previous holder's tag, so a second
			// assignment would leave both players tagged FIRST_PLAYER and the getter would keep Player 1.
			var ordinaryFirst = _gameConfig.StartPlayer < 0
				? _players[Random.Next(0, 2)]
				: _players[_gameConfig.StartPlayer - 1];
			FirstPlayer = CardSets.Client.Sets.AyaLotusKingpin.FirstPlayer(this, ordinaryFirst);
			CurrentPlayer = FirstPlayer;

			Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"Starting Player is {CurrentPlayer.Name}.");

			// first turn
			Turn = 1;

			// Run modes: mana crystals before the first turn, and loadout cards set aside to resolve with Start of Game.
			ApplyStartingMana(Player1, _gameConfig.Player1StartingMana);
			ApplyStartingMana(Player2, _gameConfig.Player2StartingMana);
			StartOfGameRules.AddLoadout(Player1, _gameConfig.Player1Loadout);
			StartOfGameRules.AddLoadout(Player2, _gameConfig.Player2Loadout);
			AddStartingBoard(Player1, _gameConfig.Player1StartingBoard);
			AddStartingBoard(Player2, _gameConfig.Player2StartingBoard);
			AddStartingWeapon(Player1, _gameConfig.Player1StartingWeapon);
			AddStartingWeapon(Player2, _gameConfig.Player2StartingWeapon);
			StageStartingHand(Player1, _gameConfig.Player1StartingHand);
			StageStartingHand(Player2, _gameConfig.Player2StartingHand);
			RunProgressRules.Apply(Player1, _gameConfig.Player1RunBossesDefeated);
			CoopRules.Apply(this, _gameConfig.Coop);
			// A starting Passive Hero Power (a boss's trigger or aura) is live from the start of the game.
			ActivatePassivePower(Player1);
			ActivatePassivePower(Player2);

			HistoryFacts.FreezeInitial(this);
            Actions.PayloadRules.CaptureTracking(this);
            // PowerHistory is null when History is off; opening is set only when it is on.
            int preparedFull = opening != null ? PowerHistory.Full.Count : 0, preparedLast = opening != null ? PowerHistory.Last.Count : 0;
            CardSets.Client.Sets.AzalinaSoulsever.PrepareDecks(this);
            DeckbuildingRules.Prepare(this);
            // Deckbuilding cards (Azalina's copies, Beatrix's sideboard copies) are starting deck cards: the client must create
            // them with the game, before the opening block, or a copy dealt into the opening hand shows face up at the deck.
            if (opening != null) PowerHistory.HoistOpeningDeckEntities(opening, preparedFull, preparedLast);

			// Capture restrictions before any opening card leaves its deck.
			StartOfGameRules.Capture(this);
			TriggerManager.OnGameStartTrigger();

			if (stopBeforeShuffling)
				return;

			// set next step
			NextStep = Step.BEGIN_FIRST;
			Model.Rewind.TimeResetRules.MaybeCaptureTurnStart(this);
		}

		// A run boss's starting board: minions in play from the start (each with its own auras and triggers live).
		private static void AddStartingBoard(Controller player, IReadOnlyList<string> cardIds)
		{
			if (cardIds == null) return;
			if (cardIds.Count > player.BoardZone.MaxSize) throw new ArgumentException("A starting board holds at most " + player.BoardZone.MaxSize + " minions.");
			foreach (string id in cardIds)
			{
				Card card = Cards.FromId(id);
				if (card?.Type != CardType.MINION) throw new ArgumentException("Starting board card " + id + " is not a minion.");
				var minion = (Minion)Entity.FromCard(player, card, new EntityData { [GameTag.ZONE] = (int)Enums.Zone.PLAY });
				player.BoardZone.Add(minion);
			}
		}

		// A run boss's starting weapon: equipped on the hero before Start of Game.
		private static void AddStartingWeapon(Controller player, string cardId)
		{
			if (string.IsNullOrEmpty(cardId)) return;
			Card card = Cards.FromId(cardId);
			if (card?.Type != CardType.WEAPON) throw new ArgumentException("Starting weapon card " + cardId + " is not a weapon.");
			var weapon = (Weapon)Entity.FromCard(player, card, new EntityData { [GameTag.ZONE] = (int)Enums.Zone.PLAY });
			weapon.Card.Power?.Aura?.Activate(weapon);
			weapon.Card.Power?.Trigger?.Activate(weapon);
			player.Hero.AddWeapon(weapon);
		}

		// Keep these cards set aside through mulligan and snapshots. They join the hand once the opening effects resolve.
		private static void StageStartingHand(Controller player, IReadOnlyList<string> cardIds)
		{
			if (cardIds == null) return;
			foreach (string id in cardIds)
			{
				Card card = Cards.FromId(id) ?? throw new ArgumentException("Starting hand card " + id + " is unknown.");
				Entity.FromCard(player, card, new EntityData {
					[GameTag.ZONE] = (int)Enums.Zone.SETASIDE, [StartOfGameRules.StartingHand] = 1
				}, player.SetasideZone);
			}
		}

		private static void AddStartingHand(Controller player)
		{
			foreach (var card in player.SetasideZone.Where(card => card[StartOfGameRules.StartingHand] != 0).ToArray())
			{
				card.NativeTags.Remove(StartOfGameRules.StartingHand);
				player.SetasideZone.Remove(card);
				Generic.AddHandPhase.Invoke(player, card);
			}
		}

		private static void ActivatePassivePower(Controller player)
		{
			var power = player.Hero?.HeroPower;
			if (power == null || !(power.IsPassiveHeroPower || BossRules.HasStandingTrigger(power.Card))) return;
			if (power.Power?.Trigger != null && power.ActivatedTrigger == null) power.Power.Trigger.Activate(power);
			if (power.Power?.Aura != null && power.OngoingEffect == null) power.Power.Aura.Activate(power);
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = BEGIN_FIRST
		/// </summary>
		public void BeginFirst()
		{
			Log(LogLevel.VERBOSE, BlockType.PLAY, "Game", !Logging ? "" : $"Begin First.");

			// set next step
			NextStep = Step.BEGIN_SHUFFLE;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = BEGIN_SHUFFLE
		/// </summary>
		public void BeginShuffle()
		{
			Log(LogLevel.VERBOSE, BlockType.PLAY, "Game", !Logging ? "" : $"Begin Shuffle.");

			if (_gameConfig.Shuffle)
			{
				Player1.DeckZone.Shuffle();
				Player2.DeckZone.Shuffle();
			}

			// set next step
			NextStep = Step.BEGIN_DRAW;
		}

		// A run mode's starting Health replaces the hero card's own (max Health too); 0 keeps the card's. Set through the
		// Health setter, so history carries it as the hero's HEALTH change and engine and client agree.
		private static void ApplyStartingHealth(Controller player, int health)
		{
			if (health < 0 || health > 1000) throw new ArgumentOutOfRangeException(nameof(health), "Starting Health must be 0..1000.");
			if (health > 0) player.Hero.BaseHealth = health;
		}

		// Mana crystals a run mode gives a player before its first turn (the turn then adds one, as usual).
		private static void ApplyStartingMana(Controller player, int mana)
		{
			if (mana < 0 || mana > Controller.MaxResources) throw new ArgumentOutOfRangeException(nameof(mana), "Starting mana must be 0..10.");
			if (mana > 0) player.BaseMana = mana;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = BEGIN_DRAW
		/// </summary>
		public void BeginDraw()
		{
			Log(LogLevel.VERBOSE, BlockType.PLAY, "Game", !Logging ? "" : $"Begin Draw.");

			//FirstPlayer.NumCardsToDraw = 3;
			//FirstPlayer.Opponent.NumCardsToDraw = 4;

			// Self-removing Start of Game sources are never dealt; with nothing else left the slot stays empty.
			// A boss that draws nothing (BossRules) gets no opening hand.
			void Deal(Controller p) { if (!StartOfGameRules.OpeningBlocked(p) && !BossRules.DrawsNothing(p)) Generic.Draw(p, StartOfGameRules.OpeningPick(p)); }

			_players.ToList().ForEach(p =>
			{
				if (!BossRules.DrawsNothing(p))
				{
					// Reserve normal slots before drawing. Questlines can lack QUEST, and a
					// Sidequest may have IsQuest for effect processing. Preserve deck order within each group.
					int slots = p == FirstPlayer ? 3 : 4;
					var reserved = p.DeckZone.Where(q => q is Spell && q.Card[GameTag.SIDEQUEST] == 0
						&& (q.Card[GameTag.QUEST] != 0 || q.Card[QuestRules.QuestlineTag] != 0))
						.OrderBy(q => q.Card[QuestRules.QuestlineTag] != 0).Take(slots).ToArray();
					foreach (var quest in reserved) Generic.Draw(p, quest);
					for (int i = reserved.Length; i < slots; i++) Deal(p);
				}

				if (p != FirstPlayer)
				{
					// Run modes can withhold the Coin (Dungeon Run's bosses get none); the fourth card stays.
					if (!_gameConfig.SkipCoin)
					{
						IPlayable coin = FromCard(FirstPlayer.Opponent, Cards.FromId("GAME_005"), new EntityData
						{
							[GameTag.ZONE] = (int)Enums.Zone.HAND,
							[GameTag.CARDTYPE] = (int)CardType.SPELL,
							[GameTag.CREATOR] = FirstPlayer.Opponent.PlayerId
						});
						Generic.AddHandPhase(FirstPlayer.Opponent, coin);
					}
				}

				p.NumTurnsLeft = 1;
			});

			// TIMEOUT is the turn length in seconds; 75 is the default. If both decks hold Nozdormu the Eternal,
			// MainBegin sets it to 15 for both players once Start of Game has resolved.
			Player1.TimeOut = 75;
			Player2.TimeOut = 75;

			// ending mulligan draw block
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			NextStep = _gameConfig.SkipMulligan ? Step.MAIN_BEGIN : Step.BEGIN_MULLIGAN;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = BEGIN_MULLIGAN
		/// </summary>
		public void BeginMulligan()
		{
			Log(LogLevel.VERBOSE, BlockType.PLAY, "Game", !Logging ? "" : $"Begin Mulligan.");

            // Opening draws bypass AuraUpdate and Process; refresh before exposing either mulligan.
            RefreshHistoryDisplays();

			// starting mulligan draw block
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, Id, "", -1, 0, effectIndex: -1));

			Player1.MulliganState = Mulligan.INPUT;
			Player2.MulliganState = Mulligan.INPUT;

			Generic.CreateChoice.Invoke(Player1, this, ChoiceType.MULLIGAN, ChoiceAction.HAND, Player1.HandZone.Select(p => p.Id).ToList());
			Generic.CreateChoice.Invoke(Player2, this, ChoiceType.MULLIGAN, ChoiceAction.HAND, Player2.HandZone.Select(p => p.Id).ToList());

			// ending mulligan draw block
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_BEGIN
		/// </summary>
		public void MainBegin()
		{
			// The native host calls MainBegin directly after mulligan. Start of Game draws belong to this phase.
			if (Step == Step.BEGIN_MULLIGAN)
				Step = Step.MAIN_BEGIN;
			Log(LogLevel.VERBOSE, BlockType.PLAY, "Game", !Logging ? "" : $"Main Begin.");

			// and a coin
			//Generic.DrawCard(FirstPlayer.Opponent, Cards.FromId("GAME_005"));

			StartOfGameRules.Resolve(this);
			AddStartingHand(Player1);
			AddStartingHand(Player2);
            CardSets.Client.Adventures.MonsterHunt.MonsterHuntHagatha.OfferOpeningPassive(this);
			if (Player1[NativeTailRules.NozdormuEnabled] != 0) Player1.TimeOut = 15;
			if (Player2[NativeTailRules.NozdormuEnabled] != 0) Player2.TimeOut = 15;

			ProcessTasks();

            if (Player1.HandZone.Any(card => card.Card.Shatter != null)) ShatterRules.SettleOpening(Player1);
            if (Player2.HandZone.Any(card => card.Card.Shatter != null)) ShatterRules.SettleOpening(Player2);
            TurnQueueRules.CaptureOpening(this);
			NextStep = Step.MAIN_READY;
			Model.Rewind.TimeResetRules.MaybeCaptureTurnStart(this);
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_READY
		/// </summary>
		public void MainReady()
		{
			Facts.TurnStarted();
            long extraTurnOperation=TurnQueueRules.ConsumeStarted(this);
            if(extraTurnOperation!=0) Facts.ExtraTurnStarted(extraTurnOperation);
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, CurrentPlayer.Id, "", 1, 0, effectIndex: -1));


			for (int i = 0; i < 2; ++i)
			{
				Controller c = _players[i];

				c.BoardZone.ForEach(p =>
				{
                    p[GameTag.NUM_TURNS_IN_PLAY]++;
					p.NumAttacksThisTurn = 0;
                    if (p[GameTag.DORMANT_AWAKENED_THIS_TURN] != 0) p[GameTag.DORMANT_AWAKENED_THIS_TURN] = 0;
				});

				//c.Hero.NumTurnsInPlay++;
				c.Hero.NumAttacksThisTurn = 0;

				c.NumCardsDrawnThisTurn = 0;
				c.NumCardsPlayedThisTurn = 0;
				c.NumMinionsPlayedThisTurn = 0;
				c.NumOptionsPlayedThisTurn = 0;
				c.NumFriendlyMinionsThatDiedThisTurn = 0;
				if (c.AmountHeroHealedThisTurn > 0)
					c.AmountHeroHealedThisTurn = 0;
			}
			

			CurrentPlayer.Hero.IsExhausted = false;
			if (CurrentPlayer.Hero.Weapon != null)
				CurrentPlayer.Hero.Weapon.IsExhausted = false;
			foreach (var power in CurrentPlayer.HeroPowers) power.IsExhausted = false;
			CurrentPlayer.BoardZone.ForEach(m => m.IsExhausted = false);
            LocationRules.RefreshAtTurnStart(this);

			// De-activate combo buff
			CurrentPlayer.IsComboActive = false;

			CurrentPlayer.SecretZone.ForEach(s => s.IsExhausted = true);

			CurrentPlayer.NumMinionsPlayerKilledThisTurn = 0;
			CurrentOpponent.NumMinionsPlayerKilledThisTurn = 0;
			CurrentPlayer.NumFriendlyMinionsThatAttackedThisTurn = 0;
			NumMinionsKilledThisTurn = 0;
			CurrentPlayer.HeroPowerActivationsThisTurn = 0;

			CurrentPlayer.NumElementalsPlayedLastTurn = CurrentPlayer.NumElementalsPlayedThisTurn;
			CurrentPlayer.NumElementalsPlayedThisTurn = 0;

            CardSets.Client.Sets.MugZee.Refresh(CurrentPlayer);
			MainRessources();

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			// set next step
			NextStep = Step.MAIN_START_TRIGGERS;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_START_TRIGGERS
		/// </summary>
		public void MainStartTriggers()
		{
            if (!Actions.ObjectiveRules.Start(CurrentPlayer)) return;
			Actions.HandTimelineRules.ControllerStart(CurrentPlayer);
			//CurrentPlayer.TurnStart = true;

			//Game.TaskQueue.StartEvent();
			Actions.DormantRules.TickControllerStart(CurrentPlayer);
			foreach (Minion minion in CurrentPlayer.BoardZone.GetSpan())
                if (!Actions.DormantRules.HasState(minion)) minion.TickDormant();
			TriggerManager.OnTurnStartTrigger(CurrentPlayer);
			ProcessTasks();

			// A start-of-turn effect (e.g. Sphere of Sapience) suspended on a player decision:
			// park the phase before the natural MAIN_START draw; the answer resumes only the tail.
			if (Resolution.HasSuspendedEffect)
			{
				this[Objectives.ObjectiveState.PendingStart] = 2;
				return;
			}

			FinishMainStartTriggers();
		}

		/// <summary>
		/// The tail of <see cref="MainStartTriggers"/>: deaths, the trigger history block and the step
		/// transition that leads to the natural turn draw. Also the resume path when a start-of-turn
		/// decision (PendingStart == 2) is answered.
		/// </summary>
		public void FinishMainStartTriggers()
		{
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, CurrentPlayer.Id, "", 8, 0, effectIndex: -1));

			DeathProcessingAndAuraUpdate();
			//Game.TaskQueue.EndEvent();
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			// set next step
			//NextStep = Step.MAIN_RESOURCE;
			NextStep = Step.MAIN_START;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_RESOURCE
		/// </summary>
		public void MainRessources()
		{
			Controller c = CurrentPlayer;

			// adding manacrystal to next player
			Generic.ChangeManaCrystal.Invoke(c, 1, false);

			// clear used mana
			c.UsedMana = 0;

			// remove temp mana
			c.TemporaryMana = 0;

			// overload
			c.OverloadLocked = c.OverloadOwed;
			c.OverloadOwed = 0;
            TemporaryRules.ControllerStart(c);

			//// set next step
			//NextStep = Step.MAIN_DRAW;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_DRAW
		/// </summary>
		public void MainDraw()
		{
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, CurrentPlayer.Id, "", 0, 0, effectIndex: -1)); // turn start effect

			//CurrentPlayer.NumCardsToDraw = 1;
			if (!Actions.BossRules.DrawsNothing(CurrentPlayer) && !Actions.DrawReplacementRules.TryReplaceNormalDraw(CurrentPlayer))
                using(Facts.TurnStartDraw()) Generic.Draw(CurrentPlayer);

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			//// set next step
			//NextStep = Step.MAIN_START;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_START
		/// </summary>
		public void MainStart()
		{
			MainDraw();

			Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"[T:{Turn}/R:{Turn / 2}] with CurrentPlayer {CurrentPlayer.Name} " +
					 $"[HP:{CurrentPlayer.Hero.Health}/M:{CurrentPlayer.RemainingMana}]");

			DeathProcessingAndAuraUpdate();

			NextStep = Step.MAIN_ACTION;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_END
		/// </summary>
		public void MainEnd()
		{
			Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"End turn proccessed by player {CurrentPlayer}");

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, CurrentPlayer.Id, "", 4, 0, effectIndex: -1));

			//CurrentPlayer.TurnStart = false;

			TaskQueue.StartEvent();
			// Freeze eligibility before ordinary end effects; resolve expiry at the shared boundary below.
            Actions.TemporaryRules.BeginControllerEnd(CurrentPlayer);
			TriggerManager.OnEndTurnTrigger(CurrentPlayer);
			ProcessTasks();
			TaskQueue.EndEvent();
			DeathProcessingAndAuraUpdate();
            Actions.CardStateBoundary.ControllerEnd(CurrentPlayer);
            Actions.AuraSpellRules.ExpireEnd(this);

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			CurrentPlayer.SnapshotCardsPlayedThisTurn();
			CurrentPlayer.CardsPlayedThisTurn.Clear();

			CurrentPlayer.Hero.DamageTakenThisTurn = 0;

			if (RushMinions.Count > 0)
			{
				RushMinions.ForEach(i => IdEntityDic[i][GameTag.ATTACKABLE_BY_RUSH] = 0);
				RushMinions.Clear();
			}

			// set next step
			//NextStep = Step.MAIN_NEXT;
			NextStep = Step.MAIN_CLEANUP;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_CLEANUP
		/// </summary>
		public void MainCleanUp()
		{
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, CurrentPlayer.Id, "", 5, 0, effectIndex: -1));

			// Removing Ghostly cards
			if (GhostlyCards.Count > 0)
			{
				foreach (int id in GhostlyCards)
				{
					IPlayable entity = IdEntityDic[id];
					if (entity.Zone.Type != Enums.Zone.HAND) continue;
					entity.Controller.SetasideZone.Add(entity.Zone.Remove(entity));
				}

				GhostlyCards.Clear();
			}

			// Cost applications have one expiry owner; never enter the generic inverse list.
            Actions.CostRules.ExpireTurn(this, Turn);

			// Removing one-turn-effects
			if (OneTurnEffectEnchantments.Count > 0)
			{
				List<Enchantment> enchantments = OneTurnEffectEnchantments;
				for (int i = enchantments.Count - 1; i >= 0; --i)
					enchantments[i].Remove();	
			}
			if (OneTurnEffects.Count > 0)
			{
				foreach ((int id, IEffect eff) in OneTurnEffects)
				{
					var target = IdEntityDic[id];
					// Generic weapon modifiers undo raw tag changes, bypassing the history setter.
					var weapon = History && eff is GenericEffect<ATK, Playable> ? target as Weapon : null;
					int before = weapon?.AttackDamage ?? 0;
					eff.RemoveFrom(target);
					if (weapon != null && weapon.AttackDamage != before)
						PowerHistory.Add(PowerHistoryBuilder.TagChange(id, GameTag.ATK, weapon.AttackDamage));
				}
				
				OneTurnEffects.Clear();
			}

			// After a player ends their turn (just before the next player's Start of
			// Turn Phase), un-Freeze all characters they control that are Frozen, 
			// don't have summoning sickness (or do have Charge) and have not attacked
			// that turn.
			CurrentPlayer.BoardZone.ForEach(m =>
			{
				if (m.IsFrozen && m.NumAttacksThisTurn == 0 && (!m.IsExhausted && !CardSets.Client.Sets.Isiset.FreezeGate(m) || OldGodRules.HasAbilities(m) && !m.Untouchable))
					m.IsFrozen = false;
			});

			if (CurrentPlayer.Hero.IsFrozen && CurrentPlayer.Hero.NumAttacksThisTurn == 0)
			{
				CurrentPlayer.Hero.IsFrozen = false;
			}

			// Exhausts weapon and secrets
			if (CurrentPlayer.Hero.Weapon != null)
				CurrentPlayer.Hero.Weapon.IsExhausted = true;
			CurrentPlayer.SecretZone.ForEach(p => p.IsExhausted = false);

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			NextStep = Step.MAIN_NEXT;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = MAIN_NEXT
		/// </summary>
		public void MainNext()
		{
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, Id, "", -1, 0, effectIndex: -1));

			// Ordered segments take precedence over the legacy alternating/extra-turn fallback.
            var previous = CurrentPlayer;
            var scheduled = TurnQueueRules.Take(this,out long turnOperation);
            if (scheduled != null)
            {
                CurrentPlayer.NumTurnsLeft = 0;
                CurrentPlayer = scheduled;
                CurrentPlayer.NumTurnsLeft = 1;
            }
            else if (CurrentPlayer.NumTurnsLeft > 1)
			{
				//this[GameTag.EXTRA_TURNS_TAKEN_THIS_GAME]++;
				//CurrentPlayer[GameTag.EXTRA_TURNS_TAKEN_THIS_GAME]++;
				//this[GameTag.IS_CURRENT_TURN_AN_EXTRA_TURN] = 1;
				CurrentPlayer.NumTurnsLeft--;
				turnOperation=HistoryFacts.TakeCurrentExtraTurnOperation();
			}
			else if
				(CurrentOpponent.TemporusFlag)
			{
				//this[GameTag.EXTRA_TURNS_TAKEN_THIS_GAME]++;
				//CurrentOpponent[GameTag.EXTRA_TURNS_TAKEN_THIS_GAME]++;
				//this[GameTag.IS_CURRENT_TURN_AN_EXTRA_TURN] = 1;
				CurrentPlayer = CurrentOpponent;
				CurrentPlayer.NumTurnsLeft = 2;
				CurrentPlayer.TemporusFlag = false;
			}
			else
			{
				CurrentPlayer.NumTurnsLeft = 0;
				CurrentOpponent.NumTurnsLeft = 1;
				// set player for next turn ...
				CurrentPlayer = CurrentOpponent;
			}
            // An extra turn leaves CURRENT_PLAYER at 1, so no tag change is recorded; the client starts every turn
            // (TurnStartManager, end-turn button input) on CURRENT_PLAYER=1, so record it for the same player again.
            if (History && CurrentPlayer == previous)
                PowerHistory.Add(PowerHistoryBuilder.TagChange(CurrentPlayer.Id, GameTag.CURRENT_PLAYER, 1));

			// count next turn
			Turn += 1;
            if(turnOperation!=0) TurnQueueRules.MarkStarted(this,turnOperation);

			Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"CurentPlayer {CurrentPlayer.Name}.");

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			// Retail turn limit (hearthstone.wiki.gg/wiki/Turn): turn 90 never starts. Both heroes explode and the game
			// is a draw, before mana, the draw and start-of-turn triggers. Set the tie directly rather than marking the
			// heroes destroyed, so no hero-resurrection effect (TIME_618) can save one of them.
			if (Turn > MaxTurns)
			{
				Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"Turn {Turn} reached the turn limit: draw.");
				Player1.PlayState = PlayState.TIED;
				Player2.PlayState = PlayState.TIED;
				NextStep = Step.FINAL_WRAPUP;
				return;
			}

			// set next step
			NextStep = Step.MAIN_READY;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = FINAL_WRAPUP
		/// </summary>
		public void FinalWrapUp()
		{
			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, Id, "", -1, 0, effectIndex: -1));

			if (CoopRules.IsCoop(this)) CoopRules.WrapUp(this);
			else foreach (Controller player in _players)
			{
				if (player.PlayState == PlayState.TIED)
				{
					player.Opponent.PlayState = PlayState.TIED;
					break;
				}

				if (player.PlayState != PlayState.LOSING && player.PlayState != PlayState.CONCEDED) continue;

				player.PlayState = PlayState.LOST;
				player.Opponent.PlayState = PlayState.WON;
			}

			if (History)
				PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

			// set next step
			NextStep = Step.FINAL_GAMEOVER;
		}

		/// <summary>
		/// Part of the state machine.
		/// Runs when STATE = RUNNING &amp;&amp; NEXTSTEP = FINAL_GAMEOVER
		/// </summary>
		public void FinalGameOver()
		{
			State = State.COMPLETE;
            SettleTerminalState();
			if (Logging)
			{
				_players.ToList().ForEach(p =>
				{
					Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"{p.Name} has {p.PlayState} the Game!");
				});
			}
		}
		#endregion

		internal List<int> ClearWeapons;
		private static readonly Func<Minion, int> GetOrderOfPlay = m => m.OrderOfPlay;
		private readonly List<Minion> _rebornMinions = new List<Minion>();
        // Only populated inside the existing non-snapshotable death/Reborn transaction.
        internal readonly Dictionary<int, DarkGifts.Rebirth> DarkGiftRebirths = new Dictionary<int, DarkGifts.Rebirth>();

		/// <summary>
		/// Move destroyed entities from <see cref="Zone.PLAY"/> <see cref="Zone{T}"/> into 
		/// <see cref="Zone.GRAVEYARD"/>
		/// <para></para>
		/// Death Creation Step (Death event is created but not resolved here)
		/// </summary>
		public void GraveYard()
		{
            using var resolution = Resolution.Enter(ResolutionKind.DeathCreation);
            // A later trigger can consume/transform a pending victim before death creation.
            DeadMinions.RemoveAll(minion => minion.Zone != minion.Controller.BoardZone);
            // Retail: damage alone leaves a minion mortally wounded only until this step; one lifted above 0 Health by a heal,
            // a Health buff or an aura survives. A Deathrattle heal comes after this step and cannot undo the death.
            DeadMinions.RemoveAll(minion => { bool rescued = minion.RescuedFromDamageWound; minion.SettleDamageWound(); return rescued; });
            Actions.DeathContextRules.CaptureBatch(this);
            Actions.PayloadRules.CaptureDeaths(this);
			if (ClearWeapons != null)
			{
				foreach (int heroId in ClearWeapons.ToArray())
                    ((Hero)IdEntityDic[heroId]).RemoveWeapon();
				ClearWeapons = null;
			}

			if (this[Actions.CombatRules.PreparationDepth] > 0 && (DeadBoardObjects.Count > 0 || DeadMinions.Count > 0))
                this[Actions.CombatRules.DeathPasses]++;
            if (DeadBoardObjects.Count > 0) ResolveMixedBoardDeaths();

			if (DeadMinions.Count > 0)
			{
				if (History)
					PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.DEATHS, 1, "", 0, 0));

				DeadMinions.InsertionSort(GetOrderOfPlay);
				foreach (Minion minion in DeadMinions)
					minion.LastBoardPosition = minion.ZonePosition;
				var deathCosts = DeadMinions.ToDictionary(m => m.Id, m => m.Cost);
				foreach (Minion minion in DeadMinions)
				{
					Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : $"{minion} is Dead! Graveyard say 'Hello'!");
					Actions.CorpseRules.RecordDeath(minion);
					// Death event created
					Facts.Died(minion, deathCosts[minion.Id]);
					TriggerManager.OnDeathTrigger(minion);
					bool reborn = minion[GameTag.REBORN] == 1 && minion[GameTag.HAS_BEEN_REBORN] == 0;

					minion.Zone.Remove(minion);

					if (minion.HasDeathrattle)
						minion.ActivateTask(PowerActivation.DEATHRATTLE);

					minion.Controller.GraveyardZone.Add(minion);
					minion.Controller.NumFriendlyMinionsThatDiedThisTurn++;
					CurrentPlayer.NumMinionsPlayerKilledThisTurn++;
					NumMinionsKilledThisTurn++;
					if (reborn)
						_rebornMinions.Add(minion);

					//minion.Damage = 0;
					//minion.IsExhausted = false;

					// should remove tags of dead cards for faster cloning
				}

				if (History)
					PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

				DeadMinions.Clear();
			}

            CheckDeadHeroes();
		}

		private void ResolveReborns()
		{
			foreach (Minion source in _rebornMinions)
			{
				Controller controller = source.Controller;
				if (controller.BoardZone.IsFull)
					continue;

				var minion = (Minion)Entity.FromCard(in controller, source.Card, new EntityData
				{
					[GameTag.DISPLAYED_CREATOR] = source.Id,
					[GameTag.REBORN] = 0,
					[GameTag.HAS_BEEN_REBORN] = 1
				}, rebornFrom: source.Id);
				PayloadRules.CopyState(source, minion, resummon: true);
				if (HeraldRules.IsSoldier(source.Card))
				{
					var death = HistoryFacts.Query.Deaths().LastOrDefault(f => f.EntityId == source.Id);
					if (death != null) HeraldRules.PreserveTier(death, minion);
					else HeraldRules.PreserveTier(source, minion);
				}
				if (DarkGiftRebirths.TryGetValue(source.Id, out var gifts))
                    DarkGifts.RestoreRebirth(minion, gifts, source);
                else minion.Damage = Math.Max(0, minion.BaseHealth - 1);
				int position = Math.Min(source.LastBoardPosition, controller.BoardZone.SlotCount);
				using (Facts.Rebirth(source,minion)) Generic.SummonBlock.Invoke(this, minion, position, source);
			}
			_rebornMinions.Clear();
            DarkGiftRebirths.Clear();
		}

		/// <summary>
		/// Update the auras on each zone (which can be influenced by entities from the 
		/// <see cref="Zone.PLAY"/> zone.
		/// </summary>
		public void AuraUpdate()
		{
            using var resolution = Resolution.Enter(ResolutionKind.AuraUpdate);
			List<IAura> auras = Auras;
			for (int i = auras.Count - 1; i >= 0; i--)
				auras[i].Update();

            Actions.Generic.RefreshRetainedSpells(this);
            CardSets.Client.Sets.Isiset.Refresh(this);
            Actions.DormantRules.CheckConditions(this);
            Actions.CombatRules.RefreshIgnoreTaunt(this);
            RefreshHistoryDisplays();
        }

        // Resolve hand-state transformations before publishing derived displays; no RNG.
        internal void RefreshHistoryDisplays()
        {
            CardSets.Client.Sets.MugZee.Refresh(Player1);
            CardSets.Client.Sets.MugZee.Refresh(Player2);
            CardSets.Client.Sets.GennCursedKing.Refresh(Player1);
            CardSets.Client.Sets.GennCursedKing.Refresh(Player2);
            Actions.BasicHeroPowerRules.RefreshPortals(Player1);
            Actions.BasicHeroPowerRules.RefreshPortals(Player2);
            CardSets.Client.Sets.DeathwingWorldbreaker.Refresh(Player1);
            CardSets.Client.Sets.DeathwingWorldbreaker.Refresh(Player2);
            Actions.CannonRules.RefreshCannons(Player1);
            Actions.CannonRules.RefreshCannons(Player2);
			foreach (var card in Player1.HandZone)
				{ Actions.CostRules.RefreshManaNumbers(card); card.Card.UpdateHistoryDisplays(card); }
			foreach (var card in Player2.HandZone)
				{ Actions.CostRules.RefreshManaNumbers(card); card.Card.UpdateHistoryDisplays(card); }
            foreach (var card in Player1.BoardZone) card.Card.UpdateBoardHistoryDisplays(card);
            foreach (var card in Player2.BoardZone) card.Card.UpdateBoardHistoryDisplays(card);
		}

		/// <summary>
		/// Process enqueued tasks.
		/// </summary>
		internal void ProcessTasks() => DrainTasks(false);

		private void DrainTasks(bool drainDeathrattleTasks)
		{
            using var resolution = Resolution.Enter(ResolutionKind.TaskDrain);
			TaskQueue queue = TaskQueue;
			queue.ResumePendingTasks();
            queue.ObserveOrder();
			while (!queue.IsEmpty)
			{
				if (queue.Process(drainDeathrattleTasks) != TaskState.COMPLETE)
				{
					Log(LogLevel.INFO, BlockType.PLAY, "Game", !Logging ? "" : "Something really bad happend during proccessing, please analyze!");
				}
			}
		}

		/// <summary>
		/// Checks for entities which are pending to be destroyed and updated
		/// active auras accordingly.
		/// </summary>
		public void DeathProcessingAndAuraUpdate()
		{
			// The outermost cleanup starts the cycle budget; nested cleanups spend from it.
			if (_cleanupDepth++ == 0 && !CycleBudgetExhausted) _cleanupCycles = 0;
			try { DeathProcessingSteps(); }
			finally { _cleanupDepth--; }
		}

		private void DeathProcessingSteps()
		{
            using var resolution = Resolution.Enter(ResolutionKind.Cleanup);
            using var deathContext = Actions.DeathContextRules.EnterDeaths(this);
			//Inter-Phase steps
			
			AuraUpdate();
			SummonResolutionStep();
			MarkMinionsWithNoHealth();

			TaskQueue.StartEvent();
			do
			{
				// Each Death Phase with deaths to resolve spends one cycle.
				if ((DeadMinions.Count != 0 || DeadBoardObjects.Count != 0) && !SpendCleanupCycle()) break;
				var playAuras = DeadMinions.Count != 0 || DeadBoardObjects.Count != 0 || ClearWeapons != null
					? Auras.Where(aura => aura.Owner.Zone?.Type == Enums.Zone.PLAY
						|| aura.Owner == Player1.Hero.Weapon || aura.Owner == Player2.Hero.Weapon).ToArray()
					: Array.Empty<IAura>();
				GraveYard();	// Death Creation Step
				// Flush only owners that left play; live auras keep their normal update timing.
				var removedAuras = playAuras.Where(aura => (aura.Owner is Weapon
					? aura.Owner != aura.Owner.Controller.Hero.Weapon
					: aura.Owner.Zone?.Type != Enums.Zone.PLAY) && Auras.Contains(aura)).ToArray();
				if (removedAuras.Length != 0)
				{
					using var auraRemoval = Resolution.Enter(ResolutionKind.AuraUpdate);
					for (int i = removedAuras.Length - 1; i >= 0; i--)
						removedAuras[i].Update();
				}

				using (Resolution.Enter(ResolutionKind.DeathResolution))
                    // The shared death-resolution phase always finishes one Deathrattle's queued work before the next
                    // sibling, whichever board clear created the deaths (Poison Seeds and Twisting Nether alike).
                    DrainTasks(true); // Death Resolution Phase
				ResolveReborns();
				// The Death Phase ends: its Deathrattle and Reborn summons resolve before the next Death Creation Step.
				if (SummonedMinions.Count != 0)
				{
					if (TriggerManager.HasOnSummonTrigger) AuraUpdate();
					SummonResolutionStep();
				}
				MarkMinionsWithNoHealth();
			} while (DeadMinions.Count != 0 || DeadBoardObjects.Count != 0);
			TaskQueue.EndEvent();
            if (Actions.LifecycleRules.ContinueDeaths(this)) DeathProcessingAndAuraUpdate();

			AuraUpdate();	// Aura Update (Other) step(Not implemented)
            Actions.Generic.ResolveDeferredSummons(this);
		}

		private void MarkMinionsWithNoHealth()
		{
			// Copies can enter with lethal damage and receive new stats later in the same effect (#595).
			// Check final Health for damaged minions here so explicit destruction, damage wounds, and synthetic
			// zero-BaseHealth test fixtures retain their existing handling.
			foreach (Controller player in _players)
				for (int i = 0; i < player.BoardZone.Count; i++)
				{
					Minion minion = player.BoardZone[i];
					if (minion.Damage > 0 && minion.Health <= 0 && !minion.ToBeDestroyed)
						minion.ToBeDestroyed = true;
				}
		}

		/// <summary>
		/// Death Phases plus Summon Resolution passes that one outermost cleanup may run, nested cleanups included.
		/// </summary>
		public const int MaxCleanupCycles = 1000;
		// Transient: a snapshot is taken only between cleanups.
		[NonSerialized] private int _cleanupDepth;
		[NonSerialized] private int _cleanupCycles;

		/// <summary>
		/// True once a cleanup ran out of <see cref="MaxCleanupCycles"/>: the game is over, and later cleanups resolve nothing.
		/// Runtime-only (never in a snapshot): it is only ever true on a finished game. Clone copies it so clones stay exact.
		/// </summary>
		[field: NonSerialized] public bool CycleBudgetExhausted { get; private set; }

		/// <summary>Called once, with a short reason, when a cleanup runs out of its cycle budget.</summary>
		[field: NonSerialized] public Action<string> CycleBudgetExhaustedDiagnostic { get; set; }

		// The rulebook repeats Death Phases "until no new Deaths occur" and states no limit, and no source says what retail
		// does when they never stop. So the death loop and the Summon Resolution Step share one budget per outermost cleanup.
		// Engine choice, not a rulebook rule: when it runs out the game ends in a draw (retail's turn limit also ends an
		// unbounded game in a draw), unless a hero already lost in this cleanup.
		private bool SpendCleanupCycle()
		{
			if (!CycleBudgetExhausted && ++_cleanupCycles <= MaxCleanupCycles) return true;
			DeadMinions.Clear();
			DeadBoardObjects.Clear();
			SummonedMinions.Clear();
			if (CycleBudgetExhausted) return false;
			CycleBudgetExhausted = true;
			string message = $"Cleanup cycle limit={MaxCleanupCycles}";
			Log(LogLevel.WARNING, BlockType.PLAY, "Game", !Logging ? "" : $"Cleanup stopped after {MaxCleanupCycles} Death Phases and Summon Resolution passes without settling; the game ends.");
			if (State != State.COMPLETE)
			{
				bool decided = Player1.PlayState == PlayState.LOSING || Player1.PlayState == PlayState.CONCEDED
					|| Player2.PlayState == PlayState.LOSING || Player2.PlayState == PlayState.CONCEDED;
				if (!decided)
				{
					Player1.PlayState = PlayState.TIED;
					Player2.PlayState = PlayState.TIED;
				}
				NextStep = Step.FINAL_WRAPUP;
			}
			try { CycleBudgetExhaustedDiagnostic?.Invoke(message); }
			catch { } // Diagnostic sinks cannot interrupt an authoritative action.
			return false;
		}

		// Summon Resolution Step: "whenever you summon" triggers for the summons of the Phase that just ended.
		// Each batch leaves the list before it fires: a reaction can reach a nested cleanup (an overdrawn IMPFERNAL!), which
		// must not fire the same summons again. Engine choice, not a rulebook rule (it does not cover summons made during
		// this step): summons made by the reactions resolve in another pass of the same step, so no summon event is left
		// pending when the action ends.
		private void SummonResolutionStep()
		{
			while (SummonedMinions.Count != 0)
			{
				if (!TriggerManager.HasOnSummonTrigger) { SummonedMinions.Clear(); return; }
				if (!SpendCleanupCycle()) return;
				var batch = SummonedMinions.ToArray();
				SummonedMinions.Clear();
				using var summonCatchUp = Resolution.Enter(ResolutionKind.SummonOn);
				TaskQueue.StartEvent();
				foreach (Minion minion in batch)
					TriggerManager.OnSummonTrigger(minion);
				ProcessTasks();
				TaskQueue.EndEvent();
			}
		}


		/// <summary>
		/// Performs a deep copy of this game instance and returns the result.
		/// </summary>
		/// <returns></returns>
		[Obsolete("Use CloneExact or CloneForSimulation")]
		public Game Clone(bool logging = false, bool resetRandomSeed = true, bool history = false)
		{
			return new Game(this, logging, resetRandomSeed, history);
		}

		/// <summary>Clones decision-boundary state and RNG without mutating the source.</summary>
		/// <param name="history">Retain future history entries. The source's history-dependent tag/entity
		/// semantics are always preserved; disabling capture may leave an empty history sink.</param>
		public Game CloneExact(bool history = false) => new Game(this, false, false, history);

		/// <summary>Clones this game with an independent, explicitly seeded RNG before cloning entities.</summary>
		public Game CloneForSimulation(long derivedSeed, bool history = false) =>
			new Game(this, false, false, history, derivedSeed);

		/// <summary>Copies the board for a read-only evaluation, even while an effect is resolving: pending effects,
		/// queued tasks, an unfinished spell and decision-play cursors are dropped, so the copy is a quiescent state
		/// that can play cards. Never feed it back into the live game.</summary>
		internal Game CloneDetached(long derivedSeed) => new Game(this, false, false, false, derivedSeed, detached: true);

		private static long CreateSeed()
		{
			var bytes = new byte[sizeof(long)];
			using (var entropy = System.Security.Cryptography.RandomNumberGenerator.Create())
				entropy.GetBytes(bytes);
			return BitConverter.ToInt64(bytes, 0);
		}

		/// <summary>Builds and stores a logentry, from the specified log message.</summary>
		/// <param name="level"><see cref="LogLevel"/></param>
		/// <param name="block"><see cref="BlockType"/></param>
		/// <param name="location">Rough string respresentation of where in the code the message came from.</param>
		/// <param name="text">The message itself.</param>
		public void Log(LogLevel level, BlockType block, string location, string text)
		{
			if (!_gameConfig.Logging)
				return;

			Logs.Enqueue(new LogEntry()
			{
				TimeStamp = DateTime.Now,
				Level = level,
				Location = location,
				BlockType = block,
				Text = text
			});
		}

#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

		public void Dump(string location, string text)
		{
			Logs.Enqueue(new LogEntry()
			{
				TimeStamp = DateTime.Now,
				Level = LogLevel.DUMP,
				Location = location,
				BlockType = BlockType.SCRIPT,
				Text = text
			});
		}

		public override string Hash(params GameTag[] ignore)
		{
			var str = new StringBuilder();
			str.Append(base.Hash(ignore));
			str.Append(Player1.Hash(ignore));
			str.Append(Player2.Hash(ignore));
			return str.ToString();
		}

		public string FullPrint()
		{
			var str = new StringBuilder();
			str.AppendLine(Player1.HandZone.FullPrint());
			str.AppendLine(Player1.Hero.FullPrint());
			str.AppendLine(Player1.BoardZone.FullPrint());
			str.AppendLine(Player2.BoardZone.FullPrint());
			str.AppendLine(Player2.Hero.FullPrint());
			str.AppendLine(Player2.HandZone.FullPrint());
			return str.ToString();
		}
		
#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
	}

	public partial class Game
	{
		/// <summary>Last turn a game can reach. At the start of the next one both heroes explode and the game is a draw.</summary>
		public const int MaxTurns = 89;

		/// <summary>
		/// Gets or sets the turn count.
		/// </summary>
		/// <value>The amount of player turns that happened in the game. When the game starts (after Mulligan),
		/// value will equal 1.</value>
		public int Turn
		{
			get { return this[GameTag.TURN]; }
			set { this[GameTag.TURN] = value; }
		}

		/// <summary>
		/// Gets or sets the game state.
		/// </summary>
		/// <value><see cref="State"/></value>
		public State State
		{
			get { return (State)this[GameTag.STATE]; }
			set { this[GameTag.STATE] = (int)value; }
		}

		/// <summary>
		/// Gets or sets the first card played this turn.
		/// </summary>
		/// <value>The entityID of the card.</value>
		public int FirstCardPlayedThisTurn
		{
			get { return this[GameTag.FIRST_CARD_PLAYED_THIS_TURN]; }
			set { this[GameTag.FIRST_CARD_PLAYED_THIS_TURN] = value; }
		}

		/// <summary>
		/// The controller which goes 'first'. This player's turn starts after Mulligan.
		/// </summary>
		/// <value><see cref="Controller"/></value>
		public Controller FirstPlayer
		{
			get => Player1[GameTag.FIRST_PLAYER] == 1 ? Player1 : Player2[GameTag.FIRST_PLAYER] == 1 ? Player2 : null;
			set => value[GameTag.FIRST_PLAYER] = 1;
		}

		/// <summary>
		/// Gets or sets the controller delegating the current turn.
		/// </summary>
		/// <value><see cref="Controller"/></value>
		public Controller CurrentPlayer
		{
			get => _currentPlayer;
			set
			{
				_currentPlayer = value;
				if (!History) return;
				value.Opponent[GameTag.CURRENT_PLAYER] = 0;
				value[GameTag.CURRENT_PLAYER] = 1;
			}
		}

		/// <summary>
		/// Gets the opponent controller of <see cref="CurrentPlayer"/>.
		/// </summary>
		/// <value><see cref="Controller"/></value>
		//public Controller CurrentOpponent
		//	=> Player1[GameTag.CURRENT_PLAYER] == 1 ? Player2 : Player2[GameTag.CURRENT_PLAYER] == 1 ? Player1 : null;
		public Controller CurrentOpponent => _currentPlayer == Player1 ? Player2 : Player1;

		/// <summary>
		/// Gets or sets the CURRENT step. These steps occur within <see cref="State.RUNNING"/> and
		/// indicate states which are used to process actions.
		/// </summary>
		/// <value><see cref="Step"/></value>
		public Step Step
		{
			get => (Step)_data[GameTag.STEP];
			set => this[GameTag.STEP] = (int)value;
		}

		/// <summary>
		/// Gets or sets the NEXT step. <seealso cref="Step"/>
		/// </summary>
		/// <value><see cref="Step"/></value>
		public Step NextStep
		{
			set
			{
				// A co-op game that ended mid-step (heroes killed by Nefarian's end-of-turn spell) stops there: the step
				// that was running must not go on to the cleanup and a new turn, which would draw cards in a finished game.
				// Ordinary games share the bug; fixing them too changes the recorded goldens, so that is a separate change.
				if (State == State.COMPLETE && value != Step.FINAL_WRAPUP && value != Step.FINAL_GAMEOVER && CoopRules.IsCoop(this)) return;
				this[GameTag.NEXT_STEP] = (int)value;
				GamesEventManager.NextStepEvent(this, value);
			}
		}

		/// <summary>
		/// Gets or sets the number of killed minions for this turn.
		/// </summary>
		/// <value>The amount of killed minions.</value>
		public int NumMinionsKilledThisTurn
		{
			get
			{
				_data.TryGetValue(GameTag.NUM_MINIONS_KILLED_THIS_TURN, out int value);
				return value;
			}
			set { this[GameTag.NUM_MINIONS_KILLED_THIS_TURN] = value; }
		}

		/// <summary>
		/// The entityID of the character which wants to attack, by entering the
		/// next combat phase.
		/// </summary>
		public int ProposedAttacker
		{
			get
			{
				_data.TryGetValue(GameTag.PROPOSED_ATTACKER, out int value);
				return value;
			}
			set => this[GameTag.PROPOSED_ATTACKER] = value;
		}

		/// <summary>
		/// The entityID of the character which has to defend during the next
		/// combat phase.
		/// </summary>
		public int ProposedDefender
		{
			get
			{
				_data.TryGetValue(GameTag.PROPOSED_DEFENDER, out int value);
				return value;
			}
			set => this[GameTag.PROPOSED_DEFENDER] = value;
		}

		/// <summary>Gets the heroes.</summary>
		/// <value><see cref="Hero"/></value>
		public List<Hero> Heroes => new List<Hero> { Game.Player1.Hero, Game.Player2.Hero };

		/// <summary>Gets ALL minions (from both sides of the board).</summary>
		/// <value><see cref="Minion"/></value>
		public List<Minion> Minions
		{
			get
			{
				var list = new List<Minion>();
				list.AddRange(Game.Player1.BoardZone);
				list.AddRange(Game.Player2.BoardZone);
				return list;
			}
		}

		/// <summary>Gets ALL characters.</summary>
		/// <value><see cref="ICharacter"/></value>
		public List<ICharacter> Characters
		{
			get
			{
				var list = new List<ICharacter>();
				list.AddRange(Minions);
				list.AddRange(Heroes);
				return list;
			}
		}
	}
}
