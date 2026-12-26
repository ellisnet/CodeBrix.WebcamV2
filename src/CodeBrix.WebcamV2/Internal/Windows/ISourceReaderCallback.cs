using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>IMFSourceReaderCallback, through which a source reader hands over what was asked of it.</summary>
[GeneratedComInterface]
[Guid("deec8d99-fa1d-4d82-84c2-2c8969944867")]
internal partial interface ISourceReaderCallback
{
    // The sample is the reader's; to keep it, take a reference.
    [PreserveSig]
    int OnReadSample(int status, uint streamIndex, uint streamFlags, long timestamp, nint sample);

    [PreserveSig]
    int OnFlush(uint streamIndex);

    [PreserveSig]
    int OnEvent(uint streamIndex, nint mediaEvent);
}
