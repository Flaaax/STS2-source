namespace MegaCrit.Sts2.Core.Entities.Multiplayer;

public static class ActionSynchronizerCombatStateExtensions
{
	public static bool IsCombat(this ActionSynchronizerCombatState state)
	{
		if (state != ActionSynchronizerCombatState.NotInCombat)
		{
			return state != ActionSynchronizerCombatState.PreCombatSetup;
		}
		return false;
	}
}
