using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Players;

namespace MegaCrit.Sts2.Core.Combat.History.Entries;

/// <summary>
/// The player lost all their melodies. Melody queries only count this turn's card plays after the player's latest one.
/// </summary>
public class MelodiesLostEntry : CombatHistoryEntry
{
	public override string Description => base.Actor.Player.Character.Id.Entry + " lost all melodies";

	/// <summary>
	/// The player lost all their melodies. Melody queries only count this turn's card plays after the player's latest one.
	/// </summary>
	public MelodiesLostEntry(Player player, int roundNumber, CombatSide currentSide, CombatHistory history, IEnumerable<Player> players)
		: base(player.Creature, roundNumber, currentSide, history, players)
	{
	}
}
