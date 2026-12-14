using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.AutoSlay.Helpers;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Debug;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Platform.Steam;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// One peer of a multiplayer scenario. Every player of the script is its own game process running this class
/// against the same script file: each joins the same run over ENet on this machine, executes the lines addressed
/// to it, and keeps in step with the others through <see cref="T:MegaCrit.Sts2.Core.AutoSlay.Scenarios.PeerSync" />.
/// </summary>
/// <remarks>
/// Deliberately not a mode of <see cref="T:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioRunner" />. That runner executes console lines on the local
/// machine, which in a multiplayer run changes one peer and not the others. Here a state change can only leave
/// through the action queue, so it reaches every peer or none.
/// </remarks>
public sealed class MultiplayerScenarioRunner
{
	/// <summary>An action about to be requested: how to recognise it once enqueued, and the request itself.</summary>
	private readonly record struct IssuedRequest(Func<GameAction, bool> IsMine, Action Send);

	private readonly record struct StateSnapshot(string Position, string Hash, string Dump);

	/// <summary>The keys peers publish under. Each is unique within a run of the script.</summary>
	private static class SyncKeys
	{
		/// <summary>The session the script starts in. A reload starts another, named after its step.</summary>
		public const string firstSession = "start";

		public const string finalSync = "final-sync";

		public const string end = "end";

		public static string LobbyOpen(string session)
		{
			return "lobby-open:" + session;
		}

		public static string LobbyJoined(string session)
		{
			return "lobby-joined:" + session;
		}

		public static string Ready(string session)
		{
			return "ready:" + session;
		}

		public static string InRun(string session)
		{
			return "in-run:" + session;
		}

		public static string Step(string step)
		{
			return "step:" + step;
		}

		public static string StepAction(string step)
		{
			return "step:" + step + ":action";
		}

		public static string StepPhase(string step, string phase)
		{
			return "step:" + step + ":" + phase;
		}

		public static string SyncRound(string prefix, int round)
		{
			return $"{prefix}:round:{round}";
		}
	}

	private const string _localhost = "127.0.0.1";

	/// <summary>How many consecutive ports the host tries, starting at the one the launcher suggested.</summary>
	private const int _hostPortAttempts = 20;

	private static readonly TimeSpan _startupTimeout = TimeSpan.FromSeconds(60L);

	private static readonly TimeSpan _menuStartTimeout = TimeSpan.FromSeconds(60L);

	/// <summary>How long a peer waits for the others during the lobby steps. Covers a slow first boot of another process.</summary>
	private static readonly TimeSpan _lobbyTimeout = TimeSpan.FromSeconds(90L);

	private static readonly TimeSpan _joinTimeout = TimeSpan.FromSeconds(30L);

	/// <summary>
	/// How long a peer may take to notice that the other end is gone without a goodbye. The host uses
	/// NetConst.timeoutMsec (20s); an ENet client keeps the library's defaults, which give up within 30s.
	/// </summary>
	private static readonly TimeSpan _transportNoticeTimeout = TimeSpan.FromSeconds(60L);

	private static readonly TimeSpan _runStartTimeout = TimeSpan.FromSeconds(120L);

	/// <summary>
	/// How long a peer gives its own part of one line: an action to be enqueued, or to execute here. A `fight` is a
	/// full room transition with animations playing.
	/// </summary>
	private static readonly TimeSpan _stepTimeout = TimeSpan.FromSeconds(120L);

	/// <summary>
	/// The backstop on a wait for another peer's marker. Not a bound a healthy or a failing run ever meets: the peer
	/// doing the work has its own bound and fails with the reason, and the launcher then stops everyone. A second
	/// bound on the waiting side, however long, races with the first one, and when the waiter wins all it can
	/// report is that it was waiting. This only ends a peer whose launcher is gone.
	/// </summary>
	private static readonly TimeSpan _peerBackstop = TimeSpan.FromMinutes(30L);

	private static readonly TimeSpan _quietTimeout = TimeSpan.FromSeconds(60L);

	/// <summary>How often a wait that is still going says so in the log, so a stuck peer's log shows what it is stuck on.</summary>
	private static readonly TimeSpan _progressInterval = TimeSpan.FromSeconds(15L);

	/// <summary>How long between two attempts of an in-sync comparison.</summary>
	private static readonly TimeSpan _syncRoundInterval = TimeSpan.FromMilliseconds(300L, 0L);

	/// <summary>How many attempts peers get to arrive at the same place in the action stream.</summary>
	private const int _maxSyncRounds = 100;

	/// <summary>
	/// How many attempts in a row may find the peers at the same place with different state before that is a
	/// divergence. Between two checksums a peer can be part way through something the other has finished, such as
	/// one enemy's attack, and that settles. A real divergence does not.
	/// </summary>
	private const int _maxMismatchRounds = 10;

	private readonly string _scenarioPath;

	private readonly string _scenarioName;

	private readonly string _seed;

	private readonly FastModeType _fastMode;

	private readonly string _peerName;

	private readonly ushort _port;

	private readonly string _syncDirectory;

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private readonly List<PeerFailure> _failures = new List<PeerFailure>();

	private ScenarioScript _script;

	private ScenarioPeer _self;

	private PeerSync _sync;

	private MegaCrit.Sts2.Core.DevConsole.DevConsole _console;

	private IReadOnlySet<string> _commandNames;

	private IReadOnlySet<string> _localOnlyCommands;

	private ScreenInvariantMonitor? _screenInvariants;

	private ScenarioActionRecord? _record;

	private ChecksumTracker? _checksumTracker;

	private INetGameService? _netService;

	private bool _faultMonitorArmed;

	private ErrorLogMonitor? _errorLog;

	/// <summary>Clients the script is about to make leave. Their disconnect is expected once.</summary>
	private readonly HashSet<ulong> _expectedDepartures = new HashSet<ulong>();

	/// <summary>True while the script is making this peer's connection to the host go away.</summary>
	private bool _expectHostGone;

	/// <summary>
	/// While this peer is held: the actions the others sent, which it has not seen yet and owes an execution on
	/// release. Each is the peer that sent it, the id it was enqueued under, and the line it came from.
	/// </summary>
	private readonly List<(string owner, uint actionId, string where)> _owedActions = new List<(string, uint, string)>();

	/// <summary>The turn number this peer last ended, so `wait turn-started` keys off that turn.</summary>
	private int? _endTurnTurnNumber;

	private CombatId? _endTurnCombatId;

	/// <summary>What the script is doing right now, for a monitor that fires in the middle of it.</summary>
	private string _doing = "Before the first line";

	private ScenarioOutcome _outcome;

	private string _failureReason = string.Empty;

	private const string _noSaveMessage = "The host has no multiplayer save to reload. The game saves at points of its own choosing (a room entered by travelling, a won combat, a finished Ancient event), and a debug jump such as 'fight' is not one of them. Winning a combat is the short way to get a save.";

	/// <summary>
	/// The local console commands that request a game action. Each maps to the action it requests, which is how the
	/// peers recognise it.
	/// </summary>
	private static readonly IReadOnlyDictionary<string, Func<GameAction, bool>> _localActionCommands = new Dictionary<string, Func<GameAction, bool>>(StringComparer.OrdinalIgnoreCase)
	{
		["play"] = (GameAction action) => action is PlayCardAction,
		["drink"] = (GameAction action) => action is UsePotionAction
	};

	/// <summary>True when the command line asks for one peer of a multiplayer scenario.</summary>
	public static bool IsRequested => CommandLineHelper.HasArg("mp-peer");

	private string HostName => _script.Peers[0].Name;

	private IReadOnlyList<string> AllPeerNames => _script.Peers.Select((ScenarioPeer p) => p.Name).ToList();

	private IReadOnlyList<string> ClientNames => (from p in _script.Peers
		where !p.IsHost
		select p.Name).ToList();

	private MultiplayerScenarioRunner(string scenarioPath, string seed, FastModeType fastMode, string peerName, ushort port, string syncDirectory)
	{
		_scenarioPath = scenarioPath;
		_scenarioName = Path.GetFileNameWithoutExtension(scenarioPath);
		_seed = seed;
		_fastMode = fastMode;
		_peerName = peerName;
		_port = port;
		_syncDirectory = syncDirectory;
	}

