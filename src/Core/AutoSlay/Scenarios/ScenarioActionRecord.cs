using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// Every action this peer has enqueued since the run started, by the id it was enqueued under, and what became
/// of it. Action ids never cross the wire, but every peer hands out the same ones because action messages arrive
/// in the same order everywhere, so "action 14" names the same action on each peer. That lets one peer say which
/// action a script line produced and the others wait for exactly that one.
/// </summary>
/// <remarks>
/// Always on from the moment the run starts, so there is nothing to arm before a peer acts.
/// Keyed by the id at enqueue: an action that pauses for a player choice gets a new id when it resumes.
/// </remarks>
internal sealed class ScenarioActionRecord : IDisposable
{
	private readonly ActionQueueSet _queueSet;

	private readonly ActionExecutor _executor;

	private readonly Dictionary<uint, GameAction> _byEnqueueId = new Dictionary<uint, GameAction>();

	private readonly HashSet<GameAction> _executed = new HashSet<GameAction>();

	private readonly HashSet<GameAction> _cancelled = new HashSet<GameAction>();

	private Func<GameAction, bool>? _awaitedIssue;

	/// <summary>
	/// The action that matched the last <see cref="M:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioActionRecord.ExpectIssue(System.Func{MegaCrit.Sts2.Core.GameActions.GameAction,System.Boolean})" />, once it has been enqueued here.
	/// </summary>
	public GameAction? Issued { get; private set; }

	public ScenarioActionRecord(ActionQueueSet queueSet, ActionExecutor executor)
	{
		_queueSet = queueSet;
		_executor = executor;
		_queueSet.ActionEnqueued += OnEnqueued;
		_executor.AfterActionExecuted += OnExecuted;
	}

	public void Dispose()
	{
		_queueSet.ActionEnqueued -= OnEnqueued;
		_executor.AfterActionExecuted -= OnExecuted;
	}

	/// <summary>
	/// Call just before requesting an action. The next enqueued action that <paramref name="isMine" /> accepts
	/// becomes <see cref="P:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioActionRecord.Issued" />. On a client that is the copy the host sends back, not the instance requested.
	/// </summary>
	public void ExpectIssue(Func<GameAction, bool> isMine)
	{
		Issued = null;
		_awaitedIssue = isMine;
	}

	public ScenarioActionOutcome OutcomeOf(uint enqueueId)
	{
		if (!_byEnqueueId.TryGetValue(enqueueId, out GameAction value))
		{
			return ScenarioActionOutcome.NotSeen;
		}
		if (_cancelled.Contains(value))
		{
			return ScenarioActionOutcome.Cancelled;
		}
		if (!_executed.Contains(value))
		{
			return ScenarioActionOutcome.Pending;
		}
		return ScenarioActionOutcome.Executed;
	}

	/// <summary>What the action enqueued under <paramref name="enqueueId" /> was, for a failure message.</summary>
	public string Describe(uint enqueueId)
	{
		if (!_byEnqueueId.TryGetValue(enqueueId, out GameAction value))
		{
			return "an action this peer never saw";
		}
		return value.ToString() ?? "an action";
	}

	private void OnEnqueued(GameAction action)
	{
		uint? id = action.Id;
		if (id.HasValue)
		{
			uint valueOrDefault = id.GetValueOrDefault();
			_byEnqueueId[valueOrDefault] = action;
			action.BeforeCancelled += OnCancelled;
			if (_awaitedIssue != null && _awaitedIssue(action))
			{
				Issued = action;
				_awaitedIssue = null;
			}
		}
	}

	private void OnExecuted(GameAction action)
	{
		_executed.Add(action);
	}

	private void OnCancelled(GameAction action)
	{
		_cancelled.Add(action);
	}
}
