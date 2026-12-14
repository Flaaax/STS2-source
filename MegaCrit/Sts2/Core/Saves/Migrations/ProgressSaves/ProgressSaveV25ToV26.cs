using System;
using System.Text.Json.Nodes;
using MegaCrit.Sts2.Core.Logging;

namespace MegaCrit.Sts2.Core.Saves.Migrations.ProgressSaves;

/// <summary>
/// Adds the HighestAscensionWon field to CharacterStats.
/// </summary>
[Migration(typeof(SerializableProgress), 25, 26)]
public class ProgressSaveV25ToV26 : MigrationBase<SerializableProgress>
{
	protected override void ApplyMigration(MigratingData saveData)
	{
		Log.Info("Progress save migration v25 -> v26: Adding HighestAscensionWon");
		if (!(saveData.GetRawNode("character_stats") is JsonArray jsonArray))
		{
			return;
		}
		foreach (JsonNode item in jsonArray)
		{
			if (item != null)
			{
				int num = item["max_ascension"]?.GetValue<int>() ?? 0;
				if (num == 10)
				{
					item["highest_ascension_won"] = 10;
				}
				else
				{
					item["highest_ascension_won"] = Math.Max(num - 1, 0);
				}
			}
		}
	}
}
