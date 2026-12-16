#nullable enable

using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed record MissionLaunch(string DatabasePath, string? EditorDraftId = null, Guid? AssignmentId = null)
{
    public string ReturnLabel => AssignmentId.HasValue ? "Classroom" : EditorDraftId is null ? "Local Packs" : "Return to Editor";

    public SavedClinicAttempt BindAssignment(SavedClinicAttempt attempt) => AssignmentId is { } id
        ? attempt with { Snapshot = attempt.Snapshot with { Metadata = attempt.Snapshot.Metadata! with { AssignmentId = id } } }
        : attempt;
}

public static class GodotMissionPacks
{
    public const string BriefingPath = "res://Scene/briefing.tscn";
    private const string EditorPath = "res://Scene/mission_editor.tscn";
    private const string ContentPrefix = "res://Content/";
    public static string LocalContentPath => ProjectSettings.GlobalizePath("user://Content");
    public static MissionDraftStore DraftStore() => new(ProjectSettings.GlobalizePath("user://mission-editor"), LocalContentPath);
    public static MissionLaunch LocalLaunch() => new(ProjectSettings.GlobalizePath("user://local-packs.db"));
    private const string ClinicPath = "res://Scene/clinic_crossing.tscn";
    private const string CampaignPath = "res://Scene/campaign_board.tscn";

    public static MissionPackReference[] LoadCatalog() =>
        MissionPackLoader.ReadCatalog(ReadText(MissionPackLoader.CatalogPath));

    public static (MissionPack Pack, PackMission Mission) LoadMission(
        MissionPackReference reference, int? savedMissionVersion = null) =>
        MissionPackLoader.ResolveMission(reference, ReadText,
            AssetExists, savedMissionVersion);

    public static bool AssetExists(string path) => Godot.FileAccess.FileExists(path) || ResourceLoader.Exists(path);

    public static IEnumerable<int> BundledVersions(string packId)
    {
        MissionPackValidator.RequireId(packId, "pack ID");
        return MissionDraftStore.ReadVersions(DirAccess.GetFilesAt($"{ContentPrefix}{packId}"));
    }

    public static IEnumerable<MissionPack> LoadLocalPacks()
    {
        if (!Directory.Exists(LocalContentPath))
        {
            yield break;
        }
        foreach (var directory in Directory.EnumerateDirectories(LocalContentPath).Order(StringComparer.Ordinal))
        {
            string id = Path.GetFileName(directory);
            foreach (int version in MissionDraftStore.ListVersions(directory).OrderDescending())
            {
                string path = Path.Combine(directory, $"{version}.json");
                MissionPack pack;
                try
                {
                    pack = MissionPackLoader.Load(File.ReadAllText(path), path, AssetExists);
                    if (id != pack.Id || version != pack.Version)
                    {
                        throw new InvalidDataException("Pack ID or version differs from its location.");
                    }
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"Skipped local pack '{path}': {error.Message}");
                    continue;
                }
                yield return pack;
            }
        }
    }

    public static (MissionPack Pack, PackMission Mission) LoadLocalMission(MissionPackReference reference,
        int? savedMissionVersion) => MissionPackLoader.ResolveMission(reference,
        path => File.ReadAllText(Path.Combine(LocalContentPath, path[ContentPrefix.Length..])),
        AssetExists, savedMissionVersion);

    public static ClinicBoardDefinition Load(SavedClinicAttempt? saved = null)
    {
        var reference = saved is null ? LoadCatalog()[0] : MissionPackLoader.ReadSavedReference(saved.Snapshot.Metadata);
        var (pack, mission) = LoadMission(reference, saved?.Snapshot.Metadata?.MissionVersion);
        return MissionPackLoader.BuildBoard(pack, mission.Id);
    }

    public static void OpenMission(SceneTree tree, MissionPack pack, PackMission mission,
        SavedClinicAttempt? saved = null, MissionLaunch? launch = null)
    {
        if (mission.UsesCampaignRules)
        {
            var board = Instantiate<CampaignBoard>(CampaignPath);
            board.Rules = new CampaignCommandRunner(pack, mission);
            board.ResumeAttempt = saved;
            board.Launch = launch;
            OpenBoard(tree, board);
            return;
        }

        OpenBoard(tree, MissionPackLoader.BuildBoard(pack, mission.Id), saved, launch);
    }

    public static void OpenBoard(SceneTree tree, ClinicBoardDefinition definition,
        SavedClinicAttempt? saved = null, MissionLaunch? launch = null)
    {
        var board = Instantiate<ClinicCrossing>(ClinicPath);
        board.BoardDefinition = definition;
        board.ResumeAttempt = saved;
        board.Launch = launch;
        OpenBoard(tree, board);
    }

    public static void OpenEditor(SceneTree tree, string? draftId = null)
    {
        var editor = Instantiate<MissionEditor>(EditorPath);
        editor.DraftId = draftId;
        OpenBoard(tree, editor);
    }

    public static void OpenClassroom(SceneTree tree) => OpenBoard(tree, new ClassroomMenu());

    public static void OpenLocalPacks(SceneTree tree) => OpenBoard(tree, new LocalPacksMenu());

    public static void OpenHistory(SceneTree tree) => OpenBoard(tree, new MissionHistory());

    public static void ReturnFromMission(SceneTree tree, MissionLaunch? launch)
    {
        if (launch?.EditorDraftId is { } draftId)
        {
            OpenEditor(tree, draftId);
        }
        else if (launch?.AssignmentId is not null)
        {
            OpenClassroom(tree);
        }
        else if (launch is not null)
        {
            OpenLocalPacks(tree);
        }
        else
        {
            tree.ChangeSceneToFile(BriefingPath);
        }
    }

    private static T Instantiate<T>(string path) where T : Node =>
        (GD.Load<PackedScene>(path) ?? throw new InvalidDataException($"Could not load '{path}'.")).Instantiate<T>();

    private static void OpenBoard(SceneTree tree, Node board)
    {
        var result = tree.ChangeSceneToNode(board);
        if (result != Error.Ok)
        {
            board.Free();
            throw new InvalidDataException($"Could not open the mission ({result}).");
        }
    }

    private static string ReadText(string path)
    {
        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (file is null)
        {
            throw new FileNotFoundException($"Mission pack resource is unavailable: {path}", path);
        }
        return file.GetAsText();
    }
}
