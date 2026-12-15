#nullable enable

using Godot;
using System.IO;

public static class GodotMissionPacks
{
    private const string BoardPath = "res://Scene/clinic_crossing.tscn";

    public static ClinicBoardDefinition Load(SavedClinicAttempt? saved = null) =>
        MissionPackLoader.Resolve(saved?.Snapshot.Metadata, saved is not null,
            ReadText, path => Godot.FileAccess.FileExists(path) || ResourceLoader.Exists(path));

    public static void OpenBoard(
        SceneTree tree, ClinicBoardDefinition definition, SavedClinicAttempt? saved = null)
    {
        var scene = GD.Load<PackedScene>(BoardPath)
            ?? throw new InvalidDataException("Could not load the Clinic Crossing scene.");
        var board = scene.Instantiate<ClinicCrossing>();
        board.BoardDefinition = definition;
        board.ResumeAttempt = saved;

        var result = tree.ChangeSceneToNode(board);
        if (result != Error.Ok)
        {
            board.Free();
            throw new InvalidDataException($"Could not open Clinic Crossing ({result}).");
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
