namespace CodeBrix.WebcamV2.Devices;

/// <summary>What kind of value a camera control takes.</summary>
public enum WebcamControlType
{
    /// <summary>A whole number between the control's minimum and maximum, in steps.</summary>
    Integer = 0,

    /// <summary>Off (0) or on (1).</summary>
    Boolean = 1,

    /// <summary>One choice from a numbered list. Not every number between the minimum and maximum has to be valid.</summary>
    Menu = 2
}
