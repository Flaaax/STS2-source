using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;

public partial class NWuppyVfx : Node2D
{
	private MegaSprite _megaSprite;

	private GpuParticles2D _reviveParticles;

	public override void _Ready()
	{
		_reviveParticles = GetNode<GpuParticles2D>("../../Particles");
		_megaSprite = new MegaSprite(GetParent<Node2D>());
		_megaSprite.ConnectAnimationEvent(Callable.From<GodotObject, GodotObject, GodotObject, GodotObject>(OnAnimationEvent));
		_reviveParticles.OneShot = true;
		_reviveParticles.Emitting = false;
	}

	private void OnAnimationEvent(GodotObject _, GodotObject __, GodotObject ___, GodotObject spineEvent)
	{
		string eventName = new MegaEvent(spineEvent).GetData().GetEventName();
		if (eventName == "revive_particles")
		{
			FireReviveParticles();
		}
	}

	private void FireReviveParticles()
	{
		_reviveParticles.Restart();
	}
}
