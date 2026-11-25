using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace MegaCrit.Sts2.Core.AutoSlay.Helpers;

/// <summary>
/// Runs <see cref="T:MegaCrit.Sts2.Core.AutoSlay.Helpers.ScreenInvariants" /> after every screen change while a driver (AutoSlay or a scenario) is running,
/// and keeps the first violation until the driver reads it. The check runs from an event, where throwing would only
/// reach the code that changed the screen, so the driver picks the failure up at its own poll points instead:
/// <see cref="T:MegaCrit.Sts2.Core.AutoSlay.Helpers.WaitHelper" /> polls <see cref="P:MegaCrit.Sts2.Core.AutoSlay.Helpers.ScreenInvariantMonitor.Current" /> next to the watchdog.
/// </summary>
public sealed class ScreenInvariantMonitor : IDisposable
{
	private readonly Action<string> _logError;

	private readonly ScreenInvariantMonitor? _previous;

	private bool _checkPending;

	private Task _pendingCheck = Task.CompletedTask;

	private bool _disposed;

	/// <summary>The monitor the running driver installed, or null.</summary>
	public static ScreenInvariantMonitor? Current { get; private set; }

	/// <summary>The first violation seen, already logged. Later ones are not recorded: the run is failing anyway.</summary>
	public string? Violation { get; private set; }

	private ScreenInvariantMonitor(Action<string> logError)
	{
		_logError = logError;
		_previous = Current;
		Current = this;
		ActiveScreenContext.Instance.Updated += OnScreenChanged;
	}

	/// <summary>Installs a monitor as <see cref="P:MegaCrit.Sts2.Core.AutoSlay.Helpers.ScreenInvariantMonitor.Current" /> until it is disposed.</summary>
	public static ScreenInvariantMonitor Install(Action<string> logError)
	{
		return new ScreenInvariantMonitor(logError);
	}

	/// <summary>Runs the checks now, recording the first violation.</summary>
	public void CheckNow(string when)
	{
		if (!_disposed && Violation == null)
		{
			IReadOnlyList<string> readOnlyList = ScreenInvariants.FindViolations();
			if (readOnlyList.Count != 0)
			{
				Violation = "Screen invariant violated " + when + ": " + string.Join("; ", readOnlyList);
				_logError(Violation);
			}
		}
	}

	/// <summary>Waits for the check a screen change scheduled, so a violation it finds is recorded before this returns.</summary>
	public Task WaitForPendingCheckAsync()
	{
		return _pendingCheck;
	}

	/// <exception cref="T:MegaCrit.Sts2.Core.AutoSlay.Helpers.ScreenInvariantException">A check has failed since the monitor was installed.</exception>
	public void ThrowIfViolated()
	{
		if (Violation != null)
		{
			throw new ScreenInvariantException(Violation);
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			ActiveScreenContext.Instance.Updated -= OnScreenChanged;
			if (Current == this)
			{
				Current = _previous;
			}
		}
	}

	private void OnScreenChanged()
	{
		if (!_disposed && !_checkPending && Violation == null)
		{
			_checkPending = true;
			_pendingCheck = TaskHelper.RunSafely(CheckAfterSettleAsync());
		}
	}

	/// <summary>
	/// Waits out the frame before checking. The event fires mid-change: a disclaimer registers as a blocking screen
	/// before it is added to the tree, and a deferred add lands only when the frame's deferred calls flush.
	/// </summary>
	private async Task CheckAfterSettleAsync()
	{
		_ = 1;
		try
		{
			NGame game = NGame.Instance;
			if (game != null)
			{
				await game.AwaitProcessFrame();
				await game.AwaitProcessFrame();
			}
		}
		finally
		{
			_checkPending = false;
		}
		CheckNow("after a screen change");
	}
}
