using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Save;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Badges;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.DailyRun;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Timeline;

namespace MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;

public partial class NGameOverScreen : NClickableControl, IOverlayScreen, IScreenContext
{
	private static readonly StringName _threshold = new StringName("threshold");

	private RunState _runState;

	private PostRunProgressUpdateResult _result;

	private RunHistory _history;

	private Player _localPlayer;

	private NGameOverContinueButton _continueButton;

	private NViewRunButton _viewRunButton;

	private NReturnToMainMenuButton _mainMenuButton;

	private NGameOverContinueButton _leaderboardButton;

	private Control _badgeContainer;

	private GridContainer _scoreLineContainer;

	private readonly List<NScoreLine> _scoreLines = new List<NScoreLine>();

	private Control _scoreBar;

	private Control _scoreFg;

	private MegaLabel _scoreProgress;

	private MegaLabel _unlocksRemaining;

	private int _score;

	private int _scoreThreshold;

	private NDailyRunLeaderboard _leaderboard;

	private Control _creatureContainer;

	private NRunSummary _summaryContainer;

	private ColorRect _fullBlackBackstop;

	private ColorRect _summaryBackstop;

	private ColorRect _backstop;

	private NCommonBanner _banner;

	private MegaRichTextLabel _deathQuote;

	private MegaRichTextLabel _victoryDamageLabel;

	private Control _uiNode;

	private Control _screenshakeContainer;

	private MegaLabel _discoveryLabel;

	private string _encounterQuote;

	private bool _isAnimatingSummary;

	private ShaderMaterial _backstopMaterial;

	private Tween? _quoteTween;

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private static string ScenePath => SceneHelper.GetScenePath("screens/game_over_screen");

	public static IEnumerable<string> AssetPaths => new global::_003C_003Ez__ReadOnlySingleElementList<string>(ScenePath);

	public NetScreenType ScreenType => NetScreenType.GameOver;

	public bool UseSharedBackstop => false;

	public Control? FocusedControlFromTopBar
	{
		get
		{
			if (_badgeContainer.GetChildCount() > 0)
			{
				return _badgeContainer.GetChild<NBadge>(0);
			}
			if (_summaryContainer.DefaultFocusedControl != null)
			{
				return _summaryContainer.DefaultFocusedControl;
			}
			return this;
		}
	}

	public Control DefaultFocusedControl => this;

