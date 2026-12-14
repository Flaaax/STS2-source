using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;

namespace MegaCrit.Sts2.Core.Models.Powers;

public sealed class LostLutePower : PowerModel
{
	public override PowerType Type => PowerType.Buff;

	public override PowerStackType StackType => PowerStackType.Counter;

	protected override IEnumerable<IHoverTip> ExtraHoverTips => new global::_003C_003Ez__ReadOnlyArray<IHoverTip>(new IHoverTip[3]
	{
		HoverTipFactory.Static(StaticHoverTip.WahMelody),
		HoverTipFactory.Static(StaticHoverTip.ChoMelody),
		HoverTipFactory.Static(StaticHoverTip.KiMelody)
	});

	public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
	{
		if (cardPlay.Card.Owner == base.Owner.Player)
		{
			int num = 0;
			if (cardPlay.Card.Tags.Contains(CardTag.Wah) && MelodyCmd.IsFirstPlayOfMelody(cardPlay, CardTag.Wah))
			{
				num++;
			}
			if (cardPlay.Card.Tags.Contains(CardTag.Cho) && MelodyCmd.IsFirstPlayOfMelody(cardPlay, CardTag.Cho))
			{
				num++;
			}
			if (cardPlay.Card.Tags.Contains(CardTag.Ki) && MelodyCmd.IsFirstPlayOfMelody(cardPlay, CardTag.Ki))
			{
				num++;
			}
			if (num > 0)
			{
				Flash();
				await CardPileCmd.AutoPlayFromDrawPile(choiceContext, base.Owner.Player, num * base.Amount, CardPilePosition.Top, forceExhaust: false);
			}
		}
	}
}
