#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class MissionMapView : Control
{
	private static readonly Color[] Grass = [new("#87B752"), new("#91BE58"), new("#81AD4D"), new("#9AC55D")];
	private static readonly Color Paper = new("#FAF6EC");
	private static readonly Color Ink = new("#233F36");
	private static readonly Color Shore = new("#417E56");
	private static readonly Color Water = new("#168FB7");
	private static readonly Color Current = new("#53B9D2");
	private static readonly Color PathEdge = new("#A77A46");
	private static readonly Color Sand = new("#EDC687");
	private static readonly Color Timber = new("#BF803F");
	private static readonly Color Gold = new("#FFD56F");

	private enum SiteKind { Depot, Clinic, Shelter }
	private enum CrossingKind { Footbridge, Cart, Barge }

	private sealed record SiteMarker(string Id, string Name, ClinicCell Cell, SiteKind Kind,
		int Required = 0, bool Complete = false, bool Stocked = false);

	private sealed record RouteMarker(string Id, IReadOnlyList<ClinicCell> Cells, ClinicCell CrossingCell,
		CrossingKind Kind, bool Open);

	private IReadOnlyList<string> _terrain = [];
	private SiteMarker[] _sites = [];
	private RouteMarker[] _routes = [];
	private HashSet<ClinicCell> _occupied = [];
	private PackMission? _campaign;
	private string? _selectedSite;
	private string? _selectedRoute;

	public event Action<string>? RoutePicked;
	public event Action<string>? SitePicked;

	public override void _Ready() => Resized += QueueRedraw;

	public void SetBoard(ClinicBoardDefinition board)
	{
		_campaign = null;
		Configure(board.Terrain,
			[new SiteMarker("depot", "Depot", board.Depot.Cell, SiteKind.Depot, Stocked: board.StartingDepotCrates > 0),
			 new SiteMarker("clinic", "Clinic", board.Clinic.Cell, SiteKind.Clinic, Stocked: board.StartingClinicCrates > 0)],
			board.Routes.Select(route => new RouteMarker(route.ContentId, route.Cells, route.CrossingCell,
				route.Id == CrossingId.CartCrossing ? CrossingKind.Cart : CrossingKind.Footbridge, route.InitiallyOpen)).ToArray());
	}

	public void SetClinicProgress(bool footbridgeOpen, bool cartOpen, int depotCrates, int clinicCrates, string? routeId = null)
	{
		for (int index = 0; index < _routes.Length; index++)
		{
			var route = _routes[index];
			_routes[index] = route with { Open = route.Kind == CrossingKind.Cart ? cartOpen : footbridgeOpen };
		}
		_sites[0] = _sites[0] with { Stocked = depotCrates > 0 };
		_sites[1] = _sites[1] with { Stocked = clinicCrates > 0 };
		_selectedRoute = routeId;
		QueueRedraw();
	}

	public void SetMission(PackMission mission)
	{
		_campaign = mission;
		var positions = mission.Sites.ToDictionary(site => site.Id, site => site.Position);
		var depot = new SiteMarker("depot", mission.Power is null ? "Depot" : "Fuel depot", positions["depot"], SiteKind.Depot);
		var destinations = mission.Power is { } power
			? power.Sites.Select(site => new SiteMarker(site.SiteId, site.Name, positions[site.SiteId],
				site.SiteId == "clinic" ? SiteKind.Clinic : SiteKind.Shelter, site.RequiredHours))
			: mission.Supplies!.Shelters.Select(site => new SiteMarker(site.SiteId, site.Name, positions[site.SiteId],
				SiteKind.Shelter, site.RequiredKits));
		var routes = mission.Routes.Select(route => new RouteMarker(route.Id, route.Cells, route.CrossingCell,
			route.Name.Contains("barge", StringComparison.OrdinalIgnoreCase) ? CrossingKind.Barge : CrossingKind.Footbridge,
			route.InitialStatus == "open")).ToArray();
		Configure(mission.Tiles, [depot, .. destinations], routes);
		SetCampaignProgress(null);
	}

	public void SetCampaignProgress(CampaignProgress? progress, string? siteId = null, string? routeId = null)
	{
		if (_campaign is not { } mission)
			return;

		_sites[0] = _sites[0] with
		{
			Stocked = mission.Supplies is { } supplies &&
				((progress?.Water ?? supplies.Water) > 0 || (progress?.Blankets ?? supplies.Blankets) > 0)
		};
		for (int index = 1; index < _sites.Length; index++)
		{
			var marker = _sites[index];
			var site = progress?.Site(marker.Id);
			_sites[index] = marker with
			{
				Complete = (mission.Power is not null ? site?.Hours ?? 0 : site?.Delivered ?? 0) >= marker.Required,
				Stocked = site is { Delivered: > 0 }
			};
		}
		_selectedSite = siteId;
		_selectedRoute = routeId;
		QueueRedraw();
	}

	private void Configure(IReadOnlyList<string> terrain, SiteMarker[] sites, RouteMarker[] routes)
	{
		_terrain = terrain;
		_sites = sites;
		_routes = routes;
		_occupied = routes.SelectMany(route => route.Cells).Concat(sites.Select(site => site.Cell)).ToHashSet();
		_selectedSite = null;
		_selectedRoute = null;
		QueueRedraw();
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (_terrain.Count == 0 ||
			@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click)
			return;

		var cell = CellSize();
		float reach = Mathf.Min(cell.X, cell.Y) * 0.58f;
		if (RoutePicked is { } onRoute)
		{
			var route = _routes.OrderBy(item => click.Position.DistanceSquaredTo(At(item.CrossingCell, cell))).FirstOrDefault();
			if (route is not null && click.Position.DistanceTo(At(route.CrossingCell, cell)) < reach)
			{
				onRoute(route.Id);
				AcceptEvent();
				return;
			}
		}
		if (SitePicked is { } onSite)
		{
			var site = _sites.Where(item => item.Kind != SiteKind.Depot)
				.OrderBy(item => click.Position.DistanceSquaredTo(At(item.Cell, cell))).FirstOrDefault();
			if (site is not null && click.Position.DistanceTo(At(site.Cell, cell)) < reach)
			{
				onSite(site.Id);
				AcceptEvent();
			}
		}
	}

	public override void _Draw()
	{
		var terrain = new Rect2(Vector2.Zero, Size);
		DrawRect(terrain, Grass[0]);
		if (_terrain.Count == 0)
			return;

		var cell = CellSize();
		float unit = Mathf.Min(cell.X, cell.Y);
		for (int y = 0; y < _terrain.Count; y++)
		{
			for (int x = 0; x < _terrain[y].Length; x++)
			{
				var tile = new Rect2(cell * new Vector2(x, y), cell);
				if (_terrain[y][x] == '~')
				{
					bool leftBank = x == 0 || _terrain[y][x - 1] != '~';
					bool rightBank = x == _terrain[y].Length - 1 || _terrain[y][x + 1] != '~';
					DrawWater(tile, y, leftBank, rightBank);
				}
				else
				{
					DrawRect(tile, Grass[(x * 31 + y * 13 + x * y) % Grass.Length]);
					DrawRect(tile, new Color(0.18f, 0.36f, 0.17f, 0.19f), false, 1);
					if (!_occupied.Contains(new ClinicCell(x, y)) && (x * 5 + y * 7) % 4 != 1)
					{
						var spot = cell * new Vector2(x + 0.47f + 0.12f * Mathf.Sin(x + y), y + 0.5f);
						DrawFoliage(spot, unit * ((x + y) % 4 == 1 ? 0.17f : 0.27f));
					}
				}
			}
		}

		foreach (var route in _routes)
			DrawRoute(route, cell, unit);
		foreach (var route in _routes)
			DrawCrossing(route, cell, unit);
		foreach (var site in _sites)
			DrawSite(site, cell, unit);

		DrawRect(terrain, new Color(0.10f, 0.25f, 0.17f, 0.40f), false, 2);
		DrawRoundedCorners();
	}

	private void DrawRoundedCorners()
	{
		const float radius = 13;
		var corner = new Vector2[10];
		for (int index = 1; index < corner.Length; index++)
		{
			float angle = (index - 1) * Mathf.Pi / 16;
			corner[index] = new Vector2(radius * (1 - Mathf.Sin(angle)), radius * (1 - Mathf.Cos(angle)));
		}
		DrawColoredPolygon(corner, Paper);
		DrawColoredPolygon(Array.ConvertAll(corner, point => new Vector2(Size.X - point.X, point.Y)), Paper);
		DrawColoredPolygon(Array.ConvertAll(corner, point => new Vector2(point.X, Size.Y - point.Y)), Paper);
		DrawColoredPolygon(Array.ConvertAll(corner, point => Size - point), Paper);
	}

	private Vector2 CellSize() => Size / new Vector2(_terrain[0].Length, _terrain.Count);

	private static Vector2 At(ClinicCell location, Vector2 cell) =>
		new Vector2(location.X + 0.5f, location.Y + 0.5f) * cell;

	private void DrawWater(Rect2 tile, int row, bool leftBank, bool rightBank)
	{
		float leftTop = leftBank ? tile.Size.X * (0.11f + 0.06f * Mathf.Sin(row * 1.9f)) : 0;
		float leftBottom = leftBank ? tile.Size.X * (0.11f + 0.06f * Mathf.Sin((row + 1) * 1.9f)) : 0;
		float rightTop = rightBank ? tile.Size.X * (0.12f + 0.05f * Mathf.Sin(row * 1.7f + 1.4f)) : 0;
		float rightBottom = rightBank ? tile.Size.X * (0.12f + 0.05f * Mathf.Sin((row + 1) * 1.7f + 1.4f)) : 0;
		var a = tile.Position + new Vector2(leftTop, 0);
		var b = tile.Position + new Vector2(tile.Size.X - rightTop, 0);
		var c = tile.End - new Vector2(rightBottom, 0);
		var d = tile.Position + new Vector2(leftBottom, tile.Size.Y);
		DrawColoredPolygon([a, b, c, d], Water);
		if (leftBank)
		{
			DrawLine(a, d, Shore, 4, true);
			DrawLine(a + new Vector2(4, 0), d + new Vector2(4, 0), Current, 2, true);
		}
		if (rightBank)
		{
			DrawLine(b, c, Shore, 4, true);
			DrawLine(b - new Vector2(4, 0), c - new Vector2(4, 0), Current, 2, true);
		}
		var ripple = tile.Position + tile.Size * new Vector2(0.45f + 0.11f * Mathf.Sin(row * 2.1f), 0.35f);
		DrawPolyline([ripple, ripple + tile.Size * new Vector2(0.04f, 0.12f), ripple + tile.Size * new Vector2(0.02f, 0.24f)],
			Current, 2, true);
	}

	private void DrawFoliage(Vector2 point, float radius)
	{
		DrawCircle(point + new Vector2(3, 5), radius * 1.19f, new Color("#497D45"), true, -1, true);
		DrawCircle(point, radius * 1.16f, new Color("#326C40"), true, -1, true);
		DrawCircle(point + new Vector2(-0.50f, -0.32f) * radius, radius * 0.63f, new Color("#629A39"), true, -1, true);
		DrawCircle(point + new Vector2(0.47f, -0.32f) * radius, radius * 0.69f, new Color("#74A63D"), true, -1, true);
		DrawCircle(point + new Vector2(-0.01f, -0.56f) * radius, radius * 0.55f, new Color("#9BC750"), true, -1, true);
	}

	private void DrawRoute(RouteMarker route, Vector2 cell, float unit)
	{
		var points = new List<Vector2> { At(route.Cells[0], cell) };
		for (int i = 1; i < route.Cells.Count - 1; i++)
		{
			var corner = At(route.Cells[i], cell);
			var before = corner.Lerp(At(route.Cells[i - 1], cell), 0.29f);
			var after = corner.Lerp(At(route.Cells[i + 1], cell), 0.29f);
			points.Add(before);
			points.Add(before.Lerp(corner, 0.75f).Lerp(after, 0.13f));
			points.Add(after);
		}
		points.Add(At(route.Cells[^1], cell));
		var line = points.ToArray();
		DrawPolyline(line, PathEdge, unit * 0.25f, true);
		DrawPolyline(line, route.Id == _selectedRoute ? Gold : Sand, unit * 0.20f, true);
	}

	private void DrawCrossing(RouteMarker route, Vector2 cell, float unit)
	{
		var center = At(route.CrossingCell, cell);
		int index = 1;
		while (route.Cells[index] != route.CrossingCell)
			index++;
		var direction = At(route.Cells[index + 1], cell) - At(route.Cells[index - 1], cell);
		float height = unit * (route.Kind == CrossingKind.Footbridge ? 0.34f : 0.47f);
		float span = Mathf.Abs(direction.X) >= Mathf.Abs(direction.Y) ? cell.X : cell.Y;
		var deck = new Rect2(-span * 0.55f, -height / 2, span * 1.10f, height);

		DrawSetTransform(center, direction.Angle());
		if (route.Kind == CrossingKind.Barge)
		{
			Vector2[] hull = [deck.Position, new Vector2(deck.End.X - span * 0.16f, deck.Position.Y),
				new Vector2(deck.End.X, 0), new Vector2(deck.End.X - span * 0.16f, deck.End.Y),
				new Vector2(deck.Position.X, deck.End.Y), deck.Position];
			DrawColoredPolygon(hull[..^1], new Color("#305C68"));
			DrawPolyline(hull, route.Id == _selectedRoute ? Gold : Ink, 3, true);
			DrawRect(new Rect2(deck.Position + new Vector2(span * 0.11f, height * 0.18f),
				new Vector2(span * 0.24f, height * 0.64f)), Sand);
		}
		else
		{
			DrawRect(deck.Grow(3), Ink);
			DrawRect(deck, Timber);
			for (int i = 1; i < 7; i++)
			{
				float x = deck.Position.X + deck.Size.X * i / 7;
				DrawLine(new Vector2(x, deck.Position.Y), new Vector2(x, deck.End.Y), PathEdge, 2);
			}
			DrawLine(deck.Position, new Vector2(deck.End.X, deck.Position.Y), Sand, 3);
			DrawLine(new Vector2(deck.Position.X, deck.End.Y), deck.End, Sand, 3);
			if (_selectedRoute == route.Id)
				DrawRect(deck.Grow(6), Gold, false, 3);
		}
		DrawSetTransform(Vector2.Zero);

		DrawStatus(center, Mathf.Clamp(unit * 0.23f, 7, 22), route.Open);
	}

	private void DrawStatus(Vector2 center, float radius, bool open)
	{
		DrawCircle(center, radius + 2, new Color("#FFF3D0"), true, -1, true);
		DrawCircle(center, radius, open ? new Color("#267A4A") : new Color("#9C3C2B"), true, -1, true);
		if (open)
		{
			DrawPolyline([center + new Vector2(-0.46f, 0) * radius, center + new Vector2(-0.15f, 0.34f) * radius,
				center + new Vector2(0.49f, -0.38f) * radius], Colors.White, 2.5f, true);
		}
		else
		{
			DrawLine(center + new Vector2(-0.47f, -0.47f) * radius, center + new Vector2(0.47f, 0.47f) * radius, Colors.White, 2.5f, true);
			DrawLine(center + new Vector2(-0.47f, 0.47f) * radius, center + new Vector2(0.47f, -0.47f) * radius, Colors.White, 2.5f, true);
		}
	}

	private void DrawSite(SiteMarker site, Vector2 cell, float unit)
	{
		var center = At(site.Cell, cell);
		bool clinic = site.Kind == SiteKind.Clinic;
		bool shelter = site.Kind == SiteKind.Shelter;
		var building = new Rect2(center - new Vector2(0.30f, 0.12f) * unit, new Vector2(0.60f, 0.44f) * unit);
		DrawRect(building.Grow(2), Ink);
		DrawRect(building, clinic || shelter ? new Color("#FFEFCA") : new Color("#D59B5A"));
		Vector2[] roof = [center + new Vector2(-0.41f, -0.10f) * unit, center + new Vector2(0, -0.39f) * unit,
			center + new Vector2(0.41f, -0.10f) * unit];
		DrawColoredPolygon(roof, clinic ? new Color("#B34D3A") : shelter ? new Color("#466B81") : new Color("#92553A"));
		DrawPolyline([roof[0], roof[1], roof[2], roof[0]], Ink, 2, true);
		DrawRect(new Rect2(center + new Vector2(-0.09f, 0.10f) * unit, new Vector2(0.18f, 0.22f) * unit), Ink);
		if (clinic)
		{
			var red = new Color("#B34D3A");
			DrawRect(new Rect2(center + new Vector2(-0.11f, -0.045f) * unit, new Vector2(0.22f, 0.064f) * unit), red);
			DrawRect(new Rect2(center + new Vector2(-0.032f, -0.12f) * unit, new Vector2(0.064f, 0.21f) * unit), red);
		}
		if (_selectedSite == site.Id)
			DrawRect(building.Grow(unit * 0.09f), Gold, false, 3);
		if (site.Stocked)
		{
			var crate = new Rect2(center + new Vector2(0.20f, 0.17f) * unit, new Vector2(0.23f, 0.21f) * unit);
			DrawRect(crate.Grow(1.5f), Ink);
			DrawRect(crate, Sand);
			DrawLine(crate.Position, crate.End, PathEdge, 2);
		}

		if (site.Required > 0)
			DrawStatus(center + new Vector2(0.33f, 0.26f) * unit, Mathf.Clamp(unit * 0.18f, 7, 17), site.Complete);

		string label = site.Name;
		var font = GetThemeDefaultFont();
		int size = Mathf.Clamp((int)(unit * 0.23f), 12, 19);
		float width = font.GetStringSize(label, fontSize: size).X;
		float x = Mathf.Clamp(center.X - width / 2, 8, Size.X - width - 8);
		float y = Mathf.Max(size + 7, center.Y - unit * 0.48f);
		DrawStyleBox(GetThemeStylebox("panel", "MapLabel"), new Rect2(x - 6, y - size, width + 12, size + 6));
		DrawString(font, new Vector2(x, y), label, fontSize: size, modulate: Ink);
	}
}
