using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

/// <summary>
/// Drops the open lobby's connection as a network loss the local player did not start. It raises the net service's
/// own disconnect event, the one the transport raises, so everything from <c>StartRunLobby.OnDisconnected</c> on runs
/// as it would for a real drop.
/// </summary>
/// <remarks>
/// The transport is not closed first. On a client the socket is left to the lobby's teardown, which skips it because
/// the service already reports itself disconnected, so the host sees the client time out rather than leave.
/// </remarks>
public class NetDropConsoleCmd : AbstractConsoleCmd
{
	public override string CmdName => "netdrop";

	public override string Args => "[reason:NetError]";

	public override string Description => "Drops the open lobby's connection as a network loss (default reason Timeout).";

	public override bool IsNetworked => false;

	public override CmdResult Process(Player? issuingPlayer, string[] args)
	{
		if (args.Length > 1)
		{
			return new CmdResult(success: false, $"Expected at most one reason, got {args.Length}.\n{Args}");
		}
		NetError result = NetError.Timeout;
		if (args.Length == 1 && !AbstractConsoleCmd.TryParseEnum<NetError>(args[0], out result))
		{
			return new CmdResult(success: false, "'" + args[0] + "' is not a NetError.");
		}
		NMainMenu nMainMenu = NGame.Instance?.MainMenu;
		if (nMainMenu == null)
		{
			return new CmdResult(success: false, "Not on the main menu, so there is no lobby to drop.");
		}
		NSubmenu nSubmenu = nMainMenu.SubmenuStack.Peek();
		if (nSubmenu is ICharacterSelectButtonDelegate characterSelectButtonDelegate)
		{
			StartRunLobby lobby = characterSelectButtonDelegate.Lobby;
			if (lobby != null)
			{
				NetErrorInfo info = new NetErrorInfo(result, selfInitiated: false);
				INetGameService netService = lobby.NetService;
				if (!(netService is NetSingleplayerGameService netSingleplayerGameService))
				{
					if (!(netService is NetClientGameService netClientGameService))
					{
						if (!(netService is NetHostGameService netHostGameService))
						{
							return new CmdResult(success: false, "Cannot drop a " + lobby.NetService.GetType().Name + " connection.");
						}
						netHostGameService.OnDisconnected(info);
					}
					else
					{
						netClientGameService.OnDisconnectedFromHost(netClientGameService.HostNetId, info);
					}
				}
				else
				{
					netSingleplayerGameService.SimulateConnectionLost(info);
				}
				return new CmdResult(success: true, $"Dropped the {lobby.NetService.Type} lobby connection on {nSubmenu.GetType().Name} with {result}");
			}
		}
		return new CmdResult(success: false, "The top submenu (" + (nSubmenu?.GetType().Name ?? "none") + ") has no lobby. Open character select, Blitz, Dread or custom run first.");
	}
}
