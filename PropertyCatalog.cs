using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace SE_SyncProp;

/// <summary>Dokumenttyp. Synchronisiert wird zwischen Dokumenten gleichen Typs; beim Übernehmen in ein 3D-Dokument
/// auch aus einem anderen 3D-Typ (dann nur die gemeinsamen Einstellungen).</summary>
public enum DocKind { Part, SheetMetal, Assembly, Draft }

public static class DocKinds
{
    public static bool Is3D(this DocKind k) => k != DocKind.Draft;

    /// <summary>Dürfen Einstellungen von <paramref name="source"/> nach <paramref name="target"/> übernommen werden?</summary>
    public static bool CanPull(DocKind source, DocKind target) => source == target || (source.Is3D() && target.Is3D());
}

/// <summary>Eine Zeile der Eigenschaftsliste (SE_Dateieinstellungen.csv).</summary>
public sealed class PropertyDef
{
    public required string ApiName { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public int TestLevel { get; init; }
    public bool PartOrSheetMetal { get; init; }
    public bool Assembly { get; init; }
    public bool Draft { get; init; }
    /// <summary>Spalte "einschließen": true/false, null = leer (gilt als eingeschlossen).</summary>
    public bool? Include { get; init; }
    /// <summary>Zeilennummer in der CSV (1 = Kopfzeile).</summary>
    public int Line { get; init; }

    /// <summary>Kontext der physikalischen Eigenschaften ("Einzelteil: Phys. Eigenschaften" → Part …), sonst null.</summary>
    public DocKind? PhysicalContext => PropertyCatalog.PhysicalContext(Category);
    public bool IsPhysical => PropertyCatalog.IsPhysicalCategory(Category);
    public bool IsGlobal => PropertyCatalog.IsGlobalCategory(Category) || !(PartOrSheetMetal || Assembly || Draft);

    /// <summary>Kategorie, wie sie im Dialog geführt wird (Schlüssel für Auswahl und Konfiguration).</summary>
    public string CategoryKey => IsPhysical ? PropertyCatalog.PhysicalKey : Category;

    /// <summary>Schlüssel der Eigenschaft für Auswahl und Auswahlsets (Kategorie|API-Name).</summary>
    public string Key => CategoryKey + "|" + ApiName;

    /// <summary>Gilt die Eigenschaft für beide Typen (Übernehmen zwischen Einzelteil, Blechteil und Baugruppe)?</summary>
    public bool IsShared(DocKind source, DocKind target) => AppliesTo(source) && AppliesTo(target);

    public bool AppliesTo(DocKind kind)
    {
        if (IsGlobal) return false;
        bool column = kind switch
        {
            DocKind.Part or DocKind.SheetMetal => PartOrSheetMetal,
            DocKind.Assembly => Assembly,
            DocKind.Draft => Draft,
            _ => false,
        };
        if (!column) return false;
        // physikalische Eigenschaften: nur die des passenden Kontexts (Einzelteil ↔ Blechteil ↔ Baugruppe)
        if (IsPhysical) return PhysicalContext == kind;
        // klassengebundene API (z. B. SheetMetalDocument.…) nur beim passenden Typ
        if (ApiName.StartsWith("SheetMetalDocument.", StringComparison.Ordinal)) return kind == DocKind.SheetMetal;
        if (ApiName.StartsWith("PartDocument.", StringComparison.Ordinal)) return kind is DocKind.Part or DocKind.SheetMetal;
        if (ApiName.StartsWith("AssemblyDocument.", StringComparison.Ordinal)) return kind == DocKind.Assembly;
        if (ApiName.StartsWith("DraftDocument.", StringComparison.Ordinal)) return kind == DocKind.Draft;
        if (ApiName.StartsWith("WeldmentDocument.", StringComparison.Ordinal)) return false;
        return true;
    }

    public override string ToString() => $"{Category} / {Description} ({ApiName})";
}

/// <summary>
/// Eigenschaftsliste aus der CSV (Trennzeichen ";", UTF-8). Erforderliche Spalten:
/// API_Name, Kategorie, Beschreibung, PAR_PSM, ASM, DFT; optional Testlevel und "einschließen".
/// </summary>
public sealed class PropertyCatalog
{
    public const string EmbeddedName = "SE_Dateieinstellungen.csv";
    /// <summary>Schlüssel der zusammengefassten Kategorie "Physikalische Eigenschaften".</summary>
    public const string PhysicalKey = "@Physical";
    public const string IncludeColumn = "einschließen";

