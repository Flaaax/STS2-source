using System;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace MegaCrit.Sts2.Core.Saves;

/// <summary>
/// Holds progress data on a per-character basis.
/// Used by SerializableProgress
/// </summary>
public class CharacterStats
{
	[JsonPropertyName("id")]
	public ModelId? Id { get; init; }

	[JsonPropertyName("max_ascension")]
	public int MaxAscension { get; set; }

	/// <summary>
	/// The highest ascension at which the player has won a standard singleplayer run.
	/// </summary>
	[JsonPropertyName("highest_ascension_won")]
	public int HighestAscensionWon { get; set; }

	/// <summary>
	/// The player's preferred Ascension level in the Standard game mode.
	/// Is set when the player chooses an Ascension level that isn't the max level during character select
	/// OR the max ascension level is incremented (they played on their highest difficulty and won).
	/// </summary>
	[JsonPropertyName("preferred_ascension")]
	public int PreferredAscension { get; set; }

	[JsonPropertyName("standard_stats")]
	public CharacterModeStats StandardStats { get; set; } = new CharacterModeStats();

	[JsonPropertyName("standard_stats_multiplayer")]
	public CharacterModeStats StandardStatsMultiplayer { get; set; } = new CharacterModeStats();

	[JsonPropertyName("blitz_stats")]
	public CharacterModeStats BlitzStats { get; set; } = new CharacterModeStats();

	[JsonPropertyName("blitz_stats_multiplayer")]
	public CharacterModeStats BlitzStatsMultiplayer { get; set; } = new CharacterModeStats();

	[JsonPropertyName("dread_stats")]
	public CharacterModeStats DreadStats { get; set; } = new CharacterModeStats();

	[JsonPropertyName("dread_stats_multiplayer")]
	public CharacterModeStats DreadStatsMultiplayer { get; set; } = new CharacterModeStats();

	/// <summary>
	/// Win streak tracking for Dread, separate from the
	/// general win streak above (delete later?).
	/// Tracked separately for singleplayer and multiplayer runs.
	///
	/// The best streak is split into a "this version" and "old version" record rather than one
	/// combined best, since a balance patch can make older records invalid. Both
	/// halves carry the game version they were set on: "this version"'s tag is compared against the
	/// running game version to detect when it has gone stale (see
	/// <see cref="M:MegaCrit.Sts2.Core.Saves.Managers.ProgressSaveManager.UpdateDreadWinStreakOnVictory(MegaCrit.Sts2.Core.Saves.CharacterStats,System.Boolean)" />), at which point it rolls
	/// into the "old version" slot if it beats what's already there.
	/// </summary>
	[JsonPropertyName("best_singleplayer_dread_win_streak_this_version")]
	public int BestSingleplayerDreadWinStreakThisVersion { get; set; }

	[JsonPropertyName("best_singleplayer_dread_win_streak_this_version_tag")]
	public string? BestSingleplayerDreadWinStreakThisVersionTag { get; set; }

	[JsonPropertyName("best_singleplayer_dread_win_streak_old_version")]
	public int BestSingleplayerDreadWinStreakOldVersion { get; set; }

	[JsonPropertyName("best_singleplayer_dread_win_streak_old_version_tag")]
	public string? BestSingleplayerDreadWinStreakOldVersionTag { get; set; }

	[JsonPropertyName("current_singleplayer_dread_win_streak")]
	public int CurrentSingleplayerDreadWinStreak { get; set; }

	[JsonPropertyName("best_multiplayer_dread_win_streak_this_version")]
	public int BestMultiplayerDreadWinStreakThisVersion { get; set; }

	[JsonPropertyName("best_multiplayer_dread_win_streak_this_version_tag")]
	public string? BestMultiplayerDreadWinStreakThisVersionTag { get; set; }

	[JsonPropertyName("best_multiplayer_dread_win_streak_old_version")]
	public int BestMultiplayerDreadWinStreakOldVersion { get; set; }

	[JsonPropertyName("best_multiplayer_dread_win_streak_old_version_tag")]
	public string? BestMultiplayerDreadWinStreakOldVersionTag { get; set; }

	[JsonPropertyName("current_multiplayer_dread_win_streak")]
	public int CurrentMultiplayerDreadWinStreak { get; set; }

	/// <summary>
	/// Cumulative time played for this specific character (in seconds).
	/// </summary>
	[JsonPropertyName("playtime")]
	public long Playtime { get; set; }

	public CharacterModeStats GetStatsForMode(GameMode gameMode, bool isSingleplayer)
	{
		switch (gameMode)
		{
		case GameMode.Standard:
			if (isSingleplayer)
			{
				return StandardStats;
			}
			return StandardStatsMultiplayer;
		case GameMode.Blitz:
			if (isSingleplayer)
			{
				return BlitzStats;
			}
			return BlitzStatsMultiplayer;
		case GameMode.Dread:
			if (isSingleplayer)
			{
				return DreadStats;
			}
			return DreadStatsMultiplayer;
		case GameMode.Daily:
			throw new InvalidOperationException("Daily gamemode not supported in character stats.");
		default:
			if (TestMode.IsOn)
			{
				return StandardStats;
			}
			throw new ArgumentOutOfRangeException("gameMode", gameMode, null);
		}
	}
}
