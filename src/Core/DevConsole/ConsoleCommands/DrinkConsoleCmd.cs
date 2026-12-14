using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;

namespace MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

/// <summary>
/// Uses a potion from the issuing player's belt through the same request the potion slot makes, so the use is
/// ordered by the host and runs on every peer like any other. Named for the button on the potion popup; a potion
/// that is thrown takes a target index.
/// </summary>
public class DrinkConsoleCmd : AbstractConsoleCmd
{
	public override string CmdName => "drink";

	public override string Args => "<slot:int> [target-index:int]";

	public override string Description => "Drinks or throws the potion in a belt slot (0 is the first). Target index as for 'power': 0 is the first player, enemies follow the players.";

	public override bool IsNetworked => false;

	public override CmdResult Process(Player? issuingPlayer, string[] args)
	{
		int num = args.Length;
		if ((num < 1 || num > 2) ? true : false)
		{
			return new CmdResult(success: false, "Expected a slot and at most one target index.\n" + Args);
		}
		if (issuingPlayer == null)
		{
			return new CmdResult(success: false, "There is no player to use a potion as.");
		}
		if (!RunManager.Instance.IsInProgress)
		{
			return new CmdResult(success: false, "A run is not in progress.");
		}
		if (!int.TryParse(args[0], out var result) || result < 0 || result >= issuingPlayer.PotionSlots.Count)
		{
			return new CmdResult(success: false, $"'{args[0]}' is not a belt slot. Valid range: 0-{issuingPlayer.PotionSlots.Count - 1}");
		}
		PotionModel potionModel = issuingPlayer.PotionSlots[result];
		if (potionModel == null)
		{
			return new CmdResult(success: false, $"Belt slot {result} is empty.");
		}
		Creature creature = issuingPlayer.Creature;
		if (potionModel.IsQueued || creature.IsDead)
		{
			return new CmdResult(success: false, potionModel.Id.Entry + " cannot be used: it is already being used, or its owner is dead.");
		}
		if (!issuingPlayer.CanUseOrRemovePotions || RunManager.Instance.IsPotionUseLocked)
		{
			return new CmdResult(success: false, "Potions cannot be used right now: they are locked, or the run is changing rooms.");
		}
		NPlayerHand? instance = NPlayerHand.Instance;
		bool flag = (instance != null && instance.IsInCardSelection) || NOverlayStack.Instance?.Peek() is ICardSelectionScreen;
		bool canUseInCombatNow = CombatManager.Instance.IsInProgress && creature.CombatState?.CurrentSide == creature.Side && creature.IsAlive && !flag && !CombatManager.Instance.PlayerActionsDisabled;
		if (!NPotionPopup.CanEnableUseButton(potionModel.Usage, canUseInCombatNow, potionModel.PassesCustomUsabilityCheck))
		{
			return new CmdResult(success: false, $"{potionModel.Id.Entry} cannot be used right now (usage {potionModel.Usage}): outside its combat, outside your turn, during a card selection, or not usable by hand.");
		}
		Creature creature2 = null;
		if (args.Length == 2 && !ConsoleTargets.TryGetCreature(args[1], out creature2, out string error))
		{
			return new CmdResult(success: false, error);
		}
		if (creature2 == null && potionModel.TargetType == TargetType.AnyEnemy)
		{
			return new CmdResult(success: false, potionModel.Id.Entry + " needs a target index: it is thrown at an enemy.");
		}
		if (creature2 != null && !potionModel.IsValidTarget(creature2))
		{
			return new CmdResult(success: false, "That is not a valid target for " + potionModel.Id.Entry + ".");
		}
		potionModel.EnqueueManualUse(creature2);
		return new CmdResult(success: true, $"Used potion {potionModel.Id.Entry} from slot {result}");
	}
}