    private static readonly Regex PhysicalRegex = new(@"^\s*(?<ctx>[^:]+):\s*Phys\.?\s*Eigenschaften\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public IReadOnlyList<PropertyDef> All { get; }
    /// <summary>Quelle der Liste (Dateipfad oder "eingebettet").</summary>
    public string Source { get; }

    private PropertyCatalog(IReadOnlyList<PropertyDef> all, string source)
    {
        All = all;
        Source = source;
    }

    public static bool IsPhysicalCategory(string category) => PhysicalRegex.IsMatch(category);

    public static bool IsGlobalCategory(string category) =>
        category.TrimStart().StartsWith("Global", StringComparison.OrdinalIgnoreCase);

    public static DocKind? PhysicalContext(string category)
    {
        var m = PhysicalRegex.Match(category);
        if (!m.Success) return null;
        var ctx = m.Groups["ctx"].Value.Trim().ToLowerInvariant();
        if (ctx.StartsWith("einzelteil") || ctx.StartsWith("teil") || ctx.StartsWith("part")) return DocKind.Part;
        if (ctx.StartsWith("blech") || ctx.StartsWith("sheet")) return DocKind.SheetMetal;
        if (ctx.Contains("baugruppe") || ctx.Contains("assembly")) return DocKind.Assembly; // auch Schweißbaugruppe
        return null;
    }

    /// <summary>Lädt die CSV; fehlt sie, wird die eingebettete Fassung verwendet.</summary>
    public static PropertyCatalog Load(string path)
    {
        if (File.Exists(path))
            return Parse(File.ReadAllText(path, Encoding.UTF8), path);
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedName)
            ?? throw new FileNotFoundException(path);
        using var r = new StreamReader(s, Encoding.UTF8);
        return Parse(r.ReadToEnd(), "(eingebettet)");
    }

