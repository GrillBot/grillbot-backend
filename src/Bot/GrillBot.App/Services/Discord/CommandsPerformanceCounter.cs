using System.Diagnostics;

namespace GrillBot.App.Services.Discord;

public static class CommandsPerformanceCounter
{
    private static readonly Dictionary<string, long> _runningTasks = [];
    private static readonly object _runningTasksLock = new();
    private static long _counter = 0;

    private static string CreateContextKey(IInteractionContext context)
        => $"{context.Interaction.GetType().Name}|{context.User.Id}|{context.Interaction.Id}";

    public static void StartTask(IInteractionContext context)
        => StartRunningTask(CreateContextKey(context));

    private static void StartRunningTask(string contextKey)
    {
        lock (_runningTasksLock)
        {
            if (_runningTasks.ContainsKey(contextKey))
                return;

            _runningTasks.Add(contextKey, Stopwatch.GetTimestamp());
            _counter++;
        }
    }

    public static int TaskFinished(IInteractionContext context)
        => RunningTaskFinished(CreateContextKey(context));

    private static int RunningTaskFinished(string contextKey)
    {
        var startTimestamp = RunningTaskCompleted(contextKey);
        var duration = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

        return Convert.ToInt32(Math.Round(duration));
    }

    private static long RunningTaskCompleted(string contextKey)
    {
        lock (_runningTasksLock)
        {
            _runningTasks.Remove(contextKey, out var startTimestamp);

            return startTimestamp;
        }
    }

    public static bool TaskExists(IInteractionContext context)
        => TaskExists(CreateContextKey(context));

    private static bool TaskExists(string contextKey)
    {
        lock (_runningTasksLock)
        {
            return _runningTasks.ContainsKey(contextKey);
        }
    }

    public static long GetCount()
    {
        lock (_runningTasksLock)
        {
            return _counter;
        }
    }
}
