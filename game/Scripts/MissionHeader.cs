#nullable enable

using Godot;

public partial class MissionHeader : PanelContainer
{
	private Window? _window;
	private Window.ContentScaleModeEnum _previousMode;

	public override void _EnterTree()
	{
		// These pages reflow their containers at the window's actual size.
		_window = GetWindow();
		_previousMode = _window.ContentScaleMode;
		_window.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
	}

	public override void _ExitTree()
	{
		if (_window is not null)
			_window.ContentScaleMode = _previousMode;
	}
}
