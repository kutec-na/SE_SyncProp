using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SolidEdgeCommunity;

using SeApplication = SolidEdgeFramework.Application;
using SeDocument = SolidEdgeFramework.SolidEdgeDocument;

namespace SE_SyncProp.Tests;

/// <summary>
/// Testet jede Eigenschaft der CSV einzeln gegen ein laufendes Solid Edge:
///   1. Originale im Testordner sichern (erster Lauf) bzw. aus der Sicherung wiederherstellen (jeder weitere Lauf)
///   2. je Dokumenttyp: Kopie des Originals anlegen, beide öffnen
///   3. je Eigenschaft: Wert im Original ändern → mit der Logik des Makros auf die Kopie übertragen → Wert in der Kopie prüfen
///   4. beide speichern, schließen, neu öffnen und erneut vergleichen (bleibt der Wert in der Datei?)
///   5. Ergebnisspalten und "einschließen" in die CSV schreiben, Statistik als Markdown
///
/// Aufruf: SE_SyncProp.Tests [--dir &lt;testordner&gt;] [--csv &lt;eigenschaftsliste&gt;] [--filter &lt;regex auf API_Name/Beschreibung&gt;]
///                           [--kinds PAR,PSM,ASM,DFT] [--include-only] [--no-csv]
/// Standard: Testdokumente in test\, Eigenschaftsliste SE_Dateieinstellungen.csv im Projektverzeichnis.
/// </summary>
internal static class PropertyTest
{
    private const string BackupFolder = "_backup";
    private const string CopySuffix = "_Kopie";
    private static readonly string[] DocExtensions = [".par", ".psm", ".asm", ".dft", ".cfg"];

    // Ergebnis-Spalten in der CSV
    private const string ColTested = "Getestet";
    private const string ColInitial = "Ausgangswert";
    private const string ColSet = "Gesetzter Wert";
    private const string ColCopy = "Wert Kopie";
    private const string ColReopen = "Wert Kopie nach Neuöffnen";
    private const string ColResult = "Ergebnis";
    private const string ColNote = "Bemerkung";
    private const string ColInclude = PropertyCatalog.IncludeColumn;
    private static string ColResultKind(DocKind k) => "Ergebnis " + SeDoc.Short(k);

    public const string Ok = "OK", Error = "Fehler", NotTestable = "nicht testbar";

    /// <summary>Testergebnis einer Eigenschaft für einen Dokumenttyp.</summary>
    private sealed class Result
    {
        public DocKind Kind;
        public string Initial = string.Empty, Set = string.Empty, Copy = string.Empty, Reopen = string.Empty;
        public string Status = NotTestable;
        public string Note = string.Empty;
        public bool Global; // Wert hängt nicht an der Datei
        public object? PreSaveOrig, PreSaveCopy;
    }

    private static readonly StringBuilder Log = new();

