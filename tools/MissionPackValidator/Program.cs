using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

if (args.Length < 3)
{
    Console.Error.WriteLine("Usage: MissionPackValidator <game directory> <pack.json> <scenario.json> [...]");
    return 2;
}

try
{
    var gameDirectory = Path.GetFullPath(args[0]);
    if (!Directory.Exists(gameDirectory))
    {
        throw new DirectoryNotFoundException($"Game directory '{gameDirectory}' does not exist.");
    }

    var pack = MissionPackLoader.Load(File.ReadAllText(args[1]), args[1],
        resource => File.Exists(Path.Combine(gameDirectory, resource[6..])));

    var scenarioIds = new HashSet<string>(StringComparer.Ordinal);
    var validatedMissions = new HashSet<string>(StringComparer.Ordinal);
    foreach (var path in args.Skip(2))
    {
        var scenario = MissionPackLoader.ReadJson<MissionScenario>(File.ReadAllText(path), path);
        if (!scenarioIds.Add(scenario.Id))
        {
            throw new InvalidDataException($"Duplicate scenario ID '{scenario.Id}'.");
        }

        var board = MissionPackLoader.BuildBoard(pack, scenario.MissionId);
        MissionScenarioRunner.Run(board, scenario);
        validatedMissions.Add(scenario.MissionId);
        Console.WriteLine($"PASS {scenario.Id}");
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
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
