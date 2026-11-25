using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;

namespace MegaCrit.Sts2.Core.Models.Powers;

public sealed class TunePower : PowerModel
{
	public override PowerType Type => PowerType.Buff;

	public override PowerStackType StackType => PowerStackType.Counter;

	protected override IEnumerable<IHoverTip> ExtraHoverTips => new global::_003C_003Ez__ReadOnlySingleElementList<IHoverTip>(HoverTipFactory.Static(StaticHoverTip.KiMelody));

	public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
	{
		if (cardPlay.Card.Owner != base.Owner.Player)
		{
			return Task.CompletedTask;
		}
		if (!cardPlay.Card.Tags.Contains(CardTag.Ki))
		{
			return Task.CompletedTask;
		}
		if (!MelodyCmd.IsFirstPlayThisTurn(cardPlay, CardTag.Ki))
		{
			return Task.CompletedTask;
		}
		Flash();
		IEnumerable<CardModel> enumerable = PileType.Hand.GetPile(base.Owner.Player).Cards.Where((CardModel c) => c.IsUpgradable).TakeRandom(base.Amount, base.Owner.Player.RunState.Rng.CombatCardSelection);
		foreach (CardModel item in enumerable)
		{
			CardCmd.Upgrade(item);
		}
		return Task.CompletedTask;
	}
}
