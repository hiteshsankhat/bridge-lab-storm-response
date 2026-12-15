using System;
using System.Collections.Generic;

public enum CrossingId
{
    Footbridge,
    CartCrossing
}

public sealed class ClinicMissionState
{
    public const int RequiredCrates = 2;

    public int DepotCrates { get; private set; } = RequiredCrates;
    public int ClinicCrates { get; private set; }
    public int DeliveryTrips { get; private set; }
    public bool IsComplete => ClinicCrates == RequiredCrates;

    private readonly HashSet<CrossingId> _openCrossings = new();

    public int TimberQuarters { get; private set; } = 8;

    public int GetDeliveryAmount(CrossingId crossing)
    {
        if (!IsOpen(crossing))
        {
            return 0;
        }
        var routeCapacity = GetCrossing(crossing).Capacity;
        var remaining = RequiredCrates - ClinicCrates;
        return Math.Min(routeCapacity, Math.Min(DepotCrates, remaining));
    }

    public bool TryDeliver(CrossingId crossing)
    {
        var amount = GetDeliveryAmount(crossing);
        if (amount == 0)
        {
            return false;
        }

        DepotCrates -= amount;
        ClinicCrates += amount;
        DeliveryTrips++;
        return true;
    }

    public static (string Name, int CostInQuarters, int Capacity) GetCrossing(
    CrossingId crossing)
    {
        return crossing switch
        {
            CrossingId.Footbridge => ("Footbridge", 6, 1),
            CrossingId.CartCrossing => ("Cart crossing", 8, 2),
            _ => throw new ArgumentOutOfRangeException(nameof(crossing))
        };
    }

    public bool IsOpen(CrossingId crossing) => _openCrossings.Contains(crossing);

    public bool CanRepair(CrossingId crossing) =>
        !IsOpen(crossing) && TimberQuarters >= GetCrossing(crossing).CostInQuarters;

    public bool TryRepair(CrossingId crossing)
    {
        if (!CanRepair(crossing))
        {
            return false;
        }

        TimberQuarters -= GetCrossing(crossing).CostInQuarters;
        _openCrossings.Add(crossing);
        return true;
    }

    public ClinicMissionSnapshot CreateSnapshot() => new(
        TimberQuarters,
        DepotCrates,
        ClinicCrates,
        DeliveryTrips,
        IsOpen(CrossingId.Footbridge),
        IsOpen(CrossingId.CartCrossing));

    public static ClinicMissionState FromSnapshot(ClinicMissionSnapshot snapshot)
    {
        var mission = new ClinicMissionState
        {
            TimberQuarters = snapshot.TimberQuarters,
            DepotCrates = snapshot.DepotCrates,
            ClinicCrates = snapshot.ClinicCrates,
            DeliveryTrips = snapshot.DeliveryTrips
        };

        if (snapshot.FootbridgeOpen)
        {
            mission._openCrossings.Add(CrossingId.Footbridge);
        }

        if (snapshot.CartCrossingOpen)
        {
            mission._openCrossings.Add(CrossingId.CartCrossing);
        }

        return mission;
    }
}