using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;

namespace MegaCrit.Sts2.Core.Models.Relics;

public sealed class ConductorsBaton : RelicModel
{
	private HashSet<int> _triggeredCompletions = new HashSet<int>();

	public override RelicRarity Rarity => RelicRarity.Rare;

	protected override IEnumerable<IHoverTip> ExtraHoverTips => new global::_003C_003Ez__ReadOnlyArray<IHoverTip>(new IHoverTip[3]
	{
		HoverTipFactory.Static(StaticHoverTip.WahMelody),
		HoverTipFactory.Static(StaticHoverTip.ChoMelody),
		HoverTipFactory.Static(StaticHoverTip.KiMelody)
	});

	public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
	{
		if (!participants.Contains(base.Owner.Creature))
		{
			return Task.CompletedTask;
		}
		_triggeredCompletions.Clear();
		return Task.CompletedTask;
	}

	public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
	{
		if (cardPlay.Card.Owner == base.Owner && CombatManager.Instance.IsInProgress)
		{
			int? num = MelodyCmd.AllMelodiesCompletion(cardPlay);
			if (num.HasValue && _triggeredCompletions.Add(num.Value))
			{
				Flash();
				await PowerCmd.Apply<ConductorsBatonPower>(choiceContext, base.Owner.Creature, 1m, base.Owner.Creature, null);
			}
		}
	}

	protected override void DeepCloneFields()
	{
		base.DeepCloneFields();
		HashSet<int> hashSet = new HashSet<int>();
		foreach (int triggeredCompletion in _triggeredCompletions)
		{
			hashSet.Add(triggeredCompletion);
		}
		_triggeredCompletions = hashSet;
	}
}
