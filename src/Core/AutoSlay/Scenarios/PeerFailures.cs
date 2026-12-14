using System.Collections.Generic;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

internal static class PeerFailures
{
	/// <summary>
	/// The failure to report out of everything the monitors saw, in the order they saw it. A divergence wins
	/// whenever there is one: the host disconnects a diverged client, and reporting that disconnect would hide the
	/// cause. Otherwise the first failure is the cause and the rest are fallout.
	/// </summary>
	public static PeerFailure? Pick(IReadOnlyList<PeerFailure> inOrder)
	{
		foreach (PeerFailure item in inOrder)
		{
			if (item.Kind == PeerFailureKind.StateDivergence)
			{
				return item;
			}
		}
		if (inOrder.Count <= 0)
		{
			return null;
		}
		return inOrder[0];
	}
}
