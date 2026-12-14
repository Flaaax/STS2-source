using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace MegaCrit.Sts2.Core.Multiplayer.Game;

public class MapSelectionSynchronizer
{
	private sealed class LocalVoteHold : IDisposable
	{
		private MapSelectionSynchronizer? _synchronizer;

		public LocalVoteHold(MapSelectionSynchronizer synchronizer)
		{
			_synchronizer = synchronizer;
			_synchronizer._localVoteHolds++;
		}

		public void Dispose()
		{
			if (_synchronizer != null)
			{
				_synchronizer._localVoteHolds--;
				_synchronizer = null;
			}
		}
	}

	private readonly INetGameService _netService;

	private readonly ActionQueueSynchronizer _actionQueueSynchronizer;

	private readonly IRunState _runState;

	private MapLocation _acceptingVotesFromSource;

	private readonly List<MapVote?> _votes = new List<MapVote?>();

	/// <summary>
	/// This is set when the local player votes for a map point.
	/// When the local player clicks a map point, we want to immediately show that they voted for it so it looks
	/// responsive. However, if the final vote is cast before the roundtrip for that action comes back, then we need to
	/// invalidate the vote that the player cast and return to their previous one.
	/// </summary>
	private MapVote? _predictedVote;

	/// <summary>
	/// This is needed because null is a valid value for <see cref="F:MegaCrit.Sts2.Core.Multiplayer.Game.MapSelectionSynchronizer._predictedVote" /> (meaning "no vote").
	/// </summary>
	private bool _predictedVoteSet;

	/// <summary>
	/// Set while a withdrawal from <see cref="M:MegaCrit.Sts2.Core.Multiplayer.Game.MapSelectionSynchronizer.WithdrawLocalVote" /> is on its way. True once it is accepted, false if the
	/// party starts moving first.
	/// </summary>
	private TaskCompletionSource<bool>? _pendingWithdrawal;

	private bool _isMoving;

	private bool _votingClosed;

	private int _localVoteHolds;

	private readonly Logger _logger = new Logger("MapSelectionSynchronizer", LogType.GameSync);

	private readonly Rng _multiplayerMapPointSelection;

	/// <summary>
	/// Each time we generate a map, this counter goes up. It is used to keep track of multiplayer map votes and to
	/// discard map votes that are for old maps.
	/// </summary>
	public int MapGenerationCount { get; private set; }

	/// <summary>
	/// This is called when the vote changes for any player.
	/// Note that it is called immediately when the local player votes for a map coordinate, and NOT when the vote is
	/// confirmed.
	/// The second argument is the previously voted for map coord (if any). The third is newly voted-for map coord.
	/// </summary>
	public event Action<Player, MapVote?, MapVote?>? PlayerVoteChanged;

	public event Action<Player, MapVote?>? PlayerVoteCancelled;

	public event Action? PlayerVotesCleared;

	public MapSelectionSynchronizer(INetGameService netService, ActionQueueSynchronizer actionQueueSynchronizer, IRunState runState)
	{
		_netService = netService;
		_actionQueueSynchronizer = actionQueueSynchronizer;
		_runState = runState;
		_multiplayerMapPointSelection = new Rng(_runState.Rng.Seed, "map_point_selection");
		OnLocationChanged(_runState.MapLocation);
	}

	public void OnLocalPlayerVotedFor(MapCoord coord)
	{
		if (_localVoteHolds > 0)
		{
			_logger.Info($"Ignoring local vote for {coord} while it is held");
			return;
		}
		MapLocation source = new MapLocation(_runState.CurrentMapCoord, _runState.CurrentActIndex);
		MapVote value = new MapVote
		{
			coord = coord,
			mapGenerationCount = MapGenerationCount
		};
		Player me = LocalContext.GetMe(_runState);
		int playerSlotIndex = _runState.GetPlayerSlotIndex(me);
		MapVote? arg = (_predictedVoteSet ? _predictedVote : _votes[playerSlotIndex]);
		_predictedVote = value;
		_predictedVoteSet = true;
		this.PlayerVoteChanged?.Invoke(me, arg, value);
		VoteForMapCoordAction action = new VoteForMapCoordAction(LocalContext.GetMe(_runState), source, value);
		_actionQueueSynchronizer.RequestEnqueue(action);
	}

