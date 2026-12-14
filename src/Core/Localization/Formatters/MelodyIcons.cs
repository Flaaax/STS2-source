using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.HoverTips;

namespace MegaCrit.Sts2.Core.Localization.Formatters;

/// <summary>
/// Shows up to the right of the Melody hovertips.
/// </summary>
public static class MelodyIcons
{
	private const string _wahIconPath = "res://images/packed/sprite_fonts/wah_icon.png";

	private const string _choIconPath = "res://images/packed/sprite_fonts/cho_icon.png";

	private const string _kiIconPath = "res://images/packed/sprite_fonts/ki_icon.png";

	public static IReadOnlyList<string> AllIconPaths => new global::_003C_003Ez__ReadOnlyArray<string>(new string[3] { "res://images/packed/sprite_fonts/wah_icon.png", "res://images/packed/sprite_fonts/cho_icon.png", "res://images/packed/sprite_fonts/ki_icon.png" });

	public static IReadOnlyList<string> GetIconPaths(StaticHoverTip tip)
	{
		return tip switch
		{
			StaticHoverTip.WahMelody => new global::_003C_003Ez__ReadOnlySingleElementList<string>("res://images/packed/sprite_fonts/wah_icon.png"), 
			StaticHoverTip.ChoMelody => new global::_003C_003Ez__ReadOnlySingleElementList<string>("res://images/packed/sprite_fonts/cho_icon.png"), 
			StaticHoverTip.KiMelody => new global::_003C_003Ez__ReadOnlySingleElementList<string>("res://images/packed/sprite_fonts/ki_icon.png"), 
			StaticHoverTip.Melody => AllIconPaths, 
			_ => Array.Empty<string>(), 
		};
	}
}
