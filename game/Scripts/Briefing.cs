using Godot;
using System;

public partial class Briefing : Control
{
	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
		var startButton = GetNode<Button>("Page/Content/StartButton");

		startButton.Pressed += () =>
			GetTree().ChangeSceneToFile("res://Scene/clinic_crossing.tscn");

		startButton.GrabFocus();
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
	}
}
