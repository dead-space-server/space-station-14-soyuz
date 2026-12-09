// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.NuclearReactor;

[Serializable, NetSerializable]
public enum ReactorDeviceUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public enum ReactorVisuals : byte
{
    State
}

[Serializable, NetSerializable]
public enum ReactorRodVisuals : byte
{
    Spent
}

[Serializable, NetSerializable]
public enum ReactorMachineState : byte
{
    Off,
    Active,
    Warning,
    Critical
}

[Serializable, NetSerializable]
public enum ReactorUiTone : byte
{
    Normal,
    Good,
    Warning,
    Danger
}

[Serializable, NetSerializable]
public enum ReactorControlKind : byte
{
    Slider,
    Toggle,
    Button
}

[Serializable, NetSerializable]
public sealed class ReactorUiLine
{
    public readonly string Label;
    public readonly string Value;
    public readonly ReactorUiTone Tone;

    public ReactorUiLine(string label, string value, ReactorUiTone tone = ReactorUiTone.Normal)
    {
        Label = label;
        Value = value;
        Tone = tone;
    }
}

[Serializable, NetSerializable]
public sealed class ReactorUiControl
{
    public readonly string Id;
    public readonly string Label;
    public readonly ReactorControlKind Kind;
    public readonly float Min;
    public readonly float Max;
    public readonly float Step;
    public readonly float Value;
    public readonly bool Enabled;
    public readonly string Suffix;

    public ReactorUiControl(string id, string label, ReactorControlKind kind, float min, float max, float step, float value, bool enabled, string suffix)
    {
        Id = id;
        Label = label;
        Kind = kind;
        Min = min;
        Max = max;
        Step = step;
        Value = value;
        Enabled = enabled;
        Suffix = suffix;
    }

    public static ReactorUiControl Slider(string id, string label, float min, float max, float step, float value, string suffix = "", bool enabled = true)
    {
        return new ReactorUiControl(id, label, ReactorControlKind.Slider, min, max, step, value, enabled, suffix);
    }

    public static ReactorUiControl Toggle(string id, string label, bool value, bool enabled = true)
    {
        return new ReactorUiControl(id, label, ReactorControlKind.Toggle, 0f, 1f, 1f, value ? 1f : 0f, enabled, string.Empty);
    }

    public static ReactorUiControl Button(string id, string label, bool enabled = true)
    {
        return new ReactorUiControl(id, label, ReactorControlKind.Button, 0f, 1f, 1f, 0f, enabled, string.Empty);
    }
}

[Serializable, NetSerializable]
public sealed class ReactorDeviceBuiState : BoundUserInterfaceState
{
    public readonly string Title;
    public readonly List<ReactorUiLine> Lines;
    public readonly List<ReactorUiControl> Controls;

    public ReactorDeviceBuiState(string title, List<ReactorUiLine> lines, List<ReactorUiControl> controls)
    {
        Title = title;
        Lines = lines;
        Controls = controls;
    }
}

[Serializable, NetSerializable]
public sealed class ReactorDeviceControlMessage : BoundUserInterfaceMessage
{
    public readonly string Id;
    public readonly float Value;

    public ReactorDeviceControlMessage(string id, float value)
    {
        Id = id;
        Value = value;
    }
}
