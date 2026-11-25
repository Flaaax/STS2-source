using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Saves.Migrations.Shared;

namespace MegaCrit.Sts2.Core.Saves.Migrations.SerializableRuns;

/// <summary>
/// Migrates renamed ModelIds:
/// - CARD.RAPID_SHOT -&gt; CARD.TWIN_SHOT (class RapidShot reworked and renamed to TwinShot)
/// </summary>
[Migration(typeof(SerializableRun), 21, 22)]
public class SerializableRunV21ToV22 : MigrationBase<SerializableRun>
{
	protected override void ApplyMigration(MigratingData saveData)
	{
		Log.Info("SerializableRun migration v21 -> v22: Migrating renamed ModelIds");
		SharedMigrationHelper.ReplaceModelIds(saveData.GetRawNode(), SharedMigrationHelper.v114Renames);
	}
}
