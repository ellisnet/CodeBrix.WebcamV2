using System;

namespace CodeBrix.WebcamV2;

/// <summary>
/// Thrown when a camera cannot be opened, configured or read, for example because it is unplugged, in use by
/// another program, or blocked by the operating system's privacy settings.
/// </summary>
public class WebcamException : Exception
{
    /// <summary>Creates the exception with a message that says what failed and, where known, what to do about it.</summary>
    /// <param name="message">The description of the failure.</param>
    public WebcamException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the lower-level error that caused it.</summary>
    /// <param name="message">The description of the failure.</param>
    /// <param name="innerException">The operating-system or interop error behind it.</param>
    public WebcamException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
