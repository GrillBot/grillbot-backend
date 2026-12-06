#pragma warning disable IDE0290 // Use primary constructor
using System.Diagnostics;

namespace GrillBot.Core.Managers.Performance;

public sealed class CounterItem : IDisposable
{
    public Guid Id { get; set; }
    public string Section { get; }
    public long StartTimestamp { get; }

    private CounterManager CounterManager { get; }

    public CounterItem(CounterManager counterManager, string section)
    {
        Id = Guid.NewGuid();
        StartTimestamp = Stopwatch.GetTimestamp();
        CounterManager = counterManager;
        Section = section;
    }

    public void Dispose()
        => CounterManager.Complete(this);
}
