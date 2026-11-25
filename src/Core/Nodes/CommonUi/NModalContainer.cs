using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace MegaCrit.Sts2.Core.Nodes.CommonUi;

/// <summary>
/// Container for Modal Windows (Confirmation screens, FTUEs, etc). This is rendered above most UI!
/// There can never be two modals active at once. If so, Casey has failed in the UI department.
/// </summary>
public partial class NModalContainer : Control
{
	private ColorRect _backstop;

	private Tween? _backstopTween;

	public static NModalContainer? Instance { get; private set; }

	public IScreenContext? OpenModal { get; private set; }

	public override void _Ready()
	{
		if (Instance != null)
		{
			Log.Error("NModalContainer already exists.");
			this.QueueFreeSafely();
		}
		else
		{
			Instance = this;
			_backstop = GetNode<ColorRect>("Backstop");
		}
	}

	/// <summary>
	/// Used when we create a FTUE or modal popup. We add it to our ModalContainer!
	/// </summary>
	public void Add(Node modalToCreate, bool showBackstop = true)
	{
		if (OpenModal != null)
		{
			Log.Warn("There's another modal already open.");
			return;
		}
		OpenModal = (IScreenContext)modalToCreate;
		this.AddChildSafely(modalToCreate);
		NHotkeyManager.Instance?.AddBlockingScreen(this);
		ActiveScreenContext.Instance.Update();
		if (showBackstop)
		{
			ShowBackstop();
		}
	}

	public void Clear()
	{
		foreach (Node child in GetChildren())
		{
			if (child != _backstop)
			{
				child.QueueFreeSafely();
			}
		}
		OpenModal = null;
		NHotkeyManager.Instance?.RemoveBlockingScreen(this);
		ActiveScreenContext.Instance.Update();
		HideBackstop();
	}

	/// <summary>
	/// <see cref="M:MegaCrit.Sts2.Core.Nodes.CommonUi.NModalContainer.Clear" />, if <paramref name="node" /> is the open modal or inside it. For a modal's own close, which
	/// can run after its modal was cleared and another opened: clearing then would close the modal that took its place.
	/// </summary>
	public void ClearIfOpen(Node node)
	{
		for (Node node2 = node; node2 != null; node2 = node2.GetParent())
		{
			if (node2 == OpenModal)
			{
				Clear();
				break;
			}
			if (!GodotObject.IsInstanceValid(node2))
			{
				break;
			}
		}
	}

	public void ShowBackstop()
	{
		base.MouseFilter = MouseFilterEnum.Stop;
		_backstop.Visible = true;
		_backstopTween?.Kill();
		_backstopTween = CreateTween();
		_backstopTween.TweenProperty(_backstop, "color:a", 0.85f, 0.3);
	}

	public void HideBackstop()
	{
		base.MouseFilter = MouseFilterEnum.Ignore;
		_backstopTween?.Kill();
		_backstopTween = CreateTween();
		_backstopTween.TweenProperty(_backstop, "color:a", 0f, 0.3);
		_backstopTween.TweenCallback(Callable.From(() => _backstop.Visible = false));
	}
}
