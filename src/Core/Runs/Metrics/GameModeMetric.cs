using System.Text.Json.Serialization;

namespace MegaCrit.Sts2.Core.Runs.Metrics;

public class GameModeMetric
{
	[JsonPropertyName("buildId")]
	public required string BuildId { get; init; }

	[JsonPropertyName("buildType")]
	public required string BuildType { get; init; }

	[JsonPropertyName("gameMode")]
	public required string GameMode { get; init; }
}
