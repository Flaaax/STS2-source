using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace MegaCrit.Sts2.Core.AutoSlay.Helpers;

/// <summary>
/// State the screen systems must never be left in, whatever screen is open. A blocking screen that left the tree
/// without being removed starts blocking again if its node is ever added back, and a modal the container does not
/// hold makes the container refuse every later modal.
/// </summary>
public static class ScreenInvariants
{
	/// <summary>Checks the live hotkey manager and modal container.</summary>
	public static IReadOnlyList<string> FindViolations()
	{
		return FindViolations((IEnumerable<Node>)(((object)NHotkeyManager.Instance?.BlockingScreens) ?? ((object)Array.Empty<Node>())), NModalContainer.Instance, NModalContainer.Instance?.OpenModal);
	}

	/// <summary>One message per violation, empty when the state is sound.</summary>
	public static IReadOnlyList<string> FindViolations(IEnumerable<Node> blockingScreens, Node? modalContainer, IScreenContext? openModal)
	{
		List<string> list = new List<string>();
		foreach (Node blockingScreen in blockingScreens)
		{
			if (GodotObject.IsInstanceValid(blockingScreen) && !blockingScreen.IsInsideTree())
			{
				list.Add($"blocking screen {blockingScreen.GetType().Name} '{blockingScreen.Name}' is registered with NHotkeyManager but is not inside the tree");
			}
		}
		if (openModal != null)
		{
			if (!(openModal is Node node))
			{
				list.Add("NModalContainer.OpenModal is a " + openModal.GetType().Name + ", which is not a node");
			}
			else if (!GodotObject.IsInstanceValid(node))
			{
				list.Add("NModalContainer.OpenModal " + node.GetType().Name + " was freed");
			}
			else
			{
				Node node2 = node;
				if (modalContainer == null || node2.GetParent() != modalContainer)
				{
					Node parent = node2.GetParent();
					list.Add($"NModalContainer.OpenModal {node2.GetType().Name} is not a child of the container (parent: {((parent == null) ? "none" : parent.GetType().Name)})");
				}
			}
		}
		return list;
	}
}
