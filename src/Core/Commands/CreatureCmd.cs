using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Save;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.ValueProps;

namespace MegaCrit.Sts2.Core.Commands;

public static class CreatureCmd
{
	public static async Task<Creature> Add<T>(ICombatState combatState, string? slotName = null) where T : MonsterModel
	{
		Creature creature = combatState.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slotName);
		await Add(creature);
		return creature;
	}

	public static async Task<Creature> Add(MonsterModel monster, ICombatState combatState, CombatSide side = CombatSide.Enemy, string? slotName = null)
	{
		monster.AssertMutable();
		Creature creature = combatState.CreateCreature(monster, side, slotName);
		await Add(creature);
		return creature;
	}

	public static async Task Add(Creature creature)
	{
		if (!CombatManager.Instance.IsInProgress)
		{
			throw new InvalidOperationException("Attempted to add a creature outside of combat.");
		}
		ICombatState combatState = creature.CombatState;
		if (combatState == null)
		{
			throw new InvalidOperationException("Attempted to add a creature with no combat state.");
		}
		if (!combatState.IsLiveCombat())
		{
			return;
		}
		combatState.AddCreature(creature);
		CombatManager.Instance.AddCreature(creature);
		NCombatRoom.Instance?.AddCreature(creature);
		await CombatManager.Instance.AfterCreatureAdded(creature);
		if (combatState.CurrentSide != CombatSide.Enemy && creature.IsMonster)
		{
			creature.PrepareForNextTurn(combatState.Players.Select((Player p) => p.Creature), rollNewMove: false);
		}
		MapPointRoomHistoryEntry mapPointRoomHistoryEntry = combatState.RunState.CurrentMapPointHistoryEntry?.Rooms.Last();
		if (mapPointRoomHistoryEntry != null && creature != null && creature.Monster != null && creature.Side == CombatSide.Enemy && !mapPointRoomHistoryEntry.MonsterIds.Contains(creature.Monster.Id))
		{
			mapPointRoomHistoryEntry.MonsterIds.Add(creature.Monster.Id);
		}
		await Hook.AfterCreatureAddedToCombat(creature.CombatState, creature);
	}

	/// <summary>
	/// Damage a creature.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature to damage.</param>
	/// <param name="damageVar">
	/// DamageVar containing the amount of damage they are taking and the properties of the damage.
	/// </param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <returns>
	/// A set of damage results. Can be multiple if another creature absorbs some damage (like Osty via DieForYou).
	/// </returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, Creature target, DamageVar damageVar, CardModel cardSource, CardPlay? cardPlay)
	{
		return await Damage(choiceContext, target, damageVar.BaseValue, damageVar.Props, cardSource, cardPlay);
	}

	/// <summary>
	/// Damage a creature.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature to damage.</param>
	/// <param name="amount">Amount of damage it is taking.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <returns>
	/// A set of damage results. Can be multiple if another creature absorbs some damage (like Osty via DieForYou).
	/// </returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, Creature target, decimal amount, ValueProp props, CardModel? cardSource, CardPlay? cardPlay)
	{
		return await Damage(choiceContext, new List<Creature> { target }, amount, props, cardSource?.Owner.Creature, cardSource, cardPlay);
	}

	/// <summary>
	/// Damage a set of creatures.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="targets">Creatures to damage.</param>
	/// <param name="damageVar">
	/// DamageVar containing the amount of damage they are taking and the properties of the damage.
	/// </param>
	/// <param name="dealer">Creature who dealt the damage.</param>
	/// <returns>A set of damage results.</returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, IEnumerable<Creature> targets, DamageVar damageVar, Creature dealer)
	{
		return await Damage(choiceContext, targets, damageVar.BaseValue, damageVar.Props, dealer);
	}

	/// <summary>
	/// Damage a set of creatures.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="targets">Creatures to damage.</param>
	/// <param name="amount">Amount of damage they are taking.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="dealer">Creature who dealt the damage.</param>
	/// <returns>A set of damage results.</returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, IEnumerable<Creature> targets, decimal amount, ValueProp props, Creature dealer)
	{
		return await Damage(choiceContext, targets, amount, props, dealer, null, null);
	}

	/// <summary>
	/// Damage a creature.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature to damage.</param>
	/// <param name="damageVar">
	/// DamageVar containing the amount of damage they are taking and the properties of the damage.
	/// </param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <returns>
	/// A set of damage results. Can be multiple if another creature absorbs some damage (like Osty via DieForYou).
	/// </returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, Creature target, DamageVar damageVar, Creature dealer)
	{
		return await Damage(choiceContext, target, damageVar.BaseValue, damageVar.Props, dealer);
	}

	/// <summary>
	/// Damage a creature.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature to damage.</param>
	/// <param name="amount">Amount of damage it is taking.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <returns>
	/// A set of damage results. Can be multiple if another creature absorbs some damage (like Osty via DieForYou).
	/// </returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, Creature target, decimal amount, ValueProp props, Creature dealer)
	{
		return await Damage(choiceContext, new global::_003C_003Ez__ReadOnlySingleElementList<Creature>(target), amount, props, dealer, null, null);
	}

	/// <summary>
	/// Damage a creature.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature to damage.</param>
	/// <param name="damageVar">
	/// DamageVar containing the amount of damage they are taking and the properties of the damage.
	/// </param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <returns>
	/// A set of damage results. Can be multiple if another creature absorbs some damage (like Osty via DieForYou).
	/// </returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, Creature target, DamageVar damageVar, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
	{
		return await Damage(choiceContext, new global::_003C_003Ez__ReadOnlySingleElementList<Creature>(target), damageVar.BaseValue, damageVar.Props, dealer, cardSource, cardPlay);
	}

	/// <summary>
	/// Damage a creature.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature to damage.</param>
	/// <param name="amount">Amount of damage it is taking.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <returns>
	/// A set of damage results. Can be multiple if another creature absorbs some damage (like Osty via DieForYou).
	/// </returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, Creature target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
	{
		return await Damage(choiceContext, new global::_003C_003Ez__ReadOnlySingleElementList<Creature>(target), amount, props, dealer, cardSource, cardPlay);
	}

	/// <summary>
	/// Damage a set of creatures.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="targets">Creatures to damage.</param>
	/// <param name="damageVar">
	/// DamageVar containing the amount of damage they are taking and the properties of the damage.
	/// </param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <returns>A set of damage results.</returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, IEnumerable<Creature>? targets, DamageVar damageVar, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
	{
		return await Damage(choiceContext, targets, damageVar.BaseValue, damageVar.Props, dealer, cardSource, cardPlay);
	}

	/// <summary>
	/// Damage a set of creatures.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="targets">Creatures to damage.</param>
	/// <param name="amount">Amount of damage they are taking.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <param name="modifyDamageHookType">
	/// Amount modifiers to apply. Use <see cref="F:MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType.Cap" /> for already-calculated damage to retain
	/// damage caps without reapplying additive or multiplicative modifiers. Other damage processing is unchanged.
	/// </param>
	/// <returns>A set of damage results.</returns>
	public static Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, IEnumerable<Creature>? targets, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay, ModifyDamageHookType modifyDamageHookType = ModifyDamageHookType.All)
	{
		return Damage(choiceContext, targets?.Select((Creature t) => new DamageTargetData(t)), amount, props, dealer, cardSource, cardPlay, modifyDamageHookType);
	}

	/// <summary>
	/// Damage a set of creatures.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="targetData">Creatures to damage.</param>
	/// <param name="amount">Amount of damage they are taking.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="dealer">Creature who dealt the damage. Optional.</param>
	/// <param name="cardSource">Card that dealt the damage. Optional.</param>
	/// <param name="cardPlay">The object which represents a card play, or null if this damage is not part of card play.
	/// Note that cardSource is set both when previewing AND when the card is played, but this is only set when the card
	/// is played.</param>
	/// <param name="modifyDamageHookType">
	/// Amount modifiers to apply. Use <see cref="F:MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType.Cap" /> for already-calculated damage to retain
	/// damage caps without reapplying additive or multiplicative modifiers. Other damage processing is unchanged.
	/// </param>
	/// <returns>A set of damage results.</returns>
	public static async Task<IEnumerable<DamageResult>> Damage(PlayerChoiceContext choiceContext, IEnumerable<DamageTargetData>? targetData, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay, ModifyDamageHookType modifyDamageHookType = ModifyDamageHookType.All)
	{
		if (targetData == null)
		{
			return Array.Empty<DamageResult>();
		}
		if (dealer != null && dealer.IsDead)
		{
			return targetData.Select((DamageTargetData t) => new DamageResult(t.target, props)).ToList();
		}
		List<DamageResult> results = new List<DamageResult>();
		List<Creature> targetList = targetData.Select((DamageTargetData d) => d.target).ToList();
		if (targetList.Count == 0)
		{
			return results;
		}
		ICombatState combatState = targetList[0].CombatState;
		IRunState runState = IRunState.GetFrom(targetList.Append<Creature>(dealer).OfType<Creature>());
		foreach (Creature originalTarget in targetList)
		{
			if (originalTarget.IsDead)
			{
				continue;
			}
			IEnumerable<AbstractModel> modifiers;
			decimal modifiedAmount = Hook.ModifyDamage(runState, combatState, originalTarget, dealer, amount, props, cardSource, cardPlay, modifyDamageHookType, CardPreviewMode.None, out modifiers);
			await Hook.AfterModifyingDamageAmount(runState, combatState, cardSource, modifiers);
			DamageResults damageResults = GetDamageResults(runState, combatState, originalTarget, modifiedAmount, props, dealer, cardSource, DamagePreviewTiming.None);
			foreach (DamageResult result in damageResults.AllResults())
			{
				Creature receiver = result.Receiver;
				bool flag = modifiedAmount == 0m && receiver == (damageResults.preBlockRedirect ?? damageResults.unblockedRedirect ?? damageResults.original).Receiver;
				if (!(result.IntendedHpLoss > 0 || (result.WasFullyBlocked && result.BlockedDamage > 0) || flag))
				{
					continue;
				}
				DamageTargetData? damageTargetData = targetData.FirstOrDefault((DamageTargetData t) => t.target == result.OriginalTarget);
				if (damageTargetData.HasValue && damageTargetData.Value.hitVfx != null)
				{
					if (damageTargetData.Value.playVfxOnCreatureCenter)
					{
						VfxCmd.PlayOnCreatureCenter(result.Receiver, damageTargetData.Value.hitVfx, result.WasTargetKilled);
					}
					else
					{
						VfxCmd.PlayOnCreature(result.Receiver, damageTargetData.Value.hitVfx, result.WasTargetKilled);
					}
				}
			}
			await Hook.BeforeDamageReceived(choiceContext, runState, combatState, originalTarget, modifiedAmount, props, dealer, cardSource);
			damageResults = GetDamageResults(runState, combatState, originalTarget, modifiedAmount, props, dealer, cardSource, DamagePreviewTiming.None);
			await ApplyDamageResults(runState, combatState, damageResults);
			List<Task> hitTriggers = new List<Task>();
			foreach (DamageResult item in damageResults.AllResults())
			{
				int damage = item.UnblockedDamage + item.OverkillDamage;
				Creature receiver2 = item.Receiver;
				if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsEnding)
				{
					CombatManager.Instance.History.DamageReceived(combatState, receiver2, dealer, item, cardSource);
				}
				bool flag2 = modifiedAmount == 0m && receiver2 == (damageResults.preBlockRedirect ?? damageResults.unblockedRedirect ?? damageResults.original).Receiver;
				if (item.WasFullyBlocked)
				{
					continue;
				}
				Node vfxContainer = receiver2.GetVfxContainer();
				if (damage > 0 || flag2)
				{
					NDamageNumVfx nDamageNumVfx = NDamageNumVfx.Create(receiver2, item);
					if (nDamageNumVfx != null)
					{
						if (vfxContainer != null)
						{
							vfxContainer.AddChildSafely(nDamageNumVfx);
						}
						else
						{
							NRun.Instance.GlobalUi.AddChildSafely(nDamageNumVfx);
						}
					}
				}
				if (damage > 0)
				{
					vfxContainer?.AddChildSafely(NHitSparkVfx.Create(receiver2));
					if (receiver2 != dealer && !props.HasFlag(ValueProp.SkipHurtAnim))
					{
						hitTriggers.Add(TriggerAnim(receiver2, "Hit", 0f));
						if (receiver2.IsMonster && receiver2.Monster.HasHurtSfx)
						{
							SfxCmd.Play(receiver2.Monster.HurtSfx);
						}
					}
					MapPointHistoryEntry mapPointHistoryEntry = receiver2.Player?.RunState.CurrentMapPointHistoryEntry;
					if (mapPointHistoryEntry != null)
					{
						mapPointHistoryEntry.GetEntry(receiver2.Player.NetId).DamageTaken += item.UnblockedDamage;
					}
				}
				await Task.WhenAll(hitTriggers);
				if (damage <= 0)
				{
					continue;
				}
				if (damageResults.AllResults().Any((DamageResult r) => r.WasBlockBroken))
				{
					SfxCmd.Play("event:/sfx/block_break");
				}
				if (LocalContext.IsMe(originalTarget) && (!CombatManager.Instance.IsInProgress || originalTarget.GetHpPercentRemaining() <= 0.25))
				{
					PlayerHurtVignetteHelper.Play();
				}
				int num = damageResults.AllResults().Sum((DamageResult d) => d.UnblockedDamage);
				if (originalTarget.Side == CombatSide.Enemy)
				{
					SfxCmd.PlayDamage(originalTarget.Monster, num);
				}
				if (CombatManager.Instance.IsInProgress || LocalContext.ContainsMe(targetList))
				{
					if (num < 6)
					{
						NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
					}
					else if (num < 11)
					{
						NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
					}
					else
					{
						NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short);
					}
				}
			}
			results.AddRange(damageResults.AllResults());
		}
		List<Creature> killedCreatures = new List<Creature>();
		foreach (DamageResult result2 in results)
		{
			Creature originalTarget = result2.Receiver;
			if (result2.WasBlockBroken)
			{
				await Hook.AfterBlockBroken(originalTarget.CombatState, choiceContext, originalTarget, dealer);
			}
			if (result2.UnblockedDamage > 0)
			{
				await Hook.AfterCurrentHpChanged(runState, combatState, originalTarget, -result2.UnblockedDamage);
			}
			if (dealer != null && dealer.Player != null && originalTarget.Player == null)
			{
				dealer.Player.ExtraFields.DamageDealt += result2.UnblockedDamage;
			}
			if (combatState != null)
			{
				await Hook.AfterDamageGiven(choiceContext, combatState, dealer, result2, props, originalTarget, cardSource);
			}
			if (!result2.WasTargetKilled || !originalTarget.IsDead)
			{
				await Hook.AfterDamageReceived(choiceContext, runState, combatState, originalTarget, result2, props, dealer, cardSource);
			}
			else
			{
				killedCreatures.Add(originalTarget);
			}
			if (result2.WasFullyBlocked && CombatManager.Instance.IsInProgress)
			{
				SfxCmd.Play("event:/sfx/block_hit");
				Node vfxContainer2 = result2.Receiver.GetVfxContainer();
				vfxContainer2?.AddChildSafely(NBlockSparkVfx.Create(result2.Receiver));
				vfxContainer2?.AddChildSafely(NDamageBlockedVfx.Create(result2.Receiver));
				NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
			}
		}
		await Kill(killedCreatures, cardSource);
		await Cmd.CustomScaledWait(0.1f, 0.2f);
		return results;
	}

	/// <summary>
	/// Obtain the resulting damage that would be done to the target.
	/// </summary>
	/// <param name="runState">The run state.</param>
	/// <param name="combatState">The combat state.</param>
	/// <param name="target">The target against whom we'll preview damage.</param>
	/// <param name="damage">The damage that will be done to the target.</param>
	/// <param name="props">The properties of the damage.</param>
	/// <param name="dealer">The dealer of the damage.</param>
	/// <param name="cardSource">The card that will be dealing damage.</param>
	/// <param name="timing">When the damage would be dealt.</param>
	/// <returns>The list of damage results that would be applied if damage were done. Note that this is a list because
	/// the damage may be redirected, e.g. to Wuppy or Osty.</returns>
	public static List<DamageResult> GetDamageResultsPreview(IRunState runState, ICombatState? combatState, Creature target, decimal damage, ValueProp props, Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
	{
		return GetDamageResults(runState, combatState, target, damage, props, dealer, cardSource, timing).AllResults().ToList();
	}

	/// <summary>
	/// Obtains the damage results that should be applied to the target.
	/// Damage may be redirected to other targets, e.g. Osty or Wuppy. The damage results list the actual damage done.
	/// </summary>
	/// <param name="runState">The run state.</param>
	/// <param name="combatState">The combat state.</param>
	/// <param name="target">The target that will be taking damage.</param>
	/// <param name="damage">The damage being done to the target.</param>
	/// <param name="props">Properties of the damage.</param>
	/// <param name="dealer">The originator of the damage.</param>
	/// <param name="cardSource">The source of the damage, if we're previewing damage from a card.</param>
	/// <param name="timing">When the damage would be dealt, if this is for a preview.</param>
	/// <returns>The list of damage results that were applied (or would be applied, if this is a dry run). Note that
	/// this is a list because the damage may be redirected, e.g. to Wuppy or Osty.</returns>
	private static DamageResults GetDamageResults(IRunState runState, ICombatState? combatState, Creature target, decimal damage, ValueProp props, Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
	{
		Creature creature = target.PetOwner?.Creature ?? target;
		List<AbstractModel> list = new List<AbstractModel>();
		List<AbstractModel> list2 = new List<AbstractModel>();
		List<AbstractModel> list3 = new List<AbstractModel>();
		List<AbstractModel> list4 = new List<AbstractModel>();
		DamageResult preBlockRedirect = null;
		DamageResult unblockedRedirect = null;
		DamageResult blockRedirect = null;
		Creature creature2 = Hook.ModifyPreBlockDamageTarget(combatState, target, damage, props, dealer);
		decimal num = damage;
		IEnumerable<AbstractModel> modifiers;
		if (creature2 != null)
		{
			decimal amount = Hook.ModifyHpLost(runState, combatState, target, num, props, dealer, cardSource, timing, HpLossHookPhase.BeforeWuppy, out modifiers);
			list2.AddRange(modifiers);
			HpLossResult hpLossResult = creature2.LoseHpInternal(amount, dryRun: true);
			preBlockRedirect = new DamageResult(creature2, props)
			{
				UnblockedDamage = hpLossResult.hpLost,
				WasTargetKilled = hpLossResult.killed,
				OverkillDamage = hpLossResult.overkillAmount,
				IntendedHpLoss = (int)num,
				OriginalTarget = target
			};
			num = hpLossResult.overkillAmount;
		}
		decimal num2 = creature.DamageBlockInternal(num, props, dryRun: true);
		num = Math.Max(num - num2, 0m);
		decimal amount2 = Hook.ModifyHpLost(runState, combatState, target, num, props, dealer, cardSource, timing, HpLossHookPhase.BeforeOsty, out modifiers);
		list.AddRange(modifiers);
		Creature creature3 = Hook.ModifyUnblockedDamageTarget(combatState, target, amount2, props, dealer);
		amount2 = Hook.ModifyHpLost(runState, combatState, creature3, amount2, props, dealer, cardSource, timing, HpLossHookPhase.AfterOsty, out modifiers);
		list3.AddRange(modifiers);
		HpLossResult hpLossResult2 = creature3.LoseHpInternal(amount2, dryRun: true);
		DamageResult damageResult = new DamageResult(creature3, props)
		{
			UnblockedDamage = hpLossResult2.hpLost,
			WasTargetKilled = hpLossResult2.killed,
			OverkillDamage = hpLossResult2.overkillAmount,
			IntendedHpLoss = (int)num,
			OriginalTarget = target
		};
		num = hpLossResult2.overkillAmount;
		bool wasBlockBroken = (decimal)target.Block <= num2 && num2 > 0m;
		bool wasFullyBlocked = !props.HasFlag(ValueProp.Unblockable) && (num2 > 0m || target.Block > 0) && (int)amount2 == 0;
		DamageResult damageResult2;
		if (target == creature3)
		{
			damageResult.BlockedDamage = (int)num2;
			damageResult.WasBlockBroken = wasBlockBroken;
			damageResult.WasFullyBlocked = wasFullyBlocked;
			damageResult2 = damageResult;
			if (damageResult2.Receiver != creature)
			{
				blockRedirect = new DamageResult(creature, props)
				{
					UnblockedDamage = 0,
					WasTargetKilled = false,
					OverkillDamage = 0,
					IntendedHpLoss = (int)num,
					BlockedDamage = (int)num2,
					WasBlockBroken = wasBlockBroken,
					WasFullyBlocked = wasFullyBlocked
				};
			}
		}
		else
		{
			unblockedRedirect = damageResult;
			decimal num3 = Hook.ModifyHpLost(runState, combatState, target, num, props, dealer, cardSource, timing, HpLossHookPhase.AfterOsty, out modifiers);
			list4.AddRange(modifiers);
			if (num3 > 0m)
			{
				HpLossResult hpLossResult3 = target.LoseHpInternal(num3, dryRun: true);
				damageResult2 = new DamageResult(target, props)
				{
					UnblockedDamage = hpLossResult3.hpLost,
					WasTargetKilled = hpLossResult3.killed,
					OverkillDamage = hpLossResult3.overkillAmount
				};
			}
			else
			{
				damageResult2 = new DamageResult(target, props);
			}
			damageResult2.IntendedHpLoss = (int)num;
			damageResult2.BlockedDamage = (int)num2;
			damageResult2.WasBlockBroken = wasBlockBroken;
			damageResult2.WasFullyBlocked = wasFullyBlocked;
		}
		return new DamageResults
		{
			original = damageResult2,
			preBlockRedirect = preBlockRedirect,
			unblockedRedirect = unblockedRedirect,
			blockRedirect = blockRedirect,
			beforeWuppyHpLossModifiers = list2,
			beforeOstyHpLossModifiers = list,
			afterOstyHpLossModifiers = list3,
			afterOstyHpLossModifiers2 = list4
		};
	}

	private static async Task ApplyDamageResults(IRunState runState, ICombatState? combatState, DamageResults results)
	{
		results.preBlockRedirect?.Receiver.LoseHpInternal(results.preBlockRedirect.UnblockedDamage);
		results.blockRedirect?.Receiver.DamageBlockInternal(results.blockRedirect.BlockedDamage, results.blockRedirect.Props);
		results.original.Receiver.DamageBlockInternal(results.original.BlockedDamage, results.original.Props);
		if (results.beforeOstyHpLossModifiers.Count > 0)
		{
			await Hook.AfterModifyingHpLostBeforeOsty(runState, combatState, results.beforeOstyHpLossModifiers);
		}
		results.unblockedRedirect?.Receiver.LoseHpInternal(results.unblockedRedirect.UnblockedDamage);
		if (results.afterOstyHpLossModifiers.Count > 0)
		{
			await Hook.AfterModifyingHpLostAfterOsty(runState, combatState, results.afterOstyHpLossModifiers);
		}
		results.original.Receiver.LoseHpInternal(results.original.UnblockedDamage);
		if (results.afterOstyHpLossModifiers2.Count > 0)
		{
			await Hook.AfterModifyingHpLostAfterOsty(runState, combatState, results.afterOstyHpLossModifiers2);
		}
	}

	public static async Task Kill(Creature creature, bool force = false)
	{
		await Kill(creature, null, force);
	}

	/// <summary>
	/// Kill the specified creature.
	/// NOTE: ALL creatures on the opposing side are considered the killer of this creature, no
	/// matter who struck the killing blow.
	/// </summary>
	/// <param name="creature">Creature to kill.</param>
	/// <param name="cardSource">Card the caused the creature's death</param>
	/// <param name="force">
	/// Whether or not to force the death (blocking death prevention by effects like Fairy in a Bottle).
	/// Usually false, but true in certain built-in cases like abandoning a run.
	/// </param>
	public static async Task Kill(Creature creature, CardModel? cardSource, bool force = false)
	{
		await Kill(new global::_003C_003Ez__ReadOnlySingleElementList<Creature>(creature), cardSource, force);
	}

	public static async Task Kill(IReadOnlyCollection<Creature> creatures, bool force = false)
	{
		await Kill(creatures, null, force);
	}

	/// <summary>
	/// Kill the specified creatures.
	/// NOTE: ALL creatures on the opposing side are considered the killer of these creatures,
	/// no matter who struck the killing blow.
	/// </summary>
	/// <param name="creatures">Creatures to kill.</param>
	/// <param name="cardSource">Card that is killing the creature</param>
	/// <param name="force">
	/// Whether or not to force the death (blocking death prevention by effects like Fairy in a Bottle).
	/// Usually false, but true in certain built-in cases like abandoning a run.
	/// </param>
	public static async Task Kill(IReadOnlyCollection<Creature> creatures, CardModel? cardSource, bool force = false)
	{
		if (creatures.Count == 0)
		{
			return;
		}
		IRunState runState = creatures.FirstOrDefault((Creature c) => c.IsPlayer)?.Player?.RunState;
		foreach (Creature item in creatures.ToList())
		{
			await KillWithoutCheckingWinCondition(item, cardSource, force);
		}
		if (!RunManager.Instance.IsInProgress || RunManager.Instance.IsCleaningUp)
		{
			return;
		}
		if (runState != null && runState.Players.All((Player p) => p.Creature.IsDead))
		{
			if (CombatManager.Instance.IsInProgress)
			{
				CombatManager.Instance.LoseCombat();
			}
			if (TestMode.IsOff)
			{
				NRun.Instance.RunMusicController.StopMusic();
				NDebugAudioManager.Instance?.StopAll();
				NAudioManager.Instance.PlayMusic("event:/temp/sfx/game_over");
				if (!RunManager.Instance.HasRunEnded)
				{
					PostRunProgressUpdateResult result = RunManager.Instance.OnEnded(isVictory: false);
					NRun.Instance.ShowGameOverScreen(result);
				}
			}
		}
		else
		{
			if (!CombatManager.Instance.IsInProgress)
			{
				return;
			}
			foreach (Creature item2 in creatures.ToList())
			{
				if (item2 != null)
				{
					ICombatState combatState = item2.CombatState;
					if (combatState != null && combatState.CurrentSide == CombatSide.Player && item2.IsDead && item2.IsPlayer)
					{
						PlayerCmd.EndTurn(item2.Player, canBackOut: false);
					}
				}
			}
		}
	}

	/// <summary>
	/// Kill the specified creature without checking win condition. For internal use only, when we know we will
	/// be checking the win condition later.
	/// </summary>
	private static async Task KillWithoutCheckingWinCondition(Creature creature, CardModel? cardSource, bool force, int recursion = 0)
	{
		CombatId? killCombatId = CombatManager.Instance.CurrentCombatId;
		if ((creature.CombatState == null && !creature.IsPlayer) || (creature.CombatState != null && !creature.CombatState.IsLiveCombat()))
		{
			return;
		}
		if (!CombatManager.Instance.IsInProgress && creature.IsPlayer && creature.Player.RunState.Players.Count > 1 && !force)
		{
			Log.Error($"Player {creature.Player.NetId} has been killed outside of combat in multiplayer! This should not occur");
			await Heal(creature, 1m);
			return;
		}
		ICombatState combatState = creature.CombatState;
		IRunState runState = IRunState.GetFrom(new global::_003C_003Ez__ReadOnlySingleElementList<Creature>(creature));
		int currentHp = creature.CurrentHp;
		if (currentHp > 0)
		{
			creature.LoseHpInternal(currentHp);
			await Hook.AfterCurrentHpChanged(runState, creature.CombatState, creature, -currentHp);
		}
		await Hook.BeforeDeath(runState, combatState, creature);
		AbstractModel preventer = null;
		if (force || creature.MaxHp <= 0 || Hook.ShouldDie(runState, combatState, creature, out preventer))
		{
			creature.InvokeDiedEvent();
			bool shouldRemoveFromCombat = combatState != null && Hook.ShouldCreatureBeRemovedFromCombatAfterDeath(combatState, creature);
			float deathAnimLength = 0f;
			NCreature nCreature = NCombatRoom.Instance?.GetCreatureNode(creature);
			if (nCreature != null)
			{
				deathAnimLength = nCreature.StartDeathAnim(shouldRemoveFromCombat && creature.IsMonster);
				if (shouldRemoveFromCombat && creature.IsMonster)
				{
					NCombatRoom.Instance?.RemoveCreatureNode(nCreature);
				}
			}
			await Hook.AfterDeath(runState, combatState, creature, cardSource, wasRemovalPrevented: false, deathAnimLength);
			List<Creature> teammates = (from t in combatState?.GetTeammatesOf(creature)
				where t.IsAlive
				select t).ToList() ?? new List<Creature>();
			bool flag = (creature.Monster != null && creature.Monster.IsPerformingMove) || creature.IsAttacking;
			if (shouldRemoveFromCombat && creature.Side == CombatSide.Enemy && (combatState?.Enemies.Contains(creature) ?? false))
			{
				CombatManager.Instance.RemoveCreature(creature);
				if (!flag)
				{
					combatState.RemoveCreature(creature);
				}
			}
			bool isPrimaryEnemy = creature.IsPrimaryEnemy;
			if (!flag || creature.IsAlive)
			{
				IEnumerable<PowerModel> enumerable = creature.RemoveAllPowersAfterDeath();
				foreach (PowerModel item in enumerable)
				{
					await item.AfterRemoved(creature);
				}
			}
			if (creature.Side == CombatSide.Enemy)
			{
				if (isPrimaryEnemy && teammates.Count != 0 && teammates.All((Creature t) => t.IsSecondaryEnemy))
				{
					await Kill(teammates, cardSource);
				}
			}
			else if (creature.IsPlayer)
			{
				Player player = creature.Player;
				player.PlayerCombatState?.OrbQueue.Clear();
				if (player.IsOstyAlive)
				{
					await Kill(player.Osty, force);
				}
				if (!creature.IsAttacking)
				{
					player.DeactivateHooks();
				}
				if (combatState != null)
				{
					await CombatManager.Instance.HandlePlayerDeath(killCombatId, player);
				}
			}
		}
		else
		{
			if (recursion >= 10)
			{
				throw new InvalidOperationException("Combat is ending, but something is continually preventing the last creature from being killed!");
			}
			await Hook.AfterDeath(runState, combatState, creature, cardSource, wasRemovalPrevented: true, 0f);
			await Hook.AfterPreventingDeath(runState, combatState, preventer, creature);
			if (creature.IsDead)
			{
				await KillWithoutCheckingWinCondition(creature, cardSource, force, recursion + 1);
			}
		}
	}

	/// <summary>
	/// Removes creature from combat without killing it and marks it escaped in the combat state.
	/// Used for things like the EscapeArtist power.
	/// Escaping happens during the monster's own move and removes every power, while Doom only kills at the end of the
	/// side's turn. A thief that escapes therefore leaves with the stolen card or gold instead of dying to Doom first.
	/// Closed as designed for Thieving Hopper and Fat Gremlin: PRG-7268.
	/// </summary>
	public static async Task Escape(Creature creature, bool removeCreatureNode = true)
	{
		if (creature.IsDead || creature.CombatState == null || !creature.CombatState.IsLiveCombat())
		{
			return;
		}
		foreach (ImpaledPower item in creature.GetPowerInstances<ImpaledPower>().ToList())
		{
			await item.DislodgeAllArrows(new BlockingPlayerChoiceContext(), null);
		}
		creature.RemoveAllPowersInternalExcept();
		if (removeCreatureNode)
		{
			NCreature nCreature = NCombatRoom.Instance?.GetCreatureNode(creature);
			if (nCreature != null)
			{
				NCombatRoom.Instance.RemoveCreatureNode(nCreature);
				nCreature.SetIsInteractable(on: false, changeVisibilityImmediately: true);
				nCreature.Visible = false;
			}
		}
		CombatManager.Instance.RemoveCreature(creature);
		creature.CombatState?.CreatureEscaped(creature);
	}

	/// <summary>
	/// Make the specified creature gain the specified amount of block.
	/// </summary>
	/// <param name="creature">Creature that should gain block.</param>
	/// <param name="blockVar">BlockVar containing the amount of block they should gain, and the properties of the block.</param>
	/// <param name="cardPlay">
	/// The CardPlay that caused the block gain.
	/// Null if it was not directly caused by a card play.
	/// </param>
	/// <param name="fast">If true, the wait that is performed after block gain is very small. Should be used in scenarios
	/// where block gain happens quickly in sequence (e.g. After Image, Barnacled Pipe).</param>
	/// <returns>The amount of block that the creature gained after all modifications were applied.</returns>
	public static async Task<decimal> GainBlock(Creature creature, BlockVar blockVar, CardPlay? cardPlay, bool fast = false)
	{
		return await GainBlock(creature, blockVar.BaseValue, blockVar.Props, cardPlay, fast);
	}

	/// <summary>
	/// Make this creature gain the specified amount of block.
	/// </summary>
	/// <param name="creature">Creature that should gain block.</param>
	/// <param name="amount">Amount of block they should gain.</param>
	/// <param name="props">Properties of the block.</param>
	/// <param name="cardPlay">
	/// The CardPlay that caused the block gain.
	/// Null if it was not directly caused by a card play.
	/// </param>
	/// <param name="fast">If true, the wait that is performed after block gain is very small. Should be used in scenarios
	/// where block gain happens quickly in sequence (e.g. After Image, Barnacled Pipe).</param>
	/// <returns>The amount of block that the creature gained after all modifications were applied.</returns>
	public static async Task<decimal> GainBlock(Creature creature, decimal amount, ValueProp props, CardPlay? cardPlay, bool fast = false)
	{
		if (CombatManager.Instance.IsOverOrEnding)
		{
			return default(decimal);
		}
		if (creature.IsDead)
		{
			return default(decimal);
		}
		ICombatState combatState = creature.CombatState;
		await Hook.BeforeBlockGained(combatState, creature, amount, props, cardPlay?.Card);
		decimal modifiedAmount = amount;
		modifiedAmount = Hook.ModifyBlock(combatState, creature, modifiedAmount, props, cardPlay?.Card, cardPlay, out IEnumerable<AbstractModel> modifiers);
		modifiedAmount = Math.Max(modifiedAmount, 0m);
		await Hook.AfterModifyingBlockAmount(combatState, modifiedAmount, cardPlay?.Card, cardPlay, modifiers);
		if (modifiedAmount > 0m)
		{
			SfxCmd.Play("event:/sfx/block_gain");
			VfxCmd.PlayOnCreatureCenter(creature, "vfx/vfx_block");
			creature.GainBlockInternal(modifiedAmount);
			CombatManager.Instance.History.BlockGained(combatState, creature, (int)modifiedAmount, props, cardPlay);
			if (!fast)
			{
				await Cmd.CustomScaledWait(0.1f, 0.25f);
			}
			else
			{
				await Cmd.CustomScaledWait(0f, 0.03f);
			}
		}
		await Hook.AfterBlockGained(combatState, creature, modifiedAmount, props, cardPlay?.Card);
		return modifiedAmount;
	}

	/// <summary>
	/// Make this creature lose the specified amount of block.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="target">Creature that should lose block.</param>
	/// <param name="amount">Amount of block they should lose.</param>
	/// <param name="remover">
	/// Creature that caused the block loss.
	/// Null if no creature was involved in the block loss, like if it was removed by a power.
	/// </param>
	public static async Task LoseBlock(PlayerChoiceContext choiceContext, Creature target, decimal amount, Creature? remover)
	{
		if (!CombatManager.Instance.IsOverOrEnding && !target.IsDead && !(amount <= 0m))
		{
			int block = target.Block;
			target.LoseBlockInternal(amount);
			if (block > 0 && target.Block <= 0)
			{
				SfxCmd.Play("event:/sfx/block_break");
				await Hook.AfterBlockBroken(target.CombatState, choiceContext, target, remover);
			}
		}
	}

	/// <summary>
	/// Heal a creature.
	/// </summary>
	/// <param name="creature">Creature to heal.</param>
	/// <param name="amount">Amount to heal them by.</param>
	/// <param name="playAnim">
	/// Whether or not to show the heal animation.
	/// True by default, and you should leave this true even if you're using it outside of combat (like when healing
	/// a player at the rest site). Only set it to false if you explicitly want the heal animation to not play even
	/// while in combat.
	/// </param>
	public static async Task Heal(Creature creature, decimal amount, bool playAnim = true)
	{
		if (CombatManager.Instance.IsEnding && !creature.IsPlayer)
		{
			return;
		}
		bool wasDead = creature.IsDead;
		decimal amountHealed = Math.Min(amount, creature.MaxHp - creature.CurrentHp);
		if (creature == null || !(creature.Monster is Osty))
		{
			SfxCmd.Play("event:/sfx/heal");
		}
		creature.HealInternal(amount);
		if (playAnim)
		{
			if (CombatManager.Instance.IsInProgress || creature.Player?.RunState.CurrentRoom is CombatRoom)
			{
				if (creature != null && creature.Monster is Osty)
				{
					VfxCmd.PlayOnCreatureCenter(creature, "vfx/vfx_heal_osty");
				}
				else
				{
					VfxCmd.PlayOnCreatureCenter(creature, "vfx/vfx_cross_heal");
				}
				if (creature.IsPlayer)
				{
					NCreature creatureNode = creature.GetCreatureNode();
					if (creatureNode != null && creatureNode.Visuals.IsPlayingIdleAnimation())
					{
						await TriggerAnim(creature, "Idle", 0f);
					}
				}
				creature.GetVfxContainer()?.AddChildSafely(NHealNumVfx.Create(creature, amount));
				if (wasDead)
				{
					NCombatRoom.Instance?.GetCreatureNode(creature)?.StartReviveAnim();
				}
			}
			else if (LocalContext.IsMe(creature))
			{
				if (creature.Player.RunState.CurrentRoom is EventRoom)
				{
					PlayerFullscreenHealVfx.Play(creature.Player, amount, NEventRoom.Instance?.VfxContainer);
				}
				else if (creature.Player.RunState.CurrentRoom is MerchantRoom)
				{
					PlayerFullscreenHealVfx.Play(creature.Player, amount, NMerchantRoom.Instance);
				}
			}
			else if (creature.Player?.RunState.CurrentRoom is RestSiteRoom && TestMode.IsOff)
			{
				NRestSiteCharacter nRestSiteCharacter = NRestSiteRoom.Instance?.Characters.First((NRestSiteCharacter c) => c.Player == creature.Player);
				string scenePath = SceneHelper.GetScenePath("vfx/vfx_cross_heal");
				Node2D node2D = PreloadManager.Cache.GetScene(scenePath).Instantiate<Node2D>(PackedScene.GenEditState.Disabled);
				nRestSiteCharacter?.AddChildSafely(node2D);
				node2D.Position = Vector2.Zero;
			}
		}
		MapPointHistoryEntry mapPointHistoryEntry = creature.Player?.RunState.CurrentMapPointHistoryEntry;
		if (mapPointHistoryEntry != null && amountHealed > 0m)
		{
			mapPointHistoryEntry.GetEntry(creature.Player.NetId).HpHealed += (int)amountHealed;
		}
		if (CombatManager.Instance.IsInProgress)
		{
			await Cmd.CustomScaledWait(0.1f, 0.25f);
		}
		if (amount > 0m && creature.CombatState != null)
		{
			await Hook.AfterCurrentHpChanged(creature.Player?.RunState ?? creature.CombatState.RunState, creature.CombatState, creature, amount);
		}
	}

	/// <summary>
	/// Set a creature's current HP to a new value.
	/// </summary>
	/// <param name="creature">Creature whose HP we're setting.</param>
	/// <param name="amount">New amount of HP they should have.</param>
	public static async Task SetCurrentHp(Creature creature, decimal amount)
	{
		bool flag = creature.IsDead && amount > 0m;
		decimal num = creature.CurrentHp;
		creature.SetCurrentHpInternal(amount);
		if (amount != num)
		{
			if (CombatManager.Instance.IsInProgress && flag)
			{
				NCombatRoom.Instance?.GetCreatureNode(creature)?.StartReviveAnim();
			}
			await Hook.AfterCurrentHpChanged(creature.Player?.RunState ?? creature.CombatState?.RunState ?? NullRunState.Instance, creature.CombatState, creature, amount - num);
		}
		if (creature.IsDead)
		{
			await Kill(creature);
		}
	}

	/// <summary>
	/// Increase a creature's maximum HP.
	/// </summary>
	/// <param name="creature">Creature to add max HP to.</param>
	/// <param name="amount">Amount of max HP to add.</param>
	public static async Task GainMaxHp(Creature creature, decimal amount)
	{
		if (amount < 0m)
		{
			throw new ArgumentException("amount must be non-negative. Use LoseMaxHp for max HP loss.");
		}
		decimal num = await SetMaxHp(creature, (decimal)creature.MaxHp + amount);
		MapPointHistoryEntry mapPointHistoryEntry = creature.Player?.RunState.CurrentMapPointHistoryEntry;
		if (mapPointHistoryEntry != null)
		{
			mapPointHistoryEntry.GetEntry(creature.Player.NetId).MaxHpGained += (int)num;
		}
		await Heal(creature, num);
	}

	/// <summary>
	/// Decrease a creature's maximum HP.
	/// </summary>
	/// <param name="choiceContext">The context that is signalled in the event of a player choice.</param>
	/// <param name="creature">Creature to remove max HP from.</param>
	/// <param name="amount">Amount of max HP to remove.</param>
	/// <param name="cardSource">
	/// Card that was the source of the hp loss Used to determine whether effects like <see cref="T:MegaCrit.Sts2.Core.Models.Cards.Rupture" /> should trigger.
	/// </param>
	public static async Task LoseMaxHp(PlayerChoiceContext choiceContext, Creature creature, decimal amount, CardModel? cardSource)
	{
		if (amount < 0m)
		{
			throw new ArgumentException("amount must be non-negative. Use GainMaxHp for max HP gain.");
		}
		decimal newMaxHp = (decimal)creature.MaxHp - amount;
		MapPointHistoryEntry mapPointHistoryEntry = creature.Player?.RunState.CurrentMapPointHistoryEntry;
		if (mapPointHistoryEntry != null)
		{
			mapPointHistoryEntry.GetEntry(creature.Player.NetId).MaxHpLost += (int)amount;
		}
		if (newMaxHp < (decimal)creature.CurrentHp)
		{
			await Damage(choiceContext, creature, (decimal)creature.CurrentHp - newMaxHp, (cardSource != null) ? (ValueProp.Unblockable | ValueProp.Unpowered | ValueProp.Move) : (ValueProp.Unblockable | ValueProp.Unpowered), cardSource, null);
		}
		await SetMaxHp(creature, Math.Max(1.0m, newMaxHp));
	}

	/// <summary>
	/// Set a creature's maximum HP to a new value.
	/// </summary>
	/// <param name="creature">Creature whose max HP we're setting.</param>
	/// <param name="amount">New amount of max HP they should have.</param>
	/// <returns>
	/// The amount that the creature's max HP changed by.
	/// A positive number means their max HP increased, a negative number means it decreased.
	/// </returns>
	public static async Task<decimal> SetMaxHp(Creature creature, decimal amount)
	{
		int oldMaxHp = creature.MaxHp;
		creature.SetMaxHpInternal(Math.Max(0m, amount));
		int newMaxHp = creature.MaxHp;
		if (creature.MaxHp <= 0)
		{
			await Kill(creature);
		}
		return newMaxHp - oldMaxHp;
	}

	/// <summary>
	/// Set a creature's maximum AND current HP to a new value.
	/// </summary>
	/// <param name="creature">Creature whose max/current HP we're setting.</param>
	/// <param name="amount">New amount of max/current HP they should have.</param>
	public static async Task SetMaxAndCurrentHp(Creature creature, decimal amount)
	{
		await SetMaxHp(creature, amount);
		await SetCurrentHp(creature, amount);
	}

	/// <summary>
	/// Stun the specified creature, performing no logic during their stunned turn.
	/// </summary>
	/// <param name="creature">Creature to stun.</param>
	/// <param name="nextMoveId">
	/// ID of the move that the creature should perform the turn after they perform stunMove.
	/// If null or empty, this will default to the last move they performed.
	/// </param>
	public static async Task Stun(Creature creature, string? nextMoveId = null)
	{
		await Stun(creature, (IReadOnlyList<Creature> _) => Task.CompletedTask, nextMoveId);
	}

	/// <summary>
	/// Stun the specified creature, performing the specified logic during their stunned turn.
	/// </summary>
	/// <param name="creature">Creature to stun.</param>
	/// <param name="stunMove">Logic for the move that the stunned creature will "perform".</param>
	/// <param name="nextMoveId">
	/// ID of the move that the creature should perform the turn after they perform stunMove.
	/// If null or empty, this will default to the last move they performed.
	/// </param>
	public static Task Stun(Creature creature, Func<IReadOnlyList<Creature>, Task> stunMove, string? nextMoveId = null)
	{
		creature.StunInternal(Wrapper, nextMoveId);
		return Task.CompletedTask;
		async Task Wrapper(IReadOnlyList<Creature> c)
		{
			NStunnedVfx vfx = NStunnedVfx.Create(creature);
			if (vfx != null)
			{
				Node vfxContainer = creature.GetVfxContainer();
				if (vfxContainer != null)
				{
					Callable.From(delegate
					{
						vfxContainer.AddChildSafely(vfx);
					}).CallDeferred();
				}
			}
			await stunMove(c);
		}
	}

	/// <summary>
	/// Trigger an animation on the specified creature.
	/// </summary>
	/// <param name="creature">Creature to animate.</param>
	/// <param name="triggerName">Name of the animation trigger.</param>
	/// <param name="waitTime">Number of seconds to wait after starting the animation.</param>
	public static async Task TriggerAnim(Creature creature, string triggerName, float waitTime)
	{
		NCreature creatureNode = creature.GetCreatureNode();
		if (creatureNode == null)
		{
			if (!TestMode.IsOn && CombatManager.Instance.IsInProgress)
			{
				Log.Error($"Attempted to play animation on creature {creature} but its creature node doesn't exist!");
			}
			return;
		}
		if (creature.IsPlayer)
		{
			CharacterModel character = creature.Player.Character;
			if (creature.IsDead)
			{
				return;
			}
			switch (triggerName)
			{
			case "Attack":
				SfxCmd.Play(character.AttackSfx);
				break;
			case "Cast":
				SfxCmd.Play(character.CastSfx);
				break;
			case "PowerUp":
				SfxCmd.Play(character.PowerUpSfx);
				break;
			}
		}
		creatureNode.SetAnimationTrigger(triggerName);
		await Cmd.CustomScaledWait(Mathf.Min(waitTime * 0.5f, 0.25f), waitTime);
	}
}