	/// <summary>
	/// Takes back the local player's map vote, if they have one, and keeps them from voting again until the returned hold
	/// is disposed, so the party can't move on without them. Completes with null if the party started moving before the
	/// withdrawal got through.
	/// </summary>
	public async Task<IDisposable?> HoldLocalVote()
	{
		LocalVoteHold hold = new LocalVoteHold(this);
		bool withdrawn = false;
		try
		{
			withdrawn = await WithdrawLocalVote();
			return withdrawn ? hold : null;
		}
		finally
		{
			if (!withdrawn)
			{
				hold.Dispose();
			}
		}
	}

	private Task<bool> WithdrawLocalVote()
	{
		if (_pendingWithdrawal != null)
		{
			return _pendingWithdrawal.Task;
		}
		if (_runState.Players.Count <= 1)
		{
			return Task.FromResult(result: true);
		}
		if (_isMoving)
		{
			return Task.FromResult(result: false);
		}
		Player me = LocalContext.GetMe(_runState);
		MapVote? vote = GetVote(me);
		if (!vote.HasValue)
		{
			return Task.FromResult(result: true);
		}
		MapVote? predictedVote = _predictedVote;
		bool predictedVoteSet = _predictedVoteSet;
		_predictedVote = null;
		_predictedVoteSet = true;
		_pendingWithdrawal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<bool> task = _pendingWithdrawal.Task;
		try
		{
			MapLocation source = new MapLocation(_runState.CurrentMapCoord, _runState.CurrentActIndex);
			_actionQueueSynchronizer.RequestEnqueue(new VoteForMapCoordAction(me, source, null));
		}
		catch
		{
			_predictedVote = predictedVote;
			_predictedVoteSet = predictedVoteSet;
			_pendingWithdrawal = null;
			throw;
		}
		this.PlayerVoteChanged?.Invoke(me, vote, null);
		return task;
	}

	private void ResolvePendingWithdrawal(bool withdrawn)
	{
		TaskCompletionSource<bool> pendingWithdrawal = _pendingWithdrawal;
		_pendingWithdrawal = null;
		pendingWithdrawal?.TrySetResult(withdrawn);
	}

	public void PlayerVotedForMapCoord(Player player, MapLocation source, MapVote? destination)
	{
		if (_acceptingVotesFromSource != source)
		{
			_logger.Warn($"Received map vote from player {player.NetId} for source {source}, but we're currently accepting votes for {_acceptingVotesFromSource}");
			if (LocalContext.IsMe(player) && !destination.HasValue)
			{
				ResolvePendingWithdrawal(withdrawn: false);
			}
			return;
		}
		if (_votingClosed)
		{
			_logger.Warn($"Received map vote from player {player.NetId} for {destination}, but every player had already voted");
			if (LocalContext.IsMe(player) && !destination.HasValue)
			{
				ResolvePendingWithdrawal(withdrawn: false);
			}
			return;
		}
		if (destination?.mapGenerationCount < MapGenerationCount)
		{
			_logger.Warn($"Received map vote from player {player.NetId} for destination {destination}, but the map generation count is lower than our current: {MapGenerationCount}");
			return;
		}
		int playerSlotIndex = _runState.GetPlayerSlotIndex(player);
		MapVote? arg = _votes[playerSlotIndex];
		_votes[playerSlotIndex] = destination;
		if (LocalContext.IsMe(player) && _predictedVoteSet && _predictedVote == destination)
		{
			_predictedVote = null;
			_predictedVoteSet = false;
		}
		else
		{
			this.PlayerVoteChanged?.Invoke(player, arg, destination);
		}
		if (destination.HasValue)
		{
			_logger.Debug($"Received vote to move to {destination} from player {player.NetId} (slot {playerSlotIndex})");
		}
		else
		{
			_logger.Debug($"Received cancellation of vote from player {player.NetId} (slot {playerSlotIndex})");
		}
		if (_votes.All((MapVote? p) => p.HasValue && p.Value.mapGenerationCount == MapGenerationCount))
		{
			_votingClosed = true;
			if (_netService.Type != NetGameType.Client)
			{
				_logger.Debug("All votes received and we are host, choosing coordinate");
				MoveToMapCoord();
			}
		}
		if (LocalContext.IsMe(player) && !destination.HasValue)
		{
			ResolvePendingWithdrawal(withdrawn: true);
		}
	}

