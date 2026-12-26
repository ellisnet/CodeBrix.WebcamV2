using Android.OS;
using Java.Lang;
using Java.Util.Concurrent;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Runs what the camera service hands over on the thread of a handler.</summary>
internal sealed class HandlerExecutor : Object, IExecutor
{
    private readonly Handler handler;

    public HandlerExecutor(Handler handler)
    {
        this.handler = handler;
    }

    // After the capture thread has ended, posting does nothing, which is what is wanted then.
    public void Execute(IRunnable command) => handler.Post(command);
}
