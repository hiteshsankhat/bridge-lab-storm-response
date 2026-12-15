#nullable enable

using Godot;
using System;
using System.Collections.Generic;

internal sealed class MissionEditorForm(VBoxContainer content)
{
    public Label Label(string text)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        content.AddChild(label);
        return label;
    }

    public void Text(string title, string value, Action<string> change)
    {
        Label(title);
        var input = new LineEdit { Text = value, PlaceholderText = title };
        content.AddChild(input);
        input.TextChanged += value => change(value);
    }

    public void Multiline(string title, string value, Action<string> change)
    {
        Label(title);
        var input = new TextEdit
        {
            Text = value, PlaceholderText = title,
            CustomMinimumSize = new Vector2(0, 68), WrapMode = TextEdit.LineWrappingMode.Boundary
        };
        content.AddChild(input);
        input.TextChanged += () => change(input.Text);
    }

    public void Number(string title, int value, Action<int> change, int min = 0, int max = int.MaxValue)
    {
        Label(title);
        var input = new SpinBox { MinValue = min, MaxValue = max, Step = 1 };
        input.SetValueNoSignal(value);
        input.GetLineEdit().PlaceholderText = title;
        content.AddChild(input);
        input.ValueChanged += number => change((int)number);
    }

    public void Flag(string title, bool value, Action<bool> change)
    {
        var input = new CheckBox { Text = title, ButtonPressed = value };
        content.AddChild(input);
        input.Toggled += enabled => change(enabled);
    }

    public void Fraction(string title, PackFraction value, Action<PackFraction> change, bool unitEditable = true)
    {
        var current = value;
        Number($"{title} numerator", value.Numerator, number => change(current = current with { Numerator = number }));
        Number($"{title} denominator", value.Denominator, number => change(current = current with { Denominator = number }));
        if (unitEditable)
        {
            Text($"{title} unit", value.Unit, unit => change(current = current with { Unit = unit }));
        }
    }

    public void Choice(string title, IReadOnlyList<string> options, int selected, Action<int> change)
    {
        Label(title);
        var box = new OptionButton();
        foreach (var option in options)
        {
            box.AddItem(option);
        }
        box.Select(selected);
        content.AddChild(box);
        box.ItemSelected += index => change((int)index);
    }

    public void Button(string title, Action action)
    {
        var button = new Button { Text = title };
        content.AddChild(button);
        button.Pressed += action;
    }
}
