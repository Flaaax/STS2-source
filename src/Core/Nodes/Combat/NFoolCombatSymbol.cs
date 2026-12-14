using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Random;

namespace MegaCrit.Sts2.Core.Nodes.Combat;

/// <summary>
/// Represents one of the symbols the Fool can create during combat.
/// Is part of a special UI specifically for the Fool.
/// </summary>
public partial class NFoolCombatSymbol : NClickableControl
{
	private static readonly string _scenePath = SceneHelper.GetScenePath("combat/fool_combat_symbol");

	private const string _wahTexturePath = "res://images/packed/fool/symbol_wah.png";

	private const string _choTexturePath = "res://images/packed/fool/symbol_cho.png";

	private const string _kiTexturePath = "res://images/packed/fool/symbol_ki.png";

	private TextureRect _symbol;

	private TextureRect _glow;

	public CardTag symbolType;

	private Vector2 _originalPosition;

	private float _timeOffset;

	private const float _wobbleRadius = 2f;

	private const float _wobbleSpeed = 1f;

	private Tween? _spawnTween;

	private Tween? _moveTween;

	private LocString Title => new LocString("static_hover_tips", symbolType.ToString().ToUpperInvariant() + "_MELODY.title");

	private LocString Description => new LocString("static_hover_tips", symbolType.ToString().ToUpperInvariant() + "_MELODY.description");

	public static IEnumerable<string> AssetPaths => new global::_003C_003Ez__ReadOnlyArray<string>(new string[4] { _scenePath, "res://images/packed/fool/symbol_wah.png", "res://images/packed/fool/symbol_cho.png", "res://images/packed/fool/symbol_ki.png" });

	public static NFoolCombatSymbol Create(CardTag melodyTag)
	{
		NFoolCombatSymbol nFoolCombatSymbol = PreloadManager.Cache.GetScene(_scenePath).Instantiate<NFoolCombatSymbol>(PackedScene.GenEditState.Disabled);
		nFoolCombatSymbol.symbolType = melodyTag;
		return nFoolCombatSymbol;
	}

	public override void _Ready()
	{
		ConnectSignals();
		_symbol = GetNode<TextureRect>("%Symbol");
		_glow = GetNode<TextureRect>("%Glow");
		_originalPosition = _symbol.Position;
		_timeOffset = Rng.Chaotic.NextFloat(0f, (float)Math.PI * 2f);
		SetVisualsAndHoverTip();
		_symbol.Modulate = StsColors.transparentWhite;
		_spawnTween = CreateTween().SetParallel();
		_spawnTween.TweenProperty(_symbol, "modulate:a", 1f, 0.3);
		_spawnTween.TweenProperty(_symbol, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out)
			.From(Vector2.One * 0.5f);
	}

	private void SetVisualsAndHoverTip()
	{
		_symbol.Texture = GetSymbolTexture(symbolType);
		_glow.Modulate = GetGlowColor(symbolType);
	}

	private static Texture2D GetSymbolTexture(CardTag melodyTag)
	{
		return melodyTag switch
		{
			CardTag.Wah => GD.Load<Texture2D>("res://images/packed/fool/symbol_wah.png"), 
			CardTag.Cho => GD.Load<Texture2D>("res://images/packed/fool/symbol_cho.png"), 
			CardTag.Ki => GD.Load<Texture2D>("res://images/packed/fool/symbol_ki.png"), 
			_ => throw new InvalidOperationException($"{melodyTag} is not a valid Melodies card tag"), 
		};
	}

	/// <summary>
	/// Gets the glow color rendered behind the Melody symbol.
	/// </summary>
	private static Color GetGlowColor(CardTag melodyTag)
	{
		return melodyTag switch
		{
			CardTag.Wah => new Color("FF005C40"), 
			CardTag.Cho => new Color("00009940"), 
			CardTag.Ki => new Color("FF000040"), 
			_ => throw new InvalidOperationException($"{melodyTag} is not a valid Melodies card tag"), 
		};
	}

	protected override void OnFocus()
	{
		LocString description = Description;
		NHoverTipSet.CreateAndShow(this, new HoverTip(Title, description))?.SetGlobalPosition(base.GlobalPosition + new Vector2(100f, 0f));
	}

	protected override void OnUnfocus()
	{
		NHoverTipSet.Remove(this);
	}

	public override void _Process(double delta)
	{
		float num = (float)Time.GetTicksMsec() * 0.001f * 1f + _timeOffset;
		float x = Mathf.Sin(num) * 2f;
		float y = Mathf.Sin(num * 0.7f + 1.3f) * 2f;
		_symbol.Position = _originalPosition + new Vector2(x, y);
	}

	public void MoveTo(Vector2 targetPosition)
	{
		_moveTween?.Kill();
		_moveTween = CreateTween().SetParallel();
		_moveTween.TweenProperty(this, "global_position", targetPosition, 0.5).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}
}
