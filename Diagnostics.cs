using Sentry;
using Sentry.Protocol;
using System.IO;

namespace Nuadha;

internal static class Diagnostics
{
    internal static IDisposable? Start()
    {
        var dsn = Environment.GetEnvironmentVariable("NUADHA_SENTRY_DSN");
        if (string.IsNullOrWhiteSpace(dsn)) return null;
        try
        {
            return SentrySdk.Init(options =>
            {
                options.Dsn = dsn;
                options.SendDefaultPii = false;
                options.AutoSessionTracking = false;
                options.MaxBreadcrumbs = 0;
                options.SetBeforeSend(evt => Filter(evt));
            });
        }
        catch (Exception) { return null; }
    }

    internal static void Report(Exception ex)
    {
        if (SentrySdk.IsEnabled) SentrySdk.CaptureException(ex);
    }

    // Keep only code locations from our own assembly. Discard SDK context,
    // exception messages, request data, arguments and local paths.
    internal static SentryEvent? Filter(SentryEvent evt)
    {
        if (evt.Exception is not Exception ex) return null;
        var trace = new SentryStackTrace();
        foreach (var frame in new System.Diagnostics.StackTrace(ex, true).GetFrames().Reverse())
        {
            var method = frame.GetMethod();
            if (method?.DeclaringType?.Assembly != typeof(App).Assembly) continue;
            trace.Frames.Add(new SentryStackFrame
            {
                Function = method.Name, Module = method.DeclaringType.FullName,
                FileName = Path.GetFileName(frame.GetFileName()), LineNumber = frame.GetFileLineNumber(),
                InApp = true
            });
        }
        return new SentryEvent
        {
            Level = SentryLevel.Error, Platform = "csharp",
            SentryExceptions = [new SentryException
            {
                Type = ex.GetType().Name, Value = "Nuadha application error", Stacktrace = trace
            }]
        };
    }
}
