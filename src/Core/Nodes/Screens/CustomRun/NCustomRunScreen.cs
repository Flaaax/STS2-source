using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using MegaCrit.Sts2.Core.Nodes.Vfx.Ui;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Timeline;
using MegaCrit.Sts2.Core.Timeline.Epochs;
using MegaCrit.Sts2.Core.Unlocks;

namespace MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;

/// <summary>
/// Allows the player to start a run with any set of ascension, character, and modifiers.
/// </summary>
public partial class NCustomRunScreen : NSubmenu, IStartRunLobbyListener, ICharacterSelectButtonDelegate
{
	private static readonly string _scenePath = SceneHelper.GetScenePath("screens/custom_run/custom_run_screen");

	private const string _sceneCharSelectButtonPath = "res://scenes/screens/char_select/char_select_button.tscn";

	private MegaLabel _disclaimer;

	private NCharacterSelectButton? _selectedButton;

	private Control _charButtonContainer;

	private NCustomRunRandomizeButton _randomizeButton;

	private NConfirmButton _confirmButton;

	private NBackButton _backButton;

	private NBackButton _unreadyButton;

	private NAscensionPanel _ascensionPanel;

	private Control _readyAndWaitingContainer;

	private LineEdit _seedInput;

	private NRemoteLobbyPlayerContainer _remotePlayerContainer;

	private NCustomRunModifiersList _modifiersList;

	private NHotkeyIcon _modifiersHotkeyIcon;

	private NDropdownPositioner _gameModeDropdownPositioner;

	private NCustomGameModeDropdown _gameModeDropdown;

	private StartRunLobby _lobby;

	private MultiplayerUiMode _uiMode;

	private string ModifiersHotkey => MegaInput.topPanel;

	public StartRunLobby Lobby => _lobby;

	public static IEnumerable<string> AssetPaths => new global::_003C_003Ez__ReadOnlyArray<string>(new string[3] { _scenePath, "res://scenes/screens/char_select/char_select_button.tscn", "res://scenes/screens/custom_run/modifier_tickbox.tscn" });

	protected override Control InitialFocusedControl => _charButtonContainer.GetChild<Control>(0);

	public static NCustomRunScreen? Create()
	{
		if (TestMode.IsOn)
		{
			return null;
		}
		return PreloadManager.Cache.GetScene(_scenePath).Instantiate<NCustomRunScreen>(PackedScene.GenEditState.Disabled);
	}

