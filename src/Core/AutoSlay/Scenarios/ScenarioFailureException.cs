using System;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>A scenario-level failure carrying the message the sentinel reports.</summary>
internal sealed class ScenarioFailureException : Exception
{
	public ScenarioFailureException(string message)
		: base(message)
	{
	}
}
