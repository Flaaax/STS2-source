using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.PeerInput;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Ftue;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.Core.TestSupport;

namespace MegaCrit.Sts2.Core.Nodes.Screens.Map;

public partial class NMapScreen : Control, IScreenContext, INetCursorPositionTranslator
{
	[Signal]
	public delegate void OpenedEventHandler();

	[Signal]
	public delegate void ClosedEventHandler();

	private ActMap _map = NullActMap.Instance;

	private Control _mapContainer;

	private Control _pathsContainer;

	private Control _points;

	private NMapShareButton _shareButton;

	private NBossMapPoint? _bossPointNode;

	private NBossMapPoint? _secondBossPointNode;

	private NMapPoint? _startingPointNode;

	private NMapBg _mapBgContainer;

	private NMapMarker _marker;

	private NBackButton _backButton;

	private NHotkeyIcon _drawingToolsHotkeyIcon;

	private Control _drawingTools;

	private NMapDrawButton _mapDrawingButton;

	private NMapEraseButton _mapErasingButton;

	private NMapClearButton _mapClearButton;

	private Control _mapLegend;

	private Control _legendItems;

	private NHotkeyIcon _legendHotkeyIcon;

	private Control _backstop;

	private Tween? _tween;

	private Vector2 _startDragPos;

	private Vector2 _targetDragPos;

	private bool _isDragging;

	private bool _hasPlayedAnimation;

	private readonly Dictionary<MapCoord, NMapPoint> _mapPointDictionary = new Dictionary<MapCoord, NMapPoint>();

	private readonly Dictionary<(MapCoord, MapCoord), IReadOnlyList<TextureRect>> _paths = new Dictionary<(MapCoord, MapCoord), IReadOnlyList<TextureRect>>();

	private float _controllerScrollAmount = 400f;

	private const float _scrollLimitTop = 1800f;

	private const float _scrollLimitBottom = -600f;

	private const float _totalHeight = 2325f;

	private const float _totalWidth = 1050f;

	private const float _pointJitterX = 21f;

	private const float _pointJitterY = 25f;

	private const float _tickDist = 22f;

	private const float _pathPosJitter = 3f;

	private const float _pathAngleJitter = 0.1f;

	private static readonly Vector2 _tickTraveledScale = Vector2.One * 1.2f;

	private Tween? _actAnimTween;

	private float _mapScrollAnimTimer;

	private const string _mapTickScenePath = "res://scenes/ui/map_dot.tscn";

	private readonly double _mapAnimStartDelay = ((SaveManager.Instance.PrefsSave.FastMode == FastModeType.Fast) ? 0.5 : 1.0);

	private readonly double _mapAnimDuration = ((SaveManager.Instance.PrefsSave.FastMode == FastModeType.Fast) ? 1.5 : 3.0);

	private bool _canInterruptAnim;

	private bool _isInputDisabled;

	private RunState _runState;

	private Tween? _promptTween;

	private NMapDrawingInput? _drawingInput;

	public static NMapScreen? Instance => NRun.Instance?.GlobalUi.MapScreen;

	public bool IsOpen { get; private set; }

	public bool IsTravelEnabled { get; private set; }

	public bool IsDebugTravelEnabled { get; private set; }

	private float MapLegendX => base.Size.X * 0.8f;

	public bool IsTraveling { get; set; }

	public NMapDrawings Drawings { get; private set; }

	public static IEnumerable<string> AssetPaths => NMapDrawings.AssetPaths.Append("res://scenes/ui/map_dot.tscn");

	public Control DefaultFocusedControl
	{
		get
		{
			List<NMapPoint> list = _mapPointDictionary.Values.Where((NMapPoint n) => n.IsEnabled).ToList();
			if (list.Count > 0)
			{
				if (_runState.CurrentMapPoint != null)
				{
					NMapPoint nMapPoint = list.FirstOrDefault((NMapPoint mp) => _runState.CurrentMapPoint.Children.Contains(mp.Point));
					if (nMapPoint != null)
					{
						return nMapPoint;
					}
				}
				return list.First();
			}
			return this;
		}
	}

	public event Action<MapPointType>? PointTypeHighlighted;

