using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// A parsed scenario: an ordered, validated statement list. Node-free and singleton-free on
/// purpose, so it is testable without a running game.
/// </summary>
public sealed class ScenarioScript
{
	/// <summary>
	/// What is known while parsing: where the script is (menu or run), who plays, and who is still connected.
	/// </summary>
	private sealed class ParseState
	{
		public List<ScenarioStatement> Statements { get; } = new List<ScenarioStatement>();

		public List<ScenarioPeer> Peers { get; } = new List<ScenarioPeer>();

		public bool StartsOnMenu { get; set; }

		/// <summary>
		/// Whether the line being parsed runs on the main menu. Directives that need a run are rejected there, at
		/// parse time. Console lines are not checked: one that needs a run fails when it executes.
		/// </summary>
		public bool OnMenu { get; set; }

		/// <summary>The peers the line being parsed belongs to. Empty in a singleplayer script.</summary>
		public ScenarioPeerSet Owners { get; set; }

		/// <summary>The peers connected to each other at the line being parsed.</summary>
		public ScenarioPeerSet Connected { get; set; }

		/// <summary>The peers whose process is still running: connected, or waiting on the main menu after a drop.</summary>
		public ScenarioPeerSet Alive { get; set; }

		/// <summary>True when the line being parsed was addressed to `all:`.</summary>
		public bool AddressedToAll { get; set; }

		/// <summary>The peers holding back incoming messages at the line being parsed. At most one.</summary>
		public ScenarioPeerSet Held { get; set; }

		/// <summary>The line the current hold started on.</summary>
		public int HeldSinceLine { get; set; }

		public bool IsMultiplayer => Peers.Count > 0;

		/// <summary>True once any statement or header has been parsed.</summary>
		public bool HasContent
		{
			get
			{
				if (!StartsOnMenu && !IsMultiplayer)
				{
					return Statements.Count > 0;
				}
				return true;
			}
		}

		/// <summary>The lines of the `together` block being parsed, or null outside one.</summary>
		public List<ScenarioStatement>? OpenBlock { get; set; }

		/// <summary>The line the open `together` block started on.</summary>
		public int OpenBlockLine { get; set; }

		public void Add(ScenarioStatement statement)
		{
			(OpenBlock ?? Statements).Add(statement with
			{
				Owners = Owners,
				Connected = Connected,
				Held = Held
			});
		}
	}

	/// <summary>Parses one directive line. Returns the failure, or null when the line was accepted.</summary>
	private delegate ScenarioParseResult? DirectiveParser(ParseState state, int lineNumber, string[] tokens);

	/// <summary>
	/// The longest a single `wait &lt;seconds&gt;` may block. Anything longer is a hang, not a wait.
	/// </summary>
	/// <remarks>
	/// Under run_scenario.py's 360s kill, which skips the runner's `finally` and so writes no
	/// sentinel. Bounds one statement, not the script: several long waits can still outlast it.
	/// </remarks>
	private const float _maxWaitSeconds = 120f;

	/// <summary>
	/// One parser per directive name. A name in <see cref="F:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioDirectives.all" /> with no entry here, or an entry
	/// here that is not in that set, is a configuration error: the set is what the console collision check covers.
	/// </summary>
	private static readonly IReadOnlyDictionary<string, DirectiveParser> _directiveParsers = new Dictionary<string, DirectiveParser>(StringComparer.OrdinalIgnoreCase)
	{
		["wait"] = ParseWait,
		["endturn"] = ParseEndTurn,
		["menu"] = ParseMenu,
		["start-run"] = ParseStartRun,
		["press"] = ParsePress,
		["expect"] = ParseExpect,
		["players"] = ParsePlayers,
		["together"] = ParseTogether,
		["end"] = ParseEnd,
		["drop"] = ParseDrop,
		["crash"] = ParseCrash,
		["hold"] = ParseHold,
		["release"] = ParseRelease,
		["reload"] = ParseReload
	};

	/// <summary>
	/// The statements to execute, in file order. Comments and blank lines are already gone.
	/// </summary>
	public IReadOnlyList<ScenarioStatement> Statements { get; }

	/// <summary>
	/// True when the script opened with `menu`: the runner boots to the main menu, and the statements up to a
	/// `start-run` (or all of them, if there is none) run there. False keeps the original behaviour, a run started
	/// before the first statement.
	/// </summary>
	public bool StartsOnMenu { get; }

