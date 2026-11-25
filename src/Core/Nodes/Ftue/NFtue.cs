using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.Nodes.Ftue;

public abstract partial class NFtue : Control, IScreenContext
{
	/// <summary>
	/// The FTUE id to mark seen when this FTUE enters the tree, or null for one that marks itself when the player
	/// answers it. One the modal container refused never enters the tree, so it shows again next time.
	/// </summary>
	protected abstract string? SeenOnShowId { get; }

	public Control DefaultFocusedControl => this;

	public override void _EnterTree()
	{
		this.ApplyRtlTextToLabels();
		base.FocusMode = FocusModeEnum.All;
		base.FocusNeighborBottom = GetPath();
		base.FocusNeighborTop = GetPath();
		base.FocusNeighborLeft = GetPath();
		base.FocusNeighborRight = GetPath();
		NHotkeyManager.Instance.AddBlockingScreen(this);
		if (SeenOnShowId != null)
		{
			SaveManager.Instance.MarkFtueAsComplete(SeenOnShowId);
		}
	}

	public override void _ExitTree()
	{
		NHotkeyManager.Instance.RemoveBlockingScreen(this);
	}

	protected void CloseFtue()
	{
		NModalContainer.Instance.ClearIfOpen(this);
		this.QueueFreeSafely();
	}
}
