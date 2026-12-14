using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.FoolArrows;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Cards;

namespace MegaCrit.Sts2.Core.Models.Powers;

public sealed class ShowOffPower : PowerModel
{
	private class Data
	{
		public CardModel? shotSource;

		public AttackCommand? shotCommand;
	}

	private ShowOff? _showOffInstance;

	public override PowerType Type => PowerType.Buff;

	public override PowerStackType StackType => PowerStackType.Counter;

	public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;

	public ShowOff? ShowOffInstance
	{
		get
		{
			return _showOffInstance;
		}
		set
		{
			AssertMutable();
			_showOffInstance = value;
		}
	}

	protected override object InitInternalData()
	{
		return new Data();
	}

	public override Task AfterArrowShot(Player owner, ArrowSlot? arrow, PlayerChoiceContext context, CardModel? source)
	{
		if (owner.Creature != base.Owner)
		{
			return Task.CompletedTask;
		}
		if (arrow == null)
		{
			return Task.CompletedTask;
		}
		if (source == null)
		{
			return Task.CompletedTask;
		}
		Data internalData = GetInternalData<Data>();
		if (internalData.shotSource != null)
		{
			return Task.CompletedTask;
		}
		internalData.shotSource = source;
		return Task.CompletedTask;
	}

	public override Task BeforeAttack(AttackCommand command)
	{
		if (command.Attacker != base.Owner)
		{
			return Task.CompletedTask;
		}
		Data internalData = GetInternalData<Data>();
		if (internalData.shotSource == null || internalData.shotCommand != null)
		{
			return Task.CompletedTask;
		}
		if (command.ModelSource != internalData.shotSource)
		{
			return Task.CompletedTask;
		}
		internalData.shotCommand = command;
		return Task.CompletedTask;
	}

	public override async Task AfterDeath(PlayerChoiceContext choiceContext, Creature target, CardModel? source, bool wasRemovalPrevented, float deathAnimLength)
	{
		Data internalData = GetInternalData<Data>();
		if (internalData.shotCommand != null && source == internalData.shotSource && target.Side != base.Owner.Side && !wasRemovalPrevented && CountsAsKill(target))
		{
			internalData.shotSource = null;
			internalData.shotCommand = null;
			Flash();
			ShowOffInstance?.IncreaseAim(base.Amount);
			await PowerCmd.Remove(this);
		}
	}

	public override async Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
	{
		Data internalData = GetInternalData<Data>();
		if (command == internalData.shotCommand)
		{
			await PowerCmd.Remove(this);
		}
	}

	public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
	{
		Data internalData = GetInternalData<Data>();
		if (internalData.shotSource != null && cardPlay.Card == internalData.shotSource)
		{
			await PowerCmd.Remove(this);
		}
	}

	private static bool CountsAsKill(Creature target)
	{
		if (target.HasPower<IllusionPower>())
		{
			return false;
		}
		return target.Powers.All((PowerModel p) => p is MinionPower || p.ShouldOwnerDeathTriggerFatal());
	}
}
