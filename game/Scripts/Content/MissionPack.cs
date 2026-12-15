#nullable enable

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.IO;

public sealed record MissionPack(
    string Id, int Version, int SchemaVersion,
    PackSkill[] Skills, PackChallenge[] Challenges, PackMission[] Missions);

public sealed record PackSkill(string Id, string[] PrerequisiteIds);

public sealed record PackChallenge(
    string Id, string SkillId, string Prompt,
    PackAnswer Answer, string RetryFeedback, string SuccessFeedback,
    string? Hint = null, PackVisualModel? VisualModel = null,
    string? VariantGroupId = null, bool PracticeOnly = false, string[]? OpeningVariantIds = null)
{
    public PackChallenge ChooseOpeningVariant(Func<string, PackChallenge> getChallenge, ClinicAttemptMetadata? metadata, long sequence)
    {
        if (OpeningVariantIds is not { Length: > 0 } variants || metadata is null)
            return this;

        var options = variants.Append(Id).Order(StringComparer.Ordinal).ToArray();
        var key = FormattableString.Invariant($"{metadata.Seed}:{sequence}:opening");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return getChallenge(options[BinaryPrimitives.ReadUInt32LittleEndian(hash) % (uint)options.Length]);
    }

    public bool IsOpeningVariant(string id) => id == Id || OpeningVariantIds?.Contains(id, StringComparer.Ordinal) == true;
}

public sealed record PackAnswer(string Type, string? CorrectOptionId, PackFraction Expected, PackOption[] Options)
{
    public const string MultipleChoice = "multiple_choice";
    public const string ExactFraction = "exact_fraction";

    public int CorrectIndex => Array.FindIndex(Options, option => option.Id == CorrectOptionId);

    public bool MatchesFraction(int numerator, int denominator) =>
        Type == ExactFraction &&
        Expected.EqualsAmount(new PackFraction(numerator, denominator, Expected.Unit));
}

public sealed record PackOption(
    string Id, PackFraction Value, string? Feedback = null, string? MisconceptionId = null);

public sealed record PackVisualModel(
    string Type, PackFraction? Step = null, int[]? Jumps = null,
    int? Segments = null, int? HighlightedSegments = null,
    string[]? ColumnLabels = null, string[][]? Rows = null);

public sealed record PackFraction(int Numerator, int Denominator, string Unit)
{
    public TimberLength ToTimber()
    {
        long scaled = 4L * Numerator;
        if (Unit != "m" || Denominator <= 0 || Numerator < 0 ||
            scaled % Denominator != 0 || scaled / Denominator > int.MaxValue)
        {
            throw new InvalidDataException("Timber must be a non-negative length in whole quarter-metres.");
        }

        return new TimberLength((int)(scaled / Denominator));
    }

    public bool EqualsAmount(PackFraction other) =>
        Denominator != 0 && other.Denominator != 0 && Unit == other.Unit &&
        (long)Numerator * other.Denominator == (long)other.Numerator * Denominator;

    public int ToFuelQuarters(string unit)
    {
        long scaled = 4L * Numerator;
        if (Unit != unit || Denominator <= 0 || Numerator < 0 ||
            scaled % Denominator != 0 || scaled / Denominator > int.MaxValue)
        {
            throw new InvalidDataException($"Fuel amounts and rates must be non-negative multiples of 1/4 {unit}.");
        }
        return (int)(scaled / Denominator);
    }
}

public sealed record PackMission(
    string Id, int Version, string Title, string Briefing,
    int Width, int Height, string[] Tiles, PackSite[] Sites, PackRoute[] Routes,
    PackRepairJob[] Jobs, PackObjective[] Objectives, PackStock? InitialStock = null,
    string[]? AssetPaths = null, PackPowerMission? Power = null, PackSupplyMission? Supplies = null)
{
    public bool UsesCampaignRules => Power is not null || Supplies is not null;
}

public sealed record PackPowerMission(PackFraction Fuel, PackPowerSite[] Sites);
public sealed record PackPowerSite(string SiteId, string Name, string Marker, PackFraction Rate,
    int RequiredHours, int MaxHours, string ChallengeId);

public sealed record PackSupplyMission(int Water, int Blankets, PackShelter[] Shelters,
    string RouteChallengeId, string BonusRouteId);
public sealed record PackShelter(string SiteId, string Name, string Marker, int WaterPerKit,
    int BlanketsPerKit, int RequiredKits, string ChallengeId);

public sealed record PackSite(string Id, ClinicCell Position);

public sealed record PackRoute(
    string Id, string Name, string From, string To, int Capacity,
    string InitialStatus, ClinicCell CrossingCell, ClinicCell[] Cells);

public sealed record PackRepairJob(
    string Id, string RouteId, PackFraction RepairCost, string ChallengeId, string[] PrerequisiteIds);

public sealed record PackObjective(
    string Id, bool Required, string Kind, string SiteId, int Crates, string[] PrerequisiteIds);

public sealed record PackStock(PackFraction Timber, int DepotCrates, int ClinicCrates);

public sealed record MissionPackReference(string PackId, int PackVersion, string MissionId);
public sealed record MissionCatalog(MissionPackReference[] Missions);
