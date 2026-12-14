using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace MegaCrit.Sts2.Core.Multiplayer.Game;

public class EventSynchronizer : IDisposable
{
	private class PlayerEventState
	{
		public EventModel eventModel;

		/// <summary>
		/// The player's latest option task. A pick is only an index into the current page, so a pick that arrives
		/// before the previous option's handler has moved the page on this peer waits for it.
		/// </summary>
		public Task? lastOptionTask;
	}

	private readonly INetGameService _netService;

	private readonly RunLocationTargetedMessageBuffer _messageBuffer;

	private readonly IPlayerCollection _playerCollection;

	private readonly ulong _localPlayerId;

	/// <summary>
	/// Each player's event and option state, indexed by player slot.
	/// </summary>
	private readonly List<PlayerEventState> _playerEvents = new List<PlayerEventState>();

	/// <summary>
	/// The canonical event we are currently in the middle of.
	/// </summary>
	private EventModel? _canonicalEvent;

	/// <summary>
	/// Votes received from players on which option to choose. Only set during shared events.
	/// </summary>
	private readonly List<uint?> _playerVotes = new List<uint?>();

	/// <summary>
	/// The "page" of options we are on. Increments every time an option is chosen.
	/// </summary>
	private uint _pageIndex;

	/// <summary>
	/// Tracks in-flight event option tasks so we can await them before room exit.
	/// Option handlers run as fire-and-forget tasks via TaskHelper.RunSafely. Without tracking,
	/// the room can exit (and checksum) before a slow handler (e.g. Shatter's per-card loop)
	/// finishes on the peer whose local event completed first, causing state divergence.
	/// </summary>
	private readonly List<Task> _pendingOptionTasks = new List<Task>();

	/// <summary>
	/// Determines what event option is chosen in multiplayer when multiple options have the same number of votes.
	/// This is only rolled on the host. Do not depend on the RNG being deterministic across peers.
	/// </summary>
	private readonly Rng _multiplayerOptionSelectionRng;

	private readonly EventCombatSynchronizer _combatSynchronizer;

	private readonly Logger _logger = new Logger("EventSynchronizer", LogType.GameSync);

	public IEnumerable<EventModel> Events => _playerEvents.Select((PlayerEventState s) => s.eventModel);

	public bool IsShared => (_canonicalEvent ?? throw new InvalidOperationException("Event is not in progress!")).IsShared;

	private Player LocalPlayer => _playerCollection.GetPlayer(_localPlayerId);

	public event Action<Player>? PlayerVoteChanged;

	public EventSynchronizer(RunLocationTargetedMessageBuffer messageBuffer, INetGameService netService, IPlayerCollection playerCollection, IRunState runState, ulong localPlayerId, ulong seed)
	{
		_netService = netService;
		_messageBuffer = messageBuffer;
		_playerCollection = playerCollection;
		_localPlayerId = localPlayerId;
		_multiplayerOptionSelectionRng = new Rng(seed, "event_synchronizer");
		_combatSynchronizer = new EventCombatSynchronizer(playerCollection, runState);
		_messageBuffer.RegisterMessageHandler<OptionIndexChosenMessage>(HandleEventOptionChosenMessage);
		_messageBuffer.RegisterMessageHandler<VotedForSharedEventOptionMessage>(HandleVotedForSharedEventOptionMessage);
		_messageBuffer.RegisterMessageHandler<SharedEventOptionChosenMessage>(HandleSharedEventOptionChosenMessage);
	}

	public void Dispose()
	{
		_messageBuffer.UnregisterMessageHandler<OptionIndexChosenMessage>(HandleEventOptionChosenMessage);
		_messageBuffer.UnregisterMessageHandler<VotedForSharedEventOptionMessage>(HandleVotedForSharedEventOptionMessage);
		_messageBuffer.UnregisterMessageHandler<SharedEventOptionChosenMessage>(HandleSharedEventOptionChosenMessage);
	}

	/// <summary>
	/// Called when an event room is entered.
	/// </summary>
	/// <param name="canonicalEvent">The canonical version of the event that will be started.</param>
	/// <param name="isPrefinished">If the event is already pre-finished</param>
	/// <param name="debugOnStart">A method to call to inject some debug code right after the model is cloned. The mutable
	/// model instances will be passed to the method.</param>
	public void BeginEvent(EventModel canonicalEvent, bool isPrefinished = false, Action<EventModel>? debugOnStart = null)
	{
		_logger.Debug($"Beginning event {canonicalEvent.Id}, shared: {canonicalEvent.IsShared}");
		for (int i = _playerVotes.Count; i < _playerCollection.Players.Count; i++)
		{
			_playerVotes.Add(null);
		}
		foreach (PlayerEventState playerEvent in _playerEvents)
		{
			EventModel eventModel = playerEvent.eventModel;
			if (!eventModel.IsFinished)
			{
				_logger.Warn($"Beginning new event {canonicalEvent}, but event {eventModel} for player {eventModel.Owner.NetId} is not yet finished!");
				eventModel.EnsureCleanup();
			}
		}
		_playerEvents.Clear();
		_pendingOptionTasks.Clear();
		ClearPlayerVotes();
		_pageIndex = 0u;
		_canonicalEvent = canonicalEvent;
		foreach (Player player in _playerCollection.Players)
		{
			EventModel eventModel2 = canonicalEvent.ToMutable();
			debugOnStart?.Invoke(eventModel2);
			_playerEvents.Add(new PlayerEventState
			{
				eventModel = eventModel2
			});
			TaskHelper.RunSafely(eventModel2.BeginEvent(player, _combatSynchronizer, isPrefinished));
			_logger.VeryDebug($"Event {eventModel2.Id} began for player {player.NetId} with options: {string.Join(",", eventModel2.CurrentOptions)}");
		}
	}

	/// <summary>Received during shared events. Records a player's vote for a given event option. </summary>
	private void HandleVotedForSharedEventOptionMessage(VotedForSharedEventOptionMessage message, ulong senderId)
	{
		_logger.Debug($"Received {"VotedForSharedEventOptionMessage"} from player {senderId} for option {message.optionIndex} on page {message.pageIndex}");
		if (!IsShared)
		{
			throw new InvalidOperationException("Received VotedForSharedEventOptionMessage during a non-shared event!");
		}
		Player player = _playerCollection.GetPlayer(senderId);
		if (player == null)
		{
			throw new InvalidOperationException($"Received {"VotedForSharedEventOptionMessage"} for player {senderId} that doesn't exist!");
		}
		PlayerVotedForSharedOptionIndex(player, message.optionIndex, message.pageIndex);
	}

	/// <summary> Records a player's vote. Called in response to a remote player's message, or immediately when the
	/// local player votes for a shared event option. </summary>
	private void PlayerVotedForSharedOptionIndex(Player player, uint optionIndex, uint pageIndex)
	{
		if (pageIndex < _pageIndex)
		{
			_logger.Warn($"Received message from player {player.NetId} voting for option {optionIndex} on page {pageIndex}, but we are on greater page {_pageIndex}. Ignoring vote");
		}
		else if (pageIndex > _pageIndex)
		{
			_logger.Error($"Received message from player {player.NetId} voting for option {optionIndex} on page {pageIndex}, but we are on lesser page {_pageIndex}. This is a bug!");
		}
		else
		{
			int playerSlotIndex = _playerCollection.GetPlayerSlotIndex(player);
			_playerVotes[playerSlotIndex] = optionIndex;
			this.PlayerVoteChanged?.Invoke(player);
			if (_playerVotes.All((uint? p) => p.HasValue) && _netService.Type != NetGameType.Client)
			{
				_logger.Debug("All votes received and we are host. Choosing shared event option");
				ChooseSharedEventOption();
			}
		}
	}

	/// <summary> Called on the host when all votes for a shared event page are received. Decides which event option
	/// should be chosen and notifies all clients of the option chosen. </summary>
	private void ChooseSharedEventOption()
	{
		if (_netService.Type == NetGameType.Client)
		{
			throw new InvalidOperationException("Only host should be choosing shared event option!");
		}
		_logger.Debug($"All votes received on host for shared event {_canonicalEvent}, choosing option");
		uint value = _multiplayerOptionSelectionRng.NextItem(_playerVotes).Value;
		_logger.Debug($"Shared event option {value} was chosen");
		SharedEventOptionChosenMessage message = new SharedEventOptionChosenMessage
		{
			optionIndex = value,
			pageIndex = _pageIndex,
			location = _messageBuffer.CurrentLocation
		};
		_netService.SendMessage(message);
		ChooseOptionForSharedEvent(value);
	}

	/// <summary> Called on clients when the host receives all player votes and decides on an event option to choose. </summary>
	private void HandleSharedEventOptionChosenMessage(SharedEventOptionChosenMessage message, ulong senderId)
	{
		_logger.Debug($"Received {"SharedEventOptionChosenMessage"} for option {message.optionIndex} on page {message.pageIndex}");
		if (_netService.Type != NetGameType.Client)
		{
			throw new InvalidOperationException($"Received {"SharedEventOptionChosenMessage"} on non-client! {_netService.Type}");
		}
		if (_pageIndex != message.pageIndex)
		{
			throw new InvalidOperationException($"Received {"SharedEventOptionChosenMessage"} for page {message.pageIndex} while we were on page {_pageIndex}!");
		}
		ChooseOptionForSharedEvent(message.optionIndex);
	}

	/// <summary> Called on all peers during non-shared events when one peer selects an event option. </summary>
	private void HandleEventOptionChosenMessage(OptionIndexChosenMessage message, ulong senderId)
	{
		if (message.type == OptionIndexType.Event)
		{
			_logger.Debug($"Received {"OptionIndexChosenMessage"} from player {senderId} for event option index {message.optionIndex}");
			if (IsShared)
			{
				throw new InvalidOperationException("Received OptionIndexChosenMessage during a shared event!");
			}
			Player player = _playerCollection.GetPlayer(senderId);
			if (player == null)
			{
				throw new InvalidOperationException($"Received EventOptionChosenMessage for player {senderId} that doesn't exist!");
			}
			ChooseOptionForEvent(player, (int)message.optionIndex);
		}
	}

	/// <summary>
	/// Called when the local player selects an event option button.
	/// During shared events, this votes for the event option.
	/// During non-shared events, this immediately executes the option and sends the event option to all other peers.
	/// </summary>
	/// <param name="index">The index of the event option that was chosen.</param>
	public void ChooseLocalOption(int index)
	{
		if (IsShared)
		{
			_logger.Debug($"Local player voted for shared event option index {index}");
			PlayerVotedForSharedOptionIndex(LocalPlayer, (uint)index, _pageIndex);
			VotedForSharedEventOptionMessage message = new VotedForSharedEventOptionMessage
			{
				optionIndex = (uint)index,
				pageIndex = _pageIndex,
				location = _messageBuffer.CurrentLocation
			};
			_netService.SendMessage(message);
		}
		else
		{
			_logger.Debug($"Local player chose event option index {index}");
			ChooseOptionForEvent(LocalPlayer, index);
			OptionIndexChosenMessage message2 = new OptionIndexChosenMessage
			{
				type = OptionIndexType.Event,
				optionIndex = (uint)index,
				location = _messageBuffer.CurrentLocation
			};
			_netService.SendMessage(message2);
		}
	}

	/// <summary> Executes the shared event option on all players' event model instances and clears player votes. </summary>
	private void ChooseOptionForSharedEvent(uint optionIndex)
	{
		if (!IsShared)
		{
			throw new InvalidOperationException("ChooseOptionForSharedEvent called during non-shared event!");
		}
		_logger.Debug($"Choosing option index {optionIndex} for shared event on page {_pageIndex}");
		ClearPlayerVotes();
		_pageIndex++;
		foreach (Player player in _playerCollection.Players)
		{
			ChooseOptionForEvent(player, (int)optionIndex);
		}
	}

	/// <summary>
	/// Executes the given event option for a given player, once their previous option has finished.
	/// </summary>
	private void ChooseOptionForEvent(Player player, int optionIndex)
	{
		PlayerEventState playerEventState = GetPlayerEventState(player);
		EventModel eventModel = playerEventState.eventModel;
		Task lastOptionTask = playerEventState.lastOptionTask;
		if (lastOptionTask != null && !lastOptionTask.IsCompleted)
		{
			_logger.Debug($"Option index {optionIndex} for player {player.NetId} in event {eventModel.Id} waits for their previous option to finish");
			Task optionTask = TaskHelper.RunSafely(ChooseOptionAfter(lastOptionTask, player, eventModel, optionIndex));
			TrackOptionTask(playerEventState, optionTask);
		}
		else
		{
			EventOption chosenOption = GetChosenOption(player, eventModel, optionIndex);
			Task optionTask2 = TaskHelper.RunSafely(ChooseOrFinish(eventModel, chosenOption));
			TrackOptionTask(playerEventState, optionTask2);
			SaveEventOptionToHistory(player, chosenOption);
		}
	}

	private void TrackOptionTask(PlayerEventState state, Task optionTask)
	{
		state.lastOptionTask = optionTask;
		_pendingOptionTasks.Add(optionTask);
	}

