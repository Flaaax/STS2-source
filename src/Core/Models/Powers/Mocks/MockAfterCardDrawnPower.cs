using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace MegaCrit.Sts2.Core.Models.Powers.Mocks;

/// <summary>
/// Test-only power that runs <see cref="P:MegaCrit.Sts2.Core.Models.Powers.Mocks.MockAfterCardDrawnPower.OnDrawn" /> after each card its owner draws. A draw does not yield in test mode,
/// so this is how a test lets other pending work run between two draws, as the draw tweens do in game.
/// </summary>
public sealed class MockAfterCardDrawnPower : PowerModel
{
	public override bool IsMock => true;

	public override PowerType Type => PowerType.Buff;

	public override PowerStackType StackType => PowerStackType.Single;

	/// <summary>Set by a test and cleared in its teardown. Static so it survives canonical/mutable copying.</summary>
	public static Func<CardModel, Task>? OnDrawn { get; set; }

	public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
	{
		if (card.Owner != base.Owner.Player)
		{
			return Task.CompletedTask;
		}
		return OnDrawn?.Invoke(card) ?? Task.CompletedTask;
	}
}
