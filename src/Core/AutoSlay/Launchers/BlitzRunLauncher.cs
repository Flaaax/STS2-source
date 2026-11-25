using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.Blitz;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.AutoSlay.Launchers;

/// <summary>
/// Starts a Blitz run from the Blitz screen. The ascension panel is left at the profile's default.
/// </summary>
public class BlitzRunLauncher : IRunLauncher
{
	public async Task LaunchAsync(NMainMenu mainMenu, Rng random, string seed, CancellationToken ct)
	{
		NSingleplayerSubmenu submenu = await ModeScreen.OpenSingleplayerSubmenuAsync(mainMenu, ct);
		bool disclaimerDue = !SaveManager.Instance.SeenPopup("blitz_disclaimer");
		Control screen = await ModeScreen.OpenModeScreenAsync(submenu, "BlitzButton", mainMenu, "Submenus/BlitzScreen", ct);
		if (disclaimerDue)
		{
			await ModeScreen.DismissDisclaimerAsync<NBlitzInfoDisclaimer>(ct);
		}
		await ModeScreen.SelectRandomCharacterAsync(screen, random, ct);
		await ModeScreen.EmbarkAsync(screen, seed, ct);
	}
}
