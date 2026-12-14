using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.Debug;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace MegaCrit.Sts2.Core.Nodes.CommonUi;

/// <summary>
/// Routes hotkeys to buttons and screens. Every binding has an owner node, and a binding fires only while its owner
/// is visible in the tree, isn't behind an open capstone (<see cref="M:MegaCrit.Sts2.Core.Nodes.NRun.IsBehindCapstone(Godot.Node)" />), and is inside the top
/// blocking screen, if there is one. Among the bindings that can fire, the highest sequence wins: the one registered
/// last, unless a binding was put back at the sequence it held.
/// </summary>
public partial class NHotkeyManager : Node
{
	/// <summary>
	/// A registered binding. <see cref="P:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.Binding.Sequence" /> is what orders it against the other bindings on
	/// the same hotkey, highest wins. Handing the same sequence back to Push after a Remove puts the
	/// binding back exactly where it was, whatever else registered or unregistered meanwhile.
	/// </summary>
	private readonly record struct Binding(long Sequence, Node Owner, Action Action);

	/// <summary>
	/// <see cref="P:MegaCrit.Sts2.Core.ControllerInput.MegaInput.AllInputs" /> built once. That property returns a new string array on every read, and each
	/// string turns back into a new StringName when checked against an input event.
	/// </summary>
	private static readonly StringName[] _allInputs = Array.ConvertAll(MegaInput.AllInputs, (string input) => new StringName(input));

	private readonly Dictionary<StringName, List<Binding>> _hotkeyPressedBindings = new Dictionary<StringName, List<Binding>>();

	private readonly Dictionary<StringName, List<Binding>> _hotkeyReleasedBindings = new Dictionary<StringName, List<Binding>>();

	/// <summary>
	/// Screens that take every hotkey for their own subtree, oldest first. Kept as nodes, not as bindings, so two
	/// screens never share one and closing one never releases another.
	/// </summary>
	private readonly List<Node> _blockingScreens = new List<Node>();

	/// <summary>Last sequence handed out. Only ever increases, so a fresh binding always outranks.</summary>
	private long _lastSequence;

	/// <summary>Sequence value meaning "no remembered position, give this top priority".</summary>
	public const long noSequence = 0L;

	public static NHotkeyManager? Instance
	{
		get
		{
			NHotkeyManager nHotkeyManager = InstanceForTest;
			if (nHotkeyManager == null)
			{
				if (NGame.Instance == null)
				{
					return null;
				}
				nHotkeyManager = NGame.Instance.HotkeyManager;
			}
			return nHotkeyManager;
		}
	}

	/// <summary>
	/// Replaces the game's manager in tests, which run without an <see cref="T:MegaCrit.Sts2.Core.Nodes.NGame" />. Null in the game.
	/// </summary>
	internal static NHotkeyManager? InstanceForTest { get; set; }

	/// <summary>
	/// Every screen registered through <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.AddBlockingScreen(Godot.Node)" /> that hasn't been freed. Read by the AutoSlay
	/// and scenario invariant checks, which fail a run when one of these has left the tree without being removed.
	/// </summary>
	public IReadOnlyCollection<Node> BlockingScreens
	{
		get
		{
			PruneFreedBlockingScreens();
			return _blockingScreens;
		}
	}

	/// <summary>
	/// Registers a binding at top priority. Pass a <paramref name="sequence" /> from
	/// <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.RemoveHotkeyPressedBinding(System.String,Godot.Node,System.Action)" /> to put a binding back at the priority it held.
	/// </summary>
	public void PushHotkeyPressedBinding(string hotkey, Node owner, Action action, long sequence = 0L)
	{
		Insert(_hotkeyPressedBindings, hotkey, owner, action, sequence, ref _lastSequence);
	}

	/// <returns>
	/// The sequence the binding held, or <see cref="F:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.noSequence" /> if it was not registered. Pass it
	/// back to <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.PushHotkeyPressedBinding(System.String,Godot.Node,System.Action,System.Int64)" /> to restore the binding at its original priority.
	/// </returns>
	public long RemoveHotkeyPressedBinding(string hotkey, Node owner, Action action)
	{
		return Remove(_hotkeyPressedBindings, hotkey, owner, action);
	}

	/// <summary>
	/// Registers a binding at top priority. Pass a <paramref name="sequence" /> from
	/// <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.RemoveHotkeyReleasedBinding(System.String,Godot.Node,System.Action)" /> to put a binding back at the priority it held.
	/// </summary>
	public void PushHotkeyReleasedBinding(string hotkey, Node owner, Action action, long sequence = 0L)
	{
		Insert(_hotkeyReleasedBindings, hotkey, owner, action, sequence, ref _lastSequence);
	}

	/// <returns>
	/// The sequence the binding held, or <see cref="F:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.noSequence" /> if it was not registered. Pass it
	/// back to <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.PushHotkeyReleasedBinding(System.String,Godot.Node,System.Action,System.Int64)" /> to restore the binding at its original priority.
	/// </returns>
	public long RemoveHotkeyReleasedBinding(string hotkey, Node owner, Action action)
	{
		return Remove(_hotkeyReleasedBindings, hotkey, owner, action);
	}

	/// <summary>The binding a press of <paramref name="hotkey" /> would run now, or null.</summary>
	public Action? GetFiringPressedBinding(string hotkey)
	{
		return GetFiring(_hotkeyPressedBindings, hotkey, ActiveBlock());
	}

	/// <summary>The binding a release of <paramref name="hotkey" /> would run now, or null.</summary>
	public Action? GetFiringReleasedBinding(string hotkey)
	{
		return GetFiring(_hotkeyReleasedBindings, hotkey, ActiveBlock());
	}

	private static Action? GetFiring(Dictionary<StringName, List<Binding>> bindings, StringName hotkey, Node? block)
	{
		if (!bindings.TryGetValue(hotkey, out List<Binding> value))
		{
			return null;
		}
		for (int num = value.Count - 1; num >= 0; num--)
		{
			if (CanFire(value[num].Owner, block))
			{
				return value[num].Action;
			}
		}
		return null;
	}

	/// <summary>
	/// A binding fires only while its owner is visible in the tree, isn't behind an open capstone, and is inside the
	/// top blocking screen if there is one.
	/// </summary>
	private static bool CanFire(Node owner, Node? block)
	{
		if (!GodotObject.IsInstanceValid(owner) || !owner.IsInsideTree())
		{
			return false;
		}
		if (owner is CanvasItem canvasItem && !canvasItem.IsVisibleInTree())
		{
			return false;
		}
		NRun? instance = NRun.Instance;
		if (instance != null && instance.IsBehindCapstone(owner))
		{
			return false;
		}
		if (block != null && block != owner)
		{
			return block.IsAncestorOf(owner);
		}
		return true;
	}

	private static void Insert(Dictionary<StringName, List<Binding>> bindings, string hotkey, Node owner, Action action, long sequence, ref long lastSequence)
	{
		if (!bindings.TryGetValue(hotkey, out List<Binding> value))
		{
			value = new List<Binding>();
			bindings.Add(hotkey, value);
		}
		if (value.FindIndex((Binding binding) => binding.Owner == owner && binding.Action == action) < 0)
		{
			Binding item = new Binding((sequence == 0L) ? (++lastSequence) : sequence, owner, action);
			int num = value.Count;
			while (num > 0 && value[num - 1].Sequence > item.Sequence)
			{
				num--;
			}
			value.Insert(num, item);
		}
	}

	private static long Remove(Dictionary<StringName, List<Binding>> bindings, string hotkey, Node owner, Action action)
	{
		if (!bindings.TryGetValue(hotkey, out List<Binding> value))
		{
			return 0L;
		}
		long result = 0L;
		int num = value.FindIndex((Binding binding) => binding.Owner == owner && binding.Action == action);
		if (num >= 0)
		{
			result = value[num].Sequence;
			value.RemoveAt(num);
		}
		if (value.Count == 0)
		{
			bindings.Remove(hotkey);
		}
		return result;
	}

	/// <summary>
	/// While <paramref name="screen" /> is the top blocking screen and visible in the tree, only bindings owned by
	/// it or by nodes under it fire. Hotkeys of everything else, including bindings registered after this call,
	/// are swallowed. Adding a screen twice is a no-op.
	/// </summary>
	public void AddBlockingScreen(Node screen)
	{
		if (!_blockingScreens.Contains(screen))
		{
			_blockingScreens.Add(screen);
		}
	}

