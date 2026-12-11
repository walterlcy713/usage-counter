using System.Runtime.ExceptionServices;

namespace UsageCounter.App.Tests;

/// <summary>Runs code on a fresh STA thread (COM and WPF objects need one).</summary>
internal static class StaThread
{
    public static void Run(Action action) => Run(() => { action(); return 0; });

    public static T Run<T>(Func<T> func)
    {
        T result = default!;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try { result = func(); }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }
}
