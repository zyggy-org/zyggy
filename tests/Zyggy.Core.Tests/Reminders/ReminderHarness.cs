using System.Text.Json;

using Microsoft.Extensions.Time.Testing;

using Zyggy.Core.Reminders;
using Zyggy.Core.Tests.Infrastructure;

namespace Zyggy.Core.Tests.Reminders;

/// <summary>
/// <c>zyggy remind</c> over a temp <c>ZYGGY_STATE_DIR</c>, a fake clock (Sunday 29 November 2026, 11:00 in Brussels) and a
/// Brussels-shaped zone with its daylight-saving rule (IANA ids do not resolve off Linux in an invariant-globalization build).
/// </summary>
internal sealed class ReminderHarness : IDisposable
{
    public ReminderHarness()
    {
        Root = Path.Combine(Path.GetTempPath(), "zyggy-remind-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Environment = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ZYGGY_STATE_DIR"] = Root,
            ["ZYGGY_TIMEZONE"] = "Europe/Brussels",
            ["ZYGGY_SECRET_PATTERNS"] = Path.Combine(Golden.Directory, "secret-patterns", "secret-patterns.txt"),
        };
    }

    public string Root { get; }

    public Dictionary<string, string?> Environment { get; }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero));

    public string StoreFile => Path.Combine(Root, "reminders", "reminders.json");

    public bool StoreExists => File.Exists(StoreFile);

    public static TimeZoneInfo FindTimeZone(string id)
    {
        if (id != "Europe/Brussels")
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }

        var start = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0, DateTimeKind.Unspecified), 3, 5, DayOfWeek.Sunday);
        var end = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0, DateTimeKind.Unspecified), 10, 5, DayOfWeek.Sunday);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1), start, end);
        return TimeZoneInfo.CreateCustomTimeZone("Europe/Brussels", TimeSpan.FromHours(1), "Test/Brussels", "CET", "CEST", [rule]);
    }

    public async Task<(int Exit, VerbConsole Console)> RunAsync(params string[] args)
    {
        var console = new VerbConsole();
        var exit = await new RemindVerb(Environment, Clock, FindTimeZone, LockWait).RunAsync(args, console.Io, CancellationToken.None);
        return (exit, console);
    }

    public TimeSpan? LockWait { get; set; }

    public string LockFile => Path.Combine(Root, "reminders", "reminders.lock");

    /// <summary>Holds the writers' lock as another writer would, until disposed.</summary>
    public FileStream HoldLock()
    {
        Directory.CreateDirectory(Path.Combine(Root, "reminders"));
        return new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public string StoreText() => File.ReadAllText(StoreFile);

    /// <summary>The stored items, each as <c>field=value</c> pairs of its string, number and boolean fields.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Items()
    {
        using var document = JsonDocument.Parse(StoreText());
        return [.. document.RootElement.GetProperty("items").EnumerateArray().Select(item =>
            (IReadOnlyDictionary<string, string>)item.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.Ordinal))];
    }

    public void WriteStore(string json)
    {
        Directory.CreateDirectory(Path.Combine(Root, "reminders"));
        File.WriteAllText(StoreFile, json);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
