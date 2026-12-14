namespace MegaCrit.Sts2.Core.Entities.Creatures;

public enum DamagePreviewTiming
{
	/// <summary>
	/// This is not a damage preview and is damage being dealt right now.
	/// </summary>
	None,
	/// <summary>
	/// The damage will be dealt immediately.
	/// </summary>
	Immediate,
	/// <summary>
	/// The damage is dealt as poison, after the beginning of the enemy turn.
	/// </summary>
	Poison
}
