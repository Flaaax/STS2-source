using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using Godot;
using Godot.Collections;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Flavor;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// Catches what only the logs show and the run carries on from. Two routes end that way: an exception thrown into
/// the engine, from a node callback such as _Process or from a handler the engine invoked, which the engine logs
/// as an error; and an error the game writes to its own log, as the net message bus does for a handler that
/// throws. Either way, what was left half done only shows up later as something unrelated.
/// </summary>
/// <remarks>
/// Both routes may be called from any thread, so they only queue what they see.
/// </remarks>
internal sealed partial class ErrorLogMonitor : Godot.Logger
{
	private const string _gameNamespace = "MegaCrit.Sts2.";

	private const int _maxSummaryLength = 300;

	/// <summary>What the start of an error says when a healthy scenario run logs it.</summary>
	private static readonly string[] _expectedErrors = new string[2]
	{
		"Attempted to send message " + typeof(MapDrawingModeChangedMessage).FullName + " while",
		"[ENetHost] Failed to create host!"
	};

	private static readonly Regex _exceptionHeader = ExceptionHeaderRegex();

	private readonly ConcurrentQueue<string> _seen = new ConcurrentQueue<string>();

	/// <summary>The engine's route. It is told about every error the engine prints.</summary>
	public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Array<ScriptBacktrace> scriptBacktraces)
	{
		string text = SummaryIfEscapedFromGameCode(rationale) ?? SummaryIfEscapedFromGameCode(code);
		if (text != null)
		{
			_seen.Enqueue("The game threw an exception that was only logged: " + text);
		}
	}

	/// <summary>The game log's route, for <see cref="E:MegaCrit.Sts2.Core.Logging.Log.LogCallback" />.</summary>
	public void OnGameLog(LogLevel level, string text, int skipFrames)
	{
		string text2 = SummaryIfGameError(level, text);
		if (text2 != null)
		{
			_seen.Enqueue("The game logged an error: " + text2);
		}
	}

	/// <summary>The next failure seen since the last call, or false when there is none.</summary>
	public bool TryTake(out string failure)
	{
		return _seen.TryDequeue(out failure);
	}

	/// <summary>
	/// The first line of <paramref name="text" /> when it is an exception with game code on its stack, else null.
	/// </summary>
	/// <remarks>
	/// The engine turns the exception into text before any game code sees it, and prints plenty of errors of its
	/// own in a healthy run, so this goes by the text: it has to start with an exception type. An exception with
	/// only engine frames is the engine's glue failing, which no game change can fix, and it does happen in a
	/// healthy run (script registration on a return to the main menu).
	/// </remarks>
	public static string? SummaryIfEscapedFromGameCode(string? text)
	{
		if (string.IsNullOrEmpty(text) || !_exceptionHeader.IsMatch(text))
		{
			return null;
		}
		if (!text.Contains("MegaCrit.Sts2.", StringComparison.Ordinal))
		{
			return null;
		}
		string text2 = FirstLine(text);
		int num = text.IndexOf("at MegaCrit.Sts2.", StringComparison.Ordinal);
		if (num < 0)
		{
			return text2;
		}
		int num2 = text.IndexOf('\n', num);
		string text3;
		if (num2 >= 0)
		{
			int num3 = num;
			text3 = text.Substring(num3, num2 - num3);
		}
		else
		{
			int num3 = num;
			text3 = text.Substring(num3, text.Length - num3);
		}
		string text4 = text3.Trim();
		int num4 = text4.IndexOf(" in ", StringComparison.Ordinal);
		return text2 + " (" + ((num4 < 0) ? text4 : text4.Substring(0, num4)) + ")";
	}

	/// <summary>
	/// The first line of <paramref name="text" /> when the game logged it as an error, else null. Every error
	/// counts, whatever it says.
	/// </summary>
	/// <remarks>
	/// Two things are left out: the scenario's own lines, which report failures already counted, and the errors
	/// a healthy run logs (see <see cref="F:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ErrorLogMonitor._expectedErrors" />).
	/// </remarks>
	public static string? SummaryIfGameError(LogLevel level, string? text)
	{
		if (level != LogLevel.Error || string.IsNullOrEmpty(text) || ScenarioLog.IsOwnLine(text))
		{
			return null;
		}
		string[] expectedErrors = _expectedErrors;
		foreach (string value in expectedErrors)
		{
			if (text.StartsWith(value, StringComparison.Ordinal))
			{
				return null;
			}
		}
		string text2 = FirstLine(text);
		if (text2.Length <= 300)
		{
			return text2;
		}
		return text2.Substring(0, 300) + "...";
	}

	private static string FirstLine(string text)
	{
		int num = text.IndexOf('\n');
		return ((num < 0) ? text : text.Substring(0, num)).Trim();
	}

	/// <remarks>
	/// Pattern:<br />
	/// <code>\\A\\s*([A-Za-z_][A-Za-z0-9_]*\\.)*[A-Za-z0-9_]*Exception\\b</code><br />
	/// Explanation:<br />
	/// <code>
	/// ○ Match if at the beginning of the string.<br />
	/// ○ Match a whitespace character greedily any number of times.<br />
	/// ○ Loop greedily any number of times.<br />
	///     ○ 1st capture group.<br />
	///         ○ Match a character in the set [A-Z_a-z].<br />
	///         ○ Match a character in the set [0-9A-Z_a-z] atomically any number of times.<br />
	///         ○ Match '.'.<br />
	/// ○ Match a character in the set [0-9A-Z_a-z] greedily any number of times.<br />
	/// ○ Match the string "Exception".<br />
	/// ○ Match if at a word boundary.<br />
	/// </code>
	/// </remarks>
	[GeneratedRegex("\\A\\s*([A-Za-z_][A-Za-z0-9_]*\\.)*[A-Za-z0-9_]*Exception\\b")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "9.0.12.31616")]
	private static Regex ExceptionHeaderRegex()
	{
		return _003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__ExceptionHeaderRegex_0.Instance;
	}
}
