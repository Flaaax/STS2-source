using System.Collections.Generic;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

/// <summary>
/// The creature a console target index names: an index into the combat's creature list, where the players come
/// first and the enemies follow.
/// </summary>
internal static class ConsoleTargets
{
	public static bool TryGetCreature(string argument, out Creature? creature, out string error)
	{
		creature = null;
		error = string.Empty;
		if (!int.TryParse(argument, out var result))
		{
			error = "The target index must be an int, got '" + argument + "'.";
			return false;
		}
		CombatState combatState = CombatManager.Instance.DebugOnlyGetState();
		if (!CombatManager.Instance.IsInProgress || combatState == null)
		{
			error = "A target index needs a combat in progress.";
			return false;
		}
		IReadOnlyList<Creature> creatures = combatState.Creatures;
		if (result < 0 || result >= creatures.Count)
		{
			error = $"Invalid target index {result}. Valid range: 0-{creatures.Count - 1}";
			return false;
		}
		creature = creatures[result];
		return true;
	}
}