	public void RemoveBlockingScreen(Node screen)
	{
		_blockingScreens.Remove(screen);
	}

	internal bool HasBlockingScreen(Node screen)
	{
		return _blockingScreens.Contains(screen);
	}

	/// <summary>
	/// Drops every binding and blocking screen whose node was freed. Most screens unregister on their close path,
	/// which never runs when a scene swap frees them while they're open, and a binding that can never fire would
	/// still make its action eat the key (see <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager.Dispatch(System.Action,Godot.Viewport)" />).
	/// </summary>
	private void PruneFreed()
	{
		PruneFreedOwners(_hotkeyPressedBindings);
		PruneFreedOwners(_hotkeyReleasedBindings);
		PruneFreedBlockingScreens();
	}

	private static void PruneFreedOwners(Dictionary<StringName, List<Binding>> bindings)
	{
		List<StringName> list = null;
		foreach (KeyValuePair<StringName, List<Binding>> binding in bindings)
		{
			if (binding.Value.RemoveAll((Binding binding) => !GodotObject.IsInstanceValid(binding.Owner)) > 0 && binding.Value.Count == 0)
			{
				(list ?? (list = new List<StringName>())).Add(binding.Key);
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (StringName item in list)
		{
			bindings.Remove(item);
		}
	}

	private void PruneFreedBlockingScreens()
	{
		_blockingScreens.RemoveAll((Node screen) => !GodotObject.IsInstanceValid(screen));
	}

	/// <summary>
	/// The newest blocking screen that is still on screen. A freed screen is skipped, and so is a hidden or detached
	/// one, so a block can neither precede its screen entering the tree nor outlive it being hidden.
	/// </summary>
	private Node? ActiveBlock()
	{
		for (int num = _blockingScreens.Count - 1; num >= 0; num--)
		{
			Node node = _blockingScreens[num];
			if (GodotObject.IsInstanceValid(node) && node.IsInsideTree() && (!(node is CanvasItem canvasItem) || canvasItem.IsVisibleInTree()))
			{
				return node;
			}
		}
		return null;
	}

	public override void _UnhandledInput(InputEvent inputEvent)
	{
		if (!NGame.IsGameFocusedWindow() || NDevConsole.IsConsoleVisible)
		{
			return;
		}
		Viewport viewport = GetViewport();
		Control control = viewport?.GuiGetFocusOwner();
		if (control != null && ((control is LineEdit lineEdit && lineEdit.IsEditing()) || (control.GetParent() is NMegaTextEdit nMegaTextEdit && nMegaTextEdit.IsEditing())))
		{
			return;
		}
		PruneFreed();
		Node node = ActiveBlock();
		foreach (KeyValuePair<StringName, List<Binding>> hotkeyPressedBinding in _hotkeyPressedBindings)
		{
			if (inputEvent.IsActionPressed(hotkeyPressedBinding.Key) && !inputEvent.IsEcho())
			{
				Dispatch(GetFiring(_hotkeyPressedBindings, hotkeyPressedBinding.Key, node), viewport);
			}
		}
		foreach (KeyValuePair<StringName, List<Binding>> hotkeyReleasedBinding in _hotkeyReleasedBindings)
		{
			if (inputEvent.IsActionReleased(hotkeyReleasedBinding.Key))
			{
				Dispatch(GetFiring(_hotkeyReleasedBindings, hotkeyReleasedBinding.Key, node), viewport);
			}
		}
		if (node == null)
		{
			return;
		}
		StringName[] allInputs = _allInputs;
		foreach (StringName action in allInputs)
		{
			if (inputEvent.IsActionPressed(action) || inputEvent.IsActionReleased(action))
			{
				viewport?.SetInputAsHandled();
				break;
			}
		}
	}

	/// <summary>
	/// Runs <paramref name="action" />, if any, and marks the event handled either way: an action with bindings eats
	/// its key even when none of them can fire, as it did before bindings had owners.
	/// </summary>
	private static void Dispatch(Action? action, Viewport? viewport)
	{
		if (action != null)
		{
			Callable.From(action.Invoke).CallDeferred();
		}
		viewport?.SetInputAsHandled();
	}
}
