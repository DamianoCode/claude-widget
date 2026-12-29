namespace ClaudeWidget.Core.Ide;

/// <summary>
/// Których czatów Orca już nie zna. <c>orca agent list</c> podaje też czaty dawno skończone, więc brak
/// na liście znaczy, że czat usunięto i nie ma jak do niego wrócić. Świeżo otwarty czat może trafić na
/// listę z opóźnieniem, dlatego brak musi się potwierdzić w kolejnych odczytach.
/// </summary>
public sealed class OrcaPresence
{
    public const long ConfirmMs = 25_000;

    private readonly Dictionary<string, long> _absentSince = [];

    /// <summary>Czaty nieobecne na liście co najmniej <see cref="ConfirmMs"/>.</summary>
    public IReadOnlySet<string> Missing { get; private set; } = new HashSet<string>();

    /// <summary>
    /// Kolejny udany odczyt listy. Nieudanego się nie podaje: wyłączona Orca nie znaczy, że czatów nie ma.
    /// </summary>
    public void Update(IReadOnlySet<string> listed, IEnumerable<string> sessions, long nowMs)
    {
        var current = sessions.ToHashSet(StringComparer.Ordinal);
        foreach (var id in _absentSince.Keys.Where(id => !current.Contains(id) || listed.Contains(id)).ToList()) _absentSince.Remove(id);
        foreach (var id in current)
        {
            if (!listed.Contains(id)) _absentSince.TryAdd(id, nowMs);
        }
        Missing = _absentSince.Where(entry => nowMs - entry.Value >= ConfirmMs).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
    }
}
