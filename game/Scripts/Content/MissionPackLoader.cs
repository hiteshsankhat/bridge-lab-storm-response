#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class MissionPackLoader
{
    public const int SupportedSchema = 2;
    public const string CatalogPath = "res://Content/catalog.json";

    private static readonly MissionPackReference LegacyClinic = new("bridge-lab-core", 1, "clinic-crossing");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        IgnoreReadOnlyProperties = true,
        WriteIndented = true
    };

    public static string WriteJson<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    public static T ReadJson<T>(string json, string source) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new InvalidDataException($"{source}: expected a JSON object.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"{source}: {error.Message}", error);
        }
    }

    public static MissionPack Load(string json, string source, Func<string, bool> assetExists)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schema_version", out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version))
            {
                throw new InvalidDataException($"{source}: schema_version must be an integer.");
            }

            if (!SupportsSchema(version))
            {
                throw new InvalidDataException(
                    $"{source}: unsupported schema version {version}. Supported versions are 1 and {SupportedSchema}.");
            }
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"{source}: {error.Message}", error);
        }

        var pack = ReadJson<MissionPack>(json, source);
        try
        {
            MissionPackValidator.Validate(pack, assetExists);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException($"{source}: {error.Message}", error);
        }

        return pack;
    }

    public static bool SupportsSchema(int version) => version is 1 or SupportedSchema;

    public static MissionPackReference[] ReadCatalog(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("missions", out _))
            {
                var missions = ReadJson<MissionCatalog>(json, CatalogPath).Missions;
                if (missions.Length == 0 || missions.Any(mission => mission is null) ||
                    missions.Select(mission => (mission.PackId, mission.MissionId)).Distinct().Count() != missions.Length)
                {
                    throw new InvalidDataException("The campaign must list one or more unique missions.");
                }
                return missions;
            }
            return [ReadJson<MissionPackReference>(json, CatalogPath)];
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"{CatalogPath}: {error.Message}", error);
        }
    }

    public static (MissionPack Pack, PackMission Mission) ResolveMission(MissionPackReference reference,
        Func<string, string> readText, Func<string, bool> assetExists, int? savedMissionVersion = null)
    {
        MissionPackValidator.RequireId(reference.PackId, "pack ID");
        MissionPackValidator.RequireId(reference.MissionId, "mission ID");
        if (reference.PackVersion < 1)
        {
            throw new InvalidDataException("The mission pack version must be positive.");
        }

        var path = $"res://Content/{reference.PackId}/{reference.PackVersion}.json";
        var pack = Load(readText(path), path, assetExists);
        if (pack.Id != reference.PackId || pack.Version != reference.PackVersion)
        {
            throw new InvalidDataException($"{path}: pack ID or version does not match the requested version.");
        }

        var mission = GetMission(pack, reference.MissionId);
        if (savedMissionVersion is int version && version != mission.Version)
        {
            throw new InvalidDataException($"{path}: the saved mission version does not match the pack.");
        }

        return (pack, mission);
    }

    public static ClinicBoardDefinition BuildBoard(MissionPack validatedPack, string missionId)
    {
        var mission = GetMission(validatedPack, missionId);
        if (mission.UsesCampaignRules)
        {
            throw new InvalidDataException($"Mission '{missionId}' does not use the Clinic Crossing board.");
        }
        return new ClinicBoardDefinition(validatedPack, mission);
    }

    public static PackMission GetMission(MissionPack pack, string missionId) =>
        pack.Missions.SingleOrDefault(item => item.Id == missionId)
        ?? throw new InvalidDataException($"Pack {pack.Id} does not contain mission {missionId}.");

    public static MissionPackReference ReadSavedReference(ClinicAttemptMetadata? metadata)
    {
        if (metadata is null)
        {
            return LegacyClinic;
        }

        if (!ClinicAttemptMetadata.SupportsRules(metadata.RulesVersion))
        {
            throw new InvalidDataException($"The save uses unsupported rules version {metadata.RulesVersion}.");
        }

        if (metadata.PackId is null && metadata.PackVersion is null && metadata.MissionId is null)
        {
            return LegacyClinic;
        }

        if (metadata.PackId is null || metadata.PackVersion is null || metadata.MissionId is null)
        {
            throw new InvalidDataException("The save has an incomplete mission pack reference.");
        }

        return new MissionPackReference(metadata.PackId, metadata.PackVersion.Value, metadata.MissionId);
    }
}
