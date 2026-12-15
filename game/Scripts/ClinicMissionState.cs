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

    public TimberLength Timber { get; private set; } = new(8);
    public int TimberQuarters => Timber.Quarters;

    public bool CanCarryCargo(
        CrossingId crossing, ClinicSiteId from, ClinicSiteId to, int crates)
    {
        if (crates <= 0 || !IsOpen(crossing))
        {
            return false;
        }

        var route = GetCrossing(crossing);
        return route.From == from && route.To == to && crates <= route.Capacity;
    }

    public CrossingId? FindOpenRoute(ClinicSiteId from, ClinicSiteId to, int crates)
    {
        foreach (var route in ClinicBoardDefinition.Routes)
        {
            if (CanCarryCargo(route.Id, from, to, crates))
            {
                return route.Id;
            }
        }

        return null;
    }

    public int GetDeliveryAmount(CrossingId crossing)
    {
        if (!CanCarryCargo(crossing, ClinicSiteId.Depot, ClinicSiteId.Clinic, 1))
        {
            return 0;
        }

        var routeCapacity = GetCrossing(crossing).Capacity;
        var remaining = RequiredCrates - ClinicCrates;
        return Math.Min(routeCapacity, Math.Min(DepotCrates, remaining));
    }

    public bool TryDeliver(CrossingId crossing) =>
        TryDeliver(crossing, GetDeliveryAmount(crossing));

    public bool TryDeliver(CrossingId crossing, int crates)
    {
        if (!CanCarryCargo(crossing, ClinicSiteId.Depot, ClinicSiteId.Clinic, crates) ||
            crates > DepotCrates || crates > RequiredCrates - ClinicCrates)
        {
            return false;
        }

        DepotCrates -= crates;
        ClinicCrates += crates;
        DeliveryTrips++;
        return true;
    }

    public static ClinicRouteDefinition GetCrossing(CrossingId crossing) =>
        ClinicBoardDefinition.GetRoute(crossing);

    public bool IsOpen(CrossingId crossing) => _openCrossings.Contains(crossing);

    public bool CanRepair(CrossingId crossing) =>
        !IsOpen(crossing) && TimberQuarters >= GetCrossing(crossing).RepairCost.Quarters;

    public bool TryRepair(CrossingId crossing)
    {
        if (!CanRepair(crossing))
        {
            return false;
        }

        Timber = new TimberLength(TimberQuarters - GetCrossing(crossing).RepairCost.Quarters);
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
            Timber = new TimberLength(snapshot.TimberQuarters),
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
