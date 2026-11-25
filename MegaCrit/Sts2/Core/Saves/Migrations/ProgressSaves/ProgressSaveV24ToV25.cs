using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Saves.Migrations.Shared;

namespace MegaCrit.Sts2.Core.Saves.Migrations.ProgressSaves;

/// <summary>
/// Migrates renamed ModelIds in progress saves.
/// Same renames as SerializableRunV21ToV22, applied to the SerializableProgress schema so that
/// discovered_cards and card_stats keep resolving to a live model after a card rename.
/// </summary>
[Migration(typeof(SerializableProgress), 24, 25)]
public class ProgressSaveV24ToV25 : MigrationBase<SerializableProgress>
{
	protected override void ApplyMigration(MigratingData saveData)
	{
		Log.Info("Progress save migration v24 -> v25: Migrating renamed ModelIds");
		SharedMigrationHelper.ReplaceModelIds(saveData.GetRawNode(), SharedMigrationHelper.v114Renames);
	}
}
