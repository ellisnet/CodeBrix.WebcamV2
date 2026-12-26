namespace CodeBrix.WebcamV2.Devices;

/// <summary>
/// One adjustable setting of a camera, with its range and live access to its value. Controls work whether or not the
/// camera is streaming, except where the operating system reserves them for the program that has the camera open.
/// </summary>
public abstract class WebcamControl
{
    internal WebcamControl(WebcamControlKind kind, string name, WebcamControlType type, int minimum, int maximum, int step, int defaultValue)
    {
        Kind = kind;
        Name = name ?? kind.ToString();
        Type = type;
        Minimum = minimum;
        Maximum = maximum;
        Step = step < 1 ? 1 : step;
        DefaultValue = defaultValue;
    }

    /// <summary>What the control adjusts, or <see cref="WebcamControlKind.Unknown"/>.</summary>
    public WebcamControlKind Kind { get; }

    /// <summary>The control's name, from the driver where it gives one. Never null.</summary>
    public string Name { get; }

    /// <summary>The kind of value the control takes.</summary>
    public WebcamControlType Type { get; }

    /// <summary>The smallest accepted value.</summary>
    public int Minimum { get; }

    /// <summary>The largest accepted value.</summary>
    public int Maximum { get; }

    /// <summary>The distance between valid values; at least 1.</summary>
    public int Step { get; }

    /// <summary>The value the driver starts from.</summary>
    public int DefaultValue { get; }

    /// <summary>True when the camera can also set this value by itself; see <see cref="GetAuto"/> and <see cref="SetAuto"/>.</summary>
    public abstract bool SupportsAuto { get; }

    /// <summary>Reads the current value from the camera.</summary>
    /// <returns>The value.</returns>
    /// <exception cref="WebcamException">The camera is gone or refuses to answer.</exception>
    public abstract int GetValue();

    /// <summary>
    /// Sends a new value to the camera. Most cameras ignore or refuse it while the automatic mode is on: call
    /// <see cref="SetAuto"/> with false first.
    /// </summary>
    /// <param name="value">The value, from <see cref="Minimum"/> to <see cref="Maximum"/>.</param>
    /// <exception cref="WebcamException">The camera is gone or refuses the value.</exception>
    public abstract void SetValue(int value);

    /// <summary>Whether the camera is setting this value by itself now.</summary>
    /// <returns>True when the automatic mode is on; false when it is off or not supported.</returns>
    /// <exception cref="WebcamException">The camera is gone or refuses to answer.</exception>
    public abstract bool GetAuto();

    /// <summary>Turns the automatic mode on or off.</summary>
    /// <param name="enabled">True to let the camera set the value itself.</param>
    /// <exception cref="WebcamException">The control has no automatic mode, or the camera is gone or refuses.</exception>
    public abstract void SetAuto(bool enabled);

    /// <summary>The control's name and range.</summary>
    /// <returns>The description.</returns>
    public override string ToString() => $"{Name} [{Minimum}..{Maximum}]";
}
