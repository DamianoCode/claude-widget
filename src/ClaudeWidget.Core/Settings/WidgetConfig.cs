using System.Text.Json.Serialization;
using ClaudeWidget.Core.Limits;

namespace ClaudeWidget.Core.Settings;

/// <summary>
/// widget-config.json: pozycja, krawędź i rozmiar okna, dźwięki, powiadomienia i pozostałe ustawienia.
/// Pisze go widżet (menu, okno ustawień), ale da się go też poprawić ręcznie — widżet wczytuje
/// zmiany na bieżąco. Brak wpisu = wartość domyślna; wartości spoza zakresu przycina się przy odczycie.
/// </summary>
public sealed record WidgetConfig
{
    public const int DefaultVolume = 100;
    public const int DefaultSoundRepeatSeconds = 15;
    public const string DefaultHotkey = "Ctrl+Alt+K";
    public const int MinOpacity = 30;
    public const int DefaultAwayMinutes = 10;

    public double? Left { get; init; }

    public double? Top { get; init; }

    public string? Size { get; init; }

    /// <summary>Strój Peta: classic, portfolio, christmas albo pixel (pierwsza, pikselowa wersja).</summary>
    public string? PetSkin { get; init; }

    [JsonIgnore] public string PetSkinKey => PetSkins.Normalize(PetSkin);

    /// <summary>Krawędź, do której przyklejony jest widżet: left, right, top, bottom; brak = swobodnie.</summary>
    public string? Dock { get; init; }

    /// <summary>Środek wyspy wzdłuż górnej albo dolnej krawędzi (jednostki WPF).</summary>
    public double? DockAnchor { get; init; }

    /// <summary>Dźwięk, gdy sesja czeka albo ma nowy wynik; brak wpisu = włączone.</summary>
    public bool? Sounds { get; init; }

    /// <summary>Powiadomienie Windows w tych samych chwilach; brak wpisu = włączone.</summary>
    public bool? Notifications { get; init; }

    /// <summary>Dźwięk „czeka”: <c>builtin</c>, <c>none</c> albo ścieżka do pliku WAV/MP3 (<see cref="AlertSounds"/>).</summary>
    public string? SoundWaiting { get; init; }

    /// <summary>Dźwięk „nowy wynik” — jak <see cref="SoundWaiting"/>.</summary>
    public string? SoundDone { get; init; }

    /// <summary>Głośność dźwięków w procentach (0–100).</summary>
    public int? Volume { get; init; }

    /// <summary>Do kiedy (ms od epoki) dźwięki i powiadomienia milczą.</summary>
    public long? MutedUntil { get; init; }

    /// <summary>Najwyżej jeden dźwięk na tyle sekund dla jednej sesji i rodzaju; 0 = bez limitu.</summary>
    public int? SoundRepeatSeconds { get; init; }

    /// <summary>Globalny skrót do sesji, która czeka najdłużej, np. <c>Ctrl+Alt+K</c>; pusty = wyłączony.</summary>
    public string? Hotkey { get; init; }

    /// <summary>Chowanie widżetu, gdy na jego monitorze działa coś na pełnym ekranie; brak wpisu = włączone.</summary>
    public bool? HideOnFullscreen { get; init; }

    /// <summary>Krycie karty widżetu w procentach (30–100); pod kursorem zawsze pełne.</summary>
    public int? Opacity { get; init; }

    /// <summary>Paski limitów: <c>used</c> (ile zużyto, domyślnie) albo <c>left</c> (ile zostało).</summary>
    public string? LimitDisplay { get; init; }

    /// <summary>Odpowiadanie czatom Orca z panelu; brak wpisu = włączone.</summary>
    public bool? Replies { get; init; }

    /// <summary>Klik w czat z nowym wynikiem: <c>reply</c> (rozwija odpowiedź, domyślnie) albo <c>open</c> (otwiera Orkę).</summary>
    public string? ReplyClick { get; init; }

    /// <summary>Czym wysyła się odpowiedź: <c>enter</c> (domyślnie) albo <c>ctrlEnter</c>.</summary>
    public string? ReplySend { get; init; }

    /// <summary>Odpowiadanie z panelu na pytania Claude (AskUserQuestion); brak wpisu = włączone.</summary>
    public bool? Questions { get; init; }

    /// <summary>Podpowiedzi nad polem odpowiedzi; klik wpisuje tekst. Brak wpisu = domyślne, pusta lista = żadnych.</summary>
    public List<string>? ReplyHints { get; init; }

    [JsonIgnore] public bool QuestionsOn => Questions ?? true;