	/// <summary>
	/// Builds a runner from the command line and starts it. `ci/scripts/run_scenario.py` is what passes these
	/// flags; nothing is meant to type them by hand.
	/// </summary>
	public static void StartFromCommandLine()
	{
		try
		{
			Start();
		}
		catch (Exception ex)
		{
			ScenarioShell.FailBeforeStart(ex.GetType().Name + ": " + ex.Message);
		}
	}

	private static void Start()
	{
		string value = CommandLineHelper.GetValue("log-file");
		if (value != null)
		{
			ScenarioLog.OpenLogFile(value);
		}
		string value2 = CommandLineHelper.GetValue("scenario");
		if (string.IsNullOrWhiteSpace(value2))
		{
			ScenarioShell.FailBeforeStart("--scenario needs a path, as --scenario=<path>.");
			return;
		}
		string value3 = CommandLineHelper.GetValue("mp-peer");
		if (string.IsNullOrWhiteSpace(value3))
		{
			ScenarioShell.FailBeforeStart("--mp-peer needs a peer name, as --mp-peer=host.");
			return;
		}
		if (!ushort.TryParse(CommandLineHelper.GetValue("mp-port"), out var result) || result == 0)
		{
			ScenarioShell.FailBeforeStart("--mp-port needs the UDP port the host of this run should try first.");
			return;
		}
		string value4 = CommandLineHelper.GetValue("mp-sync");
		if (string.IsNullOrWhiteSpace(value4))
		{
			ScenarioShell.FailBeforeStart("--mp-sync needs the directory every peer of this run shares.");
			return;
		}
		string value5 = CommandLineHelper.GetValue("fast-mode");
		if (!ScenarioRunner.TryParseFastMode(value5, out var fastMode))
		{
			ScenarioShell.FailBeforeStart($"--fast-mode='{value5}' is not one of {string.Join(", ", Enum.GetNames<FastModeType>())}.");
		}
		else
		{
			string seed = CommandLineHelper.GetValue("seed") ?? SeedHelper.GetRandomSeed();
			MultiplayerScenarioRunner multiplayerScenarioRunner = new MultiplayerScenarioRunner(value2, seed, fastMode, value3, result, Path.GetFullPath(value4));
			TaskHelper.RunSafely(multiplayerScenarioRunner.RunAsync());
		}
	}

	private async Task RunAsync()
	{
		ScenarioLog.Info($"Starting multiplayer scenario '{_scenarioName}' as {_peerName} from {_scenarioPath}");
		try
		{
			await ScenarioShell.WithTimeout(NGame.Instance.GameStartupComplete, _startupTimeout, "Game startup");
			ParseOrFail();
			CheckEnvironment();
			ApplyPreflight();
			_sync = new PeerSync(_syncDirectory, _self.Name);
			await LaunchMainMenuAsync();
			await StartRunAsync("start", fromSave: false);
			await ExecuteAsync();
			await FinishAsync();
		}
		catch (ScenarioFailureException ex)
		{
			Fail(ScenarioOutcome.Failed, ex.Message);
		}
		catch (ScreenInvariantException ex2)
		{
			Fail(ScenarioOutcome.Failed, ex2.Message);
		}
		catch (DriverTimeoutException ex3)
		{
			Fail(ScenarioOutcome.Stalled, ex3.Message);
		}
		catch (Exception ex4)
		{
			Fail(ScenarioOutcome.InternalError, ex4.GetType().Name + ": " + ex4.Message);
			ScenarioLog.Error("Unhandled scenario exception", ex4);
		}
		finally
		{
			if (_outcome == ScenarioOutcome.Completed)
			{
				ScenarioLog.Completed(_scenarioName);
			}
			else
			{
				ScenarioLog.Failed(_failureReason);
			}
			DisarmMonitors();
			_screenInvariants?.Dispose();
			_screenInvariants = null;
			_cts.Dispose();
			ScenarioShell.QuitGame(ScenarioExitCode.For(_outcome));
			ScenarioLog.CloseLogFile();
		}
	}

	/// <summary>
	/// Records the failure. When a monitor saw something first, that is the cause and the exception that ended the
	/// run is what it led to: a peer that lost its connection goes on to time out on the next line.
	/// </summary>
	private void Fail(ScenarioOutcome outcome, string reason)
	{
		PeerFailure? peerFailure = PickFailure();
		if (peerFailure.HasValue && !reason.Contains(peerFailure.Value.Message, StringComparison.Ordinal))
		{
			_outcome = ScenarioOutcome.Failed;
			_failureReason = peerFailure.Value.Message + " Then: " + reason;
		}
		else
		{
			_outcome = outcome;
			_failureReason = reason;
		}
	}

	private void ParseOrFail()
	{
		MegaCrit.Sts2.Core.DevConsole.DevConsole devConsole = new MegaCrit.Sts2.Core.DevConsole.DevConsole(shouldAllowDebugCommands: true);
		HashSet<string> hashSet = new HashSet<string>(devConsole.GetCompletionResults(string.Empty).Candidates, StringComparer.OrdinalIgnoreCase) { "help" };
		ScenarioParseResult scenarioParseResult = ScenarioScript.ParseFile(_scenarioPath, hashSet, devConsole.LocalOnlyCommandNames);
		if (!(scenarioParseResult is ScenarioParseResult.Success success))
		{
			throw new ScenarioFailureException(scenarioParseResult.Describe());
		}
		if (!success.Script.IsMultiplayer)
		{
			throw new ScenarioFailureException("This is not a multiplayer script: it has no 'players' line. Run it without --mp-peer.");
		}
		int? num = ScenarioPeer.IndexOf(_peerName);
		if (!num.HasValue || num.Value >= success.Script.Peers.Count)
		{
			throw new ScenarioFailureException($"--mp-peer={_peerName} is not a peer of this script, which has {success.Script.Peers.Count} players.");
		}
		_script = success.Script;
		_self = _script.Peers[num.Value];
		_console = devConsole;
		_commandNames = hashSet;
		_localOnlyCommands = devConsole.LocalOnlyCommandNames;
		ScenarioLog.Info($"Parsed {_script.Statements.Count} statements for {_script.Peers.Count} players; this peer is {_self.Name} ({_self.CharacterId})");
	}

	/// <summary>
	/// The conditions a multiplayer scenario refuses to start without. Each one, if wrong, would let a run do
	/// damage outside its own scratch directory or report something it should not.
	/// </summary>
	private void CheckEnvironment()
	{
		if (SteamInitializer.Initialized)
		{
			throw new ScenarioFailureException("Steam is initialized. Multiplayer scenarios run on ENet only; start without --force-steam.");
		}
		if (SentryService.IsEnabled)
		{
			throw new ScenarioFailureException("Sentry is enabled. Multiplayer scenarios must not report to it; start without --force-sentry.");
		}
		string path = Path.GetDirectoryName(_syncDirectory) ?? _syncDirectory;
		string fullPath = Path.GetFullPath(ProjectSettings.GlobalizePath("user://"));
		string value = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		if (!fullPath.StartsWith(value, StringComparison.Ordinal))
		{
			throw new ScenarioFailureException($"The user data directory ({fullPath}) is not inside this run's directory ({value}). " + "Start multiplayer scenarios through ci/scripts/run_scenario.py, which gives every peer its own profile.");
		}
	}

	private void ApplyPreflight()
	{
		if (NonInteractiveMode.IsActive)
		{
			throw new ScenarioFailureException("NonInteractiveMode.IsActive is true, so every command wait would be skipped.");
		}
		SaveManager.Instance.PrefsSave.FastMode = _fastMode;
		ScenarioLog.Info($"FastMode={_fastMode}");
		SaveManager.Instance.SetFtuesEnabled(enabled: false);
		AutoSlayUnlocks.Apply(SaveManager.Instance.Progress, AutoSlayMode.Standard);
		_screenInvariants = ScreenInvariantMonitor.Install(ScenarioLog.Error);
		TaskHelper.UnobservedFault += OnUnobservedFault;
		_errorLog = new ErrorLogMonitor();
		OS.AddLogger(_errorLog);
		Log.LogCallback += _errorLog.OnGameLog;
		_faultMonitorArmed = true;
	}

	private async Task LaunchMainMenuAsync()
	{
		await ScenarioShell.WithTimeout(NGame.Instance.LaunchMainMenu(skipLogo: true), _menuStartTimeout, "Loading the main menu");
		await WaitAsync(() => NGame.Instance.MainMenu?.IsVisibleInTree() ?? false, AutoSlayConfig.nodeWaitTimeout, () => "The main menu did not become visible");
		ScenarioLog.Info("Main menu loaded");
	}

