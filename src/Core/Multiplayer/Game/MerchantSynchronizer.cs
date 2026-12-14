using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace MegaCrit.Sts2.Core.Multiplayer.Game;

public class MerchantSynchronizer : IDisposable
{
	private readonly IRunState _runState;

	private readonly INetGameService _netService;

	private readonly RunLocationTargetedMessageBuffer _locationBuffer;

	private readonly MapSelectionSynchronizer _mapSelectionSynchronizer;

	private readonly RunLobby? _runLobby;

	private List<MerchantInventory> _inventories = new List<MerchantInventory>();

	private readonly List<TaskCompletionSource> _playersLeaving = new List<TaskCompletionSource>();

	private bool _isLocalPlayerLeaving;

	public MerchantSynchronizer(INetGameService netService, IRunState runState, RunLocationTargetedMessageBuffer locationBuffer, MapSelectionSynchronizer mapSelectionSynchronizer, RunLobby? runLobby)
	{
		_netService = netService;
		_runState = runState;
		_locationBuffer = locationBuffer;
		_mapSelectionSynchronizer = mapSelectionSynchronizer;
		_runLobby = runLobby;
		_locationBuffer.RegisterMessageHandler<MerchantEntryPurchasedMessage>(HandleMerchantOptionPurchasedMessage);
		_locationBuffer.RegisterMessageHandler<ExitingMerchantRoomMessage>(HandleExitingMerchantRoomMessage);
		if (_runLobby != null)
		{
			_runLobby.RemotePlayerDisconnected += OnPeerDisconnected;
		}
	}

	public void Dispose()
	{
		_locationBuffer.UnregisterMessageHandler<MerchantEntryPurchasedMessage>(HandleMerchantOptionPurchasedMessage);
		_locationBuffer.UnregisterMessageHandler<ExitingMerchantRoomMessage>(HandleExitingMerchantRoomMessage);
		if (_runLobby != null)
		{
			_runLobby.RemotePlayerDisconnected -= OnPeerDisconnected;
		}
	}

	public void OnMerchantEntered(List<MerchantInventory>? inventories = null)
	{
		if (_inventories.Count > 0)
		{
			Log.Warn("Entered a merchant while a merchant was already active!");
		}
		if (inventories != null)
		{
			_inventories = inventories;
		}
		else
		{
			foreach (Player player in _runState.Players)
			{
				MerchantInventory inventory = ((player.RunState.GameMode != GameMode.Blitz) ? MerchantInventory.CreateForNormalMerchant(player) : MerchantInventory.CreateForBlitzMerchant(player));
				SetMerchantInventory(player, inventory);
			}
		}
		_isLocalPlayerLeaving = false;
		_playersLeaving.Clear();
		foreach (Player player2 in _runState.Players)
		{
			TaskCompletionSource taskCompletionSource = new TaskCompletionSource();
			_playersLeaving.Add(taskCompletionSource);
			if (!_netService.Type.IsMultiplayer() || (_runLobby != null && !_runLobby.PlayerIds.Contains(player2.NetId)))
			{
				taskCompletionSource.SetResult();
			}
		}
	}

	/// <summary>
	/// This is public specifically for the fake merchant to be able to set inventories individually.
	/// </summary>
	public void SetMerchantInventory(Player player, MerchantInventory inventory)
	{
		_isLocalPlayerLeaving = false;
		int playerSlotIndex = _runState.GetPlayerSlotIndex(player);
		for (int i = _inventories.Count; i <= playerSlotIndex; i++)
		{
			_inventories.Add(new MerchantInventory(player));
		}
		_inventories[playerSlotIndex] = inventory;
	}

	public MerchantInventory GetLocalInventory()
	{
		return GetInventoryFor(LocalContext.GetMe(_runState));
	}

	public MerchantInventory GetInventoryFor(Player player)
	{
		return _inventories[_runState.GetPlayerSlotIndex(player)];
	}

	/// <summary>
	/// Call this when the local player purchases a merchant entry.
	/// The purchase is propagated to other players, and all players run the entry purchase logic deterministically.
	/// The purchase is immediately run locally, and the task for it is returned.
	/// </summary>
	public async Task<bool> PurchaseLocalEntry(MerchantEntry entry)
	{
		Log.Debug($"Local player purchasing merchant entry {entry.GetType()} with id {entry.Id}");
		if (!entry.Id.HasValue)
		{
			throw new InvalidOperationException("Attempted to purchase entry with null ID! Either it was never added to a MerchantInventory or Setup was never called on the inventory.");
		}
		if (_isLocalPlayerLeaving)
		{
			Log.Info($"Refusing purchase of merchant entry {entry.Id} because we are leaving the merchant room");
			return false;
		}
		int playerSlotIndex = _runState.GetPlayerSlotIndex(entry.Player);
		MerchantInventory inventory = _inventories[playerSlotIndex];
		if (!inventory.TryBeginPurchase())
		{
			return false;
		}
		IDisposable voteHold = null;
		try
		{
			if (entry.IsStocked && entry.EnoughGold)
			{
				voteHold = await _mapSelectionSynchronizer.HoldLocalVote();
				if (voteHold == null)
				{
					Log.Info($"Refusing purchase of merchant entry {entry.Id} because the party started moving on first");
					return false;
				}
			}
			MerchantEntryPurchasedMessage message = new MerchantEntryPurchasedMessage
			{
				Location = _locationBuffer.CurrentLocation,
				id = entry.Id.Value
			};
			_netService.SendMessage(message);
			return await PurchaseEntry(LocalContext.GetMe(_runState), entry.Id.Value);
		}
		finally
		{
			voteHold?.Dispose();
			inventory.EndPurchase();
		}
	}

	private void HandleMerchantOptionPurchasedMessage(MerchantEntryPurchasedMessage message, ulong senderId)
	{
		Log.Debug($"Received {"MerchantEntryPurchasedMessage"} from player {senderId} with id {message.id}");
		Player player = _runState.GetPlayer(senderId);
		if (_inventories.Count <= _runState.GetPlayerSlotIndex(player))
		{
			Log.Error($"Received purchase of merchant entry {message.id} from player {senderId} for {message.Location} after leaving that merchant (current location {_locationBuffer.CurrentLocation}). It is not applied here, so the run has diverged");
		}
		else
		{
			TaskHelper.RunSafely(PurchaseEntry(player, message.id));
		}
	}

	private Task<bool> PurchaseEntry(Player player, uint entryId)
	{
		int playerSlotIndex = _runState.GetPlayerSlotIndex(player);
		MerchantInventory merchantInventory = _inventories[playerSlotIndex];
		return merchantInventory.TryPurchaseEntryWithIdUnsynchronized(entryId);
	}

	/// <summary>
	/// Called by <see cref="T:MegaCrit.Sts2.Core.Rooms.MerchantRoom" /> when the local player starts leaving the merchant room. Tells the other
	/// players that we will not purchase anything else there.
	/// </summary>
	public void BeforeLocalMerchantExited()
	{
		_isLocalPlayerLeaving = true;
		_netService.SendMessage(new ExitingMerchantRoomMessage
		{
			Location = _locationBuffer.CurrentLocation
		});
		MarkPlayerLeaving(_netService.NetId);
	}

	/// <summary>
	/// Waits until every player has started leaving the merchant room. Each player's purchases arrive before their
	/// <see cref="T:MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync.ExitingMerchantRoomMessage" />, so after this no purchase can still arrive for it. Must be awaited while
	/// the merchant is still the current room, since that changes how purchases are priced, and before
	/// <see cref="M:MegaCrit.Sts2.Core.Multiplayer.Game.MerchantSynchronizer.OnMerchantExited" /> clears the inventories.
	/// </summary>
	public async Task WaitForAllPlayersLeaving()
	{
		foreach (TaskCompletionSource item in _playersLeaving)
		{
			await item.Task;
		}
	}

	private void HandleExitingMerchantRoomMessage(ExitingMerchantRoomMessage message, ulong senderId)
	{
		Log.Debug($"Received {"ExitingMerchantRoomMessage"} from player {senderId}");
		MarkPlayerLeaving(senderId);
	}

	private void OnPeerDisconnected(ulong peerId)
	{
		Log.Debug($"Player {peerId} disconnected, no longer waiting for them to leave the merchant room");
		MarkPlayerLeaving(peerId);
	}

	private void MarkPlayerLeaving(ulong playerId)
	{
		Player player = _runState.GetPlayer(playerId);
		if (player != null)
		{
			int playerSlotIndex = _runState.GetPlayerSlotIndex(player);
			if (playerSlotIndex < _playersLeaving.Count)
			{
				_playersLeaving[playerSlotIndex].TrySetResult();
			}
		}
	}

	public void OnMerchantExited()
	{
		for (int i = 0; i < _inventories.Count; i++)
		{
			MerchantInventory merchantInventory = _inventories[i];
			Player player = _runState.Players[i];
			PlayerMapPointHistoryEntry playerMapPointHistoryEntry = _runState.CurrentMapPointHistoryEntry?.GetEntry(player.NetId);
			if (playerMapPointHistoryEntry == null)
			{
				continue;
			}
			foreach (MerchantCardEntry characterCardEntry in merchantInventory.CharacterCardEntries)
			{
				if (characterCardEntry.IsStocked)
				{
					playerMapPointHistoryEntry.CardChoices.Add(new CardChoiceHistoryEntry(characterCardEntry.CreationResult.Card, wasPicked: false));
				}
			}
			foreach (MerchantCardEntry colorlessCardEntry in merchantInventory.ColorlessCardEntries)
			{
				if (colorlessCardEntry.IsStocked)
				{
					playerMapPointHistoryEntry.CardChoices.Add(new CardChoiceHistoryEntry(colorlessCardEntry.CreationResult.Card, wasPicked: false));
				}
			}
			foreach (MerchantRelicEntry relicEntry in merchantInventory.RelicEntries)
			{
				if (relicEntry.IsStocked)
				{
					playerMapPointHistoryEntry.RelicChoices.Add(new ModelChoiceHistoryEntry(relicEntry.Model.Id, wasPicked: false));
				}
			}
			foreach (MerchantPotionEntry potionEntry in merchantInventory.PotionEntries)
			{
				if (potionEntry.IsStocked)
				{
					playerMapPointHistoryEntry.PotionChoices.Add(new ModelChoiceHistoryEntry(potionEntry.Model.Id, wasPicked: false));
				}
			}
			foreach (BlitzMerchantEntry blitzEntry in merchantInventory.BlitzEntries)
			{
				if (blitzEntry.Status != BlitzMerchantEntry.BlitzEntryStatus.Used)
				{
					BlitzMerchantHistoryEntry item = blitzEntry.GenerateHistoryEntry(wasPicked: false);
					playerMapPointHistoryEntry.BlitzMerchantChoices.Add(item);
				}
			}
		}
		_inventories.Clear();
		_playersLeaving.Clear();
	}
}
