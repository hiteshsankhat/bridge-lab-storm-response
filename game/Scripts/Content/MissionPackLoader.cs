#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class MissionPackLoader
{
    public const int SupportedSchema = 1;
    public const string CatalogPath = "res://Content/catalog.json";

    private static readonly MissionPackReference LegacyClinic = new("bridge-lab-core", 1, "clinic-crossing");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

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

            if (version != SupportedSchema)
            {
                throw new InvalidDataException(
                    $"{source}: unsupported schema version {version}. Supported version is {SupportedSchema}.");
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

    public static ClinicBoardDefinition Resolve(
        ClinicAttemptMetadata? metadata, bool resume,
        Func<string, string> readText, Func<string, bool> assetExists)
    {
        var reference = resume
            ? ReadSavedReference(metadata)
            : ReadJson<MissionPackReference>(readText(CatalogPath), CatalogPath);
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

        var board = BuildBoard(pack, reference.MissionId);
        if (resume && metadata is not null && metadata.MissionVersion != board.MissionVersion)
        {
            throw new InvalidDataException($"{path}: the saved mission version does not match the pack.");
        }

        return board;
    }

    public static ClinicBoardDefinition BuildBoard(MissionPack validatedPack, string missionId)
    {
        var mission = validatedPack.Missions.SingleOrDefault(item => item.Id == missionId)
            ?? throw new InvalidDataException($"Pack {validatedPack.Id} does not contain mission {missionId}.");
        return new ClinicBoardDefinition(validatedPack, mission);
    }

    private static MissionPackReference ReadSavedReference(ClinicAttemptMetadata? metadata)
    {
        if (metadata is null)
        {
            return LegacyClinic;
        }

        if (metadata.RulesVersion != ClinicAttemptMetadata.CurrentRulesVersion)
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
