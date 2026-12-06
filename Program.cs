using System.Text;
using SolidEdgeCommunity;

using SeApplication = SolidEdgeFramework.Application;
using SeDocument = SolidEdgeFramework.SolidEdgeDocument;

namespace SE_SyncProp;

/// <summary>
/// Solid Edge Makro: Dateieinstellungen zwischen Dokumenten gleichen Typs synchronisieren.
///
/// Aufruf ohne Argumente (z. B. als Makro aus Solid Edge) zeigt den Dialog.
/// Optionale Argumente (für Tests / Stapelbetrieb):
///   --doc &lt;pfad&gt;            bereits geöffnetes Dokument statt des aktiven verwenden
///   --from &lt;datei&gt;          aktives Dokument ist Ziel, Eigenschaften aus dieser Datei
///   --to-open               aktives Dokument ist Quelle, Ziele = alle geöffneten Dokumente gleichen Typs
///   --to-folder &lt;ordner&gt;    … Ziele = alle Dokumente gleichen Typs im Ordner (--subfolders: mit Unterordnern)
///   --to-files &lt;a;b;…&gt;     … Ziele = diese Dateien
///   --categories &lt;a;b;…&gt;   Kategorien (Name aus der CSV oder Anzeigename), Standard: „Letzte Auswahl“
///   --set &lt;name&gt;            gespeichertes Auswahlset verwenden
///   --all-properties        auch Eigenschaften mit "einschließen" = 0
///   --backgrounds [--bg-purge] [--bg-keep-blocks]   Zeichnung: Hintergrundblätter übertragen
///   --blocks [--blocks-purge] [--blocks-replace]    Zeichnung: Blöcke übertragen
///   --sync-views            Zeichnung: Zeichnungsansichten auf die neuen Vorgaben setzen
///   --no-dialog             ohne Dialog, Ausgabe auf stdout
///   --list                  nur Kategorien und Eigenschaften des aktiven Dokuments ausgeben
/// Exit-Code: 0 OK, 1 Fehler, 2 abgebrochen, 3 mit Fehlern bei einzelnen Eigenschaften/Dateien.
/// </summary>
internal static class Program
{
    private static string Title => Lang.L("App.Title");
    public static string LogPath => Path.Combine(AppContext.BaseDirectory, "SE_SyncProp.log");

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var settings = MacroSettings.Load();
        Lang.Load(settings.Language);
        var cfg = MacroConfig.Load();
        Options opt;
        try { opt = Options.Parse(args); }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        if (opt.NoDialog || opt.List)
            try { Console.OutputEncoding = Encoding.UTF8; } catch { } // Umlaute in der Konsole

