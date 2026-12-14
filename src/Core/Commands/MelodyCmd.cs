using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace MegaCrit.Sts2.Core.Commands;

public static class MelodyCmd
{
	private readonly record struct MelodyWalk(IReadOnlySet<CardTag> Held, int Resets, bool ReachedPlay);

	public static bool HasWahMelody(Player player)
	{
		return HasMelody(player, CardTag.Wah);
	}

	public static bool HasChoMelody(Player player)
	{
		return HasMelody(player, CardTag.Cho);
	}

	public static bool HasKiMelody(Player player)
	{
		return HasMelody(player, CardTag.Ki);
	}

	public static bool HasMelody(Player player, CardTag cardTag)
	{
		ThrowIfNotMelodyTag(cardTag);
		return Walk(player, null).Held.Contains(cardTag);
	}

	/// <summary>
	/// Whether this play gained the player the melody for the tag: no play of theirs with the tag sits between it and
	/// their latest Lose All Melodies before it (or the start of the turn).
	/// Walks the history and compares by identity instead of counting: the current play is already recorded as started
	/// when AfterCardPlayed runs, and Lost Lute autoplays a card from its own AfterCardPlayed, so a nested play can land
	/// in the history before the outer play's hook sees it (a count reads 2 for both), and a nested Steady Cadence can
	/// clear the melodies before it. Neither changes the answer for the outer play.
	/// </summary>
	public static bool IsFirstPlayOfMelody(CardPlay cardPlay, CardTag cardTag)
	{
		ThrowIfNotMelodyTag(cardTag);
		MelodyWalk melodyWalk = Walk(cardPlay.Player, cardPlay);
		if (melodyWalk.ReachedPlay && cardPlay.Card.Tags.Contains(cardTag))
		{
			return !melodyWalk.Held.Contains(cardTag);
		}
		return false;
	}

	public static int MelodyCount(Player player)
	{
		return Walk(player, null).Held.Count;
	}

	/// <summary>
	/// Which completion of all three melodies the player was in once this play started (counting its own tags), or
	/// null if they didn't hold all three then. Melodies only build up between two Lose All Melodies, so they complete
	/// at most once in that stretch, and the number of Lose All Melodies earlier this turn names the completion. A hook
	/// that pays out once per completion keeps every one it paid this turn and checks against all of them, not just the
	/// last: a nested Lost Lute autoplay runs its hooks before the outer play's, so a later completion can pay first.
	/// Read as of the play the same way as IsFirstPlayOfMelody, so a nested Lost Lute autoplay or a nested Steady
	/// Cadence recorded after it doesn't change the answer for it.
	/// </summary>
	public static int? AllMelodiesCompletion(CardPlay cardPlay)
	{
		MelodyWalk melodyWalk = Walk(cardPlay.Player, cardPlay);
		int num = (melodyWalk.ReachedPlay ? melodyWalk.Held.Union(cardPlay.Card.Tags.Where(IsMelodyTag)).Count() : melodyWalk.Held.Count);
		if (num != 3)
		{
			return null;
		}
		return melodyWalk.Resets;
	}

	/// <summary>
	/// The same, for the melodies the player holds now.
	/// </summary>
	public static int? AllMelodiesCompletion(Player player)
	{
		MelodyWalk melodyWalk = Walk(player, null);
		if (melodyWalk.Held.Count != 3)
		{
			return null;
		}
		return melodyWalk.Resets;
	}

	private static MelodyWalk Walk(Player player, CardPlay? stopAt)
	{
		HashSet<CardTag> hashSet = new HashSet<CardTag>();
		int num = 0;
		foreach (CombatHistoryEntry item in MelodyEntriesThisTurn(player))
		{
			if (IsResetFor(item, player))
			{
				hashSet.Clear();
				num++;
			}
			else if (item is CardPlayStartedEntry cardPlayStartedEntry && cardPlayStartedEntry.CardPlay.Player == player)
			{
				if (stopAt != null && cardPlayStartedEntry.CardPlay == stopAt)
				{
					return new MelodyWalk(hashSet, num, ReachedPlay: true);
				}
				hashSet.UnionWith(cardPlayStartedEntry.CardPlay.Card.Tags.Where(IsMelodyTag));
			}
		}
		return new MelodyWalk(hashSet, num, ReachedPlay: false);
	}

	/// <summary>
	/// Clears the player's melodies. Melodies are read from this turn's card plays, so this records a reset point in
	/// the history rather than changing any state: plays before it stop counting, and the next Wah, Cho or Ki play
	/// regains that melody.
	/// </summary>
	public static void LoseAll(Player player)
	{
		CombatManager.Instance.History.MelodiesLost(player.Creature.CombatState, player);
	}

	private static IEnumerable<CombatHistoryEntry> MelodyEntriesThisTurn(Player player)
	{
		ICombatState combatState = player.Creature.CombatState;
		return CombatManager.Instance.History.Entries.Where((CombatHistoryEntry e) => ((e is CardPlayStartedEntry || e is MelodiesLostEntry) ? true : false) && e.HappenedThisTurn(combatState));
	}

	private static bool IsResetFor(CombatHistoryEntry entry, Player player)
	{
		if (entry is MelodiesLostEntry)
		{
			return entry.Actor == player.Creature;
		}
		return false;
	}

	private static bool IsMelodyTag(CardTag cardTag)
	{
		if ((uint)(cardTag - 6) <= 2u)
		{
			return true;
		}
		return false;
	}

	private static void ThrowIfNotMelodyTag(CardTag cardTag)
	{
		if (!IsMelodyTag(cardTag))
		{
			throw new InvalidOperationException($"{cardTag} is not a valid song tag");
		}
	}

	public static async Task PlayMelodyVfx(Creature creature, CardTag cardTag)
	{
		Node2D node2D;
		string text;
		switch (cardTag)
		{
		case CardTag.Wah:
			node2D = NWahVfx.Create(creature);
			text = "event:/sfx/characters/fugitive/fugitive_wa";
			break;
		case CardTag.Cho:
			node2D = NChoVfx.Create(creature);
			text = "event:/sfx/characters/fugitive/fugitive_cho";
			break;
		case CardTag.Ki:
			node2D = NKiVfx.Create(creature);
			text = "event:/sfx/characters/fugitive/fugitive_ki";
			break;
		default:
			throw new InvalidOperationException($"{cardTag} is not a valid Melodies card tag");
		}
		if (node2D != null)
		{
			SfxCmd.Play((creature.Player?.Character is Fool) ? text : "event:/sfx/buff");
			NCombatRoom.Instance?.CombatVfxContainer.AddChildSafely(node2D);
			await Cmd.CustomScaledWait(0.3f, 0.5f);
		}
	}
}
