using System;

namespace MegaCrit.Sts2.Core.AutoSlay.Helpers;

/// <summary>A <see cref="T:MegaCrit.Sts2.Core.AutoSlay.Helpers.ScreenInvariants" /> check failed during a driver run.</summary>
public sealed class ScreenInvariantException : Exception
{
	public ScreenInvariantException(string message)
		: base(message)
	{
	}
}
