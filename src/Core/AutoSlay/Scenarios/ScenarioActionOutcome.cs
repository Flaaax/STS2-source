namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>What became of an action on this peer.</summary>
internal enum ScenarioActionOutcome
{
	/// <summary>This peer has not enqueued an action with that id yet.</summary>
	NotSeen,
	/// <summary>Enqueued here, not finished.</summary>
	Pending,
	Executed,
	Cancelled
}