	/// <summary>
	/// Opens or joins a lobby through the game's own lobby screen, readies everyone and waits for the run. With
	/// <paramref name="fromSave" /> the host hosts its multiplayer save and the screen is the load screen; otherwise
	/// it is a new Standard run on the character select screen.
	/// </summary>
	/// <remarks>
	/// Either lobby starts the run as soon as every connected player is ready, so nobody readies until every player
	/// of the script has joined, and the host readies last.
	/// </remarks>
	/// <param name="session">Names this run in the sync keys: a script that reloads walks the lobby more than once.</param>
	/// <param name="fromSave">Host the multiplayer save instead of a new run.</param>
	private async Task StartRunAsync(string session, bool fromSave)
	{
		_doing = (fromSave ? "While reloading the run" : "While starting the run");
		NMainMenu mainMenu = NGame.Instance.MainMenu ?? throw new ScenarioFailureException("There is no main menu to open a lobby from.");
		NCharacterSelectScreen characterSelect = null;
		NSubmenu screen;
		if (_self.IsHost)
		{
			SerializableRun serializableRun = (fromSave ? LoadMultiplayerSaveOrFail() : null);
			var (gameService, value) = StartHostOnAFreePort();
			if (serializableRun != null)
			{
				NMultiplayerLoadGameScreen submenuType = mainMenu.SubmenuStack.GetSubmenuType<NMultiplayerLoadGameScreen>();
				submenuType.InitializeAsHost(gameService, serializableRun);
				screen = submenuType;
			}
			else
			{
				characterSelect = mainMenu.SubmenuStack.GetSubmenuType<NCharacterSelectScreen>();
				characterSelect.InitializeMultiplayerAsHost(gameService, 4);
				screen = characterSelect;
			}
			mainMenu.SubmenuStack.Push(screen);
			_sync.Publish(SyncKeys.LobbyOpen(session), value.ToString());
			ScenarioLog.Info($"Hosting {(fromSave ? "the saved run" : "a new run")} on port {value}");
		}
		else
		{
			await WaitForPeersAsync(new global::_003C_003Ez__ReadOnlySingleElementList<string>(HostName), SyncKeys.LobbyOpen(session), "open the lobby");
			ushort hostPort = ushort.Parse(_sync.Read(HostName, SyncKeys.LobbyOpen(session)));
			JoinFlow joinFlow = new JoinFlow(new NetClientGameService(PeerVersionInfo.LocalDefault()), new ENetClientConnectionInitializer(_self.NetId, "127.0.0.1", hostPort));
			JoinResult joinResult;
			try
			{
				joinResult = await ScenarioShell.WithTimeout(joinFlow.Begin(NGame.Instance.GetTree()), _joinTimeout, "Joining the host");
			}
			catch (ClientConnectionFailedException ex)
			{
				throw new ScenarioFailureException($"Could not join the host on port {hostPort}: {ex.info.GetReason()}.");
			}
			if (fromSave)
			{
				if (joinResult.sessionState != RunSessionState.InLoadedLobby || !joinResult.loadJoinResponse.HasValue)
				{
					throw new ScenarioFailureException($"Joined the host, but it was in state {joinResult.sessionState}, not in a loaded-run lobby.");
				}
				NMultiplayerLoadGameScreen submenuType2 = mainMenu.SubmenuStack.GetSubmenuType<NMultiplayerLoadGameScreen>();
				submenuType2.InitializeAsClient(joinFlow.NetService, joinResult.loadJoinResponse.Value);
				screen = submenuType2;
			}
			else
			{
				if (joinResult.sessionState != RunSessionState.InLobby || !joinResult.joinResponse.HasValue)
				{
					throw new ScenarioFailureException($"Joined the host, but it was in state {joinResult.sessionState}, not in a new-run lobby.");
				}
				characterSelect = mainMenu.SubmenuStack.GetSubmenuType<NCharacterSelectScreen>();
				characterSelect.InitializeMultiplayerAsClient(joinFlow.NetService, joinResult.joinResponse.Value);
				screen = characterSelect;
			}
			mainMenu.SubmenuStack.Push(screen);
			ScenarioLog.Info($"Joined the lobby on port {hostPort} as {_self.NetId}");
		}
		await WaitAsync(screen.IsVisibleInTree, AutoSlayConfig.nodeWaitTimeout, () => "The lobby screen did not become visible");
		if (characterSelect != null)
		{
			SelectCharacter(characterSelect);
			int playerCount = _script.Peers.Count;
			NCharacterSelectScreen lobbyScreen = characterSelect;
			await WaitAsync(() => lobbyScreen.Lobby.Players.Count == playerCount, _lobbyTimeout, () => $"The lobby has {lobbyScreen.Lobby.Players.Count} of {playerCount} players");
		}
		_sync.Publish(SyncKeys.LobbyJoined(session));
		await WaitForPeersAsync(AllPeerNames, SyncKeys.LobbyJoined(session), "join the lobby");
		NButton embarkButton = screen.GetNode<NButton>("ConfirmButton");
		if (_self.IsHost)
		{
			await WaitForPeersAsync(ClientNames, SyncKeys.Ready(session), "ready up");
			if (characterSelect != null)
			{
				ulong hostId = _self.NetId;
				NCharacterSelectScreen lobbyScreen2 = characterSelect;
				await WaitAsync(() => lobbyScreen2.Lobby.Players.All((StartRunLobbyPlayer p) => p.id == hostId || p.isReady), _lobbyTimeout, () => "The host never saw every client ready");
				NGame.Instance.DebugSeedOverride = _seed;
			}
		}
		ScenarioLog.Info("Readying up");
		await UiHelper.Click(embarkButton);
		_sync.Publish(SyncKeys.Ready(session));
		await WaitAsync(() => RunManager.Instance.DebugOnlyGetState() != null, _runStartTimeout, () => "The run did not start after every player readied");
		RunState runState = RunManager.Instance.DebugOnlyGetState();
		await WaitAsync(() => runState.CurrentRoom != null && runState.CurrentRoom.RoomType != RoomType.Unassigned, _runStartTimeout, () => "Room type not assigned");
		CheckRunIsTheOneAskedFor(runState);
		ArmRunMonitors();
		string description = $"seed={runState.Rng.StringSeed}, net={RunManager.Instance.NetService.Type}, room={runState.CurrentRoom?.RoomType}, players=[{string.Join(", ", runState.Players.Select((Player p) => $"{p.NetId}:{p.Character.Id.Entry}"))}]";
		_sync.Publish(SyncKeys.InRun(session));
		await WaitForPeersAsync(AllPeerNames, SyncKeys.InRun(session), "enter the run");
		ScenarioLog.Info("Run " + (fromSave ? "reloaded" : "started") + ": " + description);
	}

	/// <summary>
	/// Starts hosting on the port the launcher suggested, or on the next one that is free. Binding is the only
	/// check that cannot be out of date: a port probed earlier can be taken by the time the host gets to it,
	/// by another run's host or by any client's own socket.
	/// </summary>
	private (NetHostGameService service, ushort port) StartHostOnAFreePort()
	{
		NetErrorInfo? netErrorInfo = null;
		for (int i = 0; i < 20 && _port + i <= 65535; i++)
		{
			ushort num = (ushort)(_port + i);
			NetHostGameService netHostGameService = new NetHostGameService(PeerVersionInfo.LocalDefault());
			netErrorInfo = netHostGameService.StartENetHost(num, 4);
			if (!netErrorInfo.HasValue)
			{
				return (service: netHostGameService, port: num);
			}
			ScenarioLog.Info($"Port {num} is taken ({netErrorInfo.Value.GetReason()}), trying the next one");
		}
		throw new ScenarioFailureException($"Could not host on any of the ports {_port} to {_port + 20 - 1}: {netErrorInfo.Value.GetReason()}.");
	}

	/// <summary>The host's multiplayer save, read the way the Load button reads it.</summary>
	private static SerializableRun LoadMultiplayerSaveOrFail()
	{
		if (!SaveManager.Instance.HasMultiplayerRunSave)
		{
			throw new ScenarioFailureException("The host has no multiplayer save to reload. The game saves at points of its own choosing (a room entered by travelling, a won combat, a finished Ancient event), and a debug jump such as 'fight' is not one of them. Winning a combat is the short way to get a save.");
		}
		ReadSaveResult<SerializableRun> readSaveResult = SaveManager.Instance.LoadAndCanonicalizeMultiplayerRunSave(PlatformUtil.GetLocalPlayerId(PlatformType.None));
		if (!readSaveResult.Success || readSaveResult.SaveData == null)
		{
			throw new ScenarioFailureException($"The host's multiplayer save could not be loaded: {readSaveResult.Status}.");
		}
		return readSaveResult.SaveData;
	}

