#nullable enable

using Godot;
using System;
using System.Collections.Generic;

internal sealed class MissionEditorForm(VBoxContainer content)
{
    public Label Label(string text) => MenuPage.AddText(content, text, "Muted");

    public void Text(string title, string value, Action<string> change)
    {
        var field = AddField(content, title);
        var input = new LineEdit { Text = value, PlaceholderText = title, CustomMinimumSize = new Vector2(0, 40) };
        field.AddChild(input);
        input.TextChanged += value => change(value);
    }

    public void Multiline(string title, string value, Action<string> change)
    {
        var field = AddField(content, title);
        var input = new TextEdit
        {
            Text = value, PlaceholderText = title,
            CustomMinimumSize = new Vector2(0, 92), WrapMode = TextEdit.LineWrappingMode.Boundary
        };
        field.AddChild(input);
        input.TextChanged += () => change(input.Text);
    }

    public void Number(string title, int value, Action<int> change, int min = 0, int max = int.MaxValue)
        => AddNumber(AddField(content, title), title, value, change, min, max);

    private static void AddNumber(Container field, string title, int value, Action<int> change, int min = 0, int max = int.MaxValue)
    {
        var input = new SpinBox { MinValue = min, MaxValue = max, Step = 1, CustomMinimumSize = new Vector2(0, 40) };
        input.SetValueNoSignal(value);
        input.GetLineEdit().PlaceholderText = title;
        field.AddChild(input);
        input.ValueChanged += number => change((int)number);
    }

    public void Flag(string title, bool value, Action<bool> change)
    {
        var input = new CheckBox { Text = title, ButtonPressed = value, CustomMinimumSize = new Vector2(0, 40) };
        content.AddChild(input);
        input.Toggled += enabled => change(enabled);
    }

    public void Fraction(string title, PackFraction value, Action<PackFraction> change, bool unitEditable = true)
    {
        var current = value;
        var group = AddField(content, title);
        var row = new HFlowContainer();
        group.AddChild(row);
        AddNumber(AddField(row, "Numerator"), $"{title} numerator", value.Numerator,
            number => change(current = current with { Numerator = number }));
        AddNumber(AddField(row, "Denominator"), $"{title} denominator", value.Denominator,
            number => change(current = current with { Denominator = number }));
        if (unitEditable)
        {
            Text($"{title} unit", value.Unit, unit => change(current = current with { Unit = unit }));
        }
    }

    public void Choice(string title, IReadOnlyList<string> options, int selected, Action<int> change)
    {
        var box = AddOptions(AddField(content, title), options);
        box.Select(selected);
        box.ItemSelected += index => change((int)index);
    }

    public static OptionButton AddOptions(Container parent, IReadOnlyList<string> options)
    {
        var box = new OptionButton
        {
            CustomMinimumSize = new Vector2(0, 42), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FitToLongestItem = false, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        foreach (var option in options)
            box.AddItem(option);
        parent.AddChild(box);
        return box;
    }

    public void Button(string title, Action action)
    {
        var button = MenuPage.AddAction(content, title);
        button.Pressed += action;
    }

    private static VBoxContainer AddField(Container parent, string title)
    {
        var field = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        field.AddThemeConstantOverride("separation", 4);
        parent.AddChild(field);
        MenuPage.AddText(field, title, "MetricLabel");
        return field;
    }
}
