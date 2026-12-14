using Godot;

namespace MegaCrit.Sts2.Core.Nodes.Screens.Map;

/// <summary>A map point node's drawn height (size times scale) and pivot.</summary>
internal readonly record struct MapPointSize(float Height, Vector2 PivotOffset);