	private void SelectCharacter(NCharacterSelectScreen screen)
	{
		List<NCharacterSelectButton> source = UiHelper.FindAll<NCharacterSelectButton>(screen);
		NCharacterSelectButton nCharacterSelectButton = source.FirstOrDefault((NCharacterSelectButton b) => !b.IsRandom && b.Character.Id.Entry.Equals(_self.CharacterId, StringComparison.OrdinalIgnoreCase));
		if (nCharacterSelectButton == null)
		{
			string value = string.Join(", ", from b in source
				where !b.IsRandom
				select b.Character.Id.Entry);
			throw new ScenarioFailureException($"'{_self.CharacterId}' is not a character. Known: {value}.");
		}
		nCharacterSelectButton.UnlockIfPossible();
		if (nCharacterSelectButton.IsLocked)
		{
			throw new ScenarioFailureException(_self.CharacterId + " is locked on this profile; AutoSlayUnlocks does not reveal its epoch.");
		}
		ScenarioLog.Info("Selecting character " + _self.CharacterId);
		nCharacterSelectButton.Select();
	}

	/// <summary>
	/// Fails unless the run that started is a multiplayer run with exactly the script's players. Without this a
	/// script could pass having played alone, with nothing to compare.
	/// </summary>
	private void CheckRunIsTheOneAskedFor(RunState runState)
	{
		NetGameType netGameType = (_self.IsHost ? NetGameType.Host : NetGameType.Client);
		NetGameType type = RunManager.Instance.NetService.Type;
		if (type != netGameType)
		{
			throw new ScenarioFailureException($"{_self.Name} is in a run as {type}, not as {netGameType}.");
		}
		if (runState.Players.Count != _script.Peers.Count)
		{
			throw new ScenarioFailureException($"The run has {runState.Players.Count} players, and the script has {_script.Peers.Count}.");
		}
		foreach (ScenarioPeer peer in _script.Peers)
		{
			Player player = runState.GetPlayer(peer.NetId);
			if (player == null)
			{
				throw new ScenarioFailureException($"The run has no player {peer.NetId} for {peer.Name}.");
			}
			if (!player.Character.Id.Entry.Equals(peer.CharacterId, StringComparison.OrdinalIgnoreCase))
			{
				throw new ScenarioFailureException($"{peer.Name} is playing {player.Character.Id.Entry}, and the script asks for {peer.CharacterId}.");
			}
		}
		if (LocalContext.GetMe(runState)?.NetId != _self.NetId)
		{
			throw new ScenarioFailureException(_self.Name + " is not the local player of its own run.");
		}
		if (!RunManager.Instance.ChecksumTracker.IsEnabled)
		{
			throw new ScenarioFailureException("The checksum tracker is disabled, so the game would not notice a divergence.");
		}
	}

	private void ArmRunMonitors()
	{
		RunManager instance = RunManager.Instance;
		_expectedDepartures.Clear();
		_expectHostGone = false;
		_endTurnTurnNumber = null;
		_endTurnCombatId = null;
		_record = new ScenarioActionRecord(instance.ActionQueueSet, instance.ActionExecutor);
		_checksumTracker = instance.ChecksumTracker;
		_checksumTracker.StateDiverged += OnStateDiverged;
		_netService = instance.NetService;
		_netService.Disconnected += OnDisconnected;
		if (_netService is INetHostGameService netHostGameService)
		{
			netHostGameService.ClientDisconnected += OnClientDisconnected;
		}
		NDevConsole.Instance.NetCommandProcessed += OnNetCommandProcessed;
	}

	private void DisarmMonitors()
	{
		if (_faultMonitorArmed)
		{
			TaskHelper.UnobservedFault -= OnUnobservedFault;
			_faultMonitorArmed = false;
		}
		if (_errorLog != null)
		{
			Log.LogCallback -= _errorLog.OnGameLog;
			OS.RemoveLogger(_errorLog);
			_errorLog = null;
		}
		DisarmRunMonitors();
	}

	private void DisarmRunMonitors()
	{
		_record?.Dispose();
		_record = null;
		if (_checksumTracker != null)
		{
			_checksumTracker.StateDiverged -= OnStateDiverged;
			_checksumTracker = null;
		}
		if (_netService != null)
		{
			_netService.Disconnected -= OnDisconnected;
			if (_netService is INetHostGameService netHostGameService)
			{
				netHostGameService.ClientDisconnected -= OnClientDisconnected;
			}
			_netService = null;
			NDevConsole instanceOrNull = NDevConsole.InstanceOrNull;
			if (instanceOrNull != null)
			{
				instanceOrNull.NetCommandProcessed -= OnNetCommandProcessed;
			}
		}
	}

	private void OnStateDiverged(ulong peerId, NetFullCombatState remoteState)
	{
		Latch(PeerFailureKind.StateDivergence, $"State diverged from peer {peerId}. Both state dumps are in this peer's console log, under 'State divergence message received'.");
	}

	private void OnDisconnected(NetErrorInfo info)
	{
		if (_expectHostGone)
		{
			ScenarioLog.Info($"Disconnected as the script asked: {info.GetReason()}");
		}
		else
		{
			Latch(PeerFailureKind.Disconnected, $"Disconnected: {info.GetReason()} (not requested by the script).");
		}
	}

	private void OnClientDisconnected(ulong peerId, NetErrorInfo info)
	{
		if (_expectedDepartures.Remove(peerId))
		{
			ScenarioLog.Info($"Player {peerId} left as the script asked: {info.GetReason()}");
		}
		else
		{
			Latch(PeerFailureKind.Disconnected, $"Player {peerId} disconnected: {info.GetReason()} (not requested by the script).");
		}
	}

	private void OnUnobservedFault(Exception exception)
	{
		Latch(PeerFailureKind.UnobservedFault, "The game threw " + exception.GetType().Name + ": " + exception.Message);
	}

	private void OnNetCommandProcessed(string command, CmdResult result)
	{
		if (!result.success)
		{
			Latch(PeerFailureKind.CommandFailed, $"Console command '{command}' failed on {_self.Name}: {result.msg}");
		}
		else if (!string.IsNullOrWhiteSpace(result.msg))
		{
			ScenarioLog.Info("'" + command + "': " + result.msg);
		}
	}

	private void Latch(PeerFailureKind kind, string message)
	{
		LatchLoggedErrors();
		AddFailure(kind, message);
	}

	private void AddFailure(PeerFailureKind kind, string message)
	{
		string text = _doing + ": " + message;
		ScenarioLog.Error("Monitor: " + text);
		lock (_failures)
		{
			_failures.Add(new PeerFailure(kind, text));
		}
	}

	/// <summary>The failure to report out of everything the monitors have seen so far, or null.</summary>
	private PeerFailure? PickFailure()
	{
		LatchLoggedErrors();
		lock (_failures)
		{
			return PeerFailures.Pick(_failures);
		}
	}

	/// <summary>Moves what the error log monitor queued, possibly from another thread, into the failures.</summary>
	private void LatchLoggedErrors()
	{
		string failure;
		while (_errorLog != null && _errorLog.TryTake(out failure))
		{
			AddFailure(PeerFailureKind.UnobservedFault, failure);
		}
	}

	private void ThrowIfMonitorFailed()
	{
		PeerFailure? peerFailure = PickFailure();
		if (peerFailure.HasValue)
		{
			throw new ScenarioFailureException(peerFailure.Value.Message);
		}
	}

	/// <summary>
	/// The only way this runner waits: bounded by its own timeout, ended early by anything a monitor saw, and
	/// reported in the log while it is still going.
	/// </summary>
	private Task WaitAsync(Func<bool> condition, TimeSpan timeout, Func<string> timeoutMessage)
	{
		Stopwatch waited = Stopwatch.StartNew();
		TimeSpan nextReport = _progressInterval;
		return WaitHelper.Until(delegate
		{
			ThrowIfMonitorFailed();
			if (condition())
			{
				return true;
			}
			if (waited.Elapsed >= nextReport)
			{
				ScenarioLog.Info($"Waiting {waited.Elapsed.TotalSeconds:F0}s of {timeout.TotalSeconds:F0}s: {timeoutMessage()}");
				nextReport += _progressInterval;
			}
			return false;
		}, _cts.Token, timeout, timeoutMessage);
	}

