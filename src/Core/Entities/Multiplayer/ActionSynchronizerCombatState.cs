namespace MegaCrit.Sts2.Core.Entities.Multiplayer;

public enum ActionSynchronizerCombatState
{
	/// <summary>
	/// We're not in combat.
	/// </summary>
	NotInCombat,
	/// <summary>
	/// We're about to be in combat, and we're draining the queue of non-combat actions.
	/// </summary>
	PreCombatSetup,
	/// <summary>
	/// We're in combat, and the player is fully in control.
	/// </summary>
	PlayPhase,
	/// <summary>
	/// We're in combat, and we're about to enter phase one of ending the turn.
	/// All player driven actions are canceled.
	/// </summary>
	PreEndTurnPhaseOne,
	/// <summary>
	/// We're in combat, and we've entered phase one of ending the turn.
	/// All player driven actions are being canceled, and hook actions are held, so that they cannot run while the end of
	/// turn is still starting hooks for each player.
	/// </summary>
	EndTurnPhaseOne,
	/// <summary>
	/// We're in combat, and we're in phase one of ending the turn.
	/// Hook actions are released during this time, so the end of turn can wait for the hooks it started to finish. This
	/// can only be entered when we are not starting other hooks.
	/// </summary>
	EndTurnPhaseOneFlush,
	/// <summary>
	/// We're in combat, and the player is not fully in control. This encapsulates the enemy turn and the draw phase of
	/// the player's turn.
	/// </summary>
	NotPlayPhase
}
