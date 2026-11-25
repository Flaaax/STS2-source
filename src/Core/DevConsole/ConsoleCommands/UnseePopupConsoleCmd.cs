using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

/// <summary>
/// Makes a one-time popup or FTUE show again, by removing its id from the progress save's seen list. Popups such as
/// the Blitz and Dread disclaimers show once per profile, so without this a bug in them can only be reproduced on a
/// fresh profile.
/// </summary>
public class UnseePopupConsoleCmd : AbstractConsoleCmd
{
	public override string CmdName => "unsee-popup";

	public override string Args => "<id:string>";

	public override string Description => "Marks a one-time popup or FTUE as unseen, so it shows again (e.g. dread_disclaimer).";

	public override bool IsNetworked => false;

	public override CmdResult Process(Player? issuingPlayer, string[] args)
	{
		if (args.Length != 1)
		{
			return new CmdResult(success: false, $"Expected exactly one popup id, got {args.Length}.\n{Args}");
		}
		string text = args[0];
		bool flag = SaveManager.Instance.Progress.FtueCompleted.Contains(text);
		SaveManager.Instance.UnmarkFtueAsComplete(text);
		return new CmdResult(success: true, flag ? ("Marked '" + text + "' unseen") : ("'" + text + "' was not marked seen; nothing to do"));
	}
}