	/// <summary>
	/// Waits for other peers to publish <paramref name="key" />. It has no bound of its own to race with theirs,
	/// see <see cref="F:MegaCrit.Sts2.Core.AutoSlay.Scenarios.MultiplayerScenarioRunner._peerBackstop" />.
	/// </summary>
	private Task WaitForPeersAsync(IReadOnlyCollection<string> peerNames, string key, string whatTheyAreDoing)
	{
		return WaitAsync(() => _sync.Missing(peerNames, key).Count == 0, _peerBackstop, () => $"Still waiting for {string.Join(", ", _sync.Missing(peerNames, key))} to {whatTheyAreDoing}.");
	}

	private IReadOnlyList<string> NamesOf(ScenarioPeerSet peers)
	{
		return peers.Indices.Select(ScenarioPeer.NameFor).ToList();
	}

	private async Task ExecuteAsync()
	{
		for (int step = 0; step < _script.Statements.Count; step++)
		{
			ScenarioStatement statement = _script.Statements[step];
			await ExecuteStepAsync(step.ToString(), statement);
			await CheckScreenInvariantsAsync($"Line {statement.LineNumber}");
		}
	}

	private async Task CheckScreenInvariantsAsync(string when)
	{
		if (_screenInvariants == null)
		{
			return;
		}
		try
		{
			await _screenInvariants.WaitForPendingCheckAsync();
			_screenInvariants.CheckNow(when);
			_screenInvariants.ThrowIfViolated();
		}
		catch (ScreenInvariantException ex)
		{
			throw new ScreenInvariantException(when + ": " + ex.Message);
		}
	}

	/// <param name="step">A name for this step that is the same on every peer and unique in the script.</param>
	/// <param name="statement">The statement to execute.</param>
	private async Task ExecuteStepAsync(string step, ScenarioStatement statement)
	{
		if (statement is ScenarioStatement.Together block)
		{
			await ExecuteTogetherAsync(step, block);
			return;
		}
		if (statement is ScenarioStatement.Reload)
		{
			ScenarioLog.Info($"Line {statement.LineNumber}: {"reload"}");
			await ExecuteReloadAsync(step, statement);
			return;
		}
		bool flag = statement.Owners.Contains(_self.Index);
		string text = Where(statement);
		_doing = $"During line {statement.LineNumber}";
		if (flag)
		{
			ScenarioLog.Info(text + ": " + Describe(statement));
		}
		ScenarioStatement scenarioStatement = statement;
		ScenarioStatement.ConsoleLine consoleLine = scenarioStatement as ScenarioStatement.ConsoleLine;
		if ((object)consoleLine == null)
		{
			if (scenarioStatement is ScenarioStatement.EndTurn)
			{
				await ExecuteActionStepAsync(step, statement, flag ? ((Func<IssuedRequest>)(() => IssueEndTurn(statement))) : null);
				return;
			}
			if (scenarioStatement is ScenarioStatement.ExpectInSync)
			{
				await ExecuteInSyncAsync(SyncKeys.Step(step), statement.Connected, text);
				return;
			}
			if (scenarioStatement is ScenarioStatement.Drop)
			{
				await ExecuteLeaveAsync(step, statement, crash: false);
				return;
			}
			if (scenarioStatement is ScenarioStatement.Crash)
			{
				await ExecuteLeaveAsync(step, statement, crash: true);
				return;
			}
			if (scenarioStatement is ScenarioStatement.Hold)
			{
				await ExecuteHoldAsync(step, statement, flag);
				return;
			}
			if (scenarioStatement is ScenarioStatement.Release)
			{
				await ExecuteReleaseAsync(step, statement, flag);
				return;
			}
		}
		else
		{
			if (IsNetworked(consoleLine))
			{
				await ExecuteActionStepAsync(step, statement, flag ? ((Func<IssuedRequest>)(() => IssueConsoleLine(consoleLine))) : null);
				return;
			}
			ScenarioStatement.ConsoleLine line = consoleLine;
			if (IsLocalActionCommand(line))
			{
				await ExecuteActionStepAsync(step, statement, flag ? ((Func<IssuedRequest>)(() => IssueLocalActionCommand(line))) : null);
				return;
			}
		}
		await ExecuteLocalStepAsync(step, statement, flag);
	}

