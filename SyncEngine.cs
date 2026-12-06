using SeApplication = SolidEdgeFramework.Application;
using SeDocument = SolidEdgeFramework.SolidEdgeDocument;

namespace SE_SyncProp;

/// <summary>Zusammenfassung eines Laufs.</summary>
public sealed class SyncSummary
{
    public int Documents, DocumentsFailed, DocumentsSkipped, DocumentsUnsaved, PropertiesOk, PropertiesFailed, PropertiesUnchanged;
    public List<string> Log { get; } = new();
    public void Add(string line) => Log.Add(line);
}

/// <summary>
/// Überträgt die Eigenschaften der gewählten Kategorien von einer Quelle auf ein oder mehrere Ziele gleichen Typs.
/// Fehler bei einzelnen Eigenschaften oder Dateien werden protokolliert, der Lauf geht weiter.
/// </summary>
public sealed class SyncEngine
{
    private readonly SeApplication _app;
    private readonly MacroSettings _settings;

    public SyncEngine(SeApplication app, MacroSettings settings)
    {
        _app = app;
        _settings = settings;
    }

    /// <summary>Zusatzfunktionen für Zeichnungen (nur wenn Quelle und Ziel Zeichnungen sind).</summary>
    public DraftOptions Draft { get; set; } = new();

    /// <summary>Zugriffe für die gewählten Kategorien in der Reihenfolge der CSV.</summary>
    public static IReadOnlyList<Accessor> Prepare(PropertyCatalog catalog, DocKind kind, IEnumerable<string> categoryKeys, bool respectInclude) =>
        catalog.RowsFor(kind, categoryKeys, respectInclude).Select(Accessor.Create).ToList();

    /// <summary>Zugriffe für einzeln gewählte Eigenschaften.</summary>
    public static IReadOnlyList<Accessor> Prepare(IEnumerable<PropertyDef> rows) => rows.Select(Accessor.Create).ToList();

    /// <summary>Alle Eigenschaften von <paramref name="source"/> nach <paramref name="target"/> übertragen.</summary>
    public (int Ok, int Failed, int Unsupported) SyncDocument(SeDoc source, SeDoc target, IReadOnlyList<Accessor> accessors, List<string> log)
    {
        int ok = 0, failed = 0, unsupported = 0;
        void Fail(Accessor acc, Exception ex)
        {
            failed++;
            log.Add("    " + Lang.T("Log.PropertyFailed", acc.Def.Description, ex.Message));
        }
        // 1. Quelle aktivieren und alle Werte lesen (viele Einstellungen gelten nur für das aktive Dokument)
        var captured = new List<(Accessor Acc, object? Value)>();
        if (!source.IsActive) source.Activate();
        foreach (var acc in accessors)
        {
            if (acc.NotSupported is not null) { unsupported++; continue; }
            try { captured.Add((acc, acc.Capture(source))); }
            catch (Exception ex) { Fail(acc, ex); }
        }
        // 2. Ziel aktivieren und schreiben
        if (!target.IsActive) target.Activate();
        foreach (var (acc, value) in captured)
        {
            try
            {
                acc.Apply(source, target, value);
                ok++;
            }
            catch (Exception ex) { Fail(acc, ex); }
        }
        return (ok, failed, unsupported);
    }

    /// <summary>Aktives Dokument ist Ziel: Eigenschaften aus <paramref name="sourcePath"/> übernehmen.</summary>
    public SyncSummary PullInto(SeDoc active, string sourcePath, IReadOnlyList<Accessor> accessors)
    {
        var summary = new SyncSummary();
        Guard(summary, () =>
        {
            var source = OpenOrFind(sourcePath, k => DocKinds.CanPull(k, active.Kind), summary);
            if (source is null) { summary.DocumentsSkipped++; return; }
            try
            {
                if (SeDoc.Same(source.Doc, active.Doc)) { summary.Add(Lang.T("Log.SameDocument", source.Name)); summary.DocumentsSkipped++; return; }
                WarnUnsaved(source, accessors, summary);
                if (source.Kind != active.Kind)
                    summary.Add(Lang.T("Log.CrossKind", Lang.L("Kind." + source.Kind), Lang.L("Kind." + active.Kind)));
                ProcessTarget(source, active, accessors, summary);
            }
            finally
            {
                if (source.OpenedByMacro) Close(source, save: false, summary);
            }
        }, active);
        return summary;
    }