    [JsonIgnore] public IReadOnlyList<string> ReplyHintTexts => ReplyHints is null ? ReplyOptions.DefaultHints : ReplyOptions.CleanHints(ReplyHints);

    /// <summary>Karta „Co mnie ominęło” po powrocie do komputera; brak wpisu = włączona.</summary>
    public bool? AwaySummary { get; init; }

    /// <summary>Po ilu minutach bez myszy i klawiatury uznać, że Cię nie ma; 0 = tylko po zablokowaniu albo uśpieniu.</summary>
    public int? AwayMinutes { get; init; }

    [JsonIgnore] public bool AwaySummaryOn => AwaySummary ?? true;

    [JsonIgnore] public int? AwayIdleMinutes => (AwayMinutes ?? DefaultAwayMinutes) is > 0 and var minutes ? Math.Min(minutes, 24 * 60) : null;

    [JsonIgnore] public bool RepliesOn => Replies ?? true;

    [JsonIgnore] public bool ClickOpensReply => RepliesOn && !ReplyOptions.Is(ReplyClick, ReplyOptions.Open);

    [JsonIgnore] public bool SendsWithCtrlEnter => ReplyOptions.Is(ReplySend, ReplyOptions.CtrlEnter);

    [JsonIgnore] public LimitDisplayMode LimitMode => Limits.LimitDisplay.Parse(LimitDisplay);

    [JsonIgnore] public DockEdge DockEdge => Docking.Parse(Dock);

    [JsonIgnore] public bool SoundsOn => Sounds ?? true;

    [JsonIgnore] public bool NotificationsOn => Notifications ?? true;

    [JsonIgnore] public int VolumePercent => Math.Clamp(Volume ?? DefaultVolume, 0, 100);

    [JsonIgnore] public long SoundRepeatMs => Math.Clamp(SoundRepeatSeconds ?? DefaultSoundRepeatSeconds, 0, 3600) * 1000L;

    [JsonIgnore] public string HotkeyText => Hotkey ?? DefaultHotkey;

    [JsonIgnore] public bool HidesOnFullscreen => HideOnFullscreen ?? true;

    [JsonIgnore] public int OpacityPercent => Math.Clamp(Opacity ?? 100, MinOpacity, 100);

    public bool IsMuted(long nowMs) => MutedUntil is long until && until > nowMs;

    /// <summary>Czy różni je najwyżej położenie i rozmiar okna.</summary>
    public bool SameSettings(WidgetConfig other) =>
        WithoutPlacement() with { ReplyHints = null } == other.WithoutPlacement() with { ReplyHints = null }
        && ReplyHintTexts.SequenceEqual(other.ReplyHintTexts);

    /// <summary>Te same ustawienia bez położenia i rozmiaru okna — do porównania po ręcznej zmianie pliku.</summary>
    public WidgetConfig WithoutPlacement() => this with { Left = null, Top = null, Size = null, Dock = null, DockAnchor = null };
}

/// <summary>Wartości ustawień odpowiadania; nieznana znaczy to samo co domyślna.</summary>
public static class ReplyOptions
{
    public const string Reply = "reply";
    public const string Open = "open";
    public const string Enter = "enter";
    public const string CtrlEnter = "ctrlEnter";

    public const int MaxHints = 5;

    /// <summary>Spacja na końcu zostaje: po „Tak, ” pisze się dalej.</summary>
    public static readonly IReadOnlyList<string> DefaultHints = ["Tak, ", "Scal", "Zrób commit i PR"];

    public static List<string> CleanHints(IEnumerable<string?> hints) =>
        hints.OfType<string>().Select(hint => hint.ReplaceLineEndings("").TrimStart()).Where(hint => hint.Trim().Length > 0).Distinct().Take(MaxHints).ToList();

    internal static bool Is(string? value, string option) => string.Equals(value?.Trim(), option, StringComparison.OrdinalIgnoreCase);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WidgetConfig))]
public sealed partial class WidgetConfigJson : JsonSerializerContext;

public static class WidgetConfigStore
{
    // Plik poprawia się też ręcznie, więc polskie litery zostają literami zamiast \uXXXX.
    private static readonly WidgetConfigJson Readable = new(new System.Text.Json.JsonSerializerOptions(WidgetConfigJson.Default.Options)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>Ustawienia albo null, gdy pliku nie ma, jest zajęty albo nie jest poprawnym JSON-em.</summary>
    public static WidgetConfig? Read(string path) => JsonStore.Read(path, WidgetConfigJson.Default.WidgetConfig);

    public static void Write(string path, WidgetConfig config) => JsonStore.Write(path, config, Readable.WidgetConfig);
}
