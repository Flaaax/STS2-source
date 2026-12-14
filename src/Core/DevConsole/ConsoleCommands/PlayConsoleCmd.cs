using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

/// <summary>
/// Plays a card from the issuing player's hand through the same request the hand makes when a card is dropped on
/// a target, so the play is ordered by the host and runs on every peer like any other.
/// </summary>
public class PlayConsoleCmd : AbstractConsoleCmd
{
	public override string CmdName => "play";

	public override string Args => "<card-id:string> [target-index:int]";

	public override string Description => "Plays a card from your hand. Target index as for 'power': 0 is the first player, enemies follow the players.";

	public override bool IsNetworked => false;

	public override CmdResult Process(Player? issuingPlayer, string[] args)
	{
		int num = args.Length;
		if ((num < 1 || num > 2) ? true : false)
		{
			return new CmdResult(success: false, "Expected a card id and at most one target index.\n" + Args);
		}
		if (issuingPlayer == null)
		{
			return new CmdResult(success: false, "There is no player to play a card as.");
		}
		if (!CombatManager.Instance.IsInProgress)
		{
			return new CmdResult(success: false, "This doesn't appear to be a combat!");
		}
		NOverlayStack instance = NOverlayStack.Instance;
		if (instance != null && instance.ScreenCount > 0)
		{
			return new CmdResult(success: false, "Cards cannot be played right now: a screen is open over the combat.");
		}
		NPlayerHand instance2 = NPlayerHand.Instance;
		if (instance2 != null && (instance2.CurrentMode != NPlayerHand.Mode.Play || instance2.InCardPlay || instance2.PeekButton.IsPeeking))
		{
			return new CmdResult(success: false, $"Cards cannot be played right now: the hand is busy (mode {instance2.CurrentMode}, card in play {instance2.InCardPlay}).");
		}
		if (CombatManager.Instance.PlayerActionsDisabled)
		{
			return new CmdResult(success: false, "Cards cannot be played right now: the turn has not started yet, or you have ended it.");
		}
		IReadOnlyList<Player> playersTakingExtraTurn = CombatManager.Instance.PlayersTakingExtraTurn;
		if (playersTakingExtraTurn.Count > 0 && !playersTakingExtraTurn.Contains<Player>(issuingPlayer))
		{
			return new CmdResult(success: false, "Cards cannot be played right now: another player is taking an extra turn.");
		}
		string cardId = args[0].ToUpperInvariant();
		CardPile pile = PileType.Hand.GetPile(issuingPlayer);
		CardModel cardModel = pile.Cards.FirstOrDefault((CardModel c) => c.Id.Entry == cardId);
		if (cardModel == null)
		{
			return new CmdResult(success: false, "Card '" + cardId + "' is not in hand. Hand: " + string.Join(", ", pile.Cards.Select((CardModel c) => c.Id.Entry)));
		}
		Creature creature = null;
		if (args.Length == 2 && !ConsoleTargets.TryGetCreature(args[1], out creature, out string error))
		{
			return new CmdResult(success: false, error);
		}
		if (!cardModel.TryManualPlay(creature))
		{
			return new CmdResult(success: false, $"Card '{cardId}' cannot be played{((creature == null) ? "" : " on that target")} right now.");
		}
		return new CmdResult(success: true, "Played card '" + cardId + "'");
	}

	public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
	{
		if (args.Length <= 1)
		{
			List<string> candidates = ModelDb.AllCards.Select((CardModel card) => card.Id.Entry).ToList();
			return CompleteArgument(candidates, Array.Empty<string>(), args.FirstOrDefault() ?? "");
		}
		return new CompletionResult
		{
			Type = CompletionType.Argument,
			ArgumentContext = CmdName
		};
	}
}
