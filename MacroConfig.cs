using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SE_SyncProp;

/// <summary>Richtung der Synchronisation.</summary>
public enum SyncDirection
{
    /// <summary>Aktives Dokument ist das Ziel, die Eigenschaften kommen aus einer gewählten Datei.</summary>
    ActiveIsTarget,
    /// <summary>Aktives Dokument ist die Quelle, die Eigenschaften gehen an die gewählten Ziele.</summary>
    ActiveIsSource,
}

/// <summary>Ziele, wenn das aktive Dokument die Quelle ist.</summary>
public enum TargetMode
{
    /// <summary>alle geöffneten Dokumente gleichen Typs</summary>
    OpenDocuments,
    /// <summary>alle Dokumente gleichen Typs in einem Ordner</summary>
    Folder,
    /// <summary>Mehrfachauswahl von Dateien</summary>
    Files,
}

/// <summary>Gemeinsame JSON-Optionen für Einstellungen und Konfiguration.</summary>
internal static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Umlaute lesbar speichern
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Liest <paramref name="path"/>; fehlt die Datei, wird sie mit Standardwerten angelegt.</summary>
    public static T Load<T>(string path, out string? error) where T : new()
    {
        error = null;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
            var fresh = new T();
            Save(path, fresh);
            return fresh;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return new T();
        }
    }

    /// <summary>Speichert; gibt bei Fehler (z. B. keine Schreibrechte) den Text der Ausnahme zurück.</summary>
    public static string? Save<T>(string path, T value)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(value, Options));
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}

/// <summary>
/// Einstellungen des Makros (vom Anwender bearbeitet, vom Makro nur gelesen).
/// Liegen als <c>SE_SyncProp.settings.json</c> im Verzeichnis der EXE; fehlt die Datei, wird sie mit Standardwerten angelegt.
/// </summary>
public sealed class MacroSettings
{
    public const string FileName = "SE_SyncProp.settings.json";
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    /// <summary>Sprache = Gruppe in SE_SyncProp.lang.json ("DE", "EN", …); unbekannt → Englisch.</summary>
    public string Language { get; set; } = "DE";

    /// <summary>Liste der Kategorien und Eigenschaften (CSV, absolut oder relativ zur EXE).</summary>
    public string PropertyFile { get; set; } = "SE_Dateieinstellungen.csv";

    /// <summary>Eigenschaften mit "einschließen" = 0 in der CSV überspringen.</summary>
    public bool RespectIncludeColumn { get; set; } = true;

    /// <summary>Protokoll jedes Laufs in SE_SyncProp.log neben der EXE schreiben.</summary>
    public bool WriteLogFile { get; set; } = true;

    [JsonIgnore] public string? LoadError { get; private set; }

    [JsonIgnore]
    public string PropertyFilePath =>
        Path.IsPathRooted(PropertyFile) ? PropertyFile : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, PropertyFile));

    public static MacroSettings Load()
    {
        var s = Json.Load<MacroSettings>(FilePath, out var error);
        s.LoadError = error;
        if (string.IsNullOrWhiteSpace(s.Language)) s.Language = "EN";
        if (string.IsNullOrWhiteSpace(s.PropertyFile)) s.PropertyFile = new MacroSettings().PropertyFile;
        return s;
    }
}

/// <summary>Gespeicherte Auswahl von Kategorien/Eigenschaften: abgewählte Eigenschaften je Dokumenttyp
/// (neue Eigenschaften der CSV sind damit automatisch ausgewählt).</summary>
public sealed class SelectionSet
{
    /// <summary>Abgewählte Eigenschaften (Schlüssel "Kategorie|API-Name") je Dokumenttyp.</summary>
    public Dictionary<DocKind, List<string>> Excluded { get; set; } = new();

    /// <summary>Zusatzfunktionen für Zeichnungen (null = beim Laden des Sets unverändert lassen).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DraftOptions? Draft { get; set; }

    public SelectionSet Clone() => new() { Excluded = Excluded.ToDictionary(e => e.Key, e => e.Value.ToList()), Draft = Draft?.Clone() };
}

