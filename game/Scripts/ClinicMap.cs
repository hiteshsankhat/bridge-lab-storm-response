using System.Collections.Generic;
using Godot;

public partial class ClinicMap : TileMapLayer
{
	private const int CellSize = 48;
	private const string TileOrder = ".~oDCFK";

	private readonly Dictionary<char, Label> _markers = new();

	public void Render(ClinicBoardDefinition board)
	{
		var rows = board.BuildRows();
		if (GetViewport() is SubViewport viewport)
		{
			viewport.Size = new Vector2I(board.Width * CellSize, board.Height * CellSize);
		}

		var colors = new[]
		{
			Colors.SeaGreen, Colors.SteelBlue, Colors.Tan,
			Colors.SaddleBrown, Colors.DarkRed, Colors.Sienna, Colors.Sienna
		};

		var tileSize = new Vector2I(CellSize, CellSize);
		using var image = Image.CreateEmpty(
			CellSize * colors.Length, CellSize, false, Image.Format.Rgba8);
		image.Fill(Colors.DarkSlateGray);

		for (int i = 0; i < colors.Length; i++)
		{
			image.FillRect(
				new Rect2I(i * CellSize + 1, 1, CellSize - 2, CellSize - 2),
				colors[i]);
		}

		var atlas = new TileSetAtlasSource
		{
			Texture = ImageTexture.CreateFromImage(image),
			TextureRegionSize = tileSize
		};

		for (int i = 0; i < colors.Length; i++)
		{
			atlas.CreateTile(new Vector2I(i, 0));
		}

		TileSet = new TileSet { TileSize = tileSize };
		int sourceId = TileSet.AddSource(atlas);

		for (int y = 0; y < rows.Length; y++)
		{
			for (int x = 0; x < rows[y].Length; x++)
			{
				char symbol = rows[y][x];
				SetCell(new Vector2I(x, y), sourceId,
					new Vector2I(TileOrder.IndexOf(symbol), 0));

				if (symbol is 'D' or 'C' or 'F' or 'K')
				{
					var marker = new Label
					{
						Text = symbol.ToString(),
						Position = new Vector2(x * CellSize, y * CellSize),
						Size = new Vector2(CellSize, CellSize),
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center,
						MouseFilter = Control.MouseFilterEnum.Ignore,
						ZIndex = 1
					};

					AddChild(marker);
					_markers[symbol] = marker;
				}
			}
		}
	}

	public void UpdateCrossingMarkers(bool footbridgeOpen, bool cartOpen)
	{
		_markers['F'].Text = footbridgeOpen ? "F ✓" : "F ×";
		_markers['K'].Text = cartOpen ? "K ✓" : "K ×";
	}
}