	/// <summary>
	/// The players of a multiplayer script, host first. Empty for a singleplayer script.
	/// </summary>
	public IReadOnlyList<ScenarioPeer> Peers { get; }

	public bool IsMultiplayer => Peers.Count > 0;

	/// <summary>
	/// The peers still connected to each other after the last statement. Empty for a singleplayer script.
	/// </summary>
	public ScenarioPeerSet ConnectedAtEnd { get; }

	/// <summary>
	/// The peers whose process is still running after the last statement: every peer the script did not crash.
	/// Empty for a singleplayer script.
	/// </summary>
	public ScenarioPeerSet AliveAtEnd { get; }

	private ScenarioScript(IReadOnlyList<ScenarioStatement> statements, bool startsOnMenu, IReadOnlyList<ScenarioPeer> peers, ScenarioPeerSet connectedAtEnd, ScenarioPeerSet aliveAtEnd)
	{
		Statements = statements;
		StartsOnMenu = startsOnMenu;
		Peers = peers;
		ConnectedAtEnd = connectedAtEnd;
		AliveAtEnd = aliveAtEnd;
	}

	/// <summary>
	/// Reads and parses a scenario file. Fails before any game state is touched.
	/// </summary>
	public static ScenarioParseResult ParseFile(string path, IReadOnlySet<string> reservedNames, IReadOnlySet<string>? localOnlyCommands = null)
	{
		using FileAccess fileAccess = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (fileAccess == null)
		{
			return new ScenarioParseResult.FileError(path, FileAccess.GetOpenError().ToString());
		}
		string asText = fileAccess.GetAsText();
		Error error = fileAccess.GetError();
		if (error != Error.Ok)
		{
			return new ScenarioParseResult.FileError(path, error.ToString());
		}
		return Parse(asText.Split('\n'), reservedNames, localOnlyCommands);
	}

	/// <summary>
	/// Parses scenario lines. <paramref name="reservedNames" /> is the registered console command
	/// set; a directive that shadows one is a configuration error rather than a silent shadow.
	/// </summary>
	/// <param name="lines">The script, one line per entry.</param>
	/// <param name="reservedNames">Every registered console command name.</param>
	/// <param name="localOnlyCommands">
	/// The console commands that are not networked. A multiplayer script may only use the ones in
	/// <see cref="F:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioDirectives.localCommandsAllowedInMultiplayer" />. Null skips the check, which is only
	/// right where there is no console registry to ask.
	/// </param>
	public static ScenarioParseResult Parse(IEnumerable<string> lines, IReadOnlySet<string> reservedNames, IReadOnlySet<string>? localOnlyCommands = null)
	{
		IReadOnlyList<string> readOnlyList = ScenarioDirectives.FindCollisions(reservedNames);
		if (readOnlyList.Count > 0)
		{
			return new ScenarioParseResult.ConfigurationError("Directives shadow registered console commands: " + string.Join(", ", readOnlyList));
		}
		foreach (string item in ScenarioDirectives.all)
		{
			if (!_directiveParsers.ContainsKey(item))
			{
				return new ScenarioParseResult.ConfigurationError("Directive '" + item + "' is in ScenarioDirectives.all but has no parse branch.");
			}
		}
		foreach (string key2 in _directiveParsers.Keys)
		{
			if (!ScenarioDirectives.all.Contains(key2))
			{
				return new ScenarioParseResult.ConfigurationError("Directive '" + key2 + "' has a parse branch but is not in ScenarioDirectives.all, so nothing checks it against the console commands.");
			}
		}
		ParseState parseState = new ParseState();
		int num = 0;
		foreach (string line in lines)
		{
			num++;
			string text = StripComment(line.Trim()).TrimEnd();
			if (text.Length == 0)
			{
				continue;
			}
			string[] tokens = text.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			ScenarioParseResult scenarioParseResult = TakePeerPrefix(parseState, num, ref tokens);
			if (scenarioParseResult != null)
			{
				return scenarioParseResult;
			}
			string key = tokens[0];
			if (!_directiveParsers.TryGetValue(key, out DirectiveParser value))
			{
				ScenarioParseResult scenarioParseResult2 = CheckMultiplayerConsoleLine(parseState, num, tokens, localOnlyCommands);
				if (scenarioParseResult2 != null)
				{
					return scenarioParseResult2;
				}
				parseState.Add(new ScenarioStatement.ConsoleLine(num, string.Join(' ', tokens)));
			}
			else
			{
				ScenarioParseResult scenarioParseResult3 = value(parseState, num, tokens);
				if (scenarioParseResult3 != null)
				{
					return scenarioParseResult3;
				}
			}
		}
		if (!parseState.Held.IsEmpty)
		{
			return new ScenarioParseResult.LineError(parseState.HeldSinceLine, "This 'hold' is never released. Put 'release' on a later line for the same peer.");
		}
		if (parseState.OpenBlock != null)
		{
			return new ScenarioParseResult.LineError(parseState.OpenBlockLine, "This 'together' block is never closed. Put 'end' after its last line.");
		}
		return new ScenarioParseResult.Success(new ScenarioScript(parseState.Statements, parseState.StartsOnMenu, parseState.Peers, parseState.Connected, parseState.Alive));
	}