/// <summary>Zusatzfunktionen für Zeichnungen (Hintergrundblätter, Blöcke, Zeichnungsansichten).</summary>
public sealed class DraftOptions
{
    /// <summary>Alle Hintergrundblätter der Quelle in das Ziel kopieren (gleichnamige werden ersetzt).</summary>
    public bool Backgrounds { get; set; }
    /// <summary>Hintergrundblätter des Ziels, die nicht aus der Quelle kommen, löschen.</summary>
    public bool BackgroundsPurge { get; set; }
    /// <summary>In den Hintergrundblättern referenzierte Blöcke mit gleichem Namen ersetzen.</summary>
    public bool BackgroundsReplaceBlocks { get; set; } = true;
    /// <summary>Alle Blöcke der Quelle in das Ziel kopieren.</summary>
    public bool Blocks { get; set; }
    /// <summary>Blöcke des Ziels, die nicht aus der Quelle kommen, löschen.</summary>
    public bool BlocksPurge { get; set; }
    /// <summary>Blöcke mit gleichem Namen ersetzen (sonst nur fehlende übernehmen).</summary>
    public bool BlocksReplace { get; set; }
    /// <summary>Zeichnungsansichten auf die übertragenen Zeichnungsansicht-Vorgaben zurücksetzen (manuell geänderte bleiben).</summary>
    public bool SyncDrawingViews { get; set; }

    [JsonIgnore] public bool Any => Backgrounds || Blocks || SyncDrawingViews;

    public DraftOptions Clone() => (DraftOptions)MemberwiseClone();
}

/// <summary>
/// Zuletzt verwendete Dialogeinstellungen. Liegen als <c>SE_SyncProp.config.json</c> im Verzeichnis der EXE
/// und werden nach jedem Lauf mit Dialog aktualisiert.
/// </summary>
public sealed class MacroConfig
{
    public const string FileName = "SE_SyncProp.config.json";
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    /// <summary>Name des Auswahlsets mit der zuletzt verwendeten Auswahl (immer vorhanden; Anzeige über die Sprachdatei).</summary>
    public const string LastSelection = "@Letzte Auswahl";

    public SyncDirection Direction { get; set; } = SyncDirection.ActiveIsTarget;
    public TargetMode TargetMode { get; set; } = TargetMode.OpenDocuments;

    /// <summary>Zuletzt gewählte Quelldatei je Dokumenttyp des aktiven Dokuments (Richtung „aktives Dokument ist Ziel“).</summary>
    public Dictionary<DocKind, string> SourceFiles { get; set; } = new();

    /// <summary>Zuletzt gewählter Zielordner.</summary>
    public string? TargetFolder { get; set; }

    /// <summary>Unterordner einbeziehen, wenn die Ziele aus einem Ordner kommen.</summary>
    public bool IncludeSubfolders { get; set; } = false;

    /// <summary>Zuletzt gewählte Zieldateien je Dokumenttyp.</summary>
    public Dictionary<DocKind, List<string>> TargetFiles { get; set; } = new();

    /// <summary>Auswahlsets (Name → Auswahl); <see cref="LastSelection"/> wird nach jedem Lauf aktualisiert.</summary>
    public Dictionary<string, SelectionSet> SelectionSets { get; set; } = new();

    /// <summary>Zusatzfunktionen für Zeichnungen (zuletzt verwendet).</summary>
    public DraftOptions Draft { get; set; } = new();

    /// <summary>Zusammenfassung am Ende anzeigen (zuletzt verwendet). Bei Problemen wird sie immer angezeigt.</summary>
    public bool ShowResult { get; set; } = true;

    /// <summary>Veraltet (bis 1.0): abgewählte Kategorien je Dokumenttyp; wird beim Laden in „Letzte Auswahl“ übernommen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<DocKind, List<string>>? ExcludedCategories { get; set; }

    [JsonIgnore] public string? LoadError { get; private set; }

    /// <summary>Auswahlset „Letzte Auswahl“ (wird bei Bedarf angelegt).</summary>
    [JsonIgnore]
    public SelectionSet Last
    {
        get
        {
            if (!SelectionSets.TryGetValue(LastSelection, out var s)) SelectionSets[LastSelection] = s = new SelectionSet();
            return s;
        }
    }

    public static MacroConfig Load()
    {
        var c = Json.Load<MacroConfig>(FilePath, out var error);
        c.LoadError = error;
        c.SourceFiles ??= new();
        c.TargetFiles ??= new();
        c.SelectionSets ??= new();
        c.Draft ??= new();
        foreach (var k in c.SelectionSets.Keys.ToList()) c.SelectionSets[k] ??= new();
        foreach (var set in c.SelectionSets.Values) set.Excluded ??= new();
        _ = c.Last;
        return c;
    }

    /// <summary>Alte Kategorie-Abwahl (bis 1.0) in „Letzte Auswahl“ übernehmen.</summary>
    public void MigrateLegacy(PropertyCatalog catalog)
    {
        if (ExcludedCategories is null) return;
        foreach (var (kind, cats) in ExcludedCategories)
            if (!Last.Excluded.ContainsKey(kind))
                Last.Excluded[kind] = catalog.KeysOf(kind, cats ?? new(), respectInclude: false).ToList();
        ExcludedCategories = null;
    }

    public string? Save() => Json.Save(FilePath, this);
}