    /// <summary>Aktives Dokument ist Quelle: Eigenschaften auf die Ziele übertragen.</summary>
    public SyncSummary PushFrom(SeDoc active, IEnumerable<string> targetPaths, IReadOnlyList<Accessor> accessors)
    {
        var summary = new SyncSummary();
        Guard(summary, () =>
        {
            WarnUnsaved(active, accessors, summary);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in targetPaths)
            {
                if (!seen.Add(Path.GetFullPath(path))) continue;
                if (string.Equals(Path.GetFullPath(path), active.FullName, StringComparison.OrdinalIgnoreCase)) continue; // Quelle selbst
                if (SeDoc.KindOf(path) != active.Kind)
                {
                    summary.Add(Lang.T("Log.SkippedType", Path.GetFileName(path)));
                    summary.DocumentsSkipped++;
                    continue;
                }
                SeDoc? target = null;
                try
                {
                    target = OpenOrFind(path, k => k == active.Kind, summary);
                    if (target is null) { summary.DocumentsSkipped++; continue; }
                    ProcessTarget(active, target, accessors, summary);
                }
                catch (Exception ex)
                {
                    summary.DocumentsFailed++;
                    summary.Add(Lang.T("Log.DocumentFailed", Path.GetFileName(path), ex.Message));
                }
                finally
                {
                    if (target is { OpenedByMacro: true }) Close(target, save: false, summary); // gespeichert wurde in ProcessTarget
                }
            }
        }, active);
        return summary;
    }

    /// <summary>Alle geöffneten Dokumente gleichen Typs außer der Quelle (auch ungespeicherte).</summary>
    public List<SeDoc> OpenDocumentsLike(SeDoc active, out int otherTypes)
    {
        var list = new List<SeDoc>();
        otherTypes = 0;
        foreach (SeDocument d in Com.Items(_app.Documents).OfType<SeDocument>())
        {
            if (SeDoc.Same(d, active.Doc)) continue;
            var kind = SeDoc.KindOf(d);
            if (kind == active.Kind) list.Add(new SeDoc(_app, d, kind.Value));
            else otherTypes++;
        }
        return list;
    }

    /// <summary>Aktives Dokument ist Quelle, Ziele sind bereits geöffnete Dokumente.</summary>
    public SyncSummary PushToOpen(SeDoc active, IReadOnlyList<Accessor> accessors)
    {
        var summary = new SyncSummary();
        Guard(summary, () =>
        {
            WarnUnsaved(active, accessors, summary);
            var targets = OpenDocumentsLike(active, out int others);
            if (others > 0) { summary.Add(Lang.T("Log.SkippedOpenOtherType", others)); summary.DocumentsSkipped += others; }
            if (targets.Count == 0) summary.Add(Lang.T("Log.NoTargets"));
            foreach (var t in targets)
            {
                try { ProcessTarget(active, t, accessors, summary); }
                catch (Exception ex)
                {
                    summary.DocumentsFailed++;
                    summary.Add(Lang.T("Log.DocumentFailed", t.Name, ex.Message));
                }
            }
        }, active);
        return summary;
    }

    /// <summary>Dateien gleichen Typs im Ordner (optional mit Unterordnern).</summary>
    public static List<string> FilesInFolder(string folder, DocKind kind, bool recursive, out int otherTypes)
    {
        var all = Directory.EnumerateFiles(folder, "*.*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Where(f => SeDoc.KindOf(f) is not null).ToList();
        var same = all.Where(f => SeDoc.KindOf(f) == kind).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        otherTypes = all.Count - same.Count;
        return same;
    }

    // ------------------------------------------------------------------ intern

    private void ProcessTarget(SeDoc source, SeDoc target, IReadOnlyList<Accessor> accessors, SyncSummary summary)
    {
        if (target.Doc.ReadOnly)
        {
            summary.Add(Lang.T("Log.ReadOnly", target.Name));
            summary.DocumentsSkipped++;
            return;
        }
        var lines = new List<string>();
        bool draft = target.Kind == DocKind.Draft && source.Kind == DocKind.Draft;
        bool syncViews = draft && Draft.SyncDrawingViews && accessors.Any(a => DraftExtras.IsViewDefault(a.Def));
        Dictionary<string, object?>? viewDefaultsBefore = null;
        if (syncViews)
        {
            if (!target.IsActive) target.Activate();
            viewDefaultsBefore = DraftExtras.ReadViewDefaults(target, accessors.Select(a => a.Def));
        }

        var (ok, failed, _) = SyncDocument(source, target, accessors, lines);

        if (draft && Draft.Any)
        {
            if (!target.IsActive) target.Activate();
            int f = 0;
            void Step(string what, Action action)
            {
                try { action(); }
                catch (Exception ex) { f++; lines.Add("    " + Lang.T("Log.StepFailed", what, ex.Message)); }
            }
            if (Draft.Backgrounds) Step(Lang.L("Dialog.Backgrounds"), () => DraftExtras.TransferBackgrounds(_app, source, target, Draft, lines, ref f));
            if (Draft.Blocks) Step(Lang.L("Dialog.Blocks"), () => DraftExtras.TransferBlocks(source, target, Draft, lines, ref f));
            if (syncViews) Step(Lang.L("Dialog.SyncViews"), () =>
                DraftExtras.SyncDrawingViews(target, viewDefaultsBefore!, DraftExtras.ReadViewDefaults(target, accessors.Select(a => a.Def)), lines, ref f));
            failed += f;
        }

        summary.PropertiesOk += ok;
        summary.PropertiesFailed += failed;
        // Nur vom Makro geöffnete (und danach wieder geschlossene) Ziele speichern. Bereits geöffnete Dokumente
        // bleiben ungespeichert, damit der Anwender das Ergebnis prüfen und durch Schließen ohne Speichern verwerfen kann.
        string saved;
        if (target.OpenedByMacro && !string.IsNullOrEmpty(target.FullName))
        {
            saved = " " + Lang.T("Log.SavedSuffix");
            try { target.Doc.Save(); }
            catch (Exception ex) { lines.Add("    " + Lang.T("Log.SaveFailed", ex.Message)); failed++; saved = string.Empty; }
        }
        else
        {
            saved = " " + Lang.T("Log.NotSavedSuffix");
            summary.DocumentsUnsaved++;
        }
        summary.Documents++;
        if (failed > 0) summary.DocumentsFailed++;
        summary.Add(Lang.T(failed == 0 ? "Log.DocumentOk" : "Log.DocumentPartial", target.Name, ok, failed) + saved);
        summary.Log.AddRange(lines);
    }

    private SeDoc? OpenOrFind(string path, Func<DocKind, bool> allowed, SyncSummary summary)
    {
        var full = Path.GetFullPath(path);
        foreach (SeDocument d in Com.Items(_app.Documents).OfType<SeDocument>())
        {
            string fn;
            try { fn = d.FullName; } catch { continue; }
            if (string.Equals(fn, full, StringComparison.OrdinalIgnoreCase))
            {
                var k = SeDoc.KindOf(d);
                if (k is null || !allowed(k.Value)) { summary.Add(Lang.T("Log.SkippedType", Path.GetFileName(full))); return null; }
                return new SeDoc(_app, d, k.Value);
            }
        }
        if (!File.Exists(full)) { summary.Add(Lang.T("Log.FileMissing", full)); return null; }
        if (SeDoc.KindOf(full) is not { } expected || !allowed(expected)) { summary.Add(Lang.T("Log.SkippedType", Path.GetFileName(full))); return null; }
        var opened = Com.Call(_app.Documents, "Open", full) as SeDocument
            ?? throw new InvalidOperationException(Lang.T("Err.OpenFailed", full));
        var kindOpened = SeDoc.KindOf(opened);
        var doc = new SeDoc(_app, opened, kindOpened ?? expected) { OpenedByMacro = true };
        if (kindOpened is null || !allowed(kindOpened.Value))
        {
            summary.Add(Lang.T("Log.SkippedType", Path.GetFileName(full)));
            Close(doc, save: false, summary);
            return null;
        }
        return doc;
    }

    private static void Close(SeDoc d, bool save, SyncSummary summary)
    {
        try { d.Doc.Close(save); }
        catch (Exception ex) { summary.Add("    " + Lang.T("Log.CloseFailed", d.Name, ex.Message)); }
    }

    private static void WarnUnsaved(SeDoc source, IReadOnlyList<Accessor> accessors, SyncSummary summary)
    {
        bool dirty;
        try { dirty = source.Doc.Dirty; } catch { dirty = false; }
        if (dirty && accessors.Any(a => a.NeedsSavedSource))
            summary.Add(Lang.T("Log.SourceDirty", source.Name));
    }

    /// <summary>Warnmeldungen von Solid Edge aus, danach aktives Dokument und Einstellung wiederherstellen.</summary>
    private void Guard(SyncSummary summary, Action action, SeDoc active)
    {
        bool alerts = true;
        try { alerts = _app.DisplayAlerts; _app.DisplayAlerts = false; } catch { }
        try { action(); }
        catch (Exception ex) { summary.Add(Lang.T("Err.Prefix", ex.Message)); summary.DocumentsFailed++; }
        finally
        {
            try { if (!active.IsActive) active.Activate(); } catch { }
            try { _app.DisplayAlerts = alerts; } catch { }
        }
    }
}