	public MapVote? GetVote(Player player)
	{
		if (LocalContext.IsMe(player) && _predictedVoteSet)
		{
			return _predictedVote;
		}
		return _votes[_runState.GetPlayerSlotIndex(player)];
	}

	private void MoveToMapCoord()
	{
		if (_netService.Type == NetGameType.Client)
		{
			throw new InvalidOperationException("Only host should be moving to new map point!");
		}
		MapCoord coord = _multiplayerMapPointSelection.NextItem(_votes).Value.coord;
		_acceptingVotesFromSource.coord = coord;
		_logger.Debug($"Moving to coordinate {coord}");
		MoveToMapCoordAction action = new MoveToMapCoordAction(LocalContext.GetMe(_runState), coord);
		_actionQueueSynchronizer.RequestEnqueue(action);
	}

	/// <summary>
	/// Called when moving to a new location.
	/// This differs from <see cref="M:MegaCrit.Sts2.Core.Multiplayer.Game.MapSelectionSynchronizer.BeforeBeginningMoveToNewMapCoord" /> because it is called when the movement actually
	/// occurs.
	/// </summary>
	/// <param name="location"></param>
	public void OnLocationChanged(MapLocation location)
	{
		ResolvePendingWithdrawal(withdrawn: false);
		_isMoving = false;
		_votingClosed = false;
		_acceptingVotesFromSource = location;
		_votes.Clear();
		for (int i = 0; i < _runState.Players.Count; i++)
		{
			_votes.Add(null);
		}
		_predictedVoteSet = false;
		_predictedVote = null;
		this.PlayerVotesCleared?.Invoke();
	}

	public void BeforeMapGenerated()
	{
		MapGenerationCount++;
		for (int i = 0; i < _votes.Count; i++)
		{
			MapVote? mapVote = _votes[i];
			if (mapVote.HasValue && mapVote.Value.mapGenerationCount < MapGenerationCount)
			{
				Player player = _runState.Players[i];
				_logger.Debug($"Cancelling map vote for player {player.NetId} because the map has re-generated and their vote is old");
				MapVote? arg = _votes[i];
				_votes[i] = null;
				this.PlayerVoteCancelled?.Invoke(player, arg);
			}
		}
		if (_predictedVoteSet && _predictedVote.HasValue && _predictedVote.Value.mapGenerationCount < MapGenerationCount)
		{
			MapVote? predictedVote = _predictedVote;
			_predictedVoteSet = false;
			_predictedVote = null;
			this.PlayerVoteCancelled?.Invoke(LocalContext.GetMe(_runState), predictedVote);
		}
	}

	/// <summary>
	/// This is called before any animation begins for moving to the new map coord.
	/// It is used for clearing the predicted local vote, in case it was not accepted by the host.
	/// </summary>
	public void BeforeBeginningMoveToNewMapCoord()
	{
		ResolvePendingWithdrawal(withdrawn: false);
		_isMoving = true;
		if (_predictedVoteSet)
		{
			MapVote? predictedVote = _predictedVote;
			_predictedVote = null;
			_predictedVoteSet = false;
			Player me = LocalContext.GetMe(_runState);
			this.PlayerVoteChanged?.Invoke(me, predictedVote, _votes[_runState.GetPlayerSlotIndex(me)]);
		}
	}
}
