using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Builds the ids and display names of Android's cameras.</summary>
internal static class Camera2Naming
{
    private const string IdPrefix = "camera2:";

    /// <summary>
    /// The lasting id of a camera. Android numbers the built-in cameras from 0 and documents that every removable camera
    /// has an id of its own, even among several of the same model.
    /// </summary>
    public static string ToDeviceId(string cameraId) => IdPrefix + cameraId;

    /// <summary>The camera id as Android knows it.</summary>
    /// <exception cref="WebcamException">The id is from another system.</exception>
    public static string ToCameraId(string deviceId) =>
        deviceId.StartsWith(IdPrefix, StringComparison.Ordinal)
            ? deviceId[IdPrefix.Length..]
            : throw new WebcamException($"'{deviceId}' is not the id of an Android camera.");

    /// <summary>Numbers the names that occur more than once; Android has no names for its cameras, only directions.</summary>
    public static IReadOnlyList<string> MakeUnique(IReadOnlyList<string> names)
    {
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        var unique = new List<string>(names.Count);
        foreach (string name in names)
        {
            int number = used.GetValueOrDefault(name) + 1;
            used[name] = number;
            bool isRepeated = names.Count(other => string.Equals(other, name, StringComparison.Ordinal)) > 1;
            unique.Add(isRepeated ? string.Create(CultureInfo.InvariantCulture, $"{name} {number}") : name);
        }

        return unique;
    }
}
