using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MegaCrit.Sts2.Core.Saves;

public class CharacterModeStats
{
	[JsonPropertyName("total_wins")]
	public int TotalWins { get; set; }

	[JsonPropertyName("total_losses")]
	public int TotalLosses { get; set; }

	[JsonPropertyName("fastest_win_time")]
	public long FastestWinTime { get; set; } = -1L;

	[JsonPropertyName("best_win_streak")]
	public long BestWinStreak { get; set; }

	[JsonPropertyName("current_streak")]
	public long CurrentWinStreak { get; set; }

	[JsonPropertyName("badges")]
	public List<BadgeStats> Badges { get; set; } = new List<BadgeStats>();
}
