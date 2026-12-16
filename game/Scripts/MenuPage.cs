#nullable enable

using System;
using Godot;

public partial class MenuPage : VBoxContainer
{
    private const string ContentPath = "Paper/Margins/Scroll/Content";

    public VBoxContainer Body => GetNode<VBoxContainer>($"{ContentPath}/Body");
    public Button Back => GetNode<Button>($"{ContentPath}/Toolbar/Back");

    public static MenuPage Mount(Control parent, string title, Action? goBack = null)
    {
        var page = GD.Load<PackedScene>("res://UI/menu_page.tscn").Instantiate<MenuPage>();
        parent.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        page.GetNode<Label>("Header/Bar/Context").Hide();
        page.GetNode<Label>($"{ContentPath}/Toolbar/Title").Text = title;
        parent.AddChild(page);
        page.Back.Pressed += goBack ?? (() => parent.GetTree().ChangeSceneToFile(GodotMissionPacks.BriefingPath));
        return page;
    }

    public void ShowStatus(string message, bool warning = false)
    {
        var notice = GetNode<PanelContainer>($"{ContentPath}/Notice");
        var label = notice.GetNode<Label>("Message");
        notice.ThemeTypeVariation = warning ? "FeedbackCard" : "HintCard";
        label.ThemeTypeVariation = warning ? "FeedbackText" : "HintHeading";
        label.Text = message;
        notice.Visible = message.Length > 0;
    }

    public static VBoxContainer AddCard(Container parent, string variation = "Card", int minimumWidth = 0)
    {
        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(minimumWidth, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ThemeTypeVariation = variation
        };
        parent.AddChild(card);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 8);
        card.AddChild(content);
        return content;
    }

    public static Label AddText(Container parent, string text, string variation = "Label")
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = variation,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(112, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        parent.AddChild(label);
        return label;
    }

    public static Button AddAction(Container parent, string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 42),
            ThemeTypeVariation = primary ? "PrimaryButton" : "Button",
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        parent.AddChild(button);
        return button;
    }
}