	private async Task ChooseOptionAfter(Task previousTask, Player player, EventModel eventModel, int optionIndex)
	{
		try
		{
			await previousTask;
		}
		catch (Exception)
		{
		}
		if (GetEventForPlayer(player) != eventModel)
		{
			_logger.Warn($"Dropping option index {optionIndex} for player {player.NetId} in event {eventModel.Id}: a new event began while it waited");
		}
		else
		{
			EventOption chosenOption = GetChosenOption(player, eventModel, optionIndex);
			Task task = ChooseOrFinish(eventModel, chosenOption);
			SaveEventOptionToHistory(player, chosenOption);
			await task;
		}
	}

	private EventOption GetChosenOption(Player player, EventModel eventModel, int optionIndex)
	{
		if (eventModel.IsFinished)
		{
			throw new InvalidOperationException($"Option chosen for player {player} on {eventModel}, but it is already finished!");
		}
		if (optionIndex >= eventModel.CurrentOptions.Count)
		{
			throw new InvalidOperationException($"Player {player.NetId} attempted to choose option index {optionIndex} in event {eventModel.Id}, but there were only {eventModel.CurrentOptions.Count} options available!");
		}
		_logger.Debug($"Option index {optionIndex} chosen for player {player.NetId} in event {eventModel.Id}. Choice key: {eventModel.CurrentOptions[optionIndex].TextKey}");
		return eventModel.CurrentOptions[optionIndex];
	}

	private static async Task ChooseOrFinish(EventModel eventModel, EventOption option)
	{
		try
		{
			await option.Chosen();
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			eventModel.FinishAfterFault();
			throw;
		}
	}

	private void SaveEventOptionToHistory(Player player, EventOption option)
	{
		if (!option.ShouldSaveChoiceToHistory)
		{
			return;
		}
		EventOptionHistoryEntry item = new EventOptionHistoryEntry
		{
			Title = option.HistoryName,
			Variables = new Dictionary<string, object>()
		};
		if (option.ShouldSaveVariablesToHistory)
		{
			foreach (KeyValuePair<string, object> variable in option.HistoryName.Variables)
			{
				item.Variables[variable.Key] = variable.Value;
			}
		}
		player.RunState.CurrentMapPointHistoryEntry?.GetEntry(player.NetId).EventChoices.Add(item);
	}

	private void ClearPlayerVotes()
	{
		for (int i = 0; i < _playerVotes.Count; i++)
		{
			_playerVotes[i] = null;
		}
	}

	public uint? GetPlayerVote(Player player)
	{
		return _playerVotes[_playerCollection.GetPlayerSlotIndex(player)];
	}

	public EventModel GetLocalEvent()
	{
		return GetEventForPlayer(LocalPlayer);
	}

	public EventModel GetEventForPlayer(Player player)
	{
		return GetPlayerEventState(player).eventModel;
	}

	private PlayerEventState GetPlayerEventState(Player player)
	{
		int playerSlotIndex = _playerCollection.GetPlayerSlotIndex(player);
		return _playerEvents[playerSlotIndex];
	}

	public void ResumeEvents(AbstractRoom exitedRoom)
	{
		foreach (PlayerEventState playerEvent in _playerEvents)
		{
			TaskHelper.RunSafely(playerEvent.eventModel.Resume(exitedRoom));
		}
	}

	/// <summary>
	/// Called when the room is entered to ensure that state necessary for the event layout is generated.
	/// </summary>
	/// <param name="localEvent"></param>
	public void GenerateInternalCombatStateIfNecessary(EventModel localEvent)
	{
		_combatSynchronizer.InitializeForEvent(localEvent);
	}

	/// <summary>
	/// Called before the room is exited to ensure combat synchronizer state is reset.
	/// If we end up supporting multiple event combats in a single event, this will likely have to be refactored.
	/// </summary>
	public void BeforeExitingRoom()
	{
		_combatSynchronizer.ResetState();
	}

	/// <summary>
	/// Awaits all in-flight event option tasks. Called before the room exit checksum to ensure that all
	/// players' event handlers have finished mutating state. Without this, a peer whose local event
	/// finished quickly (e.g. Touch a Mirror) can exit the room while a remote player's slow handler
	/// (e.g. Shatter's per-card deck duplication loop) is still running, causing the checksum to
	/// capture incomplete state.
	/// </summary>
	public async Task AwaitPendingOptionTasks()
	{
		try
		{
			await Task.WhenAll(_pendingOptionTasks);
		}
		catch (Exception)
		{
		}
		_pendingOptionTasks.Clear();
	}
}
