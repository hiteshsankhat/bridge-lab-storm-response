#nullable enable

using Godot;

internal static class GameplayAudio
{
    public static void AfterSave(Node board, SavedClinicAttempt previous, AcceptedClinicCommand accepted, ClinicCommand command)
    {
        var attempt = accepted.Attempt;
        bool complete = !previous.IsComplete && attempt.IsComplete;
        bool action = command.Kind is ClinicCommandKind.ConfirmRepair or ClinicCommandKind.ConfirmCampaignJob or ClinicCommandKind.Deliver ||
            (command.Kind == ClinicCommandKind.DeliverKits && attempt.Snapshot.Campaign?.Question is null);
        bool solvedRepair = attempt.Snapshot.ActiveChallenge is { IsSolved: true } &&
            previous.Snapshot.ActiveChallenge is { IsSolved: false };
        bool solvedCampaign = attempt.Snapshot.Campaign?.Question is { Solved: true } &&
            previous.Snapshot.Campaign?.Question is { Solved: false };
        string? cue = complete ? "complete" : action ? "action" : solvedRepair || solvedCampaign ? "answer" : null;
        if (cue is null)
            return;

        var player = board.GetNodeOrNull<AudioStreamPlayer>("GameplaySound");
        if (player is null)
        {
            player = new AudioStreamPlayer { Name = "GameplaySound", VolumeDb = -9 };
            board.AddChild(player);
        }
        player.Stream = GD.Load<AudioStream>($"res://Assets/{cue}.wav");
        player.Play();
    }
}
