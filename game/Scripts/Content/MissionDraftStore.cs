#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

public sealed record MissionDraft(string Id, MissionPack Pack, string MissionId, int InspectorTab = 0)
{
    public PackMission Mission => MissionPackLoader.GetMission(Pack, MissionId);
}

public sealed record MissionPlaytest(MissionPack Pack, string MissionId, string DatabasePath);

public sealed class MissionDraftStore(string workspace, string localContent)
{
    private string DraftDirectory => Path.Combine(workspace, "drafts");

    public MissionDraft FromPublished(MissionPack pack, PackMission mission, bool newPack)
    {
        var id = Guid.NewGuid().ToString("N");
        if (newPack)
        {
            pack = pack with
            {
                Id = $"custom-{id[..12]}",
                Version = 1,
                Missions = [mission with { Title = $"New {mission.Title}", Version = 1 }]
            };
        }
        var draft = new MissionDraft(id, pack, mission.Id);
        return MissionPackLoader.ReadJson<MissionDraft>(MissionPackLoader.WriteJson(draft), "draft");
    }

    public string[] ListDraftIds() => Directory.Exists(DraftDirectory)
        ? Directory.EnumerateFiles(DraftDirectory, "*.json").OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(path => Path.GetFileNameWithoutExtension(path)!).Where(IsDraftId).ToArray()
        : [];

    public void Save(MissionDraft draft) => WriteAtomic(DraftPath(draft.Id), MissionPackLoader.WriteJson(draft), overwrite: true);

    public MissionDraft Load(string id)
    {
        string path = DraftPath(id);
        var draft = MissionPackLoader.ReadJson<MissionDraft>(File.ReadAllText(path), path);
        if (draft.Id != id)
        {
            throw new InvalidDataException("The draft file does not match its ID.");
        }
        _ = draft.Mission;
        return draft;
    }

    public static void Validate(MissionPack pack, Func<string, bool> assetExists)
    {
        MissionPackValidator.Validate(pack, assetExists);
        foreach (var mission in pack.Missions.Where(mission => !mission.UsesCampaignRules))
        {
            var state = new ClinicMissionState(MissionPackLoader.BuildBoard(pack, mission.Id));
            if (state.GetDeadEndReason() is { } reason)
            {
                throw new InvalidDataException($"Mission '{mission.Id}' has an unreachable objective. {reason}");
            }
        }
    }

    public MissionPlaytest CreatePlaytest(MissionDraft draft, Func<string, bool> assetExists)
    {
        Validate(draft.Pack, assetExists);
        Save(draft);
        var session = Guid.NewGuid().ToString("N");
        var pack = draft.Pack with { Id = $"playtest-{session}", Version = 1 };
        var directory = Path.Combine(workspace, "playtests", session);
        WriteAtomic(Path.Combine(directory, "Content", pack.Id, "1.json"), MissionPackLoader.WriteJson(pack), overwrite: false);
        return new MissionPlaytest(pack, draft.MissionId, Path.Combine(directory, "attempts.db"));
    }

    public MissionPack Publish(MissionDraft draft, IEnumerable<int> bundledVersions, Func<string, bool> assetExists)
    {
        MissionPackValidator.RequireId(draft.Pack.Id, "pack ID");
        var directory = Path.Combine(localContent, draft.Pack.Id);
        int last = bundledVersions.Concat(ListVersions(directory)).DefaultIfEmpty(0).Max();
        int version = checked(last + 1);
        // Pack-wide questions and skills can change more than the selected mission.
        var pack = draft.Pack with
        {
            Version = version,
            Missions = last == 0 ? draft.Pack.Missions : Array.ConvertAll(draft.Pack.Missions,
                mission => mission with { Version = Math.Max(version, checked(mission.Version + 1)) })
        };
        Validate(pack, assetExists);
        WriteAtomic(Path.Combine(directory, $"{version}.json"), MissionPackLoader.WriteJson(pack), overwrite: false);
        return pack;
    }

    public static IEnumerable<int> ListVersions(string directory) => Directory.Exists(directory)
        ? ReadVersions(Directory.EnumerateFiles(directory, "*.json")) : [];

    public static IEnumerable<int> ReadVersions(IEnumerable<string> files)
    {
        foreach (var path in files)
        {
            if (int.TryParse(Path.GetFileNameWithoutExtension(path), NumberStyles.None, CultureInfo.InvariantCulture,
                out var version) && version > 0)
            {
                yield return version;
            }
        }
    }

    private static bool IsDraftId(string id) => Guid.TryParseExact(id, "N", out _);

    private string DraftPath(string id) => IsDraftId(id)
        ? Path.Combine(DraftDirectory, $"{id}.json")
        : throw new InvalidDataException("Invalid draft ID.");

    private static void WriteAtomic(string path, string json, bool overwrite)
    {
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
