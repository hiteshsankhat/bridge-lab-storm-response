#nullable enable

using Godot;
using System;

public partial class MissionEditorMap : Control
{
    private const int CellSize = 36;
    private static readonly Color Land = new("#52745a");
    private static readonly Color Water = new("#3d6984");
    private static readonly Color PathColor = new("#ced3d8");
    private static readonly Color Selection = new("#ffd38c");

    private PackMission? _mission;
    private int _selectedRoute;
    private int _selectedSite;
    private Vector2I _cursor;

    public event Action<ClinicCell>? CellClicked;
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
        CustomMinimumSize = new Vector2(mission.Width * CellSize, mission.Height * CellSize);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_mission is not { } mission)
        {
            return;
        }

        for (int y = 0; y < mission.Height; y++)
        {
            for (int x = 0; x < mission.Width; x++)
            {
                var rect = new Rect2(x * CellSize + 1, y * CellSize + 1, CellSize - 2, CellSize - 2);
                DrawRect(rect, mission.Tiles[y][x] == '~' ? Water : Land);
            }
        }

        for (int index = 0; index < mission.Routes.Length; index++)
        {
            var route = mission.Routes[index];
            var color = index == _selectedRoute ? Selection : PathColor;
            for (int cell = 1; cell < route.Cells.Length; cell++)
            {
                var from = route.Cells[cell - 1];
                var to = route.Cells[cell];
                if (Inside(from) && Inside(to))
                {
                    DrawLine(Center(from), Center(to), color, index == _selectedRoute ? 5 : 2, true);
                }
            }
            if (route.Cells.Length > 0 && Inside(route.CrossingCell) && Array.IndexOf(route.Cells, route.CrossingCell) >= 0)
            {
                DrawCircle(Center(route.CrossingCell), 5, color);
            }
        }

        var font = GetThemeDefaultFont();
        for (int index = 0; index < mission.Sites.Length; index++)
        {
            var site = mission.Sites[index];
            if (Inside(site.Position))
            {
                var center = Center(site.Position);
                DrawCircle(center, 12, new Color("#263039"));
                DrawArc(center, 12, 0, Mathf.Tau, 24, index == _selectedSite ? Selection : PathColor, 2, true);
                string marker = site.Id.Length == 0 ? "?" : site.Id[..1].ToUpperInvariant();
                DrawString(font, center + new Vector2(-5, 5), marker, fontSize: 14, modulate: Colors.White);
            }
        }

        if (HasFocus() && Inside(new ClinicCell(_cursor.X, _cursor.Y)))
        {
            DrawRect(new Rect2(_cursor.X * CellSize + 2, _cursor.Y * CellSize + 2, CellSize - 4, CellSize - 4),
                Selection, filled: false, width: 2);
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
            AcceptEvent();
        }
    }

    private void ClickAt(Vector2 position)
    {
        var cell = new ClinicCell(Mathf.FloorToInt(position.X / CellSize), Mathf.FloorToInt(position.Y / CellSize));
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

    private static Vector2 Center(ClinicCell cell) => new((cell.X + 0.5f) * CellSize, (cell.Y + 0.5f) * CellSize);
}
