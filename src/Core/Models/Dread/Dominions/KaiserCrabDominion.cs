using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace MegaCrit.Sts2.Core.Models.Dread.Dominions;

public class KaiserCrabDominion : DominionModel
{
	private const int _platingAmount = 7;

	public override IEnumerable<IHoverTip> ExtraHoverTips
	{
		get
		{
			decimal num = ((base.IsCanonical || base.RunState == null) ? 7m : PlatingPower.GetScaledAmountForMultiplayer(base.RunState.Players.Count, 7m));
			List<IHoverTip> list = new List<IHoverTip>();
			list.AddRange(HoverTipFactory.FromPowerWithPowerHoverTips<PlatingPower>((int)num));
			return new _003C_003Ez__ReadOnlyList<IHoverTip>(list);
		}
	}

	public override LocString Description
	{
		get
		{
			LocString description = base.Description;
			decimal variable = ((base.RunState != null) ? PlatingPower.GetScaledAmountForMultiplayer(base.RunState.Players.Count, 7m) : 7m);
			description.Add("Plating", variable);
			return description;
		}
	}

	protected override async Task AfterEnemiesEnteredCombat(IEnumerable<Creature> creatures)
	{
		await PowerCmd.Apply<PlatingPower>(new ThrowingPlayerChoiceContext(), creatures, 7m, null, null);
	}
}