	public override void _Ready()
	{
		ConnectSignals();
		_disclaimer = GetNode<MegaLabel>("%Disclaimer");
		_charButtonContainer = GetNode<Control>("LeftContainer/CharSelectButtons/ButtonContainer");
		_ascensionPanel = GetNode<NAscensionPanel>("%AscensionPanel");
		_remotePlayerContainer = GetNode<NRemoteLobbyPlayerContainer>("%RemotePlayerContainer");
		_readyAndWaitingContainer = GetNode<Control>("%ReadyAndWaitingPanel");
		_modifiersList = GetNode<NCustomRunModifiersList>("%ModifiersList");
		_seedInput = GetNode<LineEdit>("%SeedInput");
		_randomizeButton = GetNode<NCustomRunRandomizeButton>("%CustomRunRandomizeButton");
		_confirmButton = GetNode<NConfirmButton>("ConfirmButton");
		_backButton = GetNode<NBackButton>("BackButton");
		_unreadyButton = GetNode<NBackButton>("UnreadyButton");
		_modifiersHotkeyIcon = GetNode<NHotkeyIcon>("%ModifiersHotkeyIcon");
		_gameModeDropdownPositioner = GetNode<NDropdownPositioner>("%GameModeDropdownContainer");
		_gameModeDropdown = GetNode<NCustomGameModeDropdown>("%GameModeDropdown");
		_randomizeButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnRandomizePressed));
		_confirmButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnEmbarkPressed));
		_unreadyButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnUnreadyPressed));
		_ascensionPanel.Connect(NAscensionPanel.SignalName.AscensionLevelChanged, Callable.From(OnAscensionPanelLevelChanged));
		_modifiersList.Connect(NCustomRunModifiersList.SignalName.ModifiersChanged, Callable.From(OnModifiersListChanged));
		_disclaimer.SetTextAutoSize(new LocString("main_menu_ui", "CUSTOM_RUN_SCREEN.disclaimer").GetFormattedText());
		GetNode<MegaLabel>("%CustomModeTitle").SetTextAutoSize(new LocString("main_menu_ui", "CUSTOM_RUN_SCREEN.CUSTOM_MODE_TITLE").GetFormattedText());
		GetNode<MegaLabel>("%ModifiersTitle").SetTextAutoSize(new LocString("main_menu_ui", "CUSTOM_RUN_SCREEN.MODIFIERS_TITLE").GetFormattedText());
		GetNode<MegaLabel>("%SeedLabel").SetTextAutoSize(new LocString("main_menu_ui", "CUSTOM_RUN_SCREEN.SEED_LABEL").GetFormattedText());
		_seedInput.PlaceholderText = new LocString("main_menu_ui", "CUSTOM_RUN_SCREEN.SEED_RANDOM_PLACEHOLDER").GetFormattedText();
		_seedInput.Connect(LineEdit.SignalName.TextChanged, Callable.From<string>(OnSeedInputSubmitted));
		InitCharacterButtons();
		_gameModeDropdownPositioner.FocusNeighborLeft = _gameModeDropdown.GetPath();
		_gameModeDropdownPositioner.FocusNeighborRight = _seedInput.GetPath();
		_gameModeDropdownPositioner.FocusNeighborTop = _gameModeDropdown.GetPath();
		_gameModeDropdown.Connect(NCustomGameModeDropdown.SignalName.GameModeUpdated, Callable.From(OnGameModeDropdownChanged));
		NControllerManager.Instance.Connect(NControllerManager.SignalName.MouseDetected, Callable.From(UpdateControllerButton));
		NControllerManager.Instance.Connect(NControllerManager.SignalName.ControllerDetected, Callable.From(UpdateControllerButton));
		NInputManager.Instance.Connect(NInputManager.SignalName.InputRebound, Callable.From(UpdateControllerButton));
	}

	public void InitializeMultiplayerAsHost(INetGameService gameService, int maxPlayers)
	{
		if (gameService.Type != NetGameType.Host)
		{
			throw new InvalidOperationException($"Initialized character select screen with GameService of type {gameService.Type} when hosting!");
		}
		_lobby = new StartRunLobby(_gameModeDropdown.SelectedGameMode, isCustom: true, gameService, this, maxPlayers);
		_ascensionPanel.Initialize(MultiplayerUiMode.Host, _gameModeDropdown.SelectedGameMode);
		_modifiersList.Initialize(MultiplayerUiMode.Host);
		_lobby.AddLocalHostPlayer(new UnlockState(SaveManager.Instance.Progress), SaveManager.Instance.Progress.MaxMultiplayerAscension, SaveManager.Instance.Progress.MaxBlitzAscension);
		_uiMode = MultiplayerUiMode.Host;
		_remotePlayerContainer.Visible = true;
		UpdateControllerButton();
		OnAscensionPanelLevelChanged();
		AfterInitialized();
	}

	public void InitializeMultiplayerAsClient(INetGameService gameService, ClientLobbyJoinResponseMessage message)
	{
		if (gameService.Type != NetGameType.Client)
		{
			throw new InvalidOperationException($"Initialized character select screen with GameService of type {gameService.Type} when joining!");
		}
		_lobby = new StartRunLobby(_gameModeDropdown.SelectedGameMode, isCustom: true, gameService, this, -1);
		_ascensionPanel.Initialize(MultiplayerUiMode.Client, _gameModeDropdown.SelectedGameMode);
		_modifiersList.Initialize(MultiplayerUiMode.Client);
		_lobby.InitializeFromMessage(message);
		_seedInput.Editable = false;
		_randomizeButton.Disable();
		_uiMode = MultiplayerUiMode.Client;
		UpdateControllerButton();
		GameModeChanged();
		AfterInitialized();
	}

	public void InitializeSingleplayer()
	{
		_lobby = new StartRunLobby(_gameModeDropdown.SelectedGameMode, isCustom: true, new NetSingleplayerGameService(), this, 1);
		_remotePlayerContainer.Visible = false;
		_ascensionPanel.Initialize(MultiplayerUiMode.Singleplayer, _gameModeDropdown.SelectedGameMode);
		_modifiersList.Initialize(MultiplayerUiMode.Singleplayer);
		_lobby.AddLocalHostPlayer(new UnlockState(SaveManager.Instance.Progress), 0, SaveManager.Instance.Progress.MaxBlitzAscension);
		_uiMode = MultiplayerUiMode.Singleplayer;
		UpdateControllerButton();
		OnAscensionPanelLevelChanged();
		AfterInitialized();
	}

	private void OnSeedInputSubmitted(string newText)
	{
		if (newText != string.Empty)
		{
			Lobby.SetSeed(newText);
		}
		else
		{
			Lobby.SetSeed(null);
		}
	}

	private void InitCharacterButtons()
	{
		foreach (CharacterModel allCharacter in ModelDb.AllCharacters)
		{
			NCharacterSelectButton nCharacterSelectButton = PreloadManager.Cache.GetScene("res://scenes/screens/char_select/char_select_button.tscn").Instantiate<NCharacterSelectButton>(PackedScene.GenEditState.Disabled);
			nCharacterSelectButton.Name = allCharacter.Id.Entry + "_button";
			_charButtonContainer.AddChildSafely(nCharacterSelectButton);
			nCharacterSelectButton.Init(allCharacter, this);
		}
		for (int i = 0; i < _charButtonContainer.GetChildCount(); i++)
		{
			Control child = _charButtonContainer.GetChild<Control>(i);
			child.FocusNeighborLeft = ((i > 0) ? _charButtonContainer.GetChild<Control>(i - 1).GetPath() : child.GetPath());
			child.FocusNeighborRight = ((i < _charButtonContainer.GetChildCount() - 1) ? _charButtonContainer.GetChild<Control>(i + 1).GetPath() : child.GetPath());
			child.FocusNeighborTop = _seedInput.GetPath();
			child.FocusNeighborBottom = child.GetPath();
		}
	}

	public override void _Input(InputEvent inputEvent)
	{
		if (inputEvent.IsActionReleased(DebugHotkey.unlockCharacters))
		{
			DebugUnlockAllCharacters();
		}
	}

	private void DebugUnlockAllCharacters()
	{
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			item.DebugUnlock();
		}
	}

	public override void OnSubmenuOpened()
	{
		base.OnSubmenuOpened();
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			if (!item.IsLocked)
			{
				item.Enable();
				item.Reset();
			}
			else
			{
				item.UnlockIfPossible();
			}
		}
		_confirmButton.Enable();
		_charButtonContainer.GetChild<NCharacterSelectButton>(0).Select();
		_remotePlayerContainer.Initialize(_lobby, displayLocalPlayer: true);
		if (_lobby.NetService.Type == NetGameType.Client)
		{
			_ascensionPanel.SetAscensionLevel(_lobby.Ascension);
			_seedInput.Text = _lobby.Seed ?? "";
		}
		_readyAndWaitingContainer.Visible = false;
		foreach (StartRunLobbyPlayer player in _lobby.Players)
		{
			RefreshButtonSelectionForPlayer(player);
		}
		NHotkeyManager.Instance.PushHotkeyPressedBinding(ModifiersHotkey, this, TryFocusOnModifiersList, 0L);
	}

	public override void OnSubmenuClosed()
	{
		base.OnSubmenuClosed();
		_confirmButton.Disable();
		_remotePlayerContainer.Cleanup();
		_ascensionPanel.Cleanup();
		if (_lobby.NetService.Type.IsMultiplayer())
		{
			PlatformUtil.SetRichPresence("MAIN_MENU", null, null);
		}
		CleanUpLobby(disconnectSession: true);
		NHotkeyManager.Instance.RemoveHotkeyPressedBinding(ModifiersHotkey, this, TryFocusOnModifiersList);
	}

	private void OnRandomizePressed(NButton _)
	{
		if (_lobby.NetService.Type == NetGameType.Client)
		{
			throw new InvalidOperationException("In multiplayer, only the host can randomize custom runs.");
		}
		if (_lobby.NetService.Type == NetGameType.Singleplayer)
		{
			RandomizeLocalCharacter();
		}
		IReadOnlyCollection<ModifierModel> tickedModifiers = ModifierModel.Pick2Good1Bad(Rng.Chaotic, _lobby.Players.Select((StartRunLobbyPlayer p) => p.character));
		_modifiersList.SetTickedModifiers(tickedModifiers);
	}

	/// <summary>
	/// Randomly selects one of the unlocked characters for the local player only. Selecting through the button routes
	/// to <see cref="M:MegaCrit.Sts2.Core.Nodes.Screens.CustomRun.NCustomRunScreen.SelectCharacter(MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NCharacterSelectButton)" /> -&gt; SetLocalCharacter, so other players in a multiplayer lobby keep their own
	/// selections.
	/// </summary>
	private void RandomizeLocalCharacter()
	{
		IEnumerable<NCharacterSelectButton> items = from b in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>()
			where b != null && !b.IsLocked && !b.IsRandom
			select b;
		Rng.Chaotic.NextItem(items)?.Select();
	}

	private void OnEmbarkPressed(NButton _)
	{
		_randomizeButton.Disable();
		_confirmButton.Disable();
		_backButton.Disable();
		_lobby.SetReady(ready: true);
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			item.Disable();
		}
		if (_lobby.NetService.Type.IsMultiplayer() && !_lobby.IsAboutToBeginGame())
		{
			_unreadyButton.Enable();
			_readyAndWaitingContainer.Visible = true;
		}
	}

	private void OnUnreadyPressed(NButton _)
	{
		if (_lobby.NetService.Type != NetGameType.Client)
		{
			_randomizeButton.Enable();
		}
		_confirmButton.Enable();
		_backButton.Enable();
		_unreadyButton.Disable();
		_lobby.SetReady(ready: false);
		_readyAndWaitingContainer.Visible = false;
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			item.Enable();
		}
	}

	private void UpdateRichPresence()
	{
		if (_lobby.NetService.Type.IsMultiplayer())
		{
			PlatformUtil.SetRichPresence("CUSTOM_MP_LOBBY", _lobby.NetService.GetRawLobbyIdentifier(), _lobby.Players.Count);
		}
	}

	public override void _Process(double delta)
	{
		if (_lobby != null && _lobby.NetService.IsConnected)
		{
			_lobby.NetService.Update();
		}
	}

	private void RemoteClientFailedToConnectToLocalHost(ulong sender, NetErrorInfo info)
	{
		bool showReportBugButton;
		string formattedText = NErrorPopup.LocStringFromNetError(info, out showReportBugButton).GetFormattedText();
		LocString locString = new LocString("main_menu_ui", "NETWORK_ERROR.HOST.PREFIX.body");
		locString.Add("playerName", PlatformUtil.GetPlayerName(_lobby.NetService.Platform, sender));
		locString.Add("info", formattedText);
		this.AddChildSafely(NFailedJoinVfx.Create(locString.GetFormattedText()));
	}

	private void CleanUpLobby(bool disconnectSession, NetError error = NetError.Quit)
	{
		_lobby.PlayerFailedToConnect -= RemoteClientFailedToConnectToLocalHost;
		_lobby.CleanUp(disconnectSession, error);
		_lobby = null;
	}

	private async Task StartNewSingleplayerRun(string seed, List<ActModel> acts, IReadOnlyList<ModifierModel> modifiers)
	{
		try
		{
			Log.Info($"Embarking on a CUSTOM {_lobby.LocalPlayer.character.Id.Entry} run. Ascension: {_lobby.Ascension} Seed: {_lobby.Seed} Modifiers: {GetModifiersString()}");
			Player player = _lobby.GeneratePlayers(seed)[0];
			SfxCmd.Play(player.Character.CharacterTransitionSfx);
			await NGame.Instance.Transition.FadeOut(0.8f, player.Character.CharacterSelectTransitionPath);
			int ascensionLevel = ((_lobby.GameMode == GameMode.Dread) ? 10 : _lobby.Ascension);
			await NGame.Instance.StartNewSingleplayerRun(player, shouldSave: true, acts, modifiers, seed, _lobby.GameMode, isCustomGame: true, ascensionLevel);
		}
		catch (Exception ex)
		{
			Log.Error($"Exception starting custom singleplayer run : {ex}");
			CleanUpLobby(disconnectSession: true, NetError.InternalError);
			await NGame.Instance.ReturnToMainMenuWithInternalError(ex);
			return;
		}
		CleanUpLobby(disconnectSession: false);
	}

	private async Task StartNewMultiplayerRun(string seed, List<ActModel> acts, IReadOnlyList<ModifierModel> modifiers)
	{
		try
		{
			Log.Info($"Embarking on a CUSTOM multiplayer run. Players: {string.Join(",", _lobby.Players)}. Ascension: {_lobby.Ascension} Seed: {_lobby.Seed} Modifiers: {GetModifiersString()}");
			List<Player> players = _lobby.GeneratePlayers(seed);
			Player player = players.First((Player p) => p.NetId == _lobby.LocalPlayer.id);
			SfxCmd.Play(player.Character.CharacterTransitionSfx);
			await NGame.Instance.Transition.FadeOut(0.8f, player.Character.CharacterSelectTransitionPath);
			int ascensionLevel = ((_lobby.GameMode == GameMode.Dread) ? 10 : _lobby.Ascension);
			await NGame.Instance.StartNewMultiplayerRun(players, _lobby, shouldSave: true, acts, modifiers, seed, ascensionLevel);
		}
		catch (Exception ex)
		{
			Log.Error($"Exception starting custom multiplayer run : {ex}");
			CleanUpLobby(disconnectSession: true, NetError.InternalError);
			await NGame.Instance.ReturnToMainMenuWithInternalError(ex);
			return;
		}
		CleanUpLobby(disconnectSession: false);
	}

	private string GetModifiersString()
	{
		return string.Join(",", _lobby.Modifiers.Select((ModifierModel m) => m.Id));
	}

	public void SelectCharacter(NCharacterSelectButton charSelectButton)
	{
		if (_lobby == null)
		{
			throw new InvalidOperationException("Cannot select character while loading!");
		}
		CharacterModel character = charSelectButton.Character;
		SfxCmd.Play(character.CharacterSelectSfx);
		_selectedButton = charSelectButton;
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			if (item != _selectedButton)
			{
				item.Deselect();
			}
		}
		_lobby.SetLocalCharacter(character);
		_gameModeDropdown.FocusNeighborBottom = _selectedButton.GetPath();
	}

	/// <summary>
	/// Called when the ascension is changed from the ascension panel.
	/// When the host hits the left and right arrow, we want to send the ascension change to clients.
	/// On the clients, this is called when the ascension sync message is received, but we don't want to do anything.
	/// </summary>
	private void OnAscensionPanelLevelChanged()
	{
		if (_lobby.NetService.Type != NetGameType.Client && _lobby.Ascension != _ascensionPanel.Ascension)
		{
			_lobby.SyncAscensionChange(_ascensionPanel.Ascension);
		}
	}

	/// <summary>
	/// Called when the custom modifiers are changed from the modifiers list.
	/// When the host ticks a modifier on or off, we want to send that change to clients.
	/// On the clients, this is called after the modifiers list syncs with the modifier sync message, but we don't need
	/// to do anything here.
	/// </summary>
	private void OnModifiersListChanged()
	{
		if (_lobby.NetService.Type != NetGameType.Client)
		{
			Lobby.SetModifiers(_modifiersList.GetModifiersTickedOn());
		}
	}

	/// <summary>
	/// Called when another player joins with a max ascension level lower than the current one.
	/// Also called when the lobby is first initialized.
	/// Also called in singleplayer if the max ascension changes due to the character changing.
	/// Called on both host and client.
	/// </summary>
	public void MaxAscensionChanged()
	{
		_ascensionPanel.SetMaxAscension(_lobby.MaxAscension);
	}

	public void PlayerConnected(StartRunLobbyPlayer player)
	{
		_remotePlayerContainer.OnPlayerConnected(player);
		RefreshButtonSelectionForPlayer(player);
		UpdateGameModeDropdownOptionsAndVisibility();
		UpdateRichPresence();
	}

	public void PlayerChanged(StartRunLobbyPlayer player)
	{
		_remotePlayerContainer.OnPlayerChanged(player);
		RefreshButtonSelectionForPlayer(player);
	}

	private void RefreshButtonSelectionForPlayer(StartRunLobbyPlayer player)
	{
		if (player.id == _lobby.LocalPlayer.id)
		{
			return;
		}
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			if (item.RemoteSelectedPlayers.Contains(player.id) && player.character != item.Character)
			{
				item.OnRemotePlayerDeselected(player.id);
			}
			else if (player.character == item.Character)
			{
				item.OnRemotePlayerSelected(player.id);
			}
		}
	}

	public void AscensionChanged()
	{
		_ascensionPanel.SetAscensionLevel(_lobby.Ascension);
	}

	public void SeedChanged()
	{
		NetGameType type = _lobby.NetService.Type;
		if ((uint)(type - 1) > 1u)
		{
			_seedInput.Text = Lobby.Seed;
		}
	}

	public void ModifiersChanged()
	{
		NetGameType type = _lobby.NetService.Type;
		if ((uint)(type - 1) > 1u)
		{
			_modifiersList.SyncModifierList(Lobby.Modifiers);
		}
	}

	public void GameModeChanged()
	{
		_gameModeDropdown.SetSelectedGameMode(_lobby.GameMode);
		_ascensionPanel.SwitchGameMode(_lobby.GameMode);
		_ascensionPanel.SetAscensionLevel(_lobby.Ascension);
		_ascensionPanel.SetMaxAscension(_lobby.MaxAscension);
	}

	public void RemotePlayerDisconnected(StartRunLobbyPlayer player)
	{
		_remotePlayerContainer.OnPlayerDisconnected(player);
		foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			if (item.RemoteSelectedPlayers.Contains(player.id) && player.character == item.Character)
			{
				item.OnRemotePlayerDeselected(player.id);
			}
		}
		UpdateRichPresence();
		UpdateGameModeDropdownOptionsAndVisibility();
	}

	public void BeginRun(string seed, List<ActModel> acts, IReadOnlyList<ModifierModel> modifiers)
	{
		NAudioManager.Instance?.StopMusic();
		_ascensionPanel.Cleanup();
		_ascensionPanel.Disable();
		_confirmButton.Disable();
		_unreadyButton.Disable();
		if (_lobby.NetService.Type == NetGameType.Singleplayer)
		{
			TaskHelper.RunSafely(StartNewSingleplayerRun(seed, acts, modifiers));
		}
		else
		{
			TaskHelper.RunSafely(StartNewMultiplayerRun(seed, acts, modifiers));
		}
	}

	public void LocalPlayerDisconnected(NetErrorInfo info)
	{
		if ((info.SelfInitiated && info.GetReason() == NetError.Quit) || !this.IsValid() || _stack == null)
		{
			return;
		}
		if (_stack.Peek() == this)
		{
			_stack.Pop();
		}
		if (TestMode.IsOff)
		{
			NErrorPopup nErrorPopup = NErrorPopup.Create(info);
			if (nErrorPopup != null)
			{
				NModalContainer.Instance.Add(nErrorPopup);
			}
		}
	}

	private void OnGameModeDropdownChanged()
	{
		if (_lobby.NetService.Type != NetGameType.Client)
		{
			Lobby.SetGameMode(_gameModeDropdown.SelectedGameMode);
		}
	}

	private void UpdateGameModeDropdownOptionsAndVisibility()
	{
		if (_lobby.NetService.Type == NetGameType.Client)
		{
			_gameModeDropdown.Disable();
		}
		int num = 1;
		List<GameMode> list = new List<GameMode>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<GameMode> span = CollectionsMarshal.AsSpan(list);
		int index = 0;
		span[index] = GameMode.Standard;
		List<GameMode> list2 = list;
		if (_lobby.Players.All((StartRunLobbyPlayer p) => p.unlockState.UnlockedEpochs.Contains(EpochModel.GetId<BlitzEpoch>())))
		{
			list2.Add(GameMode.Blitz);
		}
		if (_lobby.Players.All((StartRunLobbyPlayer p) => p.unlockState.UnlockedEpochs.Contains(EpochModel.GetId<DreadEpoch>())))
		{
			list2.Add(GameMode.Dread);
		}
		_gameModeDropdown.SetOptions(list2);
		_gameModeDropdownPositioner.Visible = list2.Count > 1;
		_gameModeDropdown.Visible = list2.Count > 1;
		if (_gameModeDropdown.Visible)
		{
			_gameModeDropdown.FocusNeighborBottom = _charButtonContainer.GetChild<NCharacterSelectButton>(0).GetPath();
			_seedInput.FocusNeighborLeft = _gameModeDropdown.GetPath();
			{
				foreach (NCharacterSelectButton item in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
				{
					item.FocusNeighborTop = _gameModeDropdown.GetPath();
				}
				return;
			}
		}
		_seedInput.FocusNeighborLeft = _seedInput.GetPath();
		foreach (NCharacterSelectButton item2 in _charButtonContainer.GetChildren().OfType<NCharacterSelectButton>())
		{
			item2.FocusNeighborTop = _seedInput.GetPath();
		}
	}

	private void AfterInitialized()
	{
		NGame.Instance.RemoteCursorContainer.Initialize(_lobby.InputSynchronizer, _lobby.Players.Select((StartRunLobbyPlayer p) => p.id));
		NGame.Instance.ReactionContainer.InitializeNetworking(_lobby.NetService);
		NGame.Instance.TimeoutOverlay.Initialize(_lobby.NetService, isGameLevel: true);
		_lobby.PlayerFailedToConnect += RemoteClientFailedToConnectToLocalHost;
		UpdateRichPresence();
		UpdateGameModeDropdownOptionsAndVisibility();
		if (!string.IsNullOrEmpty(_seedInput.Text))
		{
			_lobby.SetSeed(_seedInput.Text);
		}
		MegaCrit.Sts2.Core.Logging.Logger.logLevelTypeMap[LogType.Network] = ((_lobby.NetService.Type == NetGameType.Singleplayer) ? LogLevel.Info : LogLevel.Debug);
		MegaCrit.Sts2.Core.Logging.Logger.logLevelTypeMap[LogType.Actions] = ((_lobby.NetService.Type == NetGameType.Singleplayer) ? LogLevel.Info : LogLevel.VeryDebug);
		MegaCrit.Sts2.Core.Logging.Logger.logLevelTypeMap[LogType.GameSync] = ((_lobby.NetService.Type == NetGameType.Singleplayer) ? LogLevel.Info : LogLevel.VeryDebug);
		NGame.Instance.DebugSeedOverride = null;
	}

	private void UpdateControllerButton()
	{
		MultiplayerUiMode uiMode = _uiMode;
		if ((uint)(uiMode - 1) <= 1u)
		{
			_modifiersHotkeyIcon.Visible = NControllerManager.Instance.IsUsingDirectionalNavigation;
			_modifiersHotkeyIcon.UpdateInput(ModifiersHotkey);
		}
		else
		{
			_modifiersHotkeyIcon.Visible = false;
		}
	}

	private void TryFocusOnModifiersList()
	{
		Control control = GetViewport().GuiGetFocusOwner();
		if (control == null || !_modifiersList.IsAncestorOf(control))
		{
			MultiplayerUiMode uiMode = _uiMode;
			if ((uint)(uiMode - 1) <= 1u)
			{
				_modifiersList.DefaultFocusedControl?.TryGrabFocus();
			}
		}
	}
}
