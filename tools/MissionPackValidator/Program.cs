using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;

bool replay = args.FirstOrDefault() == "replay";
if (replay ? args.Length is not (4 or 5) : args.Length < 3)
{
    Console.Error.WriteLine("Usage: MissionPackValidator <game directory> <pack.json> <scenario.json> [...]");
    Console.Error.WriteLine("       MissionPackValidator replay <game directory> <save database> <attempt ID> [local Content directory]");
    return 2;
}

try
{
    var gameDirectory = Path.GetFullPath(args[replay ? 1 : 0]);
    if (!Directory.Exists(gameDirectory))
    {
        throw new DirectoryNotFoundException($"Game directory '{gameDirectory}' does not exist.");
    }

    if (replay)
    {
        var log = ClinicReplayVerifier.Run(gameDirectory, args[2], args[3], args.Length == 5 ? args[4] : null);
        var metadata = log.Origin.Snapshot.Metadata!;
        Console.WriteLine($"PASS {args[3]} ({metadata.PackId} v{metadata.PackVersion}, rules {metadata.RulesVersion}, " +
            $"seed {metadata.Seed}, {log.Commands.Count} commands, {log.LearningEvents.Count} learning events)");
        return 0;
    }

    var pack = MissionPackLoader.Load(File.ReadAllText(args[1]), args[1],
        resource => File.Exists(Path.Combine(gameDirectory, resource[6..])));

    var scenarioIds = new HashSet<string>(StringComparer.Ordinal);
    var validatedMissions = new HashSet<string>(StringComparer.Ordinal);
    foreach (var path in args.Skip(2))
    {
        string json = File.ReadAllText(path);
        var header = MissionPackLoader.ReadJson<ScenarioHeader>(json, path);
        if (!scenarioIds.Add(header.Id))
        {
            throw new InvalidDataException($"Duplicate scenario ID '{header.Id}'.");
        }

        var mission = MissionPackLoader.GetMission(pack, header.MissionId);
        if (mission.UsesCampaignRules)
        {
            var scenario = MissionPackLoader.ReadJson<CampaignScenario>(json, path);
            CampaignScenarioRunner.Run(new CampaignCommandRunner(pack, mission), scenario);
        }
        else
        {
            var scenario = MissionPackLoader.ReadJson<MissionScenario>(json, path);
            MissionScenarioRunner.Run(MissionPackLoader.BuildBoard(pack, mission.Id), scenario);
        }
        validatedMissions.Add(header.MissionId);
        Console.WriteLine($"PASS {header.Id}");
    }

    foreach (var mission in pack.Missions)
    {
        if (!validatedMissions.Contains(mission.Id))
        {
            throw new InvalidDataException($"Mission '{mission.Id}' has no successful scenario covering its required objectives.");
        }
    }

    Console.WriteLine($"PASS {pack.Id} v{pack.Version} (schema {pack.SchemaVersion})");
    return 0;
}

catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or SqliteException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

internal sealed record ScenarioHeader(string Id, string MissionId);