	public override void _Ready()
	{
		bool win = _runState.CurrentRoom?.IsVictoryRoom ?? false;
		_history = RunManager.Instance.History ?? new RunHistory
		{
			Win = win
		};
		_score = ScoreUtility.CalculateScore(_result.run, _history.Win);
		_uiNode = GetNode<Control>("%Ui");
		_continueButton = GetNode<NGameOverContinueButton>("%ContinueButton");
		_continueButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OpenSummaryScreen));
		_continueButton.Disable();
		_viewRunButton = GetNode<NViewRunButton>("%ViewRunButton");
		_viewRunButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OpenRunHistoryScreen));
		_mainMenuButton = GetNode<NReturnToMainMenuButton>("%MainMenuButton");
		_mainMenuButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnMainMenuButtonPressed));
		_scoreLineContainer = GetNode<GridContainer>("%ScoreLineContainer");
		_badgeContainer = GetNode<Control>("%BadgeContainer");
		_scoreBar = GetNode<Control>("%ScoreBar");
		_scoreFg = GetNode<Control>("%ScoreFg");
		_scoreProgress = GetNode<MegaLabel>("%ScoreProgress");
		_unlocksRemaining = GetNode<MegaLabel>("%UnlocksRemaining");
		_screenshakeContainer = GetNode<Control>("%ScreenshakeContainer");
		_leaderboardButton = GetNode<NGameOverContinueButton>("%LeaderboardButton");
		_leaderboardButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(ShowLeaderboard));
		_creatureContainer = GetNode<Control>("%CreatureContainer");
		_summaryContainer = GetNode<NRunSummary>("%RunSummaryContainer");
		_backstop = GetNode<ColorRect>("%Backstop");
		_fullBlackBackstop = GetNode<ColorRect>("%FullBlackBackstop");
		_backstopMaterial = (ShaderMaterial)_backstop.Material;
		_summaryBackstop = GetNode<ColorRect>("%SummaryBackstop");
		_leaderboard = GetNode<NDailyRunLeaderboard>("%DailyRunLeaderboard");
		_banner = GetNode<NCommonBanner>("%Banner");
		_victoryDamageLabel = GetNode<MegaRichTextLabel>("%VictoryDamageLabel");
		_discoveryLabel = GetNode<MegaLabel>("%DiscoveryLabel");
		_discoveryLabel.SetTextAutoSize(new LocString("game_over_screen", "DISCOVERY_HEADER").GetFormattedText());
		_deathQuote = GetNode<MegaRichTextLabel>("%DeathQuoteLabel");
		InitializeBannerAndQuote();
		_leaderboardButton.Disable();
		_viewRunButton.Disable();
		_mainMenuButton.Disable();
		_leaderboard.Visible = false;
	}

	public override void _ExitTree()
	{
		_cts.Cancel();
	}

	private bool DiscoveredAnyEpochs()
	{
		return _localPlayer.DiscoveredEpochs.Count > 0;
	}

	private void InitializeBannerAndQuote()
	{
		ModelId id = _localPlayer.Character.Id;
		if (_history.Win)
		{
			_banner.label.SetTextAutoSize(new LocString("game_over_screen", "BANNER.falseWin").GetRawText());
			_deathQuote.Text = string.Empty;
			long personalArchitectDamage = StatsManager.GetPersonalArchitectDamage();
			long? globalArchitectDamage = StatsManager.GetGlobalArchitectDamage();
			StringBuilder stringBuilder = new StringBuilder();
			LocString locString;
			if (globalArchitectDamage.HasValue)
			{
				locString = new LocString("game_over_screen", "VICTORY_DAMAGE");
				locString.Add("TotalDamage", globalArchitectDamage.Value);
			}
			else
			{
				locString = new LocString("game_over_screen", "VICTORY_DAMAGE_LOCAL");
			}
			locString.Add("PlayerDamage", _score);
			locString.Add("PersonalDamage", personalArchitectDamage);
			stringBuilder.Append(locString.GetFormattedText());
			if (_result.newMaxAscension > _result.oldMaxAscension && (_result.oldMaxAscension > 0 || !_result.isSingleplayer) && !GameModeHelper.AreAchievementsAndEpochsLockedForRun(_runState))
			{
				stringBuilder.Append("\n\n");
				LocString locString2 = new LocString("game_over_screen", "VICTORY_UNLOCKED_ASCENSION");
				locString2.Add("AscensionLevel", _runState.AscensionLevel + 1);
				locString2.Add("IsMultiplayer", !_result.isSingleplayer);
				stringBuilder.Append(locString2.GetFormattedText());
			}
			_victoryDamageLabel.Text = stringBuilder.ToString();
		}
		else
		{
			LocTable table = LocManager.Instance.GetTable("game_over_screen");
			IReadOnlyList<LocString> locStringsWithPrefix = table.GetLocStringsWithPrefix("BANNER.lose");
			_banner.label.SetTextAutoSize(Rng.Chaotic.NextItem(locStringsWithPrefix).GetRawText());
			IReadOnlyList<LocString> locStringsWithPrefix2 = table.GetLocStringsWithPrefix("QUOTES");
			_deathQuote.Text = Rng.Chaotic.NextItem(locStringsWithPrefix2).GetFormattedText();
		}
		_encounterQuote = NRunHistory.GetDeathQuote(_history, id, NRunHistory.GetGameOverType(_history));
	}

	private async Task AnimateInQuote()
	{
		if (_deathQuote.Modulate.A != 0f)
		{
			_quoteTween?.Kill();
			_quoteTween = CreateTween();
			_quoteTween.TweenProperty(_deathQuote, "modulate:a", 0f, 0.25);
			if (await _quoteTween.AwaitFinished(this) != TweenOutcome.Finished)
			{
				return;
			}
			_deathQuote.Text = _encounterQuote;
			_quoteTween.Kill();
			await Cmd.Wait(1f, _cts.Token);
		}
		if (this.IsValid())
		{
			_quoteTween?.Kill();
			_quoteTween = CreateTween().SetParallel();
			if (_history.Win)
			{
				_quoteTween.TweenProperty(_victoryDamageLabel, "visible_ratio", 1f, 2.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Sine);
				_quoteTween.TweenProperty(_victoryDamageLabel, "modulate:a", 1f, 2.0);
				await _quoteTween.AwaitFinished(this);
			}
			else
			{
				_quoteTween.TweenProperty(_deathQuote, "position:y", 156f, 2.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo)
					.From(90f);
				_quoteTween.TweenProperty(_deathQuote, "modulate:a", 1f, 1.5);
			}
		}
	}

	/// <summary>
	/// Create an instance of this screen.
	/// Null if we're in test mode.
	/// </summary>
	public static NGameOverScreen? Create(RunState runState, PostRunProgressUpdateResult result)
	{
		if (TestMode.IsOn)
		{
			return null;
		}
		NGameOverScreen nGameOverScreen = PreloadManager.Cache.GetScene(ScenePath).Instantiate<NGameOverScreen>(PackedScene.GenEditState.Disabled);
		nGameOverScreen._runState = runState;
		nGameOverScreen._result = result;
		nGameOverScreen._localPlayer = LocalContext.GetMe(runState);
		return nGameOverScreen;
	}

	/// <summary>
	/// Called when the player continues to the score/badge breakdown.
	/// </summary>
	/// <param name="_"></param>
	private void OpenSummaryScreen(NButton _)
	{
		_isAnimatingSummary = true;
		_continueButton.Disable();
		_victoryDamageLabel.Visible = false;
		Tween tween = CreateTween();
		tween.TweenProperty(_summaryBackstop, "modulate", Colors.White, 0.5);
		TaskHelper.RunSafely(AnimateInQuote());
		TaskHelper.RunSafely(AnimateRunSummary());
	}

	/// <summary>
	/// Animates the second page of our Game Over screen
	/// </summary>
	/// <exception cref="T:System.InvalidOperationException"></exception>
	private async Task AnimateRunSummary()
	{
		Tween tween = CreateTween();
		tween.TweenProperty(_banner, "position:y", _banner.Position.Y - 32f, 0.5).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		_summaryContainer.Visible = true;
		await AnimateScoreLines();
		await AnimateBadges();
		await AnimateScoreBar();
		await AnimateDiscoveries();
		for (int i = 0; i < _badgeContainer.GetChildCount(); i++)
		{
			_badgeContainer.GetChild<NBadge>(i).FocusNeighborLeft = ((i > 0) ? _badgeContainer.GetChild<NBadge>(i - 1).GetPath() : _badgeContainer.GetChild<NBadge>(_badgeContainer.GetChildCount() - 1).GetPath());
			_badgeContainer.GetChild<NBadge>(i).FocusNeighborRight = ((i < _badgeContainer.GetChildCount() - 1) ? _badgeContainer.GetChild<NBadge>(i + 1).GetPath() : _badgeContainer.GetChild<NBadge>(0).GetPath());
			_badgeContainer.GetChild<NBadge>(i).FocusNeighborTop = _badgeContainer.GetChild<NBadge>(i).GetPath();
			_badgeContainer.GetChild<NBadge>(i).FocusNeighborBottom = ((_summaryContainer.DefaultFocusedControl != null) ? _summaryContainer.DefaultFocusedControl.GetPath() : _badgeContainer.GetChild<NBadge>(i).GetPath());
		}
		_summaryContainer.SetControllerNav((_badgeContainer.GetChildCount() > 0) ? _badgeContainer.GetChild<Control>(0) : null);
		if (_badgeContainer.GetChildCount() > 0)
		{
			base.FocusNeighborBottom = _badgeContainer.GetChild<NBadge>(0).GetPath();
			base.FocusNeighborTop = _badgeContainer.GetChild<NBadge>(0).GetPath();
			base.FocusNeighborLeft = _badgeContainer.GetChild<NBadge>(0).GetPath();
			base.FocusNeighborRight = _badgeContainer.GetChild<NBadge>(0).GetPath();
		}
		else if (_summaryContainer.DefaultFocusedControl != null)
		{
			base.FocusNeighborBottom = _summaryContainer.DefaultFocusedControl.GetPath();
			base.FocusNeighborTop = _summaryContainer.DefaultFocusedControl.GetPath();
			base.FocusNeighborLeft = _summaryContainer.DefaultFocusedControl.GetPath();
			base.FocusNeighborRight = _summaryContainer.DefaultFocusedControl.GetPath();
		}
		if (_history.GameMode == GameMode.Daily)
		{
			_leaderboard.Initialize(RunManager.Instance.DailyTime.Value, _runState.Players.Select((Player p) => p.NetId), allowPagination: false);
			_leaderboardButton.Visible = true;
			_leaderboardButton.Enable();
			return;
		}
		if (DiscoveredAnyEpochs())
		{
			_mainMenuButton.SetLabelForUnlock();
		}
		_mainMenuButton.Visible = true;
		_mainMenuButton.Enable();
	}

	private async Task AnimateScoreLines()
	{
		SerializableRun run = _result.run;
		_scoreLines.Clear();
		AddScoreLine("SCORE_LINE.floorsClimbed", "FloorCount", _runState.TotalFloor, $"+{ScoreUtility.GetScoreForFloor(run.MapPointHistory)}", "res://images/ui/game_over_screen/score_floor.png");
		if (run.GameMode != GameMode.Blitz)
		{
			int amount = run.MapPointHistory.SelectMany((List<MapPointHistoryEntry> actEntries) => actEntries).Sum((MapPointHistoryEntry e) => e.GetEntry(_localPlayer.NetId).GoldGained);
			AddScoreLine("SCORE_LINE.goldGained", "GoldAmount", amount, $"+{ScoreUtility.GetScoreForGoldGained(run.MapPointHistory, run.Players.Count)}", "res://images/ui/game_over_screen/score_gold.png");
		}
		int elitesKilledCount = ScoreUtility.GetElitesKilledCount(run.MapPointHistory);
		if (elitesKilledCount > 0)
		{
			AddScoreLine("SCORE_LINE.elitesKilled", "EliteCount", elitesKilledCount, $"+{ScoreUtility.GetScoreForElitesKilled(elitesKilledCount)}", "res://images/ui/game_over_screen/score_elite.png");
		}
		int bossesSlainCount = ScoreUtility.GetBossesSlainCount(run.MapPointHistory, _history.Win);
		if (bossesSlainCount > 0)
		{
			AddScoreLine("SCORE_LINE.bossesSlain", "BossCount", bossesSlainCount, $"+{ScoreUtility.GetScoreForBossesSlain(bossesSlainCount)}", "res://images/ui/game_over_screen/score_boss.png");
		}
		if (run.GameMode == GameMode.Dread)
		{
			AddScoreLine("SCORE_LINE.dread", null, 0, "x3", "res://images/ui/game_over_screen/score_dread.png");
		}
		else
		{
			int ascension = _history.Ascension;
			if (ascension > 0)
			{
				AddScoreLine("SCORE_LINE.ascension", "AscensionLevel", ascension, "x" + GetAscensionMulti(ascension), "res://images/ui/game_over_screen/score_ascension.png");
			}
		}
		foreach (NScoreLine scoreLine in _scoreLines)
		{
			await scoreLine.AnimateIn();
		}
		await Cmd.Wait(0.5f, _cts.Token);
	}

	private async Task AnimateBadges()
	{
		SerializableRun run = _result.run;
		List<Badge> badges = ScoreUtility.GetBadges(run, _localPlayer.NetId, _history.Win);
		foreach (Badge item in badges)
		{
			_badgeContainer.AddChildSafely(NBadge.Create(item));
		}
		if (!GameModeHelper.AreAchievementsAndEpochsLockedForSerializableRun(run))
		{
			SaveBadgesToProgress(run, badges);
			SaveManager.Instance.SaveProgressFile();
		}
		await Cmd.Wait(0.25f, _cts.Token);
		foreach (NBadge item2 in _badgeContainer.GetChildren().OfType<NBadge>())
		{
			await item2.AnimateIn();
		}
		await Cmd.Wait(0.5f, _cts.Token);
	}

	/// <summary>
	/// Based on the badges you get, save them to the progress file.
	/// </summary>
	private void SaveBadgesToProgress(SerializableRun run, List<Badge> badgesToSave)
	{
		CharacterStats characterStats = SaveManager.Instance.Progress.CharacterStats[_localPlayer.Character.Id];
		CharacterModeStats statsForMode = characterStats.GetStatsForMode(run.GameMode, run.Players.Count == 1);
		foreach (Badge badge in badgesToSave)
		{
			BadgeStats badgeStats = statsForMode.Badges.FirstOrDefault((BadgeStats b) => b.Id.Equals(badge.Id) && b.Rarity == badge.Rarity);
			if (badgeStats == null)
			{
				BadgeStats item = new BadgeStats
				{
					Id = badge.Id,
					Count = 1,
					Rarity = badge.Rarity
				};
				statsForMode.Badges.Add(item);
				Log.Info("You got a new badge: " + badge.Id);
			}
			else
			{
				badgeStats.Count++;
				Log.Info($"You got badge: {badge.Id} again. Now you have {badgeStats.Count}!");
			}
		}
	}

	/// <summary>
	/// Helper function to create score lines, add child, and place it in a list to bulk animate later.
	/// </summary>
	private void AddScoreLine(string locEntryKey, string? locAmountKey = null, int amount = 0, string scoreLabel = "ERROR", string? iconPath = null)
	{
		LocString locString = new LocString("game_over_screen", locEntryKey);
		if (locAmountKey != null)
		{
			locString.Add(locAmountKey, amount);
		}
		Texture2D icon = ((iconPath == null) ? null : PreloadManager.Cache.GetTexture2D(iconPath));
		NScoreLine nScoreLine = NScoreLine.Create(locString.GetFormattedText(), scoreLabel, icon);
		_scoreLineContainer.AddChildSafely(nScoreLine);
		_scoreLines.Add(nScoreLine);
	}

	private async Task AnimateScoreBar()
	{
		int unlocksRemaining = SaveManager.Instance.GetUnlocksRemaining();
		LocString locString = new LocString("game_over_screen", "SCORE.unlocksRemaining");
		locString.Add("UnlockCount", unlocksRemaining);
		_unlocksRemaining.SetTextAutoSize(locString.GetFormattedText());
		if (unlocksRemaining > 0)
		{
			int currentScore = SaveManager.Instance.GetCurrentScore();
			_scoreThreshold = GetScoreThreshold(unlocksRemaining);
			_scoreProgress.SetTextAutoSize($"[{currentScore}/{_scoreThreshold}]");
			_scoreFg.Scale = new Vector2((float)currentScore / (float)_scoreThreshold, 1f);
			Tween scoreTween = CreateTween();
			scoreTween.TweenProperty(_scoreBar, "modulate:a", 1f, 0.3);
			if (await scoreTween.AwaitFinished(this) != TweenOutcome.Finished)
			{
				return;
			}
			if (currentScore + _score >= _scoreThreshold)
			{
				Log.Info("New Unlock, yay!");
				MegaLabel node = GetNode<MegaLabel>("%UnlockText");
				currentScore -= _scoreThreshold;
				int newThreshold = GetScoreThreshold(unlocksRemaining - 1);
				string locEntryKey = ((newThreshold == 0) ? "SCORE.unlockedAllMessage" : "SCORE.unlockedEpochMessage");
				node.SetTextAutoSize(new LocString("game_over_screen", locEntryKey).GetFormattedText());
				scoreTween = CreateTween().SetParallel();
				scoreTween.TweenInterval(1.0);
				scoreTween.Chain();
				scoreTween.TweenMethod(Callable.From<int>(TweenScore), currentScore + _scoreThreshold, _scoreThreshold, 1.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
				scoreTween.TweenProperty(_scoreFg, "scale:x", 1f, 1.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
				scoreTween.Chain();
				scoreTween.TweenCallback(Callable.From(PlayUnlockSfx));
				scoreTween.TweenProperty(node, "modulate:a", 1f, 0.25);
				scoreTween.TweenProperty(node, "position:y", -60f, 0.25).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Spring);
				if (await scoreTween.AwaitFinished(this) != TweenOutcome.Finished)
				{
					return;
				}
				EpochModel epochModel = SaveManager.Instance.GrantNextUnlock();
				if (epochModel != null)
				{
					NGame.Instance.AddChildSafely(NGainEpochVfx.Create(epochModel));
					_localPlayer.DiscoveredEpochs.Add(epochModel.Id);
					LocalContext.GetMe(_result.run).DiscoveredEpochs.Add(epochModel.Id);
				}
				LocString locString2 = new LocString("game_over_screen", "SCORE.unlocksRemaining");
				locString2.Add("UnlockCount", unlocksRemaining - 1);
				_unlocksRemaining.SetTextAutoSize(locString2.GetFormattedText());
				_scoreThreshold = newThreshold;
				currentScore += _score;
				int currentScore2;
				if (newThreshold == 0 || currentScore == 0)
				{
					Log.Info("Player has gotten all unlocks or they've overflowed exactly 0");
					currentScore2 = 0;
				}
				else if (currentScore >= newThreshold)
				{
					Log.Info("Score is too awesome. Disallow double unlock.");
					currentScore2 = newThreshold - 1;
				}
				else
				{
					Log.Info("Animate overflow score.");
					currentScore2 = currentScore;
				}
				SaveManager.Instance.Progress.CurrentScore = currentScore2;
				SaveManager.Instance.SaveProgressFile();
				if (newThreshold != 0 && currentScore != 0)
				{
					scoreTween.Kill();
					scoreTween = CreateTween().SetParallel();
					if (currentScore >= newThreshold)
					{
						scoreTween.TweenInterval(0.5);
						scoreTween.Chain();
						scoreTween.TweenMethod(Callable.From<int>(TweenScore), 0, newThreshold * 99 / 100, 1.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
						scoreTween.TweenProperty(_scoreFg, "scale:x", 1f, 1.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic)
							.From(0f);
					}
					else
					{
						scoreTween.Chain();
						scoreTween.TweenInterval(0.5);
						scoreTween.Chain();
						scoreTween.TweenMethod(Callable.From<int>(TweenScore), 0, currentScore, 1.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
						scoreTween.TweenProperty(_scoreFg, "scale:x", (float)currentScore / (float)newThreshold, 1.0).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic)
							.From(0f);
					}
					if (await scoreTween.AwaitFinished(this) == TweenOutcome.Finished)
					{
					}
				}
			}
			else
			{
				Log.Info("Not enough score to level up");
				scoreTween = CreateTween().SetParallel();
				scoreTween.TweenInterval(0.5);
				scoreTween.TweenMethod(Callable.From<int>(TweenScore), currentScore, currentScore + _score, 1.0);
				scoreTween.TweenProperty(_scoreFg, "scale:x", (float)(currentScore + _score) / (float)_scoreThreshold, 1.0);
				SaveManager.Instance.Progress.CurrentScore += _score;
				SaveManager.Instance.SaveProgressFile();
			}
		}
		else
		{
			Log.Info("This player has all unlocks. No action");
		}
	}

	private void PlayUnlockSfx()
	{
		Log.Info("TODO: Play the ding unlock sfx here pls");
	}

	private void TweenScore(int value)
	{
		_scoreProgress.SetTextAutoSize($"[{value}/{_scoreThreshold}]");
	}

	/// <summary>
	/// The score the player needs for their next unlock, given how many they have left to earn.
	/// Returns 0 once they have them all, which is what hides the score bar.
	/// </summary>
	/// <param name="unlocksRemaining">Unlocks the player has still to earn.</param>
	/// <returns>Score needed for the next unlock, or 0 if there is no next unlock.</returns>
	public static int GetScoreThreshold(int unlocksRemaining)
	{
		int num = SaveManager.TotalAgnosticUnlocks - unlocksRemaining;
		if (num < 0 || num >= EpochModel.AgnosticUnlocks.Count)
		{
			return 0;
		}
		return EpochModel.AgnosticUnlocks[num].ScoreThreshold;
	}

	private void ShowLeaderboard(NButton _)
	{
		_banner.ChangeText(new LocString("main_menu_ui", "DAILY_RUN_MENU.LEADERBOARDS.title").GetRawText());
		Tween tween = CreateTween().SetParallel();
		NDailyRunLeaderboard leaderboard = _leaderboard;
		Color modulate = _leaderboard.Modulate;
		modulate.A = 0f;
		leaderboard.Modulate = modulate;
		tween.TweenProperty(_leaderboard, "modulate:a", 1f, 0.5);
		tween.TweenProperty(_summaryContainer, "modulate:a", 0f, 0.5);
		tween.TweenProperty(_deathQuote, "modulate:a", 0f, 0.5);
		tween.Chain().TweenCallback(Callable.From(HideSummary));
		_leaderboard.Visible = true;
		_leaderboardButton.Disable();
		if (DiscoveredAnyEpochs())
		{
			_mainMenuButton.SetLabelForUnlock();
		}
		_mainMenuButton.Visible = true;
		_mainMenuButton.Enable();
	}

	private void HideSummary()
	{
		_summaryContainer.Visible = false;
		_deathQuote.Visible = false;
	}

	private async Task AnimateDiscoveries()
	{
		await _summaryContainer.AnimateInDiscoveries(_runState, _cts.Token);
		_isAnimatingSummary = false;
	}

	private void OpenRunHistoryScreen(NButton _)
	{
		Control child = ResourceLoader.Load<PackedScene>("res://scenes/screens/run_history_screen/run_history_screen_via_game_over_screen.tscn", null, ResourceLoader.CacheMode.Reuse).Instantiate<Control>(PackedScene.GenEditState.Disabled);
		this.AddChildSafely(child);
	}

	private void OnMainMenuButtonPressed(NButton _)
	{
		if (RunManager.Instance.NetService.Type == NetGameType.Host)
		{
			RunManager.Instance.NetService.Disconnect(NetError.QuitGameOver);
		}
		_mainMenuButton.Disable();
		if (DiscoveredAnyEpochs())
		{
			OpenTimeline();
		}
		else
		{
			ReturnToMainMenu();
		}
	}

	private void OpenTimeline()
	{
		TaskHelper.RunSafely(TransitionOutToTimeline());
	}

	private void ReturnToMainMenu()
	{
		TaskHelper.RunSafely(TransitionOutToMainMenu());
	}

	private async Task TransitionOutToTimeline()
	{
		await NGame.Instance.GoToTimelineAfterRun();
	}

	private async Task TransitionOutToMainMenu()
	{
		await NGame.Instance.ReturnToMainMenuAfterRun();
	}

	public void AfterOverlayOpened()
	{
		MoveCreaturesToDifferentLayerAndDisableUi();
		TaskHelper.RunSafely(AnimateIn());
	}

	/// <summary>
	/// We move the Creature nodes so they render above the game over screen backstop!
	/// Drama!
	/// </summary>
	private void MoveCreaturesToDifferentLayerAndDisableUi()
	{
		List<NCreatureVisuals> list = new List<NCreatureVisuals>();
		List<NCreature> list2;
		if (NCombatRoom.Instance != null)
		{
			if (NCombatRoom.Instance.Mode == CombatRoomMode.ActiveCombat)
			{
				NCombatRoom.Instance.Ui.AnimOut();
			}
			list2 = NCombatRoom.Instance.CreatureNodes.ToList();
			list = list2.Select((NCreature c) => c.Visuals).ToList();
		}
		else if (NMerchantRoom.Instance != null)
		{
			list2 = new List<NCreature>();
			foreach (NMerchantCharacter playerVisual in NMerchantRoom.Instance.PlayerVisuals)
			{
				playerVisual.PlayAnimation("die");
				playerVisual.Reparent(_creatureContainer);
			}
		}
		else if (NRestSiteRoom.Instance != null)
		{
			list2 = new List<NCreature>();
			list = new List<NCreatureVisuals>();
			foreach (Player player in _runState.Players)
			{
				NCreatureVisuals nCreatureVisuals = player.Creature.CreateVisuals();
				list.Add(nCreatureVisuals);
				_creatureContainer.AddChildSafely(nCreatureVisuals);
				nCreatureVisuals.SpineAnimation.SetAnimation("die", loop: false);
				NRestSiteCharacter characterForPlayer = NRestSiteRoom.Instance.GetCharacterForPlayer(player);
				nCreatureVisuals.GlobalPosition = characterForPlayer.GlobalPosition;
				nCreatureVisuals.Scale = characterForPlayer.Scale;
				characterForPlayer.Visible = false;
				Vector2 vector = new Vector2(100f, 100f);
				nCreatureVisuals.Position += vector * new Vector2(Math.Sign(nCreatureVisuals.Scale.X), Math.Sign(nCreatureVisuals.Scale.Y));
			}
		}
		else
		{
			list2 = new List<NCreature>();
			list = new List<NCreatureVisuals>();
			foreach (Player player2 in _runState.Players)
			{
				NCreatureVisuals nCreatureVisuals2 = player2.Creature.CreateVisuals();
				list.Add(nCreatureVisuals2);
				_creatureContainer.AddChildSafely(nCreatureVisuals2);
				nCreatureVisuals2.SpineAnimation.SetAnimation("die", loop: false);
			}
			float num = Math.Min(250f, (base.Size.X - 200f) / (float)(list.Count - 1));
			float num2 = (float)(list.Count - 1) * (0f - num) * 0.5f;
			foreach (NCreatureVisuals item in list)
			{
				item.Position = _creatureContainer.Size * 0.5f + new Vector2(num2, 200f);
				num2 += num;
			}
		}
		list2.Sort((NCreature c1, NCreature c2) => c1.GetIndex().CompareTo(c2.GetIndex()));
		foreach (NCreature item2 in list2)
		{
			item2.AnimHideIntent();
			item2.AnimateOutStateDisplay();
		}
		foreach (NCreatureVisuals item3 in list)
		{
			item3.Reparent(_creatureContainer);
		}
	}

	/// <summary>
	/// Called when the Game Over screen appears (immediately upon Death/Victory)
	/// </summary>
	private async Task AnimateIn()
	{
		Tween backstopTween = CreateTween();
		_uiNode.Modulate = StsColors.transparentWhite;
		if (NEventRoom.Instance != null)
		{
			ColorRect fullBlackBackstop = _fullBlackBackstop;
			Color modulate = _fullBlackBackstop.Modulate;
			modulate.A = 0f;
			fullBlackBackstop.Modulate = modulate;
			_fullBlackBackstop.Visible = true;
			backstopTween.TweenProperty(_fullBlackBackstop, "modulate:a", 1f, 0.2);
			foreach (NCreatureVisuals item in _creatureContainer.GetChildren().OfType<NCreatureVisuals>())
			{
				modulate = item.Modulate;
				modulate.A = 0f;
				item.Modulate = modulate;
				backstopTween.Parallel().TweenProperty(item, "modulate:a", 1f, 0.2);
			}
		}
		Variant shaderParameter = _backstopMaterial.GetShaderParameter(_threshold);
		backstopTween.TweenMethod(Callable.From<float>(UpdateBackstopMaterial), shaderParameter, 1f, 1.5).SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
		if (await backstopTween.AwaitFinished(this) == TweenOutcome.Finished)
		{
			_banner.AnimateIn();
			backstopTween.Kill();
			Tween tween = CreateTween();
			tween.TweenProperty(_uiNode, "modulate:a", 1f, 0.25);
			if (await tween.AwaitFinished(this) == TweenOutcome.Finished)
			{
				TaskHelper.RunSafely(AnimateInQuote());
				_continueButton.Enable();
			}
		}
	}

	private void UpdateBackstopMaterial(float value)
	{
		_backstopMaterial.SetShaderParameter(_threshold, value);
	}

	public void AfterOverlayClosed()
	{
		this.QueueFreeSafely();
	}

	public void AfterOverlayShown()
	{
		NGame.Instance.SetScreenShakeTarget(_screenshakeContainer);
		base.Visible = true;
	}

	public void AfterOverlayHidden()
	{
		base.Visible = false;
	}

	/// <summary>
	/// Little helper function that creates the x1.1 sort of string for the Score Line.
	/// </summary>
	private string GetAscensionMulti(int ascension)
	{
		int value = ascension / 10 + 1;
		int num = ascension % 10;
		if (num != 0)
		{
			return $"{value}.{num}";
		}
		return value.ToString();
	}
}