    public static PropertyCatalog Parse(string text, string source)
    {
        var table = CsvTable.Parse(text);
        int Col(string name, bool required = true)
        {
            int i = table.Header.FindIndex(h => h.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
            if (i < 0 && required) throw new InvalidDataException($"{source}: Spalte \"{name}\" fehlt.");
            return i;
        }
        int cApi = Col("API_Name"), cCat = Col("Kategorie"), cDesc = Col("Beschreibung"), cLevel = Col("Testlevel", false);
        int cPar = Col("PAR_PSM"), cAsm = Col("ASM"), cDft = Col("DFT"), cInc = Col(IncludeColumn, false);

        var list = new List<PropertyDef>();
        for (int r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            string Cell(int c) => c >= 0 && c < row.Count ? row[c].Trim() : string.Empty;
            if (Cell(cApi).Length == 0) continue;
            list.Add(new PropertyDef
            {
                ApiName = Cell(cApi),
                Category = Cell(cCat),
                Description = Cell(cDesc),
                TestLevel = int.TryParse(Cell(cLevel), out var lv) ? lv : -1,
                PartOrSheetMetal = Flag(Cell(cPar)) == true,
                Assembly = Flag(Cell(cAsm)) == true,
                Draft = Flag(Cell(cDft)) == true,
                Include = Flag(Cell(cInc)),
                Line = r + 2,
            });
        }
        return new PropertyCatalog(list, source);
    }

    /// <summary>"1", "ja", "x", "true" → true; "0", "nein", "false" → false; sonst null.</summary>
    public static bool? Flag(string s) => s.Trim().ToLowerInvariant() switch
    {
        "1" or "ja" or "j" or "x" or "true" or "yes" or "y" or "wahr" => true,
        "0" or "nein" or "n" or "false" or "no" or "falsch" or "-" => false,
        _ => null,
    };

    /// <summary>Kategorien (Schlüssel) für den Dokumenttyp in der Reihenfolge der CSV.</summary>
    public IReadOnlyList<string> CategoriesFor(DocKind kind, bool respectInclude) =>
        RowsFor(kind, respectInclude).Select(p => p.CategoryKey).Distinct().ToList();

    /// <summary>Alle Eigenschaften für den Dokumenttyp, optional ohne die mit "einschließen" = 0.</summary>
    public IEnumerable<PropertyDef> RowsFor(DocKind kind, bool respectInclude) =>
        All.Where(p => p.AppliesTo(kind) && (!respectInclude || p.Include != false));

    /// <summary>Kategorien des Dokumenttyps mit ihren Eigenschaften (Reihenfolge der CSV).</summary>
    public IReadOnlyList<(string Key, IReadOnlyList<PropertyDef> Rows)> Tree(DocKind kind, bool respectInclude) =>
        RowsFor(kind, respectInclude).GroupBy(p => p.CategoryKey)
            .Select(g => (g.Key, (IReadOnlyList<PropertyDef>)g.ToList())).ToList();

    /// <summary>Eigenschaften (Schlüssel) der gewählten Kategorien.</summary>
    public IReadOnlyList<string> KeysOf(DocKind kind, IEnumerable<string> categoryKeys, bool respectInclude) =>
        RowsFor(kind, categoryKeys, respectInclude).Select(p => p.Key).ToList();

    /// <summary>Eigenschaften der gewählten Kategorien für den Dokumenttyp.</summary>
    public IReadOnlyList<PropertyDef> RowsFor(DocKind kind, IEnumerable<string> categoryKeys, bool respectInclude)
    {
        var keys = new HashSet<string>(categoryKeys, StringComparer.Ordinal);
        return RowsFor(kind, respectInclude).Where(p => keys.Contains(p.CategoryKey)).ToList();
    }

    /// <summary>Anzeigename einer Kategorie: Übersetzung "Category.&lt;Name&gt;" aus der Sprachdatei, sonst Name aus der CSV.</summary>
    public static string DisplayName(string categoryKey)
    {
        var key = categoryKey == PhysicalKey ? "Category.Physical" : "Category." + categoryKey;
        var text = Lang.T(key);
        return text == key ? categoryKey : text;
    }
}

/// <summary>Einfache CSV-Tabelle mit ";" als Trennzeichen und Anführungszeichen nach RFC 4180.</summary>
public sealed class CsvTable
{
    public const char Separator = ';';
    public List<string> Header { get; } = new();
    public List<List<string>> Rows { get; } = new();

    public static CsvTable Parse(string text)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var records = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false, any = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(c);
                continue;
            }
            switch (c)
            {
                case '"' when cell.Length == 0: quoted = true; any = true; break;
                case Separator: row.Add(cell.ToString()); cell.Clear(); any = true; break;
                case '\r': break;
                case '\n':
                    row.Add(cell.ToString()); cell.Clear();
                    if (any || row.Count > 1 || row[0].Length > 0) records.Add(row);
                    row = new List<string>(); any = false;
                    break;
                default: cell.Append(c); any = true; break;
            }
        }
        if (any || cell.Length > 0) { row.Add(cell.ToString()); records.Add(row); }

        var t = new CsvTable();
        if (records.Count == 0) return t;
        t.Header.AddRange(records[0]);
        t.Rows.AddRange(records.Skip(1));
        return t;
    }

    public static string Escape(string s) =>
        s.IndexOfAny([Separator, '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    /// <summary>Text der Tabelle (CRLF, ohne BOM – die Kodierung legt der Aufrufer fest).</summary>
    public string Write()
    {
        var sb = new StringBuilder();
        void Line(IEnumerable<string> cells) => sb.Append(string.Join(Separator, cells.Select(Escape))).Append("\r\n");
        Line(Header);
        foreach (var r in Rows) Line(r);
        return sb.ToString();
    }

    /// <summary>Index der Spalte; fehlt sie, wird sie hinten angefügt.</summary>
    public int EnsureColumn(string name)
    {
        int i = Header.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) return i;
        Header.Add(name);
        return Header.Count - 1;
    }

    public static void Set(List<string> row, int col, string value)
    {
        while (row.Count <= col) row.Add(string.Empty);
        row[col] = value;
    }
}