	public override void _Ready()
	{
		GetNode<MegaLabel>("MapLegend/Header").SetTextAutoSize(new LocString("map", "LEGEND_HEADER").GetFormattedText());
		_mapContainer = GetNode<Control>("TheMap");
		_mapBgContainer = GetNode<NMapBg>("%MapBg");
		_pathsContainer = GetNode<Control>("TheMap/Paths");
		_points = GetNode<Control>("TheMap/Points");
		_marker = GetNode<NMapMarker>("TheMap/MapMarker");
		Drawings = GetNode<NMapDrawings>("TheMap/Drawings");
		_backButton = GetNode<NBackButton>("Back");
		_backButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnBackButtonPressed));
		_backButton.Disable();
		_mapLegend = GetNode<Control>("%MapLegend");
		_legendItems = GetNode<Control>("MapLegend/LegendItems");
		_legendHotkeyIcon = GetNode<NHotkeyIcon>("%LegendHotkeyIcon");
		_drawingToolsHotkeyIcon = GetNode<NHotkeyIcon>("%DrawingToolsHotkey");
		_backstop = GetNode<Control>("%Backstop");
		_shareButton = GetNode<NMapShareButton>("%ShareButton");
		_drawingTools = GetNode<Control>("%DrawingTools");
		_mapDrawingButton = GetNode<NMapDrawButton>("%DrawButton");
		_mapDrawingButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnMapDrawingButtonPressed));
		_mapErasingButton = GetNode<NMapEraseButton>("%EraseButton");
		_mapErasingButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnMapErasingButtonPressed));
		_mapClearButton = GetNode<NMapClearButton>("%ClearButton");
		_mapClearButton.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(OnClearMapDrawingButtonPressed));
		_shareButton.Initialize(this, _mapContainer, _mapBgContainer);
		RunManager.Instance.MapSelectionSynchronizer.PlayerVoteChanged += OnPlayerVoteChanged;
		RunManager.Instance.MapSelectionSynchronizer.PlayerVoteCancelled += OnPlayerVoteCancelled;
		RunManager.Instance.FlavorSynchronizer.MapPingReceived += PingMapCoord;
		base.ProcessMode = (ProcessModeEnum)(base.Visible ? 0 : 4);
		Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(OnVisibilityChanged));
		Callable.From(() => NCapstoneContainer.Instance.Connect(NCapstoneContainer.SignalName.Changed, Callable.From(OnCapstoneChanged))).CallDeferred();
		List<NMapLegendItem> list = _legendItems.GetChildren().OfType<NMapLegendItem>().ToList();
		for (int num = 0; num < list.Count; num++)
		{
			list[num].FocusNeighborTop = ((num > 0) ? list[num - 1].GetPath() : list[num].GetPath());
			list[num].FocusNeighborBottom = ((num < list.Count - 1) ? list[num + 1].GetPath() : list[num].GetPath());
			list[num].FocusNeighborRight = list[num].GetPath();
		}
		NControllerManager.Instance.Connect(NControllerManager.SignalName.MouseDetected, Callable.From(UpdateHotkeyDisplay));
		NControllerManager.Instance.Connect(NControllerManager.SignalName.ControllerDetected, Callable.From(UpdateHotkeyDisplay));
		NInputManager.Instance.Connect(NInputManager.SignalName.InputRebound, Callable.From(UpdateHotkeyDisplay));
		UpdateHotkeyDisplay();
	}

	public override void _Notification(int what)
	{
		if ((long)what == 1)
		{
			RunManager.Instance.MapSelectionSynchronizer.PlayerVoteChanged -= OnPlayerVoteChanged;
			RunManager.Instance.MapSelectionSynchronizer.PlayerVoteCancelled -= OnPlayerVoteCancelled;
			RunManager.Instance.FlavorSynchronizer.MapPingReceived -= PingMapCoord;
		}
	}

	public void Initialize(RunState runState)
	{
		_runState = runState;
		Drawings.Initialize(RunManager.Instance.NetService, _runState, RunManager.Instance.InputSynchronizer);
		_marker.Initialize(LocalContext.GetMe(_runState));
		_mapBgContainer.Initialize(_runState);
		RunManager.Instance.MapChanged += OnMapChanged;
	}

	private void OnMapChanged(bool clearDrawings)
	{
		SetMap(_runState.Map, _runState.Rng.Seed, clearDrawings);
	}

	/// <summary>
	/// This is to be called by the backend so we can setup our map screen.
	/// </summary>
	/// <param name="map">The new map to set.</param>
	/// <param name="seed">The seed to use for the visual jitter on the map node positions.</param>
	/// <param name="clearDrawings">True if map drawings should be cleared.</param>
	public void SetMap(ActMap map, ulong seed, bool clearDrawings)
	{
		_map = map;
		_mapPointDictionary.Clear();
		_paths.Clear();
		RemoveAllMapPointsAndPaths();
		_marker.ResetMapPoint();
		if (clearDrawings)
		{
			Drawings.ClearAllLines();
		}
		_hasPlayedAnimation = false;
		List<NMapPoint> list = new List<NMapPoint>();
		Dictionary<MapCoord, MapPointSize> dictionary = new Dictionary<MapCoord, MapPointSize>();
		foreach (MapPoint allMapPoint in map.GetAllMapPoints())
		{
			NMapPoint nMapPoint = NNormalMapPoint.Create(allMapPoint, this, _runState);
			dictionary[allMapPoint.coord] = new MapPointSize(nMapPoint.Size.Y * nMapPoint.Scale.Y, nMapPoint.PivotOffset);
			list.Add(nMapPoint);
		}
		MapPointLayout mapPointLayout = LayOutPoints(map, seed, _runState.CurrentActIndex, dictionary);
		float spacingScale = mapPointLayout.SpacingScale;
		foreach (NMapPoint item in list)
		{
			_mapPointDictionary.Add(item.Point.coord, item);
			_points.AddChildSafely(item);
			item.Position = ToCenterAnchoredPosition(mapPointLayout.GridPointPositions[item.Point.coord], _points.Size);
			if (item is NNormalMapPoint nNormalMapPoint)
			{
				nNormalMapPoint.SetAngle(Rng.Chaotic.NextGaussianFloat(0f, 8f));
			}
		}
		ActModel act = _runState.Act;
		ActModel act2 = _runState.Act;
		_bossPointNode = NBossMapPoint.Create(map.BossMapPoint, this, act2.BossEncounter, _runState);
		_bossPointNode.Position = new Vector2(-200f, -1980f * spacingScale);
		_points.AddChildSafely(_bossPointNode);
		_mapPointDictionary[map.BossMapPoint.coord] = _bossPointNode;
		if (map.SecondBossMapPoint != null)
		{
			_bossPointNode.Scale = new Vector2(0.75f, 0.75f);
			_secondBossPointNode = NBossMapPoint.Create(map.SecondBossMapPoint, this, act2.SecondBossEncounter, _runState);
			_secondBossPointNode.Position = new Vector2(-200f, -2280f * spacingScale);
			_secondBossPointNode.Scale = new Vector2(0.75f, 0.75f);
			_points.AddChildSafely(_secondBossPointNode);
			_mapPointDictionary[map.SecondBossMapPoint.coord] = _secondBossPointNode;
		}
		if (map.StartingMapPoint.PointType == MapPointType.Ancient)
		{
			_startingPointNode = NAncientMapPoint.Create(map.StartingMapPoint, this, act.Ancient, _runState);
		}
		else
		{
			_startingPointNode = NNormalMapPoint.Create(map.StartingMapPoint, this, _runState);
		}
		_startingPointNode.Position = mapPointLayout.StartingPointPosition;
		_points.AddChildSafely(_startingPointNode);
		_mapPointDictionary[map.StartingMapPoint.coord] = _startingPointNode;
		foreach (MapPoint allMapPoint2 in map.GetAllMapPoints())
		{
			DrawPaths(_mapPointDictionary[allMapPoint2.coord], allMapPoint2);
		}
		DrawPaths(_startingPointNode, map.StartingMapPoint);
		DrawPaths(_bossPointNode, map.BossMapPoint);
		IReadOnlyList<MapCoord> visitedMapCoords = _runState.VisitedMapCoords;
		for (int i = 0; i < visitedMapCoords.Count - 1; i++)
		{
			if (!_paths.TryGetValue((visitedMapCoords[i], visitedMapCoords[i + 1]), out IReadOnlyList<TextureRect> value))
			{
				continue;
			}
			foreach (TextureRect item2 in value)
			{
				item2.Modulate = _runState.Act.MapTraveledColor;
				item2.Scale = _tickTraveledScale;
			}
		}
		InitMapVotes();
		RefreshAllMapPointVotes();
		for (int j = 0; j < map.GetRowCount(); j++)
		{
			IEnumerable<MapPoint> pointsInRow = map.GetPointsInRow(j);
			List<NMapPoint> list2 = pointsInRow.Select((MapPoint p) => _mapPointDictionary[p.coord]).ToList();
			for (int num = 0; num < list2.Count; num++)
			{
				list2[num].FocusNeighborLeft = ((num > 0) ? list2[num - 1].GetPath() : list2[num].GetPath());
				list2[num].FocusNeighborRight = ((num < list2.Count - 1) ? list2[num + 1].GetPath() : list2[num].GetPath());
				list2[num].FocusNeighborTop = list2[num].GetPath();
				list2[num].FocusNeighborBottom = list2[num].GetPath();
			}
		}
		_startingPointNode.FocusNeighborLeft = _startingPointNode.GetPath();
		_startingPointNode.FocusNeighborRight = _startingPointNode.GetPath();
		_startingPointNode.FocusNeighborTop = _startingPointNode.GetPath();
		_startingPointNode.FocusNeighborBottom = _startingPointNode.GetPath();
		_bossPointNode.FocusNeighborLeft = _bossPointNode.GetPath();
		_bossPointNode.FocusNeighborRight = _bossPointNode.GetPath();
		_bossPointNode.FocusNeighborBottom = _bossPointNode.GetPath();
		if (_secondBossPointNode != null)
		{
			_bossPointNode.FocusNeighborTop = _secondBossPointNode.GetPath();
			_secondBossPointNode.FocusNeighborBottom = _bossPointNode.GetPath();
			_secondBossPointNode.FocusNeighborLeft = _secondBossPointNode.GetPath();
			_secondBossPointNode.FocusNeighborRight = _secondBossPointNode.GetPath();
			_secondBossPointNode.FocusNeighborTop = _secondBossPointNode.GetPath();
		}
		else
		{
			_bossPointNode.FocusNeighborTop = _bossPointNode.GetPath();
		}
		if (IsVisible())
		{
			RecalculateTravelability();
			RefreshAllPointVisuals();
		}
	}

	private void DrawPaths(NMapPoint mapPointNode, MapPoint mapPoint)
	{
		foreach (MapPoint child in mapPoint.Children)
		{
			if (!_mapPointDictionary.TryGetValue(child.coord, out NMapPoint value))
			{
				throw new InvalidOperationException($"Map point child with coord {child.coord} is not in the map point dictionary!");
			}
			Vector2 lineEndpoint = GetLineEndpoint(mapPointNode);
			Vector2 lineEndpoint2 = GetLineEndpoint(value);
			IReadOnlyList<TextureRect> value2 = CreatePath(lineEndpoint, lineEndpoint2, _pathsContainer, _runState.Act.MapUntraveledColor);
			_paths.Add((mapPoint.coord, child.coord), value2);
		}
	}

	/// <summary>
	/// Lays out the grid points and the starting point. Grid point positions are in the 1920x1080 layout frame and go
	/// through <see cref="M:MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen.ToCenterAnchoredPosition(Godot.Vector2,Godot.Vector2)" /> once their node is parented. The starting point position is
	/// assigned before its node is parented, so it lands as an offset from the container's centre. <c>sizes</c> holds
	/// the drawn height and pivot of each grid point's node.
	/// </summary>
	internal static MapPointLayout LayOutPoints(ActMap map, ulong seed, int actIndex, IReadOnlyDictionary<MapCoord, MapPointSize> sizes)
	{
		int rowCount = map.GetRowCount();
		int columnCount = map.GetColumnCount();
		float[] array = new float[rowCount];
		foreach (MapPoint allMapPoint in map.GetAllMapPoints())
		{
			array[allMapPoint.coord.row] = Math.Max(array[allMapPoint.coord.row], sizes[allMapPoint.coord].Height);
		}
		float num = ((map.SecondBossMapPoint != null) ? 0.9f : 1f);
		float num2 = array.Sum();
		Vector2 vector = new Vector2(1050f / (float)columnCount, (2325f * num - num2) / (float)(rowCount - 1));
		Rng rng = new Rng(seed, $"map_jitter_{actIndex}");
		bool flag = map is BlitzActMap;
		Vector2 vector2 = new Vector2(flag ? 530f : 460f, 1280f);
		Dictionary<MapCoord, Vector2> dictionary = new Dictionary<MapCoord, Vector2>();
		foreach (MapPoint allMapPoint2 in map.GetAllMapPoints())
		{
			Vector2 pivotOffset = sizes[allMapPoint2.coord].PivotOffset;
			float num3 = vector.Y * (float)allMapPoint2.coord.row + array.Take(allMapPoint2.coord.row).Sum() + pivotOffset.Y;
			Vector2 vector3 = vector2 + (float)allMapPoint2.coord.col * vector.X * Vector2.Right + num3 * Vector2.Up - pivotOffset;
			Vector2 vector4 = new Vector2(21f, 25f * (flag ? 0.5f : 1f));
			float x = rng.NextFloat(0f - vector4.X, vector4.X);
			float y = rng.NextFloat(0f - vector4.Y, vector4.Y);
			bool flag2 = map.StartingMapPoint.Children.Contains(allMapPoint2);
			dictionary[allMapPoint2.coord] = (flag2 ? vector3 : (vector3 + new Vector2(x, y)));
		}
		float num4 = ((map.StartingMapPoint.PointType == MapPointType.Ancient) ? 720f : 800f);
		Vector2 startingPointPosition = new Vector2(-80f, (float)map.StartingMapPoint.coord.row * (0f - vector.Y) + num4);
		return new MapPointLayout(dictionary, startingPointPosition, num);
	}

	/// <summary>
	/// Map points are anchored to the center of their container, so a position assigned to one moves by half of any
	/// later change in the container's size. The layout in SetMap is authored for a 1920x1080 container. This returns
	/// the position to assign now so the point lands where it would have if the map had been laid out at
	/// 1920x1080, whatever size the container is when the run starts.
	/// </summary>
	private static Vector2 ToCenterAnchoredPosition(Vector2 layoutPosition, Vector2 containerSize)
	{
		return layoutPosition + (containerSize - NGame.devResolution) * 0.5f;
	}

	private Vector2 GetLineEndpoint(NMapPoint point)
	{
		return point.Position + point.PivotOffset;
	}

	private void RecalculateTravelability()
	{
		if (_runState.VisitedMapCoords.Any())
		{
			foreach (NMapPoint value3 in _mapPointDictionary.Values)
			{
				value3.State = MapPointState.Untravelable;
			}
			foreach (MapCoord visitedMapCoord in _runState.VisitedMapCoords)
			{
				if (_mapPointDictionary.TryGetValue(visitedMapCoord, out NMapPoint value))
				{
					value.State = MapPointState.Traveled;
					continue;
				}
				Log.Error($"VisitedMapCoord {visitedMapCoord} not found in map point dictionary, map may have been regenerated");
			}
			IReadOnlyList<MapCoord> visitedMapCoords = _runState.VisitedMapCoords;
			MapCoord mapCoord = visitedMapCoords[visitedMapCoords.Count - 1];
			if (_secondBossPointNode != null && mapCoord == _bossPointNode.Point.coord)
			{
				_secondBossPointNode.State = MapPointState.Travelable;
				return;
			}
			if (mapCoord.row == _map.GetRowCount() - 1)
			{
				_bossPointNode.State = MapPointState.Travelable;
				return;
			}
			if (_mapPointDictionary.TryGetValue(mapCoord, out NMapPoint value2))
			{
				IEnumerable<MapPoint> travelablePointsFrom = MapTravel.GetTravelablePointsFrom(_runState, value2.Point);
				{
					foreach (MapPoint item in travelablePointsFrom)
					{
						_mapPointDictionary[item.coord].State = MapPointState.Travelable;
					}
					return;
				}
			}
			Log.Error($"Last visited coord {mapCoord} not found in map, falling back to starting point");
			_startingPointNode.State = MapPointState.Travelable;
		}
		else
		{
			_startingPointNode.State = MapPointState.Travelable;
		}
	}

	private void InitMapVotes()
	{
		foreach (Player player in _runState.Players)
		{
			MapCoord? mapCoord = RunManager.Instance.MapSelectionSynchronizer.GetVote(player)?.coord;
			if (mapCoord.HasValue)
			{
				OnPlayerVoteChangedInternal(player, null, mapCoord.Value);
			}
		}
	}

	public void OnMapPointSelectedLocally(NMapPoint point)
	{
		Player me = LocalContext.GetMe(_runState);
		MapVote? vote = RunManager.Instance.MapSelectionSynchronizer.GetVote(me);
		if (!vote.HasValue || vote.Value.coord != point.Point.coord)
		{
			RunManager.Instance.MapSelectionSynchronizer.OnLocalPlayerVotedFor(point.Point.coord);
		}
		else if (_runState.Players.Count > 1)
		{
			RunManager.Instance.FlavorSynchronizer.SendMapPing(point.Point.coord);
		}
	}

	private void OnPlayerVoteChanged(Player player, MapVote? oldLocation, MapVote? newLocation)
	{
		Log.Info($"Player vote changed for {player.NetId}: {oldLocation}->{newLocation}");
		OnPlayerVoteChangedInternal(player, oldLocation?.coord, newLocation?.coord);
	}

	private void OnPlayerVoteCancelled(Player player, MapVote? oldLocation)
	{
		Log.Info($"Player vote cancelled for {player.NetId}");
		OnPlayerVoteChangedInternal(player, oldLocation?.coord, null);
	}

	private void OnPlayerVoteChangedInternal(Player player, MapCoord? oldCoord, MapCoord? newCoord)
	{
		if (_runState.Players.Count > 1)
		{
			if (oldCoord.HasValue)
			{
				NMapPoint nMapPoint = _mapPointDictionary[oldCoord.Value];
				nMapPoint.VoteContainer.RefreshPlayerVotes();
			}
			else if (_runState.MapLocation.coord.HasValue)
			{
				NMapPoint nMapPoint2 = _mapPointDictionary[_runState.MapLocation.coord.Value];
				nMapPoint2.VoteContainer.RefreshPlayerVotes();
			}
			if (newCoord.HasValue)
			{
				NMapPoint nMapPoint3 = _mapPointDictionary[newCoord.Value];
				nMapPoint3.VoteContainer.RefreshPlayerVotes();
			}
			else if (_runState.MapLocation.coord.HasValue)
			{
				NMapPoint nMapPoint4 = _mapPointDictionary[_runState.MapLocation.coord.Value];
				nMapPoint4.VoteContainer.RefreshPlayerVotes();
			}
		}
	}

	/// <summary>
	/// Sets the marker to be at the specified coordinate.
	/// Since the player starts in the Neow room in a new run, TravelToMapCoord isn't called so we need to init the marker
	/// externally.
	/// </summary>
	/// <param name="coord"></param>
	public void InitMarker(MapCoord coord)
	{
		NMapPoint mapPoint = _mapPointDictionary[coord];
		_marker.SetMapPoint(mapPoint);
	}

	/// <summary>
	/// Animation and logic which occurs when a coord is finalized for travel.
	/// In multiplayer, this only occurs when all votes have been received and a map point has been selected.
	/// </summary>
	/// <param name="coord">The coordinate to travel to</param>
	public async Task TravelToMapCoord(MapCoord coord)
	{
		IsTraveling = true;
		RecalculateTravelability();
		if (NCapstoneContainer.Instance.CurrentCapstoneScreen is NDeckViewScreen)
		{
			NCapstoneContainer.Instance.Close();
		}
		_marker.HideMapPoint();
		IsTravelEnabled = false;
		MapSplitVoteAnimation mapSplitVoteAnimation = new MapSplitVoteAnimation(this, _runState, _mapPointDictionary);
		await mapSplitVoteAnimation.TryPlay(coord);
		NMapPoint node = _mapPointDictionary[coord];
		node.OnSelected();
		float scaleMultiplier = 1f;
		if (node is NAncientMapPoint)
		{
			scaleMultiplier = 1.5f;
		}
		else if (node is NBossMapPoint)
		{
			scaleMultiplier = 2f;
		}
		NMapNodeSelectVfx nMapNodeSelectVfx = NMapNodeSelectVfx.Create(scaleMultiplier);
		SfxCmd.Play("event:/sfx/ui/map/map_select");
		node.AddChildSafely(nMapNodeSelectVfx);
		nMapNodeSelectVfx.Position += node.PivotOffset;
		node.MoveChildSafely(nMapNodeSelectVfx, node.VoteContainer.GetIndex());
		IReadOnlyList<MapCoord> visitedMapCoords = _runState.VisitedMapCoords;
		SfxCmd.Play("event:/sfx/ui/wipe_map");
		Task fadeOutTask = TaskHelper.RunSafely(RunManager.Instance.FadeOut());
		if (visitedMapCoords.Any())
		{
			if (_paths.TryGetValue((visitedMapCoords[visitedMapCoords.Count - 1], node.Point.coord), out IReadOnlyList<TextureRect> value))
			{
				float waitPerTick = SaveManager.Instance.PrefsSave.FastMode switch
				{
					FastModeType.Fast => 0.3f, 
					FastModeType.Normal => 0.8f, 
					_ => 0f, 
				} / (float)value.Count;
				foreach (TextureRect tick in value)
				{
					await Cmd.Wait(waitPerTick);
					tick.Modulate = StsColors.pathDotTraveled;
					Tween tween = CreateTween();
					tween.TweenProperty(tick, "scale", _tickTraveledScale, 0.4).From(Vector2.One * 1.7f).SetEase(Tween.EaseType.Out)
						.SetTrans(Tween.TransitionType.Cubic);
				}
			}
		}
		_marker.SetMapPoint(node);
		await fadeOutTask;
		await RunManager.Instance.EnterMapCoord(coord);
		TaskHelper.RunSafely(RunManager.Instance.FadeIn());
		RefreshAllPointVisuals();
		RefreshAllMapPointVotes();
	}

	public void RefreshAllMapPointVotes()
	{
		foreach (NMapPoint value in _mapPointDictionary.Values)
		{
			value.VoteContainer.RefreshPlayerVotes();
		}
	}

	/// <summary>
	/// Just a helper class to make Init() easier to parse, don't mind me.
	/// </summary>
	private void RemoveAllMapPointsAndPaths()
	{
		_points.FreeChildren();
		_pathsContainer.FreeChildren();
		_bossPointNode?.QueueFreeSafely();
		_secondBossPointNode?.QueueFreeSafely();
		_startingPointNode?.QueueFreeSafely();
	}

	/// <summary>
	/// Creates a bunch of dots to form a path from start to end
	/// </summary>
	public static IReadOnlyList<TextureRect> CreatePath(Vector2 start, Vector2 end, Control owner, Color modulate)
	{
		List<TextureRect> list = new List<TextureRect>();
		Vector2 vector = (end - start).Normalized();
		float num = vector.Angle() + (float)Math.PI / 2f;
		float num2 = start.DistanceTo(end);
		int num3 = (int)(num2 / 22f) + 1;
		for (int i = 1; i < num3; i++)
		{
			float num4 = (float)i * 22f;
			TextureRect textureRect = PreloadManager.Cache.GetScene("res://scenes/ui/map_dot.tscn").Instantiate<TextureRect>(PackedScene.GenEditState.Disabled);
			owner.AddChildSafely(textureRect);
			textureRect.Position = start + vector * num4 - textureRect.Size * 0.5f;
			textureRect.Position += new Vector2(Rng.Chaotic.NextFloat(-3f, 3f), Rng.Chaotic.NextFloat(-3f, 3f));
			textureRect.FlipH = Rng.Chaotic.NextBool();
			textureRect.Rotation = num + Rng.Chaotic.NextGaussianFloat(0f, 0.1f);
			textureRect.Modulate = modulate;
			list.Add(textureRect);
		}
		return list;
	}

	public override void _Process(double delta)
	{
		if (IsVisibleInTree() && (_actAnimTween == null || !_actAnimTween.IsRunning()) && !_shareButton.IsTakingScreenshot())
		{
			UpdateScrollPosition(delta);
		}
	}

	private void UpdateScrollPosition(double delta)
	{
		if (_mapContainer.Position != _targetDragPos)
		{
			float a = Mathf.Sign(_mapContainer.Position.Y - _targetDragPos.Y);
			_mapContainer.Position = _mapContainer.Position.Lerp(_targetDragPos, Mathf.Clamp((float)delta * 15f, 0f, 1f));
			float b = Mathf.Sign(_mapContainer.Position.Y - _targetDragPos.Y);
			if (Math.Abs(_mapContainer.Position.Y - _targetDragPos.Y) < 0.5f || !Mathf.IsEqualApprox(a, b))
			{
				_mapContainer.Position = _targetDragPos;
			}
		}
		if (!_isDragging)
		{
			if (_targetDragPos.Y < -600f)
			{
				_targetDragPos = _targetDragPos.Lerp(new Vector2(0f, -600f), Mathf.Clamp((float)delta * 12f, 0f, 1f));
			}
			else if (_targetDragPos.Y > 1800f)
			{
				_targetDragPos = _targetDragPos.Lerp(new Vector2(0f, 1800f), Mathf.Clamp((float)delta * 12f, 0f, 1f));
			}
		}
		NGame.Instance.RemoteCursorContainer.ForceUpdateAllCursors();
	}

	public override void _GuiInput(InputEvent inputEvent)
	{
		if (IsVisibleInTree())
		{
			ProcessMouseEvent(inputEvent);
			ProcessScrollEvent(inputEvent);
		}
	}

	/// <summary>
	/// Detects mouse click up/down and updates our scroll target accordingly
	/// </summary>
	/// <param name="inputEvent"></param>
	private void ProcessMouseEvent(InputEvent inputEvent)
	{
		ProcessMouseDrawingEvent(inputEvent);
		if (_drawingInput != null)
		{
			return;
		}
		if (_isDragging && inputEvent is InputEventMouseMotion inputEventMouseMotion)
		{
			_targetDragPos += new Vector2(0f, inputEventMouseMotion.Relative.Y);
		}
		else if (inputEvent is InputEventMouseButton inputEventMouseButton)
		{
			if (inputEventMouseButton.ButtonIndex == MouseButton.Left)
			{
				if (inputEventMouseButton.Pressed && CanScroll())
				{
					_isDragging = true;
					_startDragPos = _mapContainer.Position;
					_targetDragPos = _startDragPos;
					TryCancelStartOfActAnim();
				}
				else
				{
					_isDragging = false;
				}
			}
			else if (!inputEventMouseButton.Pressed)
			{
				_isDragging = false;
			}
		}
		if (inputEvent is InputEventMouseMotion inputEventMouseMotion2 && Drawings.IsLocalDrawing())
		{
			Drawings.UpdateCurrentLinePositionLocal(Drawings.GetGlobalTransform().Inverse() * inputEventMouseMotion2.GlobalPosition);
		}
	}

	/// <summary>
	/// Detects mouse click up/down and does drawing
	/// </summary>
	private void ProcessMouseDrawingEvent(InputEvent inputEvent)
	{
		if (!_isInputDisabled && (_actAnimTween == null || !_actAnimTween.IsRunning()) && _drawingInput == null && inputEvent is InputEventMouseButton { Pressed: not false } inputEventMouseButton)
		{
			if (inputEventMouseButton.ButtonIndex == MouseButton.Right)
			{
				_drawingInput = NMapDrawingInput.Create(Drawings, DrawingMode.Drawing, stopOnMouseRelease: true);
			}
			else if (inputEventMouseButton.ButtonIndex == MouseButton.Middle)
			{
				_drawingInput = NMapDrawingInput.Create(Drawings, DrawingMode.Erasing, stopOnMouseRelease: true);
			}
			_drawingInput?.Connect(NMapDrawingInput.SignalName.Finished, Callable.From(delegate
			{
				_drawingInput = null;
				UpdateDrawingButtonStates();
			}));
			this.AddChildSafely(_drawingInput);
		}
	}

	/// <summary>
	/// Detects mouse wheel up/down and updates our scroll target accordingly
	/// </summary>
	/// <param name="inputEvent"></param>
	private void ProcessScrollEvent(InputEvent inputEvent)
	{
		if (CanScroll())
		{
			_targetDragPos += new Vector2(0f, ScrollHelper.GetDragForScrollEvent(inputEvent));
			if ((inputEvent is InputEventMouseButton || inputEvent is InputEventPanGesture) ? true : false)
			{
				TryCancelStartOfActAnim();
			}
		}
	}

	private void ProcessControllerEvent(InputEvent inputEvent)
	{
		if (inputEvent.IsActionPressed(MegaInput.up) && CanScroll())
		{
			_targetDragPos += new Vector2(0f, _controllerScrollAmount);
			TryCancelStartOfActAnim();
		}
		else if (inputEvent.IsActionPressed(MegaInput.down) && CanScroll())
		{
			_targetDragPos += new Vector2(0f, 0f - _controllerScrollAmount);
			TryCancelStartOfActAnim();
		}
		else if (inputEvent.IsActionPressed(MegaInput.right) || inputEvent.IsActionPressed(MegaInput.left) || inputEvent.IsActionPressed(MegaInput.select))
		{
			if (_runState.ActFloor == 0)
			{
				_targetDragPos = new Vector2(0f, -600f);
				return;
			}
			float rowScrollPos = GetRowScrollPos(_runState.CurrentMapCoord?.row ?? 0);
			_targetDragPos = new Vector2(0f, rowScrollPos);
		}
	}

	public void SetTravelEnabled(bool enabled)
	{
		IsTravelEnabled = enabled && Hook.ShouldProceedToNextMapPoint(_runState);
		RefreshAllPointVisuals();
	}

	public void SetDebugTravelEnabled(bool enabled)
	{
		IsDebugTravelEnabled = enabled;
		RefreshAllPointVisuals();
	}

	public void RefreshAllPointVisuals()
	{
		foreach (NMapPoint value in _mapPointDictionary.Values)
		{
			value.RefreshVisualsInstantly();
		}
		if (IsVisible())
		{
			DefaultFocusedControl.TryGrabFocus();
		}
	}

	private void PlayStartOfActAnimation()
	{
		if (_hasPlayedAnimation)
		{
			Log.Warn("Tried to play start of act animation twice! Ignoring second try");
			return;
		}
		_hasPlayedAnimation = true;
		NActBanner child = NActBanner.Create(_runState.Act, _runState.CurrentActIndex);
		NRun.Instance?.GlobalUi.MapScreen.AddChildSafely(child);
		TaskHelper.RunSafely(StartOfActAnim());
	}

	private async Task StartOfActAnim()
	{
		_mapContainer.Position = new Vector2(0f, 1800f);
		_actAnimTween?.Kill();
		_actAnimTween = CreateTween().SetParallel();
		_actAnimTween.TweenInterval(_mapAnimStartDelay);
		_actAnimTween.Chain();
		Vector2 targetDragPos = new Vector2(0f, -600f);
		_actAnimTween.TweenProperty(_mapContainer, "position:y", -600f, _mapAnimDuration).SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Expo);
		_actAnimTween.TweenCallback(Callable.From(SetInterruptable)).SetDelay(_mapAnimDuration * 0.25);
		_targetDragPos = targetDragPos;
		if (await _actAnimTween.AwaitFinished(this) == TweenOutcome.Finished)
		{
			_actAnimTween = null;
			InitMapPrompt();
		}
	}

	/// <summary>
	/// Initializes and begins to animate the "Select a Starting Room" message.
	/// This only appears in the very first map screen you enter per Act.
	/// </summary>
	private void InitMapPrompt()
	{
		if (!TestMode.IsOn && !SaveManager.Instance.SeenFtue("map_select_ftue"))
		{
			TaskHelper.RunSafely(MapFtueCheck());
		}
	}

	private async Task MapFtueCheck()
	{
		await Task.Delay(100);
		NMapSelectFtue nMapSelectFtue = NMapSelectFtue.Create(_startingPointNode);
		NModalContainer.Instance.Add(nMapSelectFtue);
		await nMapSelectFtue.WaitForPlayerToConfirm();
	}

	/// <summary>
	/// Makes the map anim interruptable via click or scroll
	/// </summary>
	private void SetInterruptable()
	{
		_canInterruptAnim = true;
	}

	/// <summary>
	/// During the first half of the map scroll animation, moving the map is disabled.
	/// </summary>
	private bool CanScroll()
	{
		if (_actAnimTween == null || _canInterruptAnim)
		{
			return !_isInputDisabled;
		}
		return false;
	}

	/// <summary>
	/// Allows the player to abort (aka cancel) the start of act animation early.
	/// </summary>
	private void TryCancelStartOfActAnim()
	{
		if (_actAnimTween != null && _canInterruptAnim)
		{
			_actAnimTween?.Kill();
			_actAnimTween = null;
			_canInterruptAnim = false;
			_isDragging = false;
			_targetDragPos = new Vector2(0f, -600f);
			TaskHelper.RunSafely(DisableInputVeryBriefly());
		}
	}

	/// <summary>
	/// This is used to disable scrolling and clicking on the map screen for 1/5 of a second
	/// for when the player interrupts the map animation. Otherwise it's possible to double click
	/// and stop the map at a strange position.
	/// </summary>
	private async Task DisableInputVeryBriefly()
	{
		_isInputDisabled = true;
		_drawingInput?.StopDrawing();
		await Task.Delay(200);
		_isInputDisabled = false;
		InitMapPrompt();
	}

	private void OnVisibilityChanged()
	{
		if (base.Visible)
		{
			RunManager.Instance.InputSynchronizer.StartOverridingCursorPositioning(this);
			return;
		}
		_isDragging = false;
		RunManager.Instance.InputSynchronizer.StopOverridingCursorPositioning();
		_backButton.Disable();
		Drawings.StopLineLocal();
		Drawings.SetDrawingModeLocal(DrawingMode.None);
		_drawingInput?.StopDrawing();
		UpdateDrawingButtonStates();
	}

	private void OnCapstoneChanged()
	{
		_backstop.Visible = !(NCapstoneContainer.Instance?.InUse ?? false);
		if (base.Visible)
		{
			if (!_backstop.Visible)
			{
				NRun.Instance.GlobalUi.TopBar.Map.StopOscillation();
			}
			else
			{
				NRun.Instance.GlobalUi.TopBar.Map.StartOscillation();
			}
		}
	}

	public void Close(bool animateOut = true)
	{
		if (IsOpen)
		{
			IsOpen = false;
			base.FocusMode = FocusModeEnum.None;
			NRun.Instance.GlobalUi.TopBar.Map.StopOscillation();
			NHotkeyManager.Instance.RemoveHotkeyPressedBinding(MegaInput.confirm, this, OnLegendHotkeyPressed);
			NHotkeyManager.Instance.RemoveHotkeyPressedBinding(MegaInput.viewExhaustPileAndTabRight, this, OnDrawingToolsHotkeyPressed);
			if (RunManager.Instance.IsSingleplayerOrFakeMultiplayer)
			{
				CombatManager.Instance.Unpause();
			}
			_backButton.Disable();
			ActiveScreenContext.Instance.Update();
			EmitSignalClosed();
			if (animateOut)
			{
				TaskHelper.RunSafely(AnimClose());
				SfxCmd.Play("event:/sfx/ui/map/map_close");
			}
			else
			{
				base.Visible = false;
				base.ProcessMode = ProcessModeEnum.Disabled;
			}
		}
	}

	private async Task AnimClose()
	{
		_tween?.Kill();
		_tween = CreateTween().SetParallel();
		_tween.TweenProperty(_backstop, "modulate:a", 0f, 0.15);
		_tween.TweenProperty(_points, "modulate:a", 0f, 0.15);
		_tween.TweenProperty(_mapContainer, "modulate", StsColors.transparentBlack, 0.25).SetDelay(0.1);
		_tween.TweenProperty(_mapContainer, "position:y", _mapContainer.Position.Y + 200f, 0.25).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		_tween.TweenProperty(_mapLegend, "modulate:a", 0f, 0.15);
		_tween.TweenProperty(_mapLegend, "position:x", MapLegendX + 120f, 0.25).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		_tween.TweenProperty(_drawingTools, "modulate:a", 0f, 0.15);
		if (await _tween.AwaitFinished(this) == TweenOutcome.Finished)
		{
			base.Visible = false;
			base.ProcessMode = ProcessModeEnum.Disabled;
		}
	}

	/// <summary>
	/// Opens the map screen.
	/// </summary>
	/// <param name="isOpenedFromTopBar">If this is true, then we'll skip the full map animation. Should be true if
	/// the player has opened the map manually instead of proceeding at the end of a room.</param>
	/// <returns>The map screen that was just opened.</returns>
	public NMapScreen Open(bool isOpenedFromTopBar = false)
	{
		if (IsOpen)
		{
			return this;
		}
		IsOpen = true;
		base.Visible = true;
		_backButton.MoveToHidePosition();
		NHotkeyManager.Instance.PushHotkeyPressedBinding(MegaInput.confirm, this, OnLegendHotkeyPressed, 0L);
		NHotkeyManager.Instance.PushHotkeyPressedBinding(MegaInput.viewExhaustPileAndTabRight, this, OnDrawingToolsHotkeyPressed, 0L);
		if (_runState.ActFloor > 0)
		{
			_backButton.Enable();
		}
		base.ProcessMode = ProcessModeEnum.Inherit;
		NRun.Instance.GlobalUi.TopBar.Map.StartOscillation();
		if (RunManager.Instance.IsSingleplayerOrFakeMultiplayer)
		{
			CombatManager.Instance.Pause();
		}
		Color modulate;
		if (((_runState.CurrentActIndex == 0 && _runState.ExtraFields.StartedWithNeow) ? (_runState.ActFloor == 1) : (_runState.ActFloor == 0)) && !_hasPlayedAnimation)
		{
			if (!isOpenedFromTopBar && (SaveManager.Instance.PrefsSave.FastMode < FastModeType.Fast || !SaveManager.Instance.SeenFtue("map_select_ftue")))
			{
				PlayStartOfActAnimation();
			}
			else
			{
				_hasPlayedAnimation = true;
				Control mapContainer = _mapContainer;
				Vector2 position = _mapContainer.Position;
				position.Y = -600f;
				mapContainer.Position = position;
				_targetDragPos = new Vector2(0f, -600f);
				NActBanner child = NActBanner.Create(_runState.Act, _runState.CurrentActIndex);
				NRun.Instance.GlobalUi.MapScreen.AddChildSafely(child);
			}
		}
		else
		{
			float rowScrollPos = GetRowScrollPos(_runState.CurrentMapCoord?.row ?? 0);
			_targetDragPos = new Vector2(0f, rowScrollPos);
			_mapContainer.Position = new Vector2(0f, rowScrollPos);
			Control points = _points;
			modulate = _points.Modulate;
			modulate.A = 0f;
			points.Modulate = modulate;
			Control backstop = _backstop;
			modulate = _backstop.Modulate;
			modulate.A = 0f;
			backstop.Modulate = modulate;
			_mapLegend.Modulate = StsColors.transparentBlack;
			_drawingTools.Modulate = StsColors.transparentBlack;
		}
		Control mapLegend = _mapLegend;
		modulate = _mapLegend.Modulate;
		modulate.A = 0f;
		mapLegend.Modulate = modulate;
		Control drawingTools = _drawingTools;
		modulate = _drawingTools.Modulate;
		modulate.A = 0f;
		drawingTools.Modulate = modulate;
		_tween?.Kill();
		_tween = CreateTween().SetParallel();
		_tween.TweenProperty(_backstop, "modulate:a", 0.85f, 0.25);
		_tween.TweenProperty(_mapContainer, "modulate", Colors.White, 0.25).From(StsColors.transparentBlack);
		_tween.TweenProperty(_mapLegend, "modulate", Colors.White, 0.25).SetDelay(0.1);
		_tween.TweenProperty(_mapLegend, "position:x", MapLegendX, 0.25).From(MapLegendX + 120f).SetEase(Tween.EaseType.Out)
			.SetTrans(Tween.TransitionType.Back)
			.SetDelay(0.1);
		_tween.TweenProperty(_drawingTools, "modulate", Colors.White, 0.25).SetDelay(0.2);
		_tween.TweenProperty(_points, "modulate:a", 1f, 0.25).SetDelay(0.1);
		RecalculateTravelability();
		if (_runState.VisitedMapCoords.Count != 0)
		{
			IReadOnlyList<MapCoord> visitedMapCoords = _runState.VisitedMapCoords;
			MapCoord mapCoord = visitedMapCoords[visitedMapCoords.Count - 1];
			if (_bossPointNode.Point.coord.row != mapCoord.row && _startingPointNode.Point.coord.row != mapCoord.row)
			{
				if (_mapPointDictionary.TryGetValue(mapCoord, out NMapPoint value))
				{
					_marker.SetMapPoint(value);
				}
				else
				{
					Log.Error($"Last visited coord {mapCoord} not found in map, marker not placed");
				}
			}
		}
		SfxCmd.Play("event:/sfx/ui/map/map_open");
		ActiveScreenContext.Instance.Update();
		EmitSignalOpened();
		NMapPoint nMapPoint = _mapPointDictionary.Values.FirstOrDefault((NMapPoint n) => n.IsEnabled);
		if (nMapPoint == null)
		{
			base.FocusMode = FocusModeEnum.All;
		}
		return this;
	}

	private void OnBackButtonPressed(NButton _)
	{
		Close();
	}

	/// <summary>
	/// Returns the Y position which _mapContainer should be set to in order to center the map on the specified row.
	/// </summary>
	private float GetRowScrollPos(int row)
	{
		IEnumerable<MapPoint> source = _map.GetPointsInRow(row);
		if (!source.Any())
		{
			if (_map.StartingMapPoint.coord.row == row)
			{
				source = new global::_003C_003Ez__ReadOnlySingleElementList<MapPoint>(_map.StartingMapPoint);
			}
			else if (_map.BossMapPoint.coord.row == row)
			{
				source = new global::_003C_003Ez__ReadOnlySingleElementList<MapPoint>(_map.BossMapPoint);
			}
			else
			{
				MapPoint? secondBossMapPoint = _map.SecondBossMapPoint;
				if (secondBossMapPoint == null || secondBossMapPoint.coord.row != row)
				{
					Log.Warn($"Tried to scroll to row {row}, but no points were found in that row. Scrolling to bottom");
					return -600f;
				}
				source = new global::_003C_003Ez__ReadOnlySingleElementList<MapPoint>(_map.SecondBossMapPoint);
			}
		}
		float num = source.Sum((MapPoint p) => _mapPointDictionary[p.coord].Position.Y);
		float num2 = source.Max((MapPoint p) => _mapPointDictionary[p.coord].Size.Y);
		float num3 = 150f;
		return Mathf.Clamp(base.Size.Y * 0.5f - num2 * 0.5f - num / (float)source.Count() + num3, -600f, 1800f);
	}

	public override void _Input(InputEvent inputEvent)
	{
		if ((GetViewport().GuiGetFocusOwner() is NMapPoint || HasFocus()) && ActiveScreenContext.Instance.IsCurrent(this))
		{
			if (inputEvent.IsActionReleased(DebugHotkey.unlockCharacters))
			{
				_mapLegend.Visible = !_mapLegend.Visible;
				NGame.Instance.AddChildSafely(NFullscreenTextVfx.Create(_mapLegend.Visible ? "Show Legend" : "Hide Legend"));
			}
			if (IsVisibleInTree())
			{
				ProcessControllerEvent(inputEvent);
			}
		}
	}

	private void OnMapDrawingButtonPressed(NButton _)
	{
		NMapDrawingInput drawingInput = _drawingInput;
		if (drawingInput != null && drawingInput.DrawingMode == DrawingMode.Drawing)
		{
			_drawingInput?.StopDrawing();
		}
		else
		{
			_drawingInput?.StopDrawing();
			_drawingInput = NMapDrawingInput.Create(Drawings, DrawingMode.Drawing);
			_drawingInput.Connect(NMapDrawingInput.SignalName.Finished, Callable.From(delegate
			{
				_drawingInput = null;
				UpdateDrawingButtonStates();
			}));
			this.AddChildSafely(_drawingInput);
		}
		UpdateDrawingButtonStates();
	}

	private void OnMapErasingButtonPressed(NButton _)
	{
		NMapDrawingInput drawingInput = _drawingInput;
		if (drawingInput != null && drawingInput.DrawingMode == DrawingMode.Erasing)
		{
			_drawingInput?.StopDrawing();
		}
		else
		{
			_drawingInput?.StopDrawing();
			_drawingInput = NMapDrawingInput.Create(Drawings, DrawingMode.Erasing);
			_drawingInput.Connect(NMapDrawingInput.SignalName.Finished, Callable.From(delegate
			{
				_drawingInput = null;
				UpdateDrawingButtonStates();
			}));
			this.AddChildSafely(_drawingInput);
		}
		UpdateDrawingButtonStates();
	}

	private void UpdateDrawingButtonStates()
	{
		_mapDrawingButton.SetIsDrawing(Drawings.GetLocalDrawingMode() == DrawingMode.Drawing);
		_mapErasingButton.SetIsErasing(Drawings.GetLocalDrawingMode() == DrawingMode.Erasing);
	}

	private void OnClearMapDrawingButtonPressed(NButton _)
	{
		Drawings.ClearDrawnLinesLocal();
		SfxCmd.Play("event:/sfx/ui/map/map_erase");
		_drawingInput?.StopDrawing();
	}

	public void HighlightPointType(MapPointType pointType)
	{
		this.PointTypeHighlighted?.Invoke(pointType);
	}

	private void PingMapCoord(Player player, MapCoord coord)
	{
		if (player.RunState.GameMode != GameMode.Blitz)
		{
			if (!_mapPointDictionary.TryGetValue(coord, out NMapPoint value))
			{
				Log.Error($"Someone tried to ping map coord {coord} that doesn't exist!");
				return;
			}
			NMapPingVfx nMapPingVfx = NMapPingVfx.Create();
			nMapPingVfx.Modulate = player.Character.MapDrawingColor;
			value.AddChildSafely(nMapPingVfx);
			value.MoveChildSafely(nMapPingVfx, 0);
			nMapPingVfx.Position = Vector2.Zero;
			nMapPingVfx.Size *= value.Size.X * (1f / 64f);
			nMapPingVfx.PivotOffset = nMapPingVfx.Size * 0.5f;
			NRun.Instance.GlobalUi.MultiplayerPlayerContainer.FlashPlayerReady(player);
			NDebugAudioManager.Instance.Play("map_ping.mp3", 1f, PitchVariance.Medium);
		}
	}

	private void OnLegendHotkeyPressed()
	{
		List<NMapLegendItem> list = _legendItems.GetChildren().OfType<NMapLegendItem>().ToList();
		if (list.Any((NMapLegendItem c) => GetViewport().GuiGetFocusOwner() == c))
		{
			DefaultFocusedControl.TryGrabFocus();
			return;
		}
		NMapPoint nMapPoint = _mapPointDictionary.Values.LastOrDefault((NMapPoint n) => n.IsEnabled);
		if (nMapPoint != null)
		{
			foreach (NMapLegendItem item in list)
			{
				if (nMapPoint != null)
				{
					item.FocusNeighborLeft = nMapPoint.GetPath();
				}
				else
				{
					item.FocusNeighborLeft = GetPath();
				}
			}
		}
		list[0].TryGrabFocus();
	}

	private void OnDrawingToolsHotkeyPressed()
	{
		NMapDrawingInput drawingInput = _drawingInput;
		if (drawingInput != null && drawingInput.DrawingMode == DrawingMode.Erasing)
		{
			_mapErasingButton.TryGrabFocus();
		}
		else
		{
			_mapDrawingButton.TryGrabFocus();
		}
	}

	public Vector2 GetNetPositionFromScreenPosition(Vector2 screenPosition)
	{
		Vector2 vector = _mapBgContainer.GetGlobalTransformWithCanvas().Inverse() * screenPosition;
		Vector2 vector2 = _mapBgContainer.Size * 0.5f;
		Vector2 vector3 = new Vector2(960f, vector2.Y);
		return (vector - vector2) / vector3;
	}

	private Vector2 GetMapPositionFromNetPosition(Vector2 netPosition)
	{
		Vector2 vector = _mapBgContainer.Size * 0.5f;
		Vector2 vector2 = new Vector2(960f, vector.Y);
		return netPosition * vector2 + vector;
	}

	public Vector2 GetScreenPositionFromNetPosition(Vector2 netPosition)
	{
		Vector2 mapPositionFromNetPosition = GetMapPositionFromNetPosition(netPosition);
		return _mapBgContainer.GetGlobalTransformWithCanvas() * mapPositionFromNetPosition;
	}

	public bool IsNodeOnScreen(NMapPoint mapPoint)
	{
		float y = mapPoint.GlobalPosition.Y;
		if (y > 0f)
		{
			return y < base.Size.Y;
		}
		return false;
	}

	public void CleanUp()
	{
		if (RunManager.Instance.IsSingleplayerOrFakeMultiplayer)
		{
			CombatManager.Instance.Unpause();
		}
		RunManager.Instance.MapChanged -= OnMapChanged;
	}

	private void UpdateHotkeyDisplay()
	{
		_legendHotkeyIcon.Visible = NControllerManager.Instance.IsUsingDirectionalNavigation;
		_legendHotkeyIcon.UpdateInput(MegaInput.confirm);
		_drawingToolsHotkeyIcon.Visible = NControllerManager.Instance.IsUsingDirectionalNavigation;
		_drawingToolsHotkeyIcon.UpdateInput(MegaInput.viewExhaustPileAndTabRight);
	}
}
