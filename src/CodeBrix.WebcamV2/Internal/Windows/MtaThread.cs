using System;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Runs work in the multithreaded apartment. The camera objects are used from several threads, which COM allows only
/// there, while the callers of this library are often user interface threads, which live in an apartment of their own.
/// </summary>
internal static class MtaThread
{
    /// <summary>Runs the action here when this is a thread pool thread, which never is a user interface thread, else on one.</summary>
    public static void Run(Action action)
    {
        if (Thread.CurrentThread.IsThreadPoolThread) action();
        else Task.Run(action).GetAwaiter().GetResult();
    }

    /// <summary>Runs the function here when this is a thread pool thread, which never is a user interface thread, else on one.</summary>
    public static T Run<T>(Func<T> function) =>
        Thread.CurrentThread.IsThreadPoolThread ? function() : Task.Run(function).GetAwaiter().GetResult();
}