	/// <summary>
	/// Starts every line of the block at once and finishes when all of them have. The lines are ordinary steps;
	/// only the order between them is given up.
	/// </summary>
	private async Task ExecuteTogetherAsync(string step, ScenarioStatement.Together block)
	{
		List<Task> list = new List<Task>();
		for (int i = 0; i < block.Lines.Count; i++)
		{
			list.Add(ExecuteStepAsync($"{step}.{i}", block.Lines[i]));
		}
		List<Task> pending = list.ToList();
		try
		{
			while (pending.Count > 0)
			{
				Task task = await Task.WhenAny(pending);
				pending.Remove(task);
				await task;
			}
		}
		finally
		{
			foreach (Task item in pending)
			{
				item.ContinueWith((Task t) => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
			}
		}
	}

	private string Where(ScenarioStatement statement)
	{
		return $"Line {statement.LineNumber} ({statement.Owners})";
	}

	private static string Describe(ScenarioStatement statement)
	{
		if (!(statement is ScenarioStatement.ConsoleLine consoleLine))
		{
			if (!(statement is ScenarioStatement.EndTurn))
			{
				if (!(statement is ScenarioStatement.WaitForCondition waitForCondition))
				{
					if (!(statement is ScenarioStatement.WaitForDuration waitForDuration))
					{
						if (!(statement is ScenarioStatement.ExpectInSync))
						{
							if (!(statement is ScenarioStatement.Together))
							{
								if (!(statement is ScenarioStatement.Drop))
								{
									if (!(statement is ScenarioStatement.Crash))
									{
										if (!(statement is ScenarioStatement.Hold))
										{
											if (!(statement is ScenarioStatement.Release))
											{
												if (!(statement is ScenarioStatement.Reload))
												{
													if (statement is ScenarioStatement.WaitForPeerLeft waitForPeerLeft)
													{
														return $"{"wait"} {"peer-left"} {ScenarioPeer.NameFor(waitForPeerLeft.PeerIndex)}";
													}
													return statement.GetType().Name;
												}
												return "reload";
											}
											return "release";
										}
										return "hold";
									}
									return "crash";
								}
								return "drop";
							}
							return "together";
						}
						return "expect in-sync";
					}
					return $"{"wait"} {waitForDuration.Seconds}";
				}
				return "wait " + ScenarioConditions.For(waitForCondition.Condition).Name;
			}
			return "endturn";
		}
		return consoleLine.Text;
	}

	/// <summary>
	/// A line that only its owners do anything for. Everyone else waits for them, so the next line starts on every
	/// peer after this one has finished on all of its owners.
	/// </summary>
	private async Task ExecuteLocalStepAsync(string step, ScenarioStatement statement, bool isMine)
	{
		string key = SyncKeys.Step(step);
		if (isMine)
		{
			if (statement is ScenarioStatement.WaitForCondition statement2)
			{
				await ExecuteWaitForConditionAsync(statement2);
			}
			else if (statement is ScenarioStatement.WaitForDuration statement3)
			{
				await ExecuteWaitForDurationAsync(statement3);
			}
			else if (statement is ScenarioStatement.ConsoleLine line)
			{
				await ExecuteLocalConsoleLineAsync(line);
			}
			else
			{
				if (!(statement is ScenarioStatement.WaitForPeerLeft statement4))
				{
					throw new ScenarioFailureException(Where(statement) + ": " + statement.GetType().Name + " cannot run in a multiplayer script.");
				}
				await ExecuteWaitForPeerLeftAsync(statement4);
			}
			_sync.Publish(key);
		}
		await WaitForPeersAsync(NamesOf(statement.Owners), key, $"finish line {statement.LineNumber}");
	}

	/// <summary>
	/// A line that sends a game action. Each owner requests its action and says which action id it became. Every
	/// connected peer then waits until its own copy of each of those actions has executed, so when this returns the
	/// line has taken effect everywhere and the next line cannot overtake it.
	/// </summary>
	private async Task ExecuteActionStepAsync(string step, ScenarioStatement statement, Func<IssuedRequest>? prepare)
	{
		string actionKey = SyncKeys.StepAction(step);
		string doneKey = SyncKeys.Step(step);
		string where = Where(statement);
		ScenarioPeerSet executing = new ScenarioPeerSet(statement.Connected.Mask & ~statement.Held.Mask);
		IReadOnlyList<string> owners = NamesOf(statement.Owners);
		if (!statement.Connected.Contains(_self.Index))
		{
			await WaitForPeersAsync(NamesOf(executing), doneKey, $"execute line {statement.LineNumber}");
			return;
		}
		if (statement.Held.Contains(_self.Index))
		{
			await WaitForPeersAsync(owners, actionKey, $"send the action for line {statement.LineNumber}");
			foreach (string item in owners)
			{
				_owedActions.Add((item, uint.Parse(_sync.Read(item, actionKey)), where));
			}
			await WaitForPeersAsync(NamesOf(executing), doneKey, $"execute line {statement.LineNumber}");
			return;
		}
		ScenarioActionRecord record = _record ?? throw new ScenarioFailureException(where + ": there is no run to act in.");
		if (prepare != null)
		{
			await WaitAsync(IsLocallyQuiet, _quietTimeout, () => where + ": this peer never went quiet enough to act");
			IssuedRequest issuedRequest = prepare();
			record.ExpectIssue(issuedRequest.IsMine);
			issuedRequest.Send();
			await WaitAsync(() => record.Issued != null, _stepTimeout, () => where + ": the action was requested but never enqueued. It may be waiting for this player's turn.");
			_sync.Publish(actionKey, record.Issued.Id.Value.ToString());
		}
		await WaitForPeersAsync(owners, actionKey, $"send the action for line {statement.LineNumber}");
		foreach (string owner in owners)
		{
			uint actionId = uint.Parse(_sync.Read(owner, actionKey));
			await WaitAsync(() => HasExecuted(record, actionId, owner, where), _stepTimeout, () => $"{where}: action {actionId} from {owner} ({record.Describe(actionId)}) never executed on {_self.Name}.");
		}
		_sync.Publish(doneKey);
		await WaitForPeersAsync(NamesOf(executing), doneKey, $"execute line {statement.LineNumber}");
	}

	private bool HasExecuted(ScenarioActionRecord record, uint actionId, string owner, string where)
	{
		return record.OutcomeOf(actionId) switch
		{
			ScenarioActionOutcome.Executed => true, 
			ScenarioActionOutcome.Cancelled => throw new ScenarioFailureException($"{where}: the game cancelled the action from {owner} on {_self.Name} ({record.Describe(actionId)}). " + "It does that to an action it can no longer run: one still queued when the turn or the combat ends, or one whose card, potion or target is no longer valid."), 
			_ => false, 
		};
	}

	private bool IsNetworked(ScenarioStatement.ConsoleLine line)
	{
		string item = line.Text.Split(' ')[0];
		return !_localOnlyCommands.Contains(item);
	}

	private static bool IsLocalActionCommand(ScenarioStatement.ConsoleLine line)
	{
		return _localActionCommands.ContainsKey(line.Text.Split(' ')[0]);
	}

	/// <summary>
	/// Runs a command such as `play` on this machine. The command makes the same request the hand or the potion
	/// belt makes, and that request is the action the peers wait for.
	/// </summary>
	private IssuedRequest IssueLocalActionCommand(ScenarioStatement.ConsoleLine line)
	{
		string where = Where(line);
		Func<GameAction, bool> isRightKind = _localActionCommands[line.Text.Split(' ')[0]];
		Player player = LocalPlayerOrFail(line);
		ulong netId = player.NetId;
		string text = line.Text;
		return new IssuedRequest((GameAction action) => isRightKind(action) && action.OwnerId == netId, delegate
		{
			CmdResult cmdResult = _console.ProcessNetCommand(player, text);
			if (!cmdResult.success)
			{
				throw new ScenarioFailureException($"{where}: '{text}' failed: {cmdResult.msg}");
			}
		});
	}

	/// <summary>Requests a networked console command the way the dev console does, and says how to recognise it.</summary>
	private IssuedRequest IssueConsoleLine(ScenarioStatement.ConsoleLine line)
	{
		string text = line.Text.Split(' ')[0];
		if (!_commandNames.Contains(text))
		{
			throw new ScenarioFailureException(Where(line) + ": the command '" + text + "' does not exist.");
		}
		Player player = LocalPlayerOrFail(line);
		ulong netId = player.NetId;
		string text2 = line.Text;
		return new IssuedRequest((GameAction action) => action is ConsoleCmdGameAction consoleCmdGameAction && consoleCmdGameAction.OwnerId == netId && consoleCmdGameAction.Cmd == text2, delegate
		{
			RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new ConsoleCmdGameAction(player, text2, CombatManager.Instance.IsInProgress));
		});
	}

