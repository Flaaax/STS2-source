using System;
using System.Collections.Generic;
using System.Linq;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// The closed directive set. The bar for adding one: it is about the runner or about time, never
/// about game state. Anything that mutates game state becomes a real console command instead.
/// </summary>
public static class ScenarioDirectives
{
	public const string wait = "wait";

	public const string endTurn = "endturn";

	public const string menu = "menu";

	public const string startRun = "start-run";

	public const string press = "press";

	public const string expect = "expect";

	/// <summary>`players &lt;CHARACTER&gt; &lt;CHARACTER&gt; [...]`: first statement of a multiplayer script.</summary>
	public const string players = "players";

	/// <summary>`together`: opens a block whose lines start at once, one per peer. Multiplayer only.</summary>
	public const string together = "together";

	/// <summary>`end`: closes a `together` block.</summary>
	public const string end = "end";

	/// <summary>`drop`: the peer leaves the run and waits on its main menu. Multiplayer only.</summary>
	public const string drop = "drop";

	/// <summary>`hold`: a client stops taking in game messages; they queue up. Multiplayer only.</summary>
	public const string hold = "hold";

	/// <summary>`release`: a held client takes in everything that queued up, in order, in one go.</summary>
	public const string release = "release";

	/// <summary>`crash`: the peer's process ends at once with no goodbye to the others. Multiplayer only.</summary>
	public const string crash = "crash";

	/// <summary>`reload`: the host reloads its multiplayer save and every peer joins the loaded lobby. Multiplayer only.</summary>
	public const string reload = "reload";

	/// <summary>`wait peer-left &lt;peer&gt;`: until this peer's run no longer lists that peer as connected.</summary>
	public const string waitPeerLeft = "peer-left";

	/// <summary>`expect modal &lt;TypeName|none&gt;`.</summary>
	public const string expectModal = "modal";

	/// <summary>`expect hotkeys-free`.</summary>
	public const string expectHotkeysFree = "hotkeys-free";

	/// <summary>`expect in-sync`. Multiplayer only.</summary>
	public const string expectInSync = "in-sync";

	/// <summary>The `expect modal` argument meaning no modal is open.</summary>
	public const string noModal = "none";

	/// <summary>
	/// Every directive name. Directives shadow console commands, so this set must stay disjoint
	/// from the console registry.
	/// </summary>
	public static readonly IReadOnlySet<string> all = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"wait", "endturn", "menu", "start-run", "press", "expect", "players", "together", "end", "drop",
		"crash", "reload", "hold", "release"
	};

	/// <summary>
	/// Console commands that act on the issuing machine only and are still allowed in a multiplayer script. Any
	/// other command that is not networked is rejected there: it would change one peer and not the others.
	/// </summary>
	public static readonly IReadOnlySet<string> localCommandsAllowedInMultiplayer = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "screenshot", "log", "dump", "play", "drink" };

	/// <summary>
	/// The console command that plays a card from the hand. It is local, but it requests a card play that every
	/// peer runs, so a multiplayer script waits for that play like any other action.
	/// </summary>
	public const string playCommand = "play";

	/// <summary>The console command that uses a potion from the belt. Local in the same way as <see cref="F:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioDirectives.playCommand" />.</summary>
	public const string drinkCommand = "drink";

	/// <summary>The console command that jumps to an encounter. In multiplayer it must pin its RNG seed.</summary>
	public const string fightCommand = "fight";

	/// <summary>
	/// The `wait` conditions, keyed by the name scenario authors write.
	/// </summary>
	public static readonly IReadOnlyDictionary<string, ScenarioWaitCondition> waitConditions = new Dictionary<string, ScenarioWaitCondition>(StringComparer.OrdinalIgnoreCase)
	{
		["combat-started"] = ScenarioWaitCondition.CombatStarted,
		["turn-started"] = ScenarioWaitCondition.TurnStarted
	};

	/// <summary>
	/// Directive names that are also registered console command names, sorted for a stable message.
	/// </summary>
	public static IReadOnlyList<string> FindCollisions(IReadOnlySet<string> reservedNames)
	{
		HashSet<string> hashSet = new HashSet<string>(reservedNames, StringComparer.OrdinalIgnoreCase);
		return all.Where(hashSet.Contains).OrderBy<string, string>((string name) => name, StringComparer.Ordinal).ToList();
	}
}