        OleMessageFilter.Register();
        IWin32Window? owner = null;
        try
        {
            SeApplication app;
            try { app = SolidEdgeUtils.Connect(false); }
            catch { throw new InvalidOperationException(Lang.T("Err.SolidEdgeNotRunning")); }
            owner = new Win32Window(app.hWnd);
            return Run(app, settings, cfg, opt, owner);
        }
        catch (Exception ex)
        {
            Report(opt, owner, Lang.T("Err.Prefix", ex.Message), MessageBoxIcon.Error);
            return 1;
        }
        finally
        {
            OleMessageFilter.Unregister();
        }
    }

    private static int Run(SeApplication app, MacroSettings settings, MacroConfig cfg, Options opt, IWin32Window owner)
    {
        var active = GetActive(app, opt.DocPath);
        var catalog = PropertyCatalog.Load(settings.PropertyFilePath);
        cfg.MigrateLegacy(catalog);
        bool respectInclude = settings.RespectIncludeColumn && !opt.AllProperties;
        var tree = catalog.Tree(active.Kind, respectInclude);
        if (tree.Count == 0) throw new InvalidOperationException(Lang.T("Err.NoCategories", Lang.L("Kind." + active.Kind)));

        if (opt.List)
        {
            Console.WriteLine($"{active.Name} ({active.Kind}), Liste: {catalog.Source}, Sprache: {Lang.Current}");
            foreach (var (key, rows) in tree)
            {
                Console.WriteLine($"  [{PropertyCatalog.DisplayName(key)}] ({rows.Count})");
                foreach (var acc in SyncEngine.Prepare(rows))
                    Console.WriteLine($"    {acc.GetType().Name,-24} {acc.Def.Description}{(acc.NotSupported is { } r ? "  – " + r : string.Empty)}");
            }
            return 0;
        }

        var engine = new SyncEngine(app, settings);
        engine.OpenDocumentsLike(active, out int openOthers);
        int openSame = engine.OpenDocumentsLike(active, out _).Count;

        SyncDirection direction;
        TargetMode mode;
        string? source = null, folder = null;
        bool subfolders, showResult = true;
        List<string> files;
        IReadOnlyList<PropertyDef> selected;
        var draftOptions = new DraftOptions();

        if (opt.NoDialog)
        {
            if (opt.From is not null) { direction = SyncDirection.ActiveIsTarget; mode = cfg.TargetMode; source = opt.From; }
            else if (opt.ToFolder is not null) { direction = SyncDirection.ActiveIsSource; mode = TargetMode.Folder; folder = opt.ToFolder; }
            else if (opt.ToFiles is not null) { direction = SyncDirection.ActiveIsSource; mode = TargetMode.Files; }
            else if (opt.ToOpen) { direction = SyncDirection.ActiveIsSource; mode = TargetMode.OpenDocuments; }
            else throw new ArgumentException(Lang.T("Err.NoDirection"));
            subfolders = opt.Subfolders;
            files = opt.ToFiles ?? new();
            var all = tree.SelectMany(t => t.Rows).ToList();
            if (opt.Categories is not null)
            {
                var keys = ResolveCategories(opt.Categories, tree.Select(t => t.Key).ToList()).ToHashSet(StringComparer.Ordinal);
                selected = all.Where(p => keys.Contains(p.CategoryKey)).ToList();
            }
            else
            {
                SelectionSet set = cfg.Last;
                if (opt.Set is not null)
                {
                    var name = cfg.SelectionSets.Keys.FirstOrDefault(k => string.Equals(k, opt.Set, StringComparison.OrdinalIgnoreCase))
                               ?? throw new ArgumentException(Lang.T("Err.UnknownSet", opt.Set));
                    set = cfg.SelectionSets[name];
                }
                var excluded = (set.Excluded.GetValueOrDefault(active.Kind) ?? new()).ToHashSet(StringComparer.Ordinal);
                selected = all.Where(p => !excluded.Contains(p.Key)).ToList();
            }
            // Übernehmen aus einem anderen 3D-Typ: nur gemeinsame Einstellungen
            if (source is not null && SeDoc.KindOf(source) is { } sk && sk != active.Kind && DocKinds.CanPull(sk, active.Kind))
                selected = selected.Where(p => p.AppliesTo(sk)).ToList();
            draftOptions = new DraftOptions
            {
                Backgrounds = opt.Backgrounds, BackgroundsPurge = opt.BackgroundsPurge, BackgroundsReplaceBlocks = !opt.BackgroundsKeepBlocks,
                Blocks = opt.Blocks, BlocksPurge = opt.BlocksPurge, BlocksReplace = opt.BlocksReplace,
                SyncDrawingViews = opt.SyncViews,
            };
        }
        else
        {
            using var dlg = new SyncDialog(active.Name, active.FullName, active.Kind, tree, cfg, openSame, openOthers);
            if (dlg.ShowDialog(owner) != DialogResult.OK) return 2;
            direction = dlg.Direction; mode = dlg.TargetMode;
            source = dlg.SourcePath; folder = dlg.Folder; subfolders = dlg.IncludeSubfolders; files = dlg.Files.ToList();
            selected = dlg.SelectedProperties;
            showResult = dlg.ShowResult;
            if (active.Kind == DocKind.Draft) { draftOptions = dlg.DraftOptions; cfg.Draft = dlg.DraftChecks; }

            cfg.Direction = direction;
            cfg.TargetMode = mode;
            if (source.Length > 0) cfg.SourceFiles[active.Kind] = source;
            if (folder.Length > 0) cfg.TargetFolder = folder;
            cfg.IncludeSubfolders = subfolders;
            cfg.TargetFiles[active.Kind] = files;
            cfg.Last.Excluded[active.Kind] = dlg.ExcludedKeys.ToList();
            cfg.ShowResult = showResult;
        }
        engine.Draft = active.Kind == DocKind.Draft ? draftOptions : new DraftOptions();

        var accessors = SyncEngine.Prepare(selected);
        var head = new List<string>();
        bool problems = false; // Warnungen/Fehler → Zusammenfassung immer zeigen
        if (settings.LoadError is not null) { head.Add(Lang.T("Err.SettingsLoad", settings.LoadError)); problems = true; }
        if (cfg.LoadError is not null) { head.Add(Lang.T("Err.ConfigLoad", cfg.LoadError)); problems = true; }
        if (Lang.LoadError is not null) { head.Add(Lang.LoadError); problems = true; }

        SyncSummary summary;
        using (new WaitCursor())
        {
            if (direction == SyncDirection.ActiveIsTarget)
            {
                head.Add(Lang.T("Log.HeadPull", Path.GetFileName(source), active.Name));
                summary = engine.PullInto(active, source!, accessors);
            }
            else if (mode == TargetMode.OpenDocuments)
            {
                head.Add(Lang.T("Log.HeadPushOpen", active.Name));
                summary = engine.PushToOpen(active, accessors);
            }
            else
            {
                List<string> targets;
                if (mode == TargetMode.Folder)
                {
                    targets = SyncEngine.FilesInFolder(folder!, active.Kind, subfolders, out int others);
                    targets.RemoveAll(f => string.Equals(f, active.FullName, StringComparison.OrdinalIgnoreCase)); // Quelle selbst
                    head.Add(Lang.T("Log.HeadPushFolder", active.Name, folder, targets.Count));
                    if (others > 0) head.Add(Lang.T("Log.SkippedFolderOtherType", others));
                }
                else
                {
                    targets = files;
                    head.Add(Lang.T("Log.HeadPushFiles", active.Name, files.Count));
                }
                summary = engine.PushFrom(active, targets, accessors);
            }
        }

        int unsupported = accessors.Count(a => a.NotSupported is not null);
        head.Add(Lang.T("Log.Categories", selected.Select(p => p.CategoryKey).Distinct().Count(), accessors.Count, unsupported));
        var extras = engine.Draft;
        if (extras.Any)
            head.Add(Lang.T("Log.Extras", string.Join(", ", new[]
            {
                extras.Backgrounds ? Lang.L("Dialog.Backgrounds") : null,
                extras.Blocks ? Lang.L("Dialog.Blocks") : null,
                extras.SyncDrawingViews ? Lang.L("Dialog.SyncViews") : null,
            }.OfType<string>())));
        var text = new StringBuilder();
        foreach (var l in head) text.AppendLine(l);
        text.AppendLine();
        foreach (var l in summary.Log) text.AppendLine(l);
        text.AppendLine();
        text.AppendLine(Lang.T("Log.Summary", summary.Documents, summary.DocumentsFailed, summary.DocumentsSkipped, summary.PropertiesOk, summary.PropertiesFailed));
        if (summary.DocumentsUnsaved > 0) text.AppendLine(Lang.T("Log.UnsavedHint", summary.DocumentsUnsaved));
        if (unsupported > 0)
        {
            text.AppendLine();
            text.AppendLine(Lang.T("Log.UnsupportedHead"));
            foreach (var a in accessors.Where(a => a.NotSupported is not null))
                text.AppendLine($"  {a.Def.Description}: {a.NotSupported}");
        }

        if (settings.WriteLogFile)
        {
            try { File.WriteAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{text}", Encoding.UTF8); }
            catch (Exception ex) { text.AppendLine(Lang.T("Err.LogWrite", ex.Message)); problems = true; }
        }
        if (!opt.NoDialog && cfg.Save() is { } saveError) { text.AppendLine(Lang.T("Err.ConfigSave", saveError)); problems = true; }

        bool failed = summary.DocumentsFailed > 0 || summary.PropertiesFailed > 0;
        if (opt.NoDialog) Console.Write(text.ToString());
        else if (showResult || problems || failed)
        {
            using var result = new ResultForm(Title, text.ToString());
            result.ShowDialog(owner);
        }
        return failed ? 3 : 0;
    }

    private static List<string> ResolveCategories(IEnumerable<string> wanted, IReadOnlyList<string> available)
    {
        var list = new List<string>();
        foreach (var w in wanted)
        {
            var hit = available.FirstOrDefault(k => k.Equals(w, StringComparison.OrdinalIgnoreCase)
                                                    || PropertyCatalog.DisplayName(k).Equals(w, StringComparison.OrdinalIgnoreCase))
                      ?? throw new ArgumentException(Lang.T("Err.UnknownCategory", w));
            list.Add(hit);
        }
        return list;
    }

    private static SeDoc GetActive(SeApplication app, string? path)
    {
        SeDocument? doc = null;
        if (path is not null)
        {
            var full = Path.GetFullPath(path);
            doc = Com.Items(app.Documents).OfType<SeDocument>().FirstOrDefault(d => string.Equals(d.FullName, full, StringComparison.OrdinalIgnoreCase))
                  ?? throw new InvalidOperationException(Lang.T("Err.DocNotOpen", path));
            new SeDoc(app, doc, DocKind.Part).Activate();
        }
        else if (app.Documents.Count > 0)
        {
            doc = app.ActiveDocument as SeDocument;
        }
        if (doc is null) throw new InvalidOperationException(Lang.T("Err.NoActiveDocument"));
        var kind = SeDoc.KindOf(doc) ?? throw new InvalidOperationException(Lang.T("Err.UnsupportedType", new SeDoc(app, doc, DocKind.Part).Name));
        return new SeDoc(app, doc, kind);
    }

    private static void Report(Options opt, IWin32Window? owner, string message, MessageBoxIcon icon)
    {
        if (opt.NoDialog || opt.List) Console.WriteLine(message);
        else if (owner is not null) MessageBox.Show(owner, message, Title, MessageBoxButtons.OK, icon);
        else MessageBox.Show(message, Title, MessageBoxButtons.OK, icon);
    }

    private sealed class Win32Window(int handle) : IWin32Window
    {
        public IntPtr Handle { get; } = new(handle);
    }

    private sealed class WaitCursor : IDisposable
    {
        private readonly Cursor _old = Cursor.Current ?? Cursors.Default;
        public WaitCursor() => Cursor.Current = Cursors.WaitCursor;
        public void Dispose() => Cursor.Current = _old;
    }

    private sealed class Options
    {
        public string? DocPath, From, ToFolder;
        public string? Set;
        public List<string>? ToFiles, Categories;
        public bool ToOpen, Subfolders, NoDialog, List, AllProperties;
        public bool Backgrounds, BackgroundsPurge, BackgroundsKeepBlocks, Blocks, BlocksPurge, BlocksReplace, SyncViews;

        public static Options Parse(string[] args)
        {
            var o = new Options();
            static List<string> Split(string s) => s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i]! : throw new ArgumentException(Lang.T("Err.MissingValue", args[i]));
                switch (args[i].ToLowerInvariant())
                {
                    case "--doc": o.DocPath = Next(); break;
                    case "--from": o.From = Next(); break;
                    case "--to-open": o.ToOpen = true; break;
                    case "--to-folder": o.ToFolder = Next(); break;
                    case "--to-files": o.ToFiles = Split(Next()); break;
                    case "--subfolders": o.Subfolders = true; break;
                    case "--categories": o.Categories = Split(Next()); break;
                    case "--all-properties": o.AllProperties = true; break;
                    case "--set": o.Set = Next(); break;
                    case "--backgrounds": o.Backgrounds = true; break;
                    case "--bg-purge": o.BackgroundsPurge = true; break;
                    case "--bg-keep-blocks": o.BackgroundsKeepBlocks = true; break;
                    case "--blocks": o.Blocks = true; break;
                    case "--blocks-purge": o.BlocksPurge = true; break;
                    case "--blocks-replace": o.BlocksReplace = true; break;
                    case "--sync-views": o.SyncViews = true; break;
                    case "--no-dialog": o.NoDialog = true; break;
                    case "--list": o.List = true; break;
                    default: throw new ArgumentException(Lang.T("Err.UnknownArgument", args[i]));
                }
            }
            return o;
        }
    }
}
