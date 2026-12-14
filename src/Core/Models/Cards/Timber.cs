using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace MegaCrit.Sts2.Core.Models.Cards;

public class Timber : CardModel
{
	private const string _onKillDamageKey = "OnKillDamage";

	protected override IEnumerable<DynamicVar> CanonicalVars => new global::_003C_003Ez__ReadOnlyArray<DynamicVar>(new DynamicVar[2]
	{
		new DamageVar(22m, ValueProp.Move),
		new DamageVar("OnKillDamage", 30m, ValueProp.Move | ValueProp.IsAoe)
	});

	public Timber()
		: base(3, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
	{
	}

	protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
	{
		ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
		await CreatureCmd.TriggerAnim(base.Owner.Creature, "Attack", base.Owner.Character.AttackAnimDelay);
		VfxCmd.PlayOnCreatureCenter(cardPlay.Target, "vfx/vfx_heavy_blunt");
		NDebugAudioManager.Instance?.Play("heavy_attack.mp3");
		await using AttackContext context = await AttackCommand.CreateContextAsync(base.CombatState, choiceContext, cardPlay);
		List<DamageResult> list = (await CreatureCmd.Damage(choiceContext, cardPlay.Target, base.DynamicVars.Damage.BaseValue, ValueProp.Move, this, cardPlay)).ToList();
		context.AddHit(list);
		if (list.Any((DamageResult r) => r.WasTargetKilled))
		{
			List<Creature> targets = (from e in base.CombatState.GetOpponentsOf(base.Owner.Creature)
				where e.IsHittable
				select e).ToList();
			VfxCmd.PlayOnSide(base.Owner.Creature.Side.GetOppositeSide(), "vfx/vfx_giant_horizontal_slash", base.CombatState);
			NDebugAudioManager.Instance?.Play("slash_attack.mp3");
			context.AddHit(await CreatureCmd.Damage(choiceContext, targets, base.DynamicVars["OnKillDamage"].BaseValue, ValueProp.Move, base.Owner.Creature, this, cardPlay));
		}
	}

	protected override void OnUpgrade()
	{
		base.DynamicVars.Damage.UpgradeValueBy(5m);
		base.DynamicVars["OnKillDamage"].UpgradeValueBy(5m);
	}
}
