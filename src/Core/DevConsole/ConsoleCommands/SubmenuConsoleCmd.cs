using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Timeline;
using MegaCrit.Sts2.Core.Timeline.Epochs;

namespace MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

/// <summary>
/// Opens a main menu submenu. The mode screens open by clicking their button on the singleplayer submenu, so the
/// button's own handler runs, lobby setup and first-visit popups included. Only runs from the main menu root or the
/// singleplayer submenu.
/// </summary>
public class SubmenuConsoleCmd : AbstractConsoleCmd
{
	private const string _singleplayer = "singleplayer";

	private const string _blitz = "blitz";

	private const string _dread = "dread";

	private static readonly IReadOnlyCollection<string> _options = new global::_003C_003Ez__ReadOnlyArray<string>(new string[3] { "singleplayer", "blitz", "dread" });

	public override string CmdName => "submenu";

	public override string Args => "singleplayer|blitz|dread";

	public override string Description => "Opens a main menu submenu. Blitz and Dread open through their singleplayer submenu button.";

	public override bool IsNetworked => false;

	public override CmdResult Process(Player? issuingPlayer, string[] args)
	{
		if (args.Length != 1 || !_options.Contains(args[0]))
		{
			return new CmdResult(success: false, "Expected one of " + Args + ".");
		}
		NMainMenu nMainMenu = NGame.Instance?.MainMenu;
		if (nMainMenu == null)
		{
			return new CmdResult(success: false, "Not on the main menu.");
		}
		NSubmenu nSubmenu = nMainMenu.SubmenuStack.Peek();
		NSingleplayerSubmenu nSingleplayerSubmenu2;
		if (nSubmenu != null)
		{
			if (!(nSubmenu is NSingleplayerSubmenu nSingleplayerSubmenu))
			{
				return new CmdResult(success: false, "The top submenu is " + nSubmenu.GetType().Name + ". Go back to the main menu or the singleplayer submenu first.");
			}
			nSingleplayerSubmenu2 = nSingleplayerSubmenu;
		}
		else
		{
			nSingleplayerSubmenu2 = nMainMenu.OpenSingleplayerSubmenu();
		}
		if (args[0] == "singleplayer")
		{
			return new CmdResult(success: true, "Opened the singleplayer submenu");
		}
		string text;
		string text2;
		if (!(args[0] == "blitz"))
		{
			string id = EpochModel.GetId<DreadEpoch>();
			text = id;
			text2 = "DreadButton";
		}
		else
		{
			string id = EpochModel.GetId<BlitzEpoch>();
			text = id;
			text2 = "BlitzButton";
		}
		NButton node = nSingleplayerSubmenu2.GetNode<NButton>("%" + text2);
		if (!node.IsEnabled || !node.Visible)
		{
			return new CmdResult(success: false, text2 + " is locked. Run 'unlock epochs " + text + "' first.");
		}
		node.ForceClick();
		return new CmdResult(success: true, "Clicked " + text2 + "; the top submenu is now " + (nMainMenu.SubmenuStack.Peek()?.GetType().Name ?? "none"));
	}

	public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
	{
		if (args.Length <= 1)
		{
			return CompleteArgument(_options, Array.Empty<string>(), args.FirstOrDefault() ?? "");
		}
		return new CompletionResult
		{
			Type = CompletionType.Argument,
			ArgumentContext = CmdName
		};
	}
}
