using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Map;

namespace MegaCrit.Sts2.Core.Nodes.Screens.Map;

internal sealed record MapPointLayout(IReadOnlyDictionary<MapCoord, Vector2> GridPointPositions, Vector2 StartingPointPosition, float SpacingScale);
