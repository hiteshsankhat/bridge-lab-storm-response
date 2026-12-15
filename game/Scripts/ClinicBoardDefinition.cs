using System;
using System.Collections.Generic;

public enum ClinicSiteId
{
    Depot,
    Clinic
}

public readonly record struct ClinicCell(int X, int Y);

public sealed record ClinicSiteDefinition(
    ClinicSiteId Id, ClinicCell Cell, char Marker);

public sealed record ClinicRouteDefinition(
    CrossingId Id,
    string Name,
    ClinicSiteId From,
    ClinicSiteId To,
    TimberLength RepairCost,
    int Capacity,
    ClinicCell CrossingCell,
    char Marker,
    IReadOnlyList<ClinicCell> Cells);

public static class ClinicBoardDefinition
{
    public const int Width = 7;
    public const int Height = 5;
    private const int RiverColumn = 3;

    public static ClinicSiteDefinition Depot { get; } =
        new(ClinicSiteId.Depot, new(0, 2), 'D');

    public static ClinicSiteDefinition Clinic { get; } =
        new(ClinicSiteId.Clinic, new(6, 2), 'C');

    private static readonly ClinicRouteDefinition Footbridge = new(
        CrossingId.Footbridge, "Footbridge", Depot.Id, Clinic.Id,
        new TimberLength(6), 1, new(3, 2), 'F',
        Array.AsReadOnly<ClinicCell>(
            [new(0, 2), new(1, 2), new(2, 2), new(3, 2),
             new(4, 2), new(5, 2), new(6, 2)]));

    private static readonly ClinicRouteDefinition CartCrossing = new(
        CrossingId.CartCrossing, "Cart crossing", Depot.Id, Clinic.Id,
        new TimberLength(8), 2, new(3, 4), 'K',
        Array.AsReadOnly<ClinicCell>(
            [new(0, 2), new(0, 3), new(0, 4), new(1, 4),
             new(2, 4), new(3, 4), new(4, 4), new(5, 4),
             new(6, 4), new(6, 3), new(6, 2)]));

    public static IReadOnlyList<ClinicRouteDefinition> Routes { get; } =
        Array.AsReadOnly(new[] { Footbridge, CartCrossing });

    public static ClinicRouteDefinition GetRoute(CrossingId id) => id switch
    {
        CrossingId.Footbridge => Footbridge,
        CrossingId.CartCrossing => CartCrossing,
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public static string[] BuildRows()
    {
        var grid = new char[Height][];
        for (int y = 0; y < Height; y++)
        {
            grid[y] = new char[Width];
            Array.Fill(grid[y], '.');
            grid[y][RiverColumn] = '~';
        }

        foreach (var route in Routes)
        {
            foreach (var cell in route.Cells)
            {
                grid[cell.Y][cell.X] = 'o';
            }

            var crossing = route.CrossingCell;
            grid[crossing.Y][crossing.X] = route.Marker;
        }

        grid[Depot.Cell.Y][Depot.Cell.X] = Depot.Marker;
        grid[Clinic.Cell.Y][Clinic.Cell.X] = Clinic.Marker;
        return Array.ConvertAll(grid, row => new string(row));
    }
}
