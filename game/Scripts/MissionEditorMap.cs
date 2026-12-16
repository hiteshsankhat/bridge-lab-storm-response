#nullable enable

using Godot;
using System;

public partial class MissionEditorMap : Control
{
    private static readonly Color Land = new("#91be58");
    private static readonly Color Water = new("#168fb7");
    private static readonly Color Grid = new("#51754d");
    private static readonly Color Ink = new("#1b344c");
    private static readonly Color PathColor = new("#fff4d8");
    private static readonly Color Selection = new("#ffd56f");

    private PackMission? _mission;
    private int _selectedRoute;
    private int _selectedSite;
    private Vector2I _cursor;
    private Vector2 _viewportSize;
    private int _cellSize = 40;

    public event Action<ClinicCell>? CellClicked;
    public event Action<Rect2>? CursorMoved;
    public bool PaintOnDrag { get; set; }

    public MissionEditorMap()
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.Cross;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    public void SetMission(PackMission mission, int selectedSite, int selectedRoute)
    {
        _mission = mission;
        _selectedSite = selectedSite;
        _selectedRoute = selectedRoute;
        _cursor = _cursor.Clamp(Vector2I.Zero, new Vector2I(mission.Width - 1, mission.Height - 1));
        FitGrid(_viewportSize);
    }

    public void FitGrid(Vector2 viewportSize)
    {
        _viewportSize = viewportSize;
        if (_mission is not { } mission)
            return;

        float width = (viewportSize.X - 16) / mission.Width;
        float height = (viewportSize.Y - 16) / mission.Height;
        _cellSize = Math.Clamp(Mathf.FloorToInt(Math.Min(width, height)), 34, 68);
        CustomMinimumSize = new Vector2(mission.Width * _cellSize, mission.Height * _cellSize);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_mission is not { } mission)
        {
            return;
        }

        DrawRect(new Rect2(Vector2.Zero, CustomMinimumSize), Grid);
        for (int y = 0; y < mission.Height; y++)
        {
            for (int x = 0; x < mission.Width; x++)
            {
                var rect = CellRect(x, y).Grow(-0.5f);
                bool water = mission.Tiles[y][x] == '~';
                DrawRect(rect, (water ? Water : Land).Darkened((x + y) % 2 == 0 ? 0.04f : 0));
                if (water)
                {
                    var center = rect.GetCenter();
                    DrawLine(center - new Vector2(_cellSize * 0.19f, 0), center + new Vector2(_cellSize * 0.19f, 0),
                        Water.Lightened(0.33f), width: 2, antialiased: true);
                }
            }
        }

        for (int index = 0; index < mission.Routes.Length; index++)
        {
            var route = mission.Routes[index];
            bool selected = index == _selectedRoute;
            var color = selected ? Selection : PathColor;
            for (int cell = 1; cell < route.Cells.Length; cell++)
            {
                var from = route.Cells[cell - 1];
                var to = route.Cells[cell];
                if (Inside(from) && Inside(to))
                {
                    DrawLine(Center(from), Center(to), Ink, selected ? 8 : 6, true);
                    DrawLine(Center(from), Center(to), color, selected ? 5 : 3, true);
                }
            }
            if (route.Cells.Length > 0 && Inside(route.CrossingCell) && Array.IndexOf(route.Cells, route.CrossingCell) >= 0)
            {
                var center = Center(route.CrossingCell);
                var crossing = new Rect2(center - new Vector2(7, 7), new Vector2(14, 14));
                DrawRect(crossing, Ink);
                DrawRect(crossing.Grow(-2), color);
            }
        }

        var font = GetThemeDefaultFont();
        for (int index = 0; index < mission.Sites.Length; index++)
        {
            var site = mission.Sites[index];
            if (Inside(site.Position))
            {
                var center = Center(site.Position);
                float radius = _cellSize * 0.31f;
                DrawCircle(center, radius, Ink, antialiased: true);
                DrawArc(center, radius, 0, Mathf.Tau, 32, index == _selectedSite ? Selection : PathColor, 2.5f, true);
                string marker = site.Id.Length == 0 ? "?" : site.Id[..1].ToUpperInvariant();
                int fontSize = Mathf.RoundToInt(radius * 1.28f);
                var width = font.GetStringSize(marker, fontSize: fontSize).X;
                float baseline = (font.GetAscent(fontSize) - font.GetDescent(fontSize)) / 2;
                DrawString(font, center + new Vector2(-width / 2, baseline), marker, fontSize: fontSize, modulate: Colors.White);
            }
        }

        if (HasFocus() && Inside(new ClinicCell(_cursor.X, _cursor.Y)))
        {
            var rect = CellRect(_cursor.X, _cursor.Y).Grow(-3);
            DrawRect(rect, Ink, filled: false, width: 5);
            DrawRect(rect, Selection, filled: false, width: 2.5f);
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (_mission is null)
        {
            return;
        }
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mouse)
        {
            GrabFocus();
            ClickAt(mouse.Position);
        }
        else if (PaintOnDrag && input is InputEventMouseMotion motion && motion.ButtonMask.HasFlag(MouseButtonMask.Left))
        {
            ClickAt(motion.Position);
        }
        else if (input is InputEventKey { Pressed: true } key)
        {
            Vector2I offset;
            switch (key.Keycode)
            {
                case Key.Left: offset = Vector2I.Left; break;
                case Key.Right: offset = Vector2I.Right; break;
                case Key.Up: offset = Vector2I.Up; break;
                case Key.Down: offset = Vector2I.Down; break;
                case Key.Enter:
                case Key.Space:
                    ClickAt(Center(new ClinicCell(_cursor.X, _cursor.Y)));
                    return;
                default: return;
            }
            _cursor = (_cursor + offset).Clamp(Vector2I.Zero, new Vector2I(_mission.Width - 1, _mission.Height - 1));
            QueueRedraw();
            CursorMoved?.Invoke(CellRect(_cursor.X, _cursor.Y));
            AcceptEvent();
        }
    }

    private void ClickAt(Vector2 position)
    {
        var cell = new ClinicCell(Mathf.FloorToInt(position.X / _cellSize), Mathf.FloorToInt(position.Y / _cellSize));
        if (Inside(cell))
        {
            _cursor = new Vector2I(cell.X, cell.Y);
            CellClicked?.Invoke(cell);
            QueueRedraw();
            AcceptEvent();
        }
    }

    private bool Inside(ClinicCell cell) => _mission is { } mission && cell.X >= 0 && cell.Y >= 0 &&
        cell.X < mission.Width && cell.Y < mission.Height;

    private Rect2 CellRect(int x, int y) => new(x * _cellSize, y * _cellSize, _cellSize, _cellSize);

    private Vector2 Center(ClinicCell cell) => CellRect(cell.X, cell.Y).GetCenter();
}
