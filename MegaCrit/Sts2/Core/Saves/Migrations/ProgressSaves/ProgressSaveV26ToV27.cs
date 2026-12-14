using System.Text.Json.Nodes;
using MegaCrit.Sts2.Core.Logging;

namespace MegaCrit.Sts2.Core.Saves.Migrations.ProgressSaves;

/// <summary>
/// Adds the HighestAscensionWon field to CharacterStats.
/// </summary>
[Migration(typeof(SerializableProgress), 26, 27)]
public class ProgressSaveV26ToV27 : MigrationBase<SerializableProgress>
{
	private static readonly string[] _propertyNames = new string[6] { "total_wins", "total_losses", "fastest_win_time", "best_win_streak", "current_streak", "badges" };

	protected override void ApplyMigration(MigratingData saveData)
	{
		Log.Info("Progress save migration v26 -> v27: Splitting character stats by mode");
		if (!(saveData.GetRawNode("character_stats") is JsonArray jsonArray))
		{
			return;
		}
		foreach (JsonNode item in jsonArray)
		{
			if (item == null)
			{
				continue;
			}
			JsonObject jsonObject = new JsonObject();
			string[] propertyNames = _propertyNames;
			foreach (string propertyName in propertyNames)
			{
				JsonNode jsonNode = item[propertyName];
				if (jsonNode != null)
				{
					jsonObject[propertyName] = jsonNode.DeepClone();
				}
				item.AsObject().Remove(propertyName);
			}
			item["standard_stats"] = jsonObject;
		}
	}
}
