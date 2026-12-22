using System.Collections.Concurrent;

namespace Dexa.Helpers;

/// <summary>
/// Pilnuje trwających uruchomień i zamknięć scrcpy, żeby wyjście z Dexy mogło na nie poczekać —
/// inaczej scrcpy zostałoby uruchomione bez niej.
/// </summary>
public static class PendingClosings
{
    private static readonly ConcurrentDictionary<Task, byte> _closings = new();

    public static void Run(Action close) => Register(close).Start();

    // Na bieżącym wątku; wyjątek trafia do wywołującego jak przy zwykłym wywołaniu
    public static void RunAndWait(Action close)
    {
        var closing = Register(close);
        closing.RunSynchronously(TaskScheduler.Default);
        closing.GetAwaiter().GetResult();
    }

    public static void WaitForAll()
    {
        try
        {
            Task.WaitAll(_closings.Keys.ToArray());
        }
        catch (AggregateException ex)
        {
            FileLogger.Log($"Zamykanie scrcpy w tle nie powiodło się: {ex.Message}");
        }
    }

    private static Task Register(Action close)
    {
        var closing = new Task(close);
        _closings.TryAdd(closing, 0);
        closing.ContinueWith(Forget);
        return closing;
    }

    private static void Forget(Task closing) => _closings.TryRemove(closing, out _);
}