	/// <summary>Ends the local player's turn with the same enqueue the end turn button makes.</summary>
	private IssuedRequest IssueEndTurn(ScenarioStatement statement)
	{
		string text = Where(statement);
		Player player = LocalPlayerOrFail(statement);
		if (!CombatManager.Instance.IsInProgress || player.PlayerCombatState == null)
		{
			throw new ScenarioFailureException(text + ": 'endturn' needs combat in progress.");
		}
		if (CombatManager.Instance.IsPlayerReadyToEndTurn(player))
		{
			throw new ScenarioFailureException(text + ": 'endturn' ran while this player had already ended the turn.");
		}
		if (player.PlayerCombatState.Phase != PlayerTurnPhase.Play)
		{
			throw new ScenarioFailureException($"{text}: '{"endturn"}' needs this player's play phase, but the phase is {player.PlayerCombatState.Phase}. " + "Put a 'wait combat-started' or 'wait turn-started' before it.");
		}
		NPlayerHand instance = NPlayerHand.Instance;
		if (instance != null && (instance.InCardPlay || instance.CurrentMode != NPlayerHand.Mode.Play))
		{
			throw new ScenarioFailureException($"{text}: '{"endturn"}' cannot end the turn while the hand is busy (InCardPlay={instance.InCardPlay}, mode={instance.CurrentMode}).");
		}
		int turnNumber = player.PlayerCombatState.TurnNumber;
		ulong netId = player.NetId;
		_endTurnTurnNumber = turnNumber;
		_endTurnCombatId = CombatManager.Instance.CurrentCombatId;
		return new IssuedRequest((GameAction action) => action is EndPlayerTurnAction && action.OwnerId == netId, delegate
		{
			RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, turnNumber));
		});
	}

	private Player LocalPlayerOrFail(ScenarioStatement statement)
	{
		return LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState()) ?? throw new ScenarioFailureException(Where(statement) + ": there is no local player to act as.");
	}

	/// <summary>
	/// True when nothing is in flight on this peer: no queued or running action, and not in the enemy's turn.
	/// </summary>
	private static bool IsLocallyQuiet()
	{
		RunManager instance = RunManager.Instance;
		if (instance.DebugOnlyGetState() == null)
		{
			return false;
		}
		if (!instance.ActionQueueSet.IsEmpty || instance.ActionExecutor.IsRunning)
		{
			return false;
		}
		if (CombatManager.Instance.IsInProgress)
		{
			CombatState? combatState = CombatManager.Instance.DebugOnlyGetState();
			if (combatState == null)
			{
				return true;
			}
			return combatState.CurrentSide != CombatSide.Enemy;
		}
		return true;
	}

	/// <summary>A console command that is allowed to run on this machine only, such as a screenshot.</summary>
	private async Task ExecuteLocalConsoleLineAsync(ScenarioStatement.ConsoleLine line)
	{
		string text = Where(line);
		CmdResult cmdResult = _console.ProcessNetCommand(LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState()), line.Text);
		if (!cmdResult.success)
		{
			throw new ScenarioFailureException($"{text}: '{line.Text}' failed: {cmdResult.msg}");
		}
		if (!string.IsNullOrWhiteSpace(cmdResult.msg))
		{
			ScenarioLog.Info(text + ": " + cmdResult.msg);
		}
		if (cmdResult.task != null)
		{
			await WaitHelper.ForTask(cmdResult.task, _cts.Token, _stepTimeout, text + ": '" + line.Text + "' did not complete.");
		}
	}

	private async Task ExecuteWaitForConditionAsync(ScenarioStatement.WaitForCondition statement)
	{
		ScenarioConditionDescriptor descriptor = ScenarioConditions.For(statement.Condition);
		string where = Where(statement);
		Func<bool> condition;
		switch (statement.Condition)
		{
		case ScenarioWaitCondition.CombatStarted:
			condition = delegate
			{
				if (CombatManager.Instance.IsInProgress)
				{
					PlayerCombatState playerCombatState = LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState())?.PlayerCombatState;
					if (playerCombatState != null)
					{
						return playerCombatState.Phase == PlayerTurnPhase.Play;
					}
					return false;
				}
				return false;
			};
			break;
		case ScenarioWaitCondition.TurnStarted:
		{
			Player player = LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState());
			int baseline = ((_endTurnCombatId == CombatManager.Instance.CurrentCombatId) ? _endTurnTurnNumber : ((int?)null)) ?? (player?.PlayerCombatState?.TurnNumber).GetValueOrDefault();
			condition = delegate
			{
				if (!CombatManager.Instance.IsInProgress)
				{
					throw new ScenarioFailureException(where + ": combat ended while waiting for the next turn.");
				}
				PlayerCombatState playerCombatState = player?.PlayerCombatState;
				return playerCombatState != null && playerCombatState.Phase == PlayerTurnPhase.Play && playerCombatState.TurnNumber > baseline;
			};
			break;
		}
		default:
			throw new ScenarioFailureException($"{where}: no predicate for wait condition {statement.Condition}.");
		}
		await WaitAsync(condition, descriptor.Timeout, () => $"{where}: {descriptor.FailureMessage} on {_self.Name}.");
		if (statement.Condition == ScenarioWaitCondition.TurnStarted)
		{
			_endTurnTurnNumber = null;
			_endTurnCombatId = null;
		}
	}

	private async Task ExecuteWaitForDurationAsync(ScenarioStatement.WaitForDuration statement)
	{
		DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(statement.Seconds);
		while (DateTime.UtcNow < end)
		{
			ThrowIfMonitorFailed();
			TimeSpan timeSpan = end - DateTime.UtcNow;
			TimeSpan timeSpan2 = ((timeSpan < TimeSpan.FromSeconds(1L)) ? timeSpan : TimeSpan.FromSeconds(1L));
			if (timeSpan2 > TimeSpan.Zero)
			{
				await Task.Delay(timeSpan2, _cts.Token);
			}
		}
	}

	/// <summary>
	/// One peer leaves the run, cleanly or by its process ending. The peers that stay say they expect it before it
	/// goes, because the peer that leaves and the peers that watch reach this line at slightly different moments,
	/// and a disconnect seen before it was expected would fail the run.
	/// </summary>
	/// <param name="step">The step's name in the sync keys.</param>
	/// <param name="statement">The drop or crash statement.</param>
	/// <param name="crash">End the owner's process with no disconnect, instead of leaving the way a player does.</param>
	private async Task ExecuteLeaveAsync(string step, ScenarioStatement statement, bool crash)
	{
		string where = Where(statement);
		int num = statement.Owners.Indices.First();
		ScenarioPeer owner = _script.Peers[num];
		bool isMine = num == _self.Index;
		bool wasConnected = statement.Connected.Contains(_self.Index);
		IReadOnlyList<string> others = NamesOf(statement.Connected.Without(num));
		string doneKey = SyncKeys.Step(step);
		TimeSpan noticeTimeout = (crash ? (_menuStartTimeout + _transportNoticeTimeout) : _menuStartTimeout);
		if (statement.Connected.Count >= 2)
		{
			await ExecuteInSyncAsync(SyncKeys.StepPhase(step, "sync"), statement.Connected, where);
		}
		if (isMine)
		{
			await WaitForPeersAsync(others, SyncKeys.StepPhase(step, "expecting"), "expect " + owner.Name + " to leave");
			if (crash)
			{
				CrashNow(where, doneKey);
				return;
			}
			await LeaveRunAsync(where);
			_sync.Publish(doneKey);
		}
		else if (wasConnected)
		{
			if (owner.IsHost)
			{
				_expectHostGone = true;
				_sync.Publish(SyncKeys.StepPhase(step, "expecting"));
				await WaitForPeersAsync(new global::_003C_003Ez__ReadOnlySingleElementList<string>(owner.Name), doneKey, $"leave the run on line {statement.LineNumber}");
				await ReachMainMenuAsync(where, noticeTimeout);
				_sync.Publish(SyncKeys.StepPhase(step, "at-menu"));
			}
			else
			{
				_expectedDepartures.Add(owner.NetId);
				_sync.Publish(SyncKeys.StepPhase(step, "expecting"));
			}
		}
		await WaitForPeersAsync(new global::_003C_003Ez__ReadOnlySingleElementList<string>(owner.Name), doneKey, $"leave the run on line {statement.LineNumber}");
		if (owner.IsHost)
		{
			await WaitForPeersAsync(others, SyncKeys.StepPhase(step, "at-menu"), "return to the main menu");
		}
	}

	/// <summary>
	/// Ends this process on the spot. Everything this peer owes the script is written first: its verdict, because
	/// it has done all it was asked to, and the step marker the other peers are waiting on.
	/// </summary>
	private void CrashNow(string where, string doneKey)
	{
		ScenarioLog.Info(where + ": ending this process with no disconnect");
		ScenarioLog.Completed(_scenarioName);
		ScenarioLog.CloseLogFile();
		_sync.Publish(doneKey);
		Process.GetCurrentProcess().Kill();
	}

	/// <summary>
	/// Leaves the run the way the pause menu does: a client disconnects, the host returns to the menu. Both end on
	/// the main menu with the process still running.
	/// </summary>
	private async Task LeaveRunAsync(string where)
	{
		DisarmRunMonitors();
		if (_self.IsHost)
		{
			ScenarioLog.Info(where + ": returning to the main menu, which ends the session for every client");
			await ScenarioShell.WithTimeout(NGame.Instance.ReturnToMainMenu(), _menuStartTimeout, "Returning to the main menu");
		}
		else
		{
			ScenarioLog.Info(where + ": disconnecting from the host");
			RunManager.Instance.NetService.Disconnect(NetError.Quit);
		}
		await ReachMainMenuAsync(where);
	}

	/// <summary>
	/// Waits until this peer is back on the main menu with no run, then clears the popup a lost connection leaves
	/// there, which would otherwise sit in front of the next lobby.
	/// </summary>
	private async Task ReachMainMenuAsync(string where, TimeSpan? timeout = null)
	{
		await WaitAsync(delegate
		{
			NMainMenu? mainMenu = NGame.Instance.MainMenu;
			return mainMenu != null && mainMenu.IsVisibleInTree() && RunManager.Instance.DebugOnlyGetState() == null;
		}, timeout ?? _menuStartTimeout, () => where + ": " + _self.Name + " never got back to the main menu");
		DisarmRunMonitors();
		await Task.Delay(TimeSpan.FromMilliseconds(500L, 0L), _cts.Token);
		NModalContainer.Instance?.Clear();
	}

	private async Task ExecuteWaitForPeerLeftAsync(ScenarioStatement.WaitForPeerLeft statement)
	{
		ScenarioPeer target = _script.Peers[statement.PeerIndex];
		ulong netId = target.NetId;
		await WaitAsync(() => RunManager.Instance.RunLobby?.Players.All((RunLobbyPlayer p) => p.id != netId) ?? false, _transportNoticeTimeout, () => $"{Where(statement)}: {_self.Name} still lists {target.Name} as connected.");
	}

	/// <summary>
	/// Ends the session and starts it again from the host's save: the host returns to the menu, every peer ends up
	/// on its own menu, and then they walk the lobby again with the load screen in place of character select.
	/// </summary>
	/// <remarks>
	/// The run comes back as it was last saved, not as it is at this line. The game saves when a room is entered by
	/// travelling, after a won combat and after a finished Ancient event.
	/// </remarks>
	private async Task ExecuteReloadAsync(string step, ScenarioStatement statement)
	{
		string where = $"Line {statement.LineNumber}";
		_doing = $"During line {statement.LineNumber}";
		bool wasConnected = statement.Connected.Contains(_self.Index);
		bool hostInRun = statement.Connected.Contains(0);
		if (statement.Connected.Count >= 2)
		{
			await ExecuteInSyncAsync(SyncKeys.StepPhase(step, "sync"), statement.Connected, where);
		}
		if (_self.IsHost)
		{
			if (!SaveManager.Instance.HasMultiplayerRunSave)
			{
				throw new ScenarioFailureException(where + ": The host has no multiplayer save to reload. The game saves at points of its own choosing (a room entered by travelling, a won combat, a finished Ancient event), and a debug jump such as 'fight' is not one of them. Winning a combat is the short way to get a save.");
			}
			if (hostInRun)
			{
				IReadOnlyList<string> peerNames = NamesOf(statement.Connected.Without(0));
				await WaitForPeersAsync(peerNames, SyncKeys.StepPhase(step, "expecting"), "expect the host to leave");
				await LeaveRunAsync(where);
			}
		}
		else if (wasConnected)
		{
			_expectHostGone = true;
			_sync.Publish(SyncKeys.StepPhase(step, "expecting"));
			await WaitForPeersAsync(new global::_003C_003Ez__ReadOnlySingleElementList<string>(HostName), SyncKeys.StepPhase(step, "at-menu"), "leave the run and reach its menu");
		}
		await ReachMainMenuAsync(where);
		_sync.Publish(SyncKeys.StepPhase(step, "at-menu"));
		await WaitForPeersAsync(NamesOf(statement.Owners), SyncKeys.StepPhase(step, "at-menu"), "return to the main menu");
		await StartRunAsync(step, fromSave: true);
	}

	/// <summary>
	/// The owner stops taking in game messages, with the switch the lobbies use while a run loads. Heartbeats still
	/// pass, so the connection stays up, and everything else queues in arrival order.
	/// </summary>
	private async Task ExecuteHoldAsync(string step, ScenarioStatement statement, bool isMine)
	{
		string doneKey = SyncKeys.Step(step);
		if (isMine)
		{
			await WaitAsync(IsLocallyQuiet, _quietTimeout, () => Where(statement) + ": this peer never went quiet enough to hold");
			_owedActions.Clear();
			RunManager.Instance.NetService.SetBufferMessages(bufferMessages: true);
			_sync.Publish(doneKey);
		}
		await WaitForPeersAsync(NamesOf(statement.Owners), doneKey, $"hold on line {statement.LineNumber}");
	}

	/// <summary>
	/// The owner takes in everything that queued up, back to back, and then has to get through every action the
	/// others sent in the meantime. This is the point of holding: on this peer those actions run with no gap between
	/// them, so one can start before the follow-up work of the one before it has finished.
	/// </summary>
	private async Task ExecuteReleaseAsync(string step, ScenarioStatement statement, bool isMine)
	{
		string doneKey = SyncKeys.Step(step);
		string where = Where(statement);
		if (isMine)
		{
			ScenarioActionRecord record = _record ?? throw new ScenarioFailureException(where + ": there is no run to release into.");
			ScenarioLog.Info($"{where}: releasing {_owedActions.Count} held action(s)");
			RunManager.Instance.NetService.SetBufferMessages(bufferMessages: false);
			foreach (var owedAction in _owedActions)
			{
				var (owner, actionId, sentOn) = owedAction;
				await WaitAsync(() => HasExecuted(record, actionId, owner, where + ", releasing the action of " + sentOn), _stepTimeout, () => $"{where}: action {actionId} from {owner}, sent on {sentOn} ({record.Describe(actionId)}), never executed on {_self.Name} after the release.");
			}
			_owedActions.Clear();
			_sync.Publish(doneKey);
		}
		await WaitForPeersAsync(NamesOf(statement.Owners), doneKey, $"release on line {statement.LineNumber}");
	}

	/// <summary>
	/// Fails unless every peer in <paramref name="peers" /> is at the same place in the action stream and holds the
	/// same run state. Peers first agree on where they are, because comparing a peer that has run one action more
	/// would report a divergence that is only a delay, and a peer that never catches up is a different bug from two
	/// peers that disagree at the same place.
	/// </summary>
	/// <remarks>
	/// Every peer decides from the same published entries, so they all pass or all fail on the same round.
	/// </remarks>
	private async Task ExecuteInSyncAsync(string keyPrefix, ScenarioPeerSet peers, string where)
	{
		IReadOnlyList<string> names = NamesOf(peers);
		if (peers.Contains(_self.Index))
		{
			int mismatchRounds = 0;
			int round = 0;
			StateSnapshot snapshot;
			while (true)
			{
				await WaitAsync(IsLocallyQuiet, _quietTimeout, () => where + ": this peer never went quiet enough to compare");
				snapshot = TakeSnapshot();
				string roundKey = SyncKeys.SyncRound(keyPrefix, round);
				_sync.Publish(roundKey, snapshot.Position + " " + snapshot.Hash);
				await WaitForPeersAsync(names, roundKey, "compare state");
				Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>();
				foreach (string item in names)
				{
					string[] array = _sync.Read(item, roundKey).Split(' ');
					dictionary[item] = (array[0], array[1]);
				}
				bool flag = dictionary.Values.Select<(string, string), string>(((string position, string hash) v) => v.position).Distinct().Count() == 1;
				bool flag2 = dictionary.Values.Select<(string, string), string>(((string position, string hash) v) => v.hash).Distinct().Count() == 1;
				if (flag && flag2)
				{
					break;
				}
				if (flag)
				{
					mismatchRounds++;
					if (mismatchRounds >= 10)
					{
						ScenarioLog.Error($"{where}: state on {_self.Name} at {snapshot.Position}:\n{snapshot.Dump}");
						throw new ScenarioFailureException($"{where}: peers are at the same place ({snapshot.Position}) with different state: {string.Join(", ", dictionary.Select<KeyValuePair<string, (string, string)>, string>((KeyValuePair<string, (string position, string hash)> p) => p.Key + "=" + p.Value.hash))}. Each peer's log has its state dump.");
					}
				}
				else
				{
					mismatchRounds = 0;
				}
				if (round >= 100)
				{
					throw new ScenarioFailureException(where + ": peers never reached the same place (next action id/next checksum id): " + string.Join(", ", dictionary.Select<KeyValuePair<string, (string, string)>, string>((KeyValuePair<string, (string position, string hash)> p) => p.Key + " at " + p.Value.position)) + ".");
				}
				await Task.Delay(_syncRoundInterval, _cts.Token);
				round++;
			}
			ScenarioLog.Info($"{where}: in sync at {snapshot.Position}, state {snapshot.Hash}");
			_sync.Publish(keyPrefix);
		}
		await WaitForPeersAsync(names, keyPrefix, "finish comparing state");
	}

	/// <summary>
	/// Where this peer is and a hash of what it holds. Reads only: it must use the checksum function that hashes a
	/// state it is given. The tracker's other entry point records a checksum and, on a client, sends it to the
	/// host, which would itself put the peers out of step.
	/// </summary>
	private static StateSnapshot TakeSnapshot()
	{
		RunManager instance = RunManager.Instance;
		RunState runState = instance.DebugOnlyGetState();
		NetFullCombatState netFullCombatState = NetFullCombatState.FromRun(runState, null);
		uint value = instance.ChecksumTracker.GenerateChecksum(netFullCombatState);
		StringBuilder stringBuilder = new StringBuilder();
		foreach (Player item in runState.Players.OrderBy((Player p) => p.NetId))
		{
			stringBuilder.Append(item.NetId).Append(": hp ").Append(item.Creature.CurrentHp)
				.Append('/')
				.Append(item.Creature.MaxHp)
				.Append(" deck ");
			foreach (CardModel card in item.Deck.Cards)
			{
				stringBuilder.Append(card.Id).Append('+').Append(card.CurrentUpgradeLevel)
					.Append(' ');
			}
			stringBuilder.Append('\n');
		}
		string text = stringBuilder.ToString();
		uint value2 = XxHash32.HashToUInt32(Encoding.UTF8.GetBytes(text));
		string position = $"{instance.ActionQueueSet.NextActionId}/{instance.ChecksumTracker.NextId}";
		return new StateSnapshot(position, $"{value:X8}-{value2:X8}", $"{netFullCombatState}\n{text}");
	}

	/// <summary>
	/// The end of the script: one last comparison, then every peer stops watching for disconnects before any peer
	/// is allowed to quit. Otherwise the first to quit would fail the others.
	/// </summary>
	private async Task FinishAsync()
	{
		_doing = "At the end of the script";
		if (_script.ConnectedAtEnd.Count >= 2)
		{
			await ExecuteInSyncAsync("final-sync", _script.ConnectedAtEnd, "End of the script");
		}
		ThrowIfMonitorFailed();
		DisarmMonitors();
		_sync.Publish("end");
		await WaitForPeersAsync(NamesOf(_script.AliveAtEnd), "end", "reach the end of the script");
	}
}
