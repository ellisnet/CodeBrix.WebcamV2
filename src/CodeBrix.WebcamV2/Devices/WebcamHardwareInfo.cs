namespace CodeBrix.WebcamV2.Devices;

/// <summary>What the operating system knows about a camera's hardware. Unknown values are 0 or an empty string.</summary>
public sealed class WebcamHardwareInfo
{
    internal WebcamHardwareInfo(ushort vendorId, ushort productId, string serialNumber, string location, string driverName)
    {
        VendorId = vendorId;
        ProductId = productId;
        SerialNumber = serialNumber ?? string.Empty;
        Location = location ?? string.Empty;
        DriverName = driverName ?? string.Empty;
    }

    /// <summary>The USB vendor id, for example <c>0x046D</c> for Logitech; 0 when unknown or not USB.</summary>
    public ushort VendorId { get; }

    /// <summary>The USB product id; 0 when unknown or not USB.</summary>
    public ushort ProductId { get; }

    /// <summary>The serial number the camera reports. Many cameras report none, or the same one for every unit.</summary>
    public string SerialNumber { get; }

    /// <summary>Where the camera is attached, in the operating system's own notation.</summary>
    public string Location { get; }

    /// <summary>The driver that runs the camera, for example <c>uvcvideo</c>.</summary>
    public string DriverName { get; }
}