	/// <summary>
	/// In a multiplayer script, takes the `host:`, `clientN:` or `all:` prefix off the line and records who owns it.
	/// In a singleplayer script, rejects a line that has one.
	/// </summary>
	private static ScenarioParseResult? TakePeerPrefix(ParseState state, int lineNumber, ref string[] tokens)
	{
		state.Owners = ScenarioPeerSet.None;
		state.AddressedToAll = false;
		string text = tokens[0];
		object obj;
		if (text.Length > 1)
		{
			if (text[text.Length - 1] == ':')
			{
				string text2 = text;
				obj = text2.Substring(0, text2.Length - 1);
				goto IL_0049;
			}
		}
		obj = null;
		goto IL_0049;
		IL_0049:
		string text3 = (string)obj;
		bool flag = text3?.Equals("all", StringComparison.OrdinalIgnoreCase) ?? false;
		int? num = ((text3 == null) ? ((int?)null) : ScenarioPeer.IndexOf(text3));
		if (state.IsMultiplayer && IsBlockFrame(text))
		{
			return null;
		}
		if (state.IsMultiplayer && (flag || num.HasValue) && tokens.Length > 1 && IsBlockFrame(tokens[1]))
		{
			return new ScenarioParseResult.LineError(lineNumber, "'" + tokens[1] + "' frames a block for every peer, so it takes no peer in front of it.");
		}
		if (!state.IsMultiplayer)
		{
			if (flag || num.HasValue)
			{
				return new ScenarioParseResult.LineError(lineNumber, $"'{text}' names a peer, but this is not a multiplayer script. A multiplayer script starts with '{"players"} <CHARACTER> <CHARACTER>'.");
			}
			return null;
		}
		if (!flag && !num.HasValue)
		{
			return new ScenarioParseResult.LineError(lineNumber, "Every line of a multiplayer script names its peer. Start this one with one of: " + DescribePrefixes(state) + ".");
		}
		if (num.HasValue && num.Value >= state.Peers.Count)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{text}' is not a peer of this script, which has {state.Peers.Count} players. Use one of: {DescribePrefixes(state)}.");
		}
		if (tokens.Length == 1)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'" + text + "' is followed by nothing to run.");
		}
		if (num.HasValue && !state.Connected.Contains(num.Value))
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{text}' names a peer that left the run earlier in the script. Until an '{"all"}: {"reload"}' brings it back, it has no lines.");
		}
		bool flag2 = tokens[1].Equals("reload", StringComparison.OrdinalIgnoreCase);
		if (state.Connected.IsEmpty && !flag2)
		{
			return new ScenarioParseResult.LineError(lineNumber, "The host has left, so no peer is in a run. Only 'all: reload' or the end of the script may follow.");
		}
		if (state.OpenBlock != null)
		{
			if (flag)
			{
				return new ScenarioParseResult.LineError(lineNumber, "A line inside 'together' belongs to one peer. 'all:' already means every peer at once.");
			}
			foreach (ScenarioStatement item in state.OpenBlock)
			{
				if (item.Owners.Contains(num.Value))
				{
					return new ScenarioParseResult.LineError(lineNumber, $"'{text}' already has a line in this '{"together"}' block (line {item.LineNumber}). A block takes one line per peer.");
				}
			}
		}
		state.Owners = (flag ? state.Connected : ScenarioPeerSet.Of(num.Value));
		state.AddressedToAll = flag;
		tokens = tokens[1..];
		return CheckLineWhileHeld(state, lineNumber, tokens, flag);
	}

	/// <summary>
	/// What a line may be while a peer is held. The held peer sees nothing the others do, so it cannot take part in
	/// a line that every peer finishes together, and it cannot act: its own actions come back from the host in the
	/// messages it is holding.
	/// </summary>
	private static ScenarioParseResult? CheckLineWhileHeld(ParseState state, int lineNumber, string[] tokens, bool isAll)
	{
		if (state.Held.IsEmpty)
		{
			return null;
		}
		string value = ScenarioPeer.NameFor(state.Held.Indices.First());
		if (isAll)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"{value} is held since line {state.HeldSinceLine}, so a line cannot be for '{"all"}:'. Name the peer, or '{"release"}' first.");
		}
		if (state.Owners != state.Held)
		{
			return null;
		}
		bool flag = tokens[0].Equals("release", StringComparison.OrdinalIgnoreCase);
		float result;
		bool flag2 = tokens.Length == 2 && tokens[0].Equals("wait", StringComparison.OrdinalIgnoreCase) && float.TryParse(tokens[1], NumberStyles.Float, CultureInfo.InvariantCulture, out result);
		if (flag || flag2)
		{
			return null;
		}
		return new ScenarioParseResult.LineError(lineNumber, $"{value} is held since line {state.HeldSinceLine}. Until its '{"release"}', its only other lines are '{"wait"} <seconds>'.");
	}

	private static ScenarioParseResult.LineError? RejectWhileHeld(ParseState state, int lineNumber, string what)
	{
		if (state.Held.IsEmpty)
		{
			return null;
		}
		return new ScenarioParseResult.LineError(lineNumber, $"'{what}' cannot run while {ScenarioPeer.NameFor(state.Held.Indices.First())} is held (since line {state.HeldSinceLine}). '{"release"}' it first.");
	}

	private static ScenarioParseResult? ParseHold(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "hold", "no arguments");
		}
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'hold' is for multiplayer scripts.");
		}
		if (state.AddressedToAll || state.OpenBlock != null)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'hold' is one client, on a line of its own, such as 'client: hold'.");
		}
		if (state.Owners.Contains(0))
		{
			return new ScenarioParseResult.LineError(lineNumber, "Only a client can be held. Holding the host would stop it ordering the other peers' actions.");
		}
		if (!state.Held.IsEmpty)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"{ScenarioPeer.NameFor(state.Held.Indices.First())} is already held since line {state.HeldSinceLine}. One peer is held at a time.");
		}
		state.Add(new ScenarioStatement.Hold(lineNumber));
		state.Held = state.Owners;
		state.HeldSinceLine = lineNumber;
		return null;
	}

	private static ScenarioParseResult? ParseRelease(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "release", "no arguments");
		}
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'release' is for multiplayer scripts.");
		}
		if (state.AddressedToAll || state.Owners != state.Held || state.Held.IsEmpty)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'release' is for the peer an earlier 'hold' named, and no such peer is held here.");
		}
		state.Add(new ScenarioStatement.Release(lineNumber));
		state.Held = ScenarioPeerSet.None;
		return null;
	}

	private static bool IsBlockFrame(string token)
	{
		if (!token.Equals("together", StringComparison.OrdinalIgnoreCase))
		{
			return token.Equals("end", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static string DescribePrefixes(ParseState state)
	{
		List<string> list = new List<string>();
		foreach (ScenarioPeer peer in state.Peers)
		{
			list.Add(peer.Name + ":");
		}
		list.Add("all:");
		return string.Join(", ", list);
	}

	/// <summary>
	/// The rules a console line has to meet in a multiplayer script. Both failures here are silent at run time: the
	/// peers end up in different states and the script only finds out at its next comparison.
	/// </summary>
	private static ScenarioParseResult? CheckMultiplayerConsoleLine(ParseState state, int lineNumber, string[] tokens, IReadOnlySet<string>? localOnlyCommands)
	{
		if (!state.IsMultiplayer)
		{
			return null;
		}
		string text = tokens[0];
		if (localOnlyCommands != null && localOnlyCommands.Contains(text) && !ScenarioDirectives.localCommandsAllowedInMultiplayer.Contains(text))
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{text}' is not a networked console command, so it would change one peer and not the others. Local commands allowed in a multiplayer script: {string.Join(", ", ScenarioDirectives.localCommandsAllowedInMultiplayer)}.");
		}
		if (text.Equals("fight", StringComparison.OrdinalIgnoreCase) && tokens.Length < 3)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'fight' needs its RNG seed in a multiplayer script, as 'fight <id> <rng-seed>'. Without one each peer rolls its own.");
		}
		return null;
	}

	private static ScenarioParseResult? ParsePlayers(ParseState state, int lineNumber, string[] tokens)
	{
		if (state.HasContent)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'players' must be the first statement, and there is only one. It decides whether the script is multiplayer.");
		}
		int num = tokens.Length - 1;
		if (num < 2 || num > 4)
		{
			return ArgumentCountError(lineNumber, "players", $"{2} to {4} character ids, the host's first, such as '{"players"} IRONCLAD SILENT'");
		}
		for (int i = 0; i < num; i++)
		{
			state.Peers.Add(new ScenarioPeer(i, tokens[i + 1].ToUpperInvariant()));
		}
		state.Connected = ScenarioPeerSet.FirstN(num);
		state.Alive = state.Connected;
		return null;
	}

	private static ScenarioParseResult? ParseWaitPeerLeft(ParseState state, int lineNumber, string peerName)
	{
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'wait peer-left' is for multiplayer scripts.");
		}
		int? num = ScenarioPeer.IndexOf(peerName);
		if (!num.HasValue || num.Value >= state.Peers.Count)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{peerName}' is not a peer of this script. Use one of: {DescribePrefixes(state)}.");
		}
		if (state.Connected.Contains(num.Value))
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{"wait peer-left"} {peerName}' would never come true: nothing before this line makes {ScenarioPeer.NameFor(num.Value)} leave.");
		}
		state.Add(new ScenarioStatement.WaitForPeerLeft(lineNumber, num.Value));
		return null;
	}

	private static ScenarioParseResult? ParseDrop(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "drop", "no arguments");
		}
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'drop' is for multiplayer scripts.");
		}
		ScenarioParseResult.LineError lineError = RejectWhileHeld(state, lineNumber, "drop");
		if ((object)lineError != null)
		{
			return lineError;
		}
		if (state.AddressedToAll || state.OpenBlock != null)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'drop' is one peer leaving, on a line of its own, such as 'client: drop'.");
		}
		ScenarioPeerSet owners = state.Owners;
		state.Add(new ScenarioStatement.Drop(lineNumber));
		state.Connected = (owners.Contains(0) ? ScenarioPeerSet.None : new ScenarioPeerSet(state.Connected.Mask & ~owners.Mask));
		return null;
	}

	private static ScenarioParseResult? ParseCrash(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "crash", "no arguments");
		}
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'crash' is for multiplayer scripts.");
		}
		ScenarioParseResult.LineError lineError = RejectWhileHeld(state, lineNumber, "crash");
		if ((object)lineError != null)
		{
			return lineError;
		}
		if (state.AddressedToAll || state.OpenBlock != null)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'crash' is one peer's process ending, on a line of its own, such as 'client: crash'.");
		}
		ScenarioPeerSet owners = state.Owners;
		state.Add(new ScenarioStatement.Crash(lineNumber));
		state.Connected = (owners.Contains(0) ? ScenarioPeerSet.None : new ScenarioPeerSet(state.Connected.Mask & ~owners.Mask));
		state.Alive = new ScenarioPeerSet(state.Alive.Mask & ~owners.Mask);
		return null;
	}

	private static ScenarioParseResult? ParseReload(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "reload", "no arguments");
		}
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'reload' is for multiplayer scripts.");
		}
		if (!state.AddressedToAll || state.OpenBlock != null)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'reload' involves every peer, on a line of its own: 'all: reload'.");
		}
		if (state.Alive.Count != state.Peers.Count)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'reload' needs every peer still running, and one has crashed earlier in the script.");
		}
		state.Owners = state.Alive;
		state.Add(new ScenarioStatement.Reload(lineNumber));
		state.Connected = state.Alive;
		return null;
	}

	private static ScenarioParseResult? ParseTogether(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "together", "no arguments");
		}
		if (!state.IsMultiplayer)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'together' runs lines on several peers at once, and this is not a multiplayer script.");
		}
		ScenarioParseResult.LineError lineError = RejectWhileHeld(state, lineNumber, "together");
		if ((object)lineError != null)
		{
			return lineError;
		}
		if (state.OpenBlock != null)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{"together"}' cannot be nested. The block opened on line {state.OpenBlockLine} is still open.");
		}
		state.OpenBlock = new List<ScenarioStatement>();
		state.OpenBlockLine = lineNumber;
		return null;
	}

	private static ScenarioParseResult? ParseEnd(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "end", "no arguments");
		}
		if (state.OpenBlock == null)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'end' closes a 'together' block, and none is open.");
		}
		if (state.OpenBlock.Count < 2)
		{
			return new ScenarioParseResult.LineError(lineNumber, "A 'together' block needs lines from at least two peers. With one there is nothing to run at the same time.");
		}
		List<ScenarioStatement> openBlock = state.OpenBlock;
		ScenarioPeerSet owners = ScenarioPeerSet.None;
		foreach (ScenarioStatement item in openBlock)
		{
			owners = new ScenarioPeerSet(owners.Mask | item.Owners.Mask);
		}
		int openBlockLine = state.OpenBlockLine;
		state.OpenBlock = null;
		state.Owners = owners;
		state.Add(new ScenarioStatement.Together(openBlockLine, openBlock));
		return null;
	}

	private static ScenarioParseResult? ParseWait(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length == 3 && tokens[1].Equals("peer-left", StringComparison.OrdinalIgnoreCase))
		{
			return ParseWaitPeerLeft(state, lineNumber, tokens[2]);
		}
		if (tokens.Length != 2)
		{
			return ArgumentCountError(lineNumber, "wait", "exactly one condition name or duration in seconds");
		}
		if (tokens[1].Equals("peer-left", StringComparison.OrdinalIgnoreCase))
		{
			return new ScenarioParseResult.LineError(lineNumber, "'wait peer-left' takes the peer to wait for, as 'wait peer-left client'.");
		}
		if (ScenarioDirectives.waitConditions.TryGetValue(tokens[1], out var value))
		{
			if (state.OnMenu)
			{
				return NeedsRunError(lineNumber, "wait " + tokens[1]);
			}
			state.Add(new ScenarioStatement.WaitForCondition(lineNumber, value));
			return null;
		}
		if (!float.TryParse(tokens[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !float.IsFinite(result) || result < 0f)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'{tokens[1]}' is neither a known wait condition ({string.Join(", ", ScenarioDirectives.waitConditions.Keys)}) nor a non-negative number of seconds.");
		}
		if (result > 120f)
		{
			return new ScenarioParseResult.LineError(lineNumber, $"'wait {tokens[1]}' exceeds the maximum wait of {120f} seconds.");
		}
		state.Add(new ScenarioStatement.WaitForDuration(lineNumber, result));
		return null;
	}

	private static ScenarioParseResult? ParseEndTurn(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "endturn", "no arguments");
		}
		if (state.OnMenu)
		{
			return NeedsRunError(lineNumber, "endturn");
		}
		state.Add(new ScenarioStatement.EndTurn(lineNumber));
		return null;
	}

	private static ScenarioParseResult? ParseMenu(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "menu", "no arguments");
		}
		if (state.IsMultiplayer)
		{
			return MultiplayerStartsInRunError(lineNumber, "menu");
		}
		if (state.HasContent)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'menu' must be the first statement. It decides whether the script starts on the main menu or in a run.");
		}
		state.StartsOnMenu = true;
		state.OnMenu = true;
		return null;
	}

	private static ScenarioParseResult? ParseStartRun(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 1)
		{
			return ArgumentCountError(lineNumber, "start-run", "no arguments");
		}
		if (state.IsMultiplayer)
		{
			return MultiplayerStartsInRunError(lineNumber, "start-run");
		}
		if (!state.OnMenu)
		{
			return new ScenarioParseResult.LineError(lineNumber, state.StartsOnMenu ? "'start-run' appears twice. A scenario has one run." : "'start-run' needs 'menu' as the first statement. Without it the run starts before the first line.");
		}
		state.OnMenu = false;
		state.Add(new ScenarioStatement.StartRun(lineNumber));
		return null;
	}

	private static ScenarioParseResult? ParsePress(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length != 2)
		{
			return ArgumentCountError(lineNumber, "press", "exactly one input action name, such as ui_confirm");
		}
		if (state.IsMultiplayer)
		{
			return SingleplayerOnlyError(lineNumber, "press");
		}
		state.Add(new ScenarioStatement.Press(lineNumber, tokens[1]));
		return null;
	}

	/// <summary>
	/// Discards an inline comment: a '#' preceded by whitespace, or at the start of the line. The
	/// console commands here take model ids and numbers, so a literal whitespace-then-hash argument
	/// is not a real case.
	/// </summary>
	private static string StripComment(string line)
	{
		for (int i = 0; i < line.Length; i++)
		{
			if (line[i] == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
			{
				return line.Substring(0, i);
			}
		}
		return line;
	}

	private static ScenarioParseResult? ParseExpect(ParseState state, int lineNumber, string[] tokens)
	{
		if (tokens.Length < 2)
		{
			return new ScenarioParseResult.LineError(lineNumber, "'expect' takes a subject: 'expect modal <TypeName|none>', 'expect hotkeys-free' or, in a multiplayer script, 'expect in-sync'.");
		}
		string text = tokens[1];
		if (text.Equals("modal", StringComparison.OrdinalIgnoreCase))
		{
			if (tokens.Length != 3)
			{
				return ArgumentCountError(lineNumber, "expect modal", "exactly one modal type name, or 'none'");
			}
			if (state.IsMultiplayer)
			{
				return SingleplayerOnlyError(lineNumber, "expect modal");
			}
			string typeName = (tokens[2].Equals("none", StringComparison.OrdinalIgnoreCase) ? null : tokens[2]);
			state.Add(new ScenarioStatement.ExpectModal(lineNumber, typeName));
			return null;
		}
		if (text.Equals("hotkeys-free", StringComparison.OrdinalIgnoreCase))
		{
			if (tokens.Length != 2)
			{
				return ArgumentCountError(lineNumber, "expect hotkeys-free", "no arguments");
			}
			if (state.IsMultiplayer)
			{
				return SingleplayerOnlyError(lineNumber, "expect hotkeys-free");
			}
			state.Add(new ScenarioStatement.ExpectHotkeysFree(lineNumber));
			return null;
		}
		if (text.Equals("in-sync", StringComparison.OrdinalIgnoreCase))
		{
			if (tokens.Length != 2)
			{
				return ArgumentCountError(lineNumber, "expect in-sync", "no arguments");
			}
			if (!state.IsMultiplayer)
			{
				return new ScenarioParseResult.LineError(lineNumber, "'expect in-sync' compares peers, and this is not a multiplayer script.");
			}
			if (state.Owners != state.Connected)
			{
				return new ScenarioParseResult.LineError(lineNumber, "'expect in-sync' compares every connected peer, so it goes under 'all:'.");
			}
			if (state.Connected.Count < 2)
			{
				return new ScenarioParseResult.LineError(lineNumber, $"'{"expect"} {"in-sync"}' has nothing to compare: only {state.Connected} is still in the run at this line.");
			}
			state.Add(new ScenarioStatement.ExpectInSync(lineNumber));
			return null;
		}
		return new ScenarioParseResult.LineError(lineNumber, $"'{text}' is not something '{"expect"}' can check. Use {"'expect modal <TypeName|none>', 'expect hotkeys-free' or, in a multiplayer script, 'expect in-sync'"}.");
	}

	private static ScenarioParseResult.LineError NeedsRunError(int lineNumber, string statement)
	{
		return new ScenarioParseResult.LineError(lineNumber, $"'{statement}' needs a run, and this line runs on the main menu. Put '{"start-run"}' before it.");
	}

	private static ScenarioParseResult.LineError SingleplayerOnlyError(int lineNumber, string directive)
	{
		return new ScenarioParseResult.LineError(lineNumber, "'" + directive + "' is not available in a multiplayer script.");
	}

	private static ScenarioParseResult.LineError MultiplayerStartsInRunError(int lineNumber, string directive)
	{
		return new ScenarioParseResult.LineError(lineNumber, "'" + directive + "' is for singleplayer scripts. A multiplayer script starts in its run: the lobby is opened, joined and readied before the first line.");
	}

	private static ScenarioParseResult.LineError ArgumentCountError(int lineNumber, string directive, string expected)
	{
		return new ScenarioParseResult.LineError(lineNumber, $"'{directive}' takes {expected}.");
	}
}
