using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.AutoSlay.Helpers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Random;

namespace MegaCrit.Sts2.Core.AutoSlay.Handlers.Screens;

/// <summary>
/// Handles an animation that a rest site option shows as an overlay, such as the Byrdpip evolution or the Wuppy
/// revive. The overlay closes itself, so this handler waits for it instead of clicking anything.
/// </summary>
public class RestSiteOverlayScreenHandler<TScreen> : IScreenHandler, IHandler where TScreen : Node
{
	public Type ScreenType => typeof(TScreen);

	public TimeSpan Timeout => TimeSpan.FromSeconds(30L);

	public async Task HandleAsync(Rng random, CancellationToken ct)
	{
		string screenName = typeof(TScreen).Name;
		AutoSlayLog.EnterScreen(screenName);
		TScreen screen = AutoSlayer.GetCurrentScreen<TScreen>();
		AutoSlayLog.Action("Waiting for " + screenName + " to finish");
		await WaitHelper.Until(() => NOverlayStack.Instance?.Peek() != screen, ct, TimeSpan.FromSeconds(20L), screenName + " did not finish");
		NProceedButton proceedButton = NRestSiteRoom.Instance?.ProceedButton;
		if (proceedButton != null)
		{
			await WaitHelper.Until(() => !GodotObject.IsInstanceValid(proceedButton) || proceedButton.IsEnabled, ct, TimeSpan.FromSeconds(5L), "Rest site proceed button did not become enabled after " + screenName);
		}
	}
}
