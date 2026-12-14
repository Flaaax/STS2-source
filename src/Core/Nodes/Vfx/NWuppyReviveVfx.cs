using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace MegaCrit.Sts2.Core.Nodes.Vfx;

public partial class NWuppyReviveVfx : Control, IOverlayScreen, IScreenContext
{
	private GpuParticles2D _glowParticles;

	private GpuParticles2D _finaleParticles;

	private MegaSprite _wuppySprite;

	private OwnedTween _tween;

	private bool _playedFinale;

	private TaskCompletionSource tcs = new TaskCompletionSource();

	private static string ScenePath => SceneHelper.GetScenePath("vfx/wuppy_revive_vfx");

	public static IEnumerable<string> AssetPaths => new global::_003C_003Ez__ReadOnlySingleElementList<string>(ScenePath);

	public Control DefaultFocusedControl => this;

	public NetScreenType ScreenType => NetScreenType.None;

	public bool UseSharedBackstop => true;

	public static NWuppyReviveVfx ShowScreen()
	{
		NWuppyReviveVfx nWuppyReviveVfx = PreloadManager.Cache.GetScene(ScenePath).Instantiate<NWuppyReviveVfx>(PackedScene.GenEditState.Disabled);
		NOverlayStack.Instance.Push(nWuppyReviveVfx);
		return nWuppyReviveVfx;
	}

	public override void _Ready()
	{
		_glowParticles = GetNode<GpuParticles2D>("%GlowParticles");
		_finaleParticles = GetNode<GpuParticles2D>("%FinaleParticles");
		_wuppySprite = new MegaSprite(GetNode("%Sprite"));
		this.RunWhenSpineReady(_wuppySprite, delegate(MegaAnimationState animState)
		{
			animState.SetAnimation("revive_ready");
		});
		base.Modulate = StsColors.transparentWhite;
		_tween = new OwnedTween(this);
	}

	public Task PlayAnimation()
	{
		TaskHelper.RunSafely(_tween.Play(delegate(Tween tween)
		{
			tween.TweenProperty(this, "modulate:a", 1f, 0.30000001192092896);
			tween.TweenCallback(Callable.From(delegate
			{
				_wuppySprite.GetAnimationState().SetAnimation("revive");
			}));
			tween.TweenInterval(0.6000000238418579);
			tween.TweenCallback(Callable.From(PlayParticles));
			tween.TweenInterval(2.0);
			tween.TweenCallback(Callable.From(delegate
			{
				NOverlayStack.Instance?.Remove(this);
			}));
		}));
		return tcs.Task;
	}

	public override void _Input(InputEvent inputEvent)
	{
		if (!_playedFinale && ActiveScreenContext.Instance.GetCurrentScreen() == this && ((inputEvent is InputEventMouseButton inputEventMouseButton && inputEventMouseButton.ButtonIndex == MouseButton.Left && inputEventMouseButton.Pressed) || inputEvent.IsActionPressed(MegaInput.select) || inputEvent.IsActionPressed(MegaInput.cancel)))
		{
			GetViewport().SetInputAsHandled();
			SkipToFinale();
		}
	}

	private void SkipToFinale()
	{
		_tween.Kill();
		PlayParticles();
		base.Modulate = Colors.White;
		_wuppySprite.GetAnimationState().SetAnimation("revive");
		_wuppySprite.GetAnimationState().GetCurrent(0)?.SetTrackTime(0.6f);
		TaskHelper.RunSafely(_tween.Play(delegate(Tween tween)
		{
			tween.TweenInterval(0.5);
			tween.TweenCallback(Callable.From(delegate
			{
				NOverlayStack.Instance?.Remove(this);
			}));
		}));
	}

	private void PlayParticles()
	{
		_playedFinale = true;
		_glowParticles.Emitting = true;
		_finaleParticles.Emitting = true;
	}

	public override void _ExitTree()
	{
	}

	public void AfterOverlayOpened()
	{
	}

	public void AfterOverlayClosed()
	{
		_tween.Kill();
		if (!tcs.Task.IsCompleted)
		{
			tcs.SetResult();
		}
		TaskHelper.RunSafely(_tween.Play(delegate(Tween tween)
		{
			tween.TweenProperty(this, "modulate:a", 0, 0.25);
			tween.TweenCallback(Callable.From(this.QueueFreeSafely));
		}));
	}

	public void AfterOverlayShown()
	{
	}

	public void AfterOverlayHidden()
	{
	}
}
