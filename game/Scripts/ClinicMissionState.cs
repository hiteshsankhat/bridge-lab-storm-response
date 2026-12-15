using System;

public sealed class ClinicMissionState
{
    public const int RequiredCrates = 2;

    public int DepotCrates { get; private set; } = RequiredCrates;
    public int ClinicCrates { get; private set; }
    public int DeliveryTrips { get; private set; }
    public bool IsComplete => ClinicCrates == RequiredCrates;

    public int GetDeliveryAmount(bool routeIsOpen, int routeCapacity)
    {
        if (!routeIsOpen || routeCapacity <= 0)
        {
            return 0;
        }

        var remaining = RequiredCrates - ClinicCrates;
        return Math.Min(routeCapacity, Math.Min(DepotCrates, remaining));
    }

    public bool TryDeliver(bool routeIsOpen, int routeCapacity)
    {
        var amount = GetDeliveryAmount(routeIsOpen, routeCapacity);
        if (amount == 0)
        {
            return false;
        }

        DepotCrates -= amount;
        ClinicCrates += amount;
        DeliveryTrips++;
        return true;
    }
}