using System;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// A setting that travels with the capture requests. It can be changed at any time: an open camera follows at once, a
/// closed one gets the value when it is opened.
/// </summary>
internal sealed class Camera2Control : WebcamControl
{
    private readonly Camera2Settings settings;

    public Camera2Control(Camera2Settings settings, WebcamControlKind kind, string name, int minimum, int maximum, int defaultValue)
        : base(kind, name, WebcamControlType.Integer, minimum, maximum, 1, defaultValue)
    {
        this.settings = settings;
    }

    public override bool SupportsAuto => false;

    public override int GetValue() => settings.Get(Kind) ?? DefaultValue;

    public override void SetValue(int value)
    {
        if (value < Minimum || value > Maximum)
        {
            throw new WebcamException($"The control '{Name}' could not be set to {value}: it goes from {Minimum} to {Maximum}.");
        }

        try
        {
            settings.Set(Kind, value);
        }
        catch (Exception error)
        {
            throw new WebcamException($"The control '{Name}' could not be set to {value}: {error.Message}", error);
        }
    }

    public override bool GetAuto() => false;

    public override void SetAuto(bool enabled) =>
        throw new WebcamException($"The control '{Name}' has no automatic mode on this camera.");
}
