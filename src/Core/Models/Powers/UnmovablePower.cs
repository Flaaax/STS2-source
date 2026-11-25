using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.ValueProps;

namespace MegaCrit.Sts2.Core.Models.Powers;

public sealed class UnmovablePower : PowerModel
{
	public override PowerType Type => PowerType.Buff;

	public override PowerStackType StackType => PowerStackType.Counter;

	protected override IEnumerable<IHoverTip> ExtraHoverTips => new global::_003C_003Ez__ReadOnlySingleElementList<IHoverTip>(HoverTipFactory.Static(StaticHoverTip.Block));

	public override decimal ModifyBlockMultiplicative(Creature target, decimal block, ValueProp props, CardModel? cardSource, CardPlay? cardPlay)
	{
		if (target.IsMonster)
		{
			return 1m;
		}
		if (!props.IsCardOrMonsterMove())
		{
			return 1m;
		}
		if (cardSource != null && cardSource.Owner.Creature != base.Owner)
		{
			return 1m;
		}
		int num = (from e in CombatManager.Instance.History.Entries.OfType<BlockGainedEntry>()
			where e.HappenedThisTurn(base.CombatState) && e.CardPlay != null && e.CardPlay.Player.Creature == base.Owner && e.Props.IsCardOrMonsterMove() && e.CardPlay != cardPlay
			select e).DistinctBy((BlockGainedEntry e) => e.CardPlay).Count();
		if (num >= base.Amount)
		{
			return 1m;
		}
		return 2m;
	}
}