    private static void Out(string s)
    {
        Console.WriteLine(s);
        Log.AppendLine(s);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string projectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\.."));
        string dir = Path.Combine(projectDir, "test");
        string csvPath = Path.Combine(projectDir, "SE_Dateieinstellungen.csv");
        string? filter = null;
        var kinds = new List<DocKind> { DocKind.Part, DocKind.SheetMetal, DocKind.Assembly, DocKind.Draft };
        bool includeOnly = false, writeCsv = true;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--dir": dir = Path.GetFullPath(args[++i]); break;
                case "--csv": csvPath = Path.GetFullPath(args[++i]); break;
                case "--filter": filter = args[++i]; break;
                case "--kinds":
                    kinds = args[++i].Split(',').Select(s => s.Trim().ToUpperInvariant() switch
                    {
                        "PAR" => DocKind.Part, "PSM" => DocKind.SheetMetal, "ASM" => DocKind.Assembly, "DFT" => DocKind.Draft,
                        _ => throw new ArgumentException(s),
                    }).ToList();
                    break;
                case "--include-only": includeOnly = true; break;
                case "--no-csv": writeCsv = false; break;
                default: Console.Error.WriteLine("Unbekanntes Argument: " + args[i]); return 1;
            }
        }

        Lang.Load("DE");
        var catalog = PropertyCatalog.Load(csvPath);
        var rx = filter is null ? null : new Regex(filter, RegexOptions.IgnoreCase);
        bool Selected(PropertyDef p) =>
            (rx is null || rx.IsMatch(p.ApiName) || rx.IsMatch(p.Description) || rx.IsMatch(p.Category)) && (!includeOnly || p.Include != false);

        OleMessageFilter.Register();
        var results = new Dictionary<int, List<Result>>(); // Zeile → Ergebnisse je Typ
        var sw = Stopwatch.StartNew();
        try
        {
            var app = SolidEdgeUtils.Connect(true, true);
            app.DisplayAlerts = false;
            CloseTestDocuments(app, dir);
            BackupOrRestore(dir);
            EnsureSheetMetal(app, dir);

            foreach (var kind in kinds)
            {
                var original = FindOriginal(dir, kind);
                if (original is null) { Out($"== {SeDoc.Short(kind)}: kein Testdokument – übersprungen"); continue; }
                var rows = catalog.All.Where(p => p.AppliesTo(kind) && Selected(p)).ToList();
                if (rows.Count == 0) continue;
                Out($"== {SeDoc.Short(kind)}: {Path.GetFileName(original)} – {rows.Count} Eigenschaft(en)");
                foreach (var (row, r) in TestKind(app, kind, original, rows))
                {
                    if (!results.TryGetValue(row.Line, out var list)) results[row.Line] = list = new();
                    list.Add(r);
                }
            }
            CloseTestDocuments(app, dir);
            BackupOrRestore(dir); // Originale für den nächsten Lauf wiederherstellen
            app.DisplayAlerts = true;
        }
        catch (Exception ex)
        {
            Out("ABBRUCH: " + ex);
        }
        finally
        {
            OleMessageFilter.Unregister();
        }
        Out($"Dauer: {sw.Elapsed:hh\\:mm\\:ss}");

        if (writeCsv && results.Count > 0)
        {
            WriteCsv(csvPath, catalog, results);
            var stats = Statistics(csvPath);
            File.WriteAllText(Path.Combine(dir, "SE_SyncProp_Statistik.md"), stats, new UTF8Encoding(false));
            Console.WriteLine(stats);
        }
        File.WriteAllText(Path.Combine(dir, BackupFolder, "Testlauf.log"), Log.ToString(), new UTF8Encoding(true));
        return 0;
    }

    // ------------------------------------------------------------------ Test je Dokumenttyp

    private static IEnumerable<(PropertyDef, Result)> TestKind(SeApplication app, DocKind kind, string originalPath, List<PropertyDef> rows)
    {
        string copyPath = Path.Combine(Path.GetDirectoryName(originalPath)!,
            Path.GetFileNameWithoutExtension(originalPath) + CopySuffix + Path.GetExtension(originalPath));
        File.Copy(originalPath, copyPath, true);
        File.SetAttributes(copyPath, FileAttributes.Normal);

        var orig = Open(app, originalPath, kind);
        var copy = Open(app, copyPath, kind);
        var list = new List<(PropertyDef Def, Accessor Acc, Result R)>();

        foreach (var def in rows)
        {
            var acc = Accessor.Create(def);
            var r = new Result { Kind = kind };
            list.Add((def, acc, r));
            TestOne(acc, orig, copy, r);
            Out($"  {r.Status,-13} {def.Category} / {def.Description}: {Short(r.Initial)} → {Short(r.Set)} ⇒ {Short(r.Copy)}{(r.Note.Length > 0 ? "  [" + r.Note + "]" : string.Empty)}");
        }

        // Stand vor dem Speichern merken, speichern, schließen, neu öffnen, vergleichen
        foreach (var (_, acc, r) in list)
        {
            r.PreSaveOrig = TryRead(acc, orig);
            r.PreSaveCopy = TryRead(acc, copy);
        }
        foreach (var d in new[] { orig, copy })
        {
            try { d.Doc.Save(); } catch (Exception ex) { Out($"  Speichern {d.Name}: {ex.Message}"); }
            try { d.Doc.Close(false); } catch (Exception ex) { Out($"  Schließen {d.Name}: {ex.Message}"); }
        }
        orig = Open(app, originalPath, kind);
        copy = Open(app, copyPath, kind);
        int changed = 0;
        foreach (var (def, acc, r) in list)
        {
            if (r.Status != Ok) continue;
            var o = TryRead(acc, orig);
            var c = TryRead(acc, copy);
            r.Reopen = Value.Format(c);
            if (!Value.Equal(o, c))
            {
                r.Status = Error;
                r.Note = Join(r.Note, $"nach Speichern/Neuöffnen abweichend (Original {Short(Value.Format(o))}, Kopie {Short(Value.Format(c))})");
            }
            else if (!Value.Equal(r.PreSaveCopy, c) && !Value.Equal(r.PreSaveOrig, o))
            {
                r.Status = Error;
                r.Note = Join(r.Note, $"Wert wird nicht in der Datei gespeichert (vor dem Speichern {Short(Value.Format(r.PreSaveCopy))}, danach {Short(Value.Format(c))})");
            }
            else continue;
            changed++;
            Out($"  {r.Status,-13} {def.Category} / {def.Description}: {r.Note}");
        }
        Out($"  Neuöffnen: {changed} Abweichung(en)");
        try { orig.Doc.Close(false); } catch { }
        try { copy.Doc.Close(false); } catch { }

        return list.Select(x => (x.Def, x.R));
    }

    private static void TestOne(Accessor acc, SeDoc orig, SeDoc copy, Result r)
    {
        object? initial;
        orig.Activate();
        try { initial = acc.Read(orig); r.Initial = Value.Format(initial); }
        catch (Exception ex)
        {
            r.Status = acc.NotSupported is not null ? NotTestable : Error;
            r.Note = acc.NotSupported ?? "Lesen nicht möglich: " + ex.Message;
            return;
        }
        if (acc.NotSupported is { } reason)
        {
            r.Status = NotTestable;
            r.Note = reason;
            return;
        }

        object? copyBefore = TryRead(acc, copy);
        bool modified;
        object? before, after;
        string? note;
        orig.Activate();
        try { modified = acc.TryModify(orig, out before, out after, out note); }
        catch (Exception ex) { modified = false; after = initial; note = ex.Message; }
        r.Set = Value.Format(after);

        if (!modified)
        {
            // Übertragung trotzdem ausführen: darf keinen Fehler werfen
            try { acc.Sync(orig, copy); }
            catch (Exception ex) { r.Status = Error; r.Note = Join("Wert im Original nicht änderbar" + (note is null ? string.Empty : $" ({note})"), "Übertragung: " + ex.Message); return; }
            r.Copy = Value.Format(TryRead(acc, copy));
            r.Status = NotTestable;
            r.Note = "Wert im Original nicht änderbar" + (note is null ? string.Empty : $" ({note})");
            return;
        }

        // Hängt der Wert an der Datei? Ändert sich die (noch nicht synchronisierte) Kopie mit, ist er global.
        var copyNow = TryRead(acc, copy);
        if (!Value.Equal(copyBefore, after) && Value.Equal(copyNow, after))
        {
            r.Global = true;
            r.Copy = Value.Format(copyNow);
            r.Status = NotTestable;
            r.Note = "Wert ist nicht dateigebunden (Kopie änderte sich ohne Übertragung mit)";
            return;
        }

        try
        {
            if (acc.NeedsSavedSource) orig.Doc.Save();
            acc.Sync(orig, copy);
        }
        catch (Exception ex)
        {
            r.Copy = Value.Format(TryRead(acc, copy));
            r.Status = Error;
            r.Note = "Übertragung: " + ex.Message;
            return;
        }
        var copyAfter = TryRead(acc, copy);
        var origNow = TryRead(acc, orig);
        r.Copy = Value.Format(copyAfter);
        if (Value.Equal(copyAfter, origNow)) r.Status = Ok;
        else
        {
            r.Status = Error;
            r.Note = $"Wert kommt in der Kopie nicht an (Original {Short(Value.Format(origNow))})";
        }
    }

    private static object? TryRead(Accessor acc, SeDoc d)
    {
        try
        {
            if (!d.IsActive) d.Activate(); // Einstellungen wirken oft nur auf das aktive Dokument
            return acc.Read(d);
        }
        catch (Exception ex) { return "<Fehler: " + ex.Message + ">"; }
    }

    // ------------------------------------------------------------------ Dateien

    private static SeDoc Open(SeApplication app, string path, DocKind kind)
    {
        var d = Com.Call(app.Documents, "Open", path) as SeDocument ?? throw new InvalidOperationException("Öffnen fehlgeschlagen: " + path);
        var doc = new SeDoc(app, d, kind) { OpenedByMacro = true };
        doc.Activate();
        return doc;
    }

    private static string? FindOriginal(string dir, DocKind kind)
    {
        var preferred = kind switch
        {
            DocKind.Part => "KTN_261114K1000_Klotz mit Loch.par",
            DocKind.Assembly => "KTN_261114K1001_Turm mit Loch.asm",
            DocKind.Draft => "KTN_261114K1000_Klotz mit Loch_INT.dft",
            DocKind.SheetMetal => "SyncTest_Blech.psm",
            _ => string.Empty,
        };
        var p = Path.Combine(dir, preferred);
        if (File.Exists(p)) return p;
        return Directory.EnumerateFiles(dir, "*" + SeDoc.Extension(kind))
            .FirstOrDefault(f => !Path.GetFileNameWithoutExtension(f).EndsWith(CopySuffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Erster Lauf: Testdokumente nach _backup sichern. Jeder weitere: aus _backup wiederherstellen, Kopien löschen.</summary>
    private static void BackupOrRestore(string dir)
    {
        var backup = Path.Combine(dir, BackupFolder);
        foreach (var f in Directory.EnumerateFiles(dir).Where(f => Path.GetFileNameWithoutExtension(f).EndsWith(CopySuffix, StringComparison.OrdinalIgnoreCase)))
            File.Delete(f);
        if (!Directory.Exists(backup))
        {
            Directory.CreateDirectory(backup);
            foreach (var f in Directory.EnumerateFiles(dir))
                File.Copy(f, Path.Combine(backup, Path.GetFileName(f)));
            Out($"Originale gesichert nach {backup}");
            return;
        }
        int n = 0;
        foreach (var f in Directory.EnumerateFiles(backup).Where(f => DocExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())))
        {
            var dest = Path.Combine(dir, Path.GetFileName(f));
            if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
            File.Copy(f, dest, true);
            n++;
        }
        Out($"{n} Testdokument(e) aus {backup} wiederhergestellt");
    }

    /// <summary>Für Blechteile gibt es keine Testdatei: einmalig ein leeres Blechteil aus der Standardvorlage anlegen (wird mitgesichert).</summary>
    private static void EnsureSheetMetal(SeApplication app, string dir)
    {
        var path = Path.Combine(dir, "SyncTest_Blech.psm");
        if (File.Exists(path)) return;
        try
        {
            var d = (SeDocument)Com.Call(app.Documents, "Add", "SolidEdge.SheetMetalDocument")!;
            Com.Call(d, "SaveAs", path);
            d.Close(false);
            File.Copy(path, Path.Combine(dir, BackupFolder, Path.GetFileName(path)), true);
            Out("Blechteil angelegt: " + path);
        }
        catch (Exception ex) { Out("Blechteil konnte nicht angelegt werden: " + ex.Message); }
    }

    /// <summary>Im Testordner geöffnete Dokumente ohne Speichern schließen (andere Dokumente bleiben unberührt).</summary>
    private static void CloseTestDocuments(SeApplication app, string dir)
    {
        foreach (var d in Com.Items(app.Documents).OfType<SeDocument>().ToList())
        {
            string fn;
            try { fn = d.FullName; } catch { continue; }
            if (fn.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                try { d.Close(false); } catch { }
        }
    }

    // ------------------------------------------------------------------ CSV und Statistik

    /// <summary>Riskante Eigenschaften, die unabhängig vom Ergebnis nicht empfohlen werden.</summary>
    private static readonly Dictionary<string, string> ExcludeAlways = new(StringComparer.Ordinal)
    {
        ["PartDocument.ModelingMode"] = "schaltet zwischen synchroner und sequentieller Modellierung um – verändert das Modell",
        ["AssemblyDocument.WeldmentAssembly"] = "wandelt die Baugruppe in eine Schweißbaugruppe um",
        ["AssemblyDocument.ActiveConfiguration"] = "Konfiguration ist modellspezifisch (Namen unterscheiden sich je Baugruppe)",
        ["AssemblyDocument.ActivateSimplifiedAssembly"] = "Arbeitszustand der Baugruppe, keine Vorgabe",
        ["AssemblyDocument.HidePreviousLevel"] = "Arbeitszustand der Baugruppe, keine Vorgabe",
        ["Window.View.ViewStyle.BackgroundImageFile"] = "Pfad zu einer Bilddatei – wird mit der Ansichtsformatvorlage übertragen",
        ["DraftDocument.Sheets.Item(i).SheetSetup.SheetSizeOption"] = "Blattformat gehört zur einzelnen Zeichnung (Ansichten passen sonst nicht aufs Blatt)",
        ["DraftDocument.Sheets.Item(i).SheetSetup.SheetWidth"] = "Blattformat gehört zur einzelnen Zeichnung",
        ["DraftDocument.Sheets.Item(i).SheetSetup.SheetHeight"] = "Blattformat gehört zur einzelnen Zeichnung",
        ["DraftDocument.Sheets.Item(i).Background"] = "Hintergrundblatt passt zum Blattformat der einzelnen Zeichnung",
        ["DraftDocument.Sheets.Item(i).SheetSetup.ScaleOption"] = "Maßstab gehört zur einzelnen Zeichnung",
    };

    private static void WriteCsv(string path, PropertyCatalog catalog, Dictionary<int, List<Result>> results)
    {
        var raw = File.ReadAllBytes(path);
        bool bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
        var table = CsvTable.Parse(Encoding.UTF8.GetString(raw));
        var kinds = new[] { DocKind.Part, DocKind.SheetMetal, DocKind.Assembly, DocKind.Draft };
        int cTested = table.EnsureColumn(ColTested), cInit = table.EnsureColumn(ColInitial), cSet = table.EnsureColumn(ColSet),
            cCopy = table.EnsureColumn(ColCopy), cReopen = table.EnsureColumn(ColReopen), cRes = table.EnsureColumn(ColResult);
        var cKind = kinds.ToDictionary(k => k, k => table.EnsureColumn(ColResultKind(k)));
        int cNote = table.EnsureColumn(ColNote), cInc = table.EnsureColumn(ColInclude);
        var defs = catalog.All.ToDictionary(d => d.Line);

        for (int i = 0; i < table.Rows.Count; i++)
        {
            int line = i + 2;
            var row = table.Rows[i];
            if (!defs.TryGetValue(line, out var def)) continue;

            if (!results.TryGetValue(line, out var res))
            {
                // nicht getestet (gefiltert oder für keinen Typ zutreffend) → nur Empfehlung für nicht anwendbare Zeilen
                if (def.IsGlobal || !kinds.Any(def.AppliesTo))
                {
                    CsvTable.Set(row, cRes, NotTestable);
                    CsvTable.Set(row, cNote, PropertyCatalog.IsGlobalCategory(def.Category) ? "global (Registry/Benutzerprofil) – nicht dateigebunden, im Dialog ausgeblendet"
                                                         : "nur Schweißbaugruppe (.pwd) – Dokumenttyp wird nicht unterstützt");
                    CsvTable.Set(row, cInc, "0");
                }
                continue;
            }
            string Combine(Func<Result, string> f) => res.Count == 1 ? Clip(f(res[0])) : string.Join(" | ", res.Select(r => $"{SeDoc.Short(r.Kind)}: {Clip(f(r), 80)}"));
            CsvTable.Set(row, cTested, string.Join(", ", res.Select(r => SeDoc.Short(r.Kind))));
            CsvTable.Set(row, cInit, Combine(r => r.Initial));
            CsvTable.Set(row, cSet, Combine(r => r.Set));
            CsvTable.Set(row, cCopy, Combine(r => r.Copy));
            CsvTable.Set(row, cReopen, Combine(r => r.Reopen));
            foreach (var k in kinds) CsvTable.Set(row, cKind[k], res.FirstOrDefault(r => r.Kind == k)?.Status ?? string.Empty);
            string overall = res.Any(r => r.Status == Error) ? Error : res.Any(r => r.Status == Ok) ? Ok : NotTestable;
            CsvTable.Set(row, cRes, overall);

            var (include, why) = Recommend(def, res, overall);
            var notes = res.Where(r => r.Note.Length > 0).Select(r => res.Count == 1 ? r.Note : $"{SeDoc.Short(r.Kind)}: {r.Note}");
            CsvTable.Set(row, cNote, Clip(Join(string.Join(" | ", notes), "Empfehlung: " + why), 600));
            CsvTable.Set(row, cInc, include);
        }

        var text = table.Write();
        File.WriteAllText(path, text, new UTF8Encoding(bom));
        Out($"CSV geschrieben: {path}");
    }

    private static (string Include, string Why) Recommend(PropertyDef def, List<Result> res, string overall)
    {
        if (ExcludeAlways.TryGetValue(def.ApiName, out var risky)) return ("0", risky);
        if (res.Any(r => r.Global)) return ("0", "nicht dateigebunden – Übertragung wirkt global");
        if (overall == Error) return ("0", "Übertragung fehlerhaft");
        if (overall == Ok)
            return res.All(r => r.Status == Ok)
                ? ("1", "Übertragung geprüft")
                : ("1", "Übertragung geprüft (" + string.Join(", ", res.Where(r => r.Status == Ok).Select(r => SeDoc.Short(r.Kind))) + "), übrige Typen nicht testbar");
        if (res.Any(r => r.Note.StartsWith("Übertragung nicht implementiert") || r.Note.Contains("nicht übertragbar") || r.Note.Contains("schreibgeschützt") || r.Note.Contains("nicht importieren")))
            return ("0", "nicht übertragbar");
        if (res.Any(r => r.Note.StartsWith("Lesen nicht möglich") || r.Note.Contains("Typbibliothek")))
            return ("0", "per API nicht zugänglich");
        return ("0", "nicht verifizierbar (Wert ließ sich im Test nicht ändern)");
    }

    /// <summary>Statistik je Kategorie und Dokumenttyp aus der fertigen CSV.</summary>
    private static string Statistics(string csvPath)
    {
        var table = CsvTable.Parse(File.ReadAllText(csvPath, Encoding.UTF8));
        var kinds = new[] { DocKind.Part, DocKind.SheetMetal, DocKind.Assembly, DocKind.Draft };
        int cCat = table.Header.IndexOf("Kategorie"), cInc = table.Header.IndexOf(ColInclude);
        var cKind = kinds.ToDictionary(k => k, k => table.Header.IndexOf(ColResultKind(k)));
        var sb = new StringBuilder();
        sb.AppendLine("# SE_SyncProp – Statistik der Eigenschaftstests");
        sb.AppendLine();
        sb.AppendLine($"Stand: {DateTime.Now:dd.MM.yyyy HH:mm} · Quelle: `SE_Dateieinstellungen.csv`, Spalten „Ergebnis PAR/PSM/ASM/DFT“");
        sb.AppendLine();
        sb.AppendLine("| Kategorie | Typ | OK | Fehler | nicht testbar | Summe | empfohlen (einschließen = 1) |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|");
        int tOk = 0, tErr = 0, tNt = 0;
        foreach (var cat in table.Rows.Select(r => r[cCat]).Distinct())
        {
            var rows = table.Rows.Where(r => r[cCat] == cat).ToList();
            foreach (var k in kinds)
            {
                var st = rows.Select(r => cKind[k] < r.Count ? r[cKind[k]] : string.Empty).Where(s => s.Length > 0).ToList();
                if (st.Count == 0) continue;
                int ok = st.Count(s => s == Ok), err = st.Count(s => s == Error), nt = st.Count(s => s == NotTestable);
                int inc = rows.Count(r => cKind[k] < r.Count && r[cKind[k]].Length > 0 && cInc < r.Count && r[cInc] == "1");
                tOk += ok; tErr += err; tNt += nt;
                sb.AppendLine($"| {cat} | {SeDoc.Short(k)} | {ok} | {err} | {nt} | {st.Count} | {inc} |");
            }
        }
        sb.AppendLine($"| **Summe** | | **{tOk}** | **{tErr}** | **{tNt}** | **{tOk + tErr + tNt}** | |");
        return sb.ToString();
    }

    private static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + "; " + b;
    private static string Short(string s) => Clip(s, 60);
    private static string Clip(string s, int max = 200)
    {
        s = s.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' '); // Stilnamen enthalten teils Zeilenumbrüche
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }
}
