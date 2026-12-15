#nullable enable

public sealed record ClinicChallengeSnapshot(
    CrossingId Crossing,
    int[] SubmittedChoices,
    bool UsedHint,
    bool IsSolved);

public sealed record ClinicMissionSnapshot(
    int TimberQuarters,
    int DepotCrates,
    int ClinicCrates,
    int DeliveryTrips,
    bool FootbridgeOpen,
    bool CartCrossingOpen,
    ClinicChallengeSnapshot? ActiveChallenge = null);