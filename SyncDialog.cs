namespace SE_SyncProp;

/// <summary>
/// Dialog: oben Richtung und Quelle bzw. Ziele, darunter Kategorien und Einstellungen als Baum (bei Zeichnungen mit den
/// Zusatzfunktionen als rote Einträge in ihren Kategorien), Auswahlsets und „Ergebnisprotokoll anzeigen“.
/// </summary>
public sealed class SyncDialog : Form
{
    private readonly DocKind _kind;
    private readonly string _activePath;
    private readonly int _openCount;
    private readonly int _openOtherTypes;
    private readonly MacroConfig _cfg;
    private List<string> _files;
    private bool _loading;

    private readonly RadioButton _rbTarget = new() { Text = Lang.L("Dialog.ActiveIsTarget"), AutoSize = true, Margin = new Padding(3, 3, 3, 0) };
    private readonly RadioButton _rbSource = new() { Text = Lang.L("Dialog.ActiveIsSource"), AutoSize = true, Margin = new Padding(3, 10, 3, 0) };
    private readonly TextBox _txtSource = new() { Width = 420 };
    private readonly Button _btnSource = new() { Text = "…", Width = 32 };

    private readonly RadioButton _rbOpen = new() { AutoSize = true };
    private readonly RadioButton _rbFolder = new() { Text = Lang.L("Dialog.TargetFolder"), AutoSize = true };
    private readonly RadioButton _rbFiles = new() { Text = Lang.L("Dialog.TargetFiles"), AutoSize = true };
    private readonly TextBox _txtFolder = new() { Width = 300 };
    private readonly Button _btnFolder = new() { Text = "…", Width = 32 };
    private readonly CheckBox _chkSub = new() { Text = Lang.L("Dialog.Subfolders"), AutoSize = true };
    private readonly TextBox _txtFiles = new() { Width = 300, ReadOnly = true };
    private readonly Button _btnFiles = new() { Text = "…", Width = 32 };

    private readonly CategoryTree _tree = new() { Width = 560, Height = 300 };
    private readonly Button _btnSave = new() { Text = Lang.L("Dialog.SaveSet"), AutoSize = true, Enabled = false };
    private readonly ComboBox _cmbSet = new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Label _lblCount = new() { AutoSize = true, Margin = new Padding(12, 8, 0, 0), ForeColor = SystemColors.GrayText };

    private readonly CheckBox _chkResult = new() { Text = Lang.L("Dialog.ShowResult"), AutoSize = true };

    private readonly Label _lblWarn = new() { AutoSize = false, AutoEllipsis = true, ForeColor = Color.DarkRed, UseMnemonic = false };
    private readonly ToolTip _tip = new();

    // ---------- Ergebnis ----------
    public SyncDirection Direction => _rbSource.Checked ? SyncDirection.ActiveIsSource : SyncDirection.ActiveIsTarget;
    public TargetMode TargetMode => _rbFolder.Checked ? TargetMode.Folder : _rbFiles.Checked ? TargetMode.Files : TargetMode.OpenDocuments;
    public string SourcePath => _txtSource.Text.Trim().Trim('"');
    public string Folder => _txtFolder.Text.Trim().Trim('"');
    public bool IncludeSubfolders => _chkSub.Checked;
    public IReadOnlyList<string> Files => _files;
    /// <summary>Gewählte und übertragbare Eigenschaften (Reihenfolge der CSV).</summary>
    public IReadOnlyList<PropertyDef> SelectedProperties => _tree.Selected;
    /// <summary>Abgewählte Eigenschaften (für „Letzte Auswahl“).</summary>
    public IReadOnlyList<string> ExcludedKeys => _tree.ExcludedKeys;
    public bool ShowResult => _chkResult.Checked;

    /// <summary>Zusatzfunktionen für Zeichnungen, wie sie ausgeführt werden (nur gewählte und verfügbare).</summary>
    public DraftOptions DraftOptions => new()
    {
        Backgrounds = _tree.IsActive(FnBackgrounds),
        BackgroundsPurge = _tree.IsChecked(FnBackgroundsPurge),
        BackgroundsReplaceBlocks = _tree.IsChecked(FnBackgroundsReplaceBlocks),
        Blocks = _tree.IsActive(FnBlocks),
        BlocksPurge = _tree.IsChecked(FnBlocksPurge),
        BlocksReplace = _tree.IsChecked(FnBlocksReplace),
        SyncDrawingViews = _tree.IsActive(FnSyncViews),
    };

    /// <summary>Haken der Zusatzfunktionen, wie sie im Baum stehen (für Konfiguration und Auswahlsets).</summary>
    public DraftOptions DraftChecks => new()
    {
        Backgrounds = _tree.IsChecked(FnBackgrounds),
        BackgroundsPurge = _tree.IsChecked(FnBackgroundsPurge),
        BackgroundsReplaceBlocks = _tree.IsChecked(FnBackgroundsReplaceBlocks),
        Blocks = _tree.IsChecked(FnBlocks),
        BlocksPurge = _tree.IsChecked(FnBlocksPurge),
        BlocksReplace = _tree.IsChecked(FnBlocksReplace),
        SyncDrawingViews = _tree.IsChecked(FnSyncViews),
    };

    // Zusatzfunktionen (Zeichnung) im Baum
    private const string FnBackgrounds = "Backgrounds", FnBackgroundsPurge = "BackgroundsPurge", FnBackgroundsReplaceBlocks = "BackgroundsReplaceBlocks";
    private const string FnBlocks = "Blocks", FnBlocksPurge = "BlocksPurge", FnBlocksReplace = "BlocksReplace", FnSyncViews = "SyncDrawingViews";
    private const string CatSheetSetup = "Blatt einrichten / Hintergrundblätter", CatViewDefaults = "Zeichnungsansicht-Vorgaben";

    private static IReadOnlyList<(string, TreeFunction)> DraftFunctions() =>
    [
        (CatSheetSetup, new TreeFunction
        {
            Id = FnBackgrounds, Text = Lang.L("Dialog.Backgrounds"), Tip = Lang.L("Dialog.BackgroundsTip"),
            Options =
            [
                new() { Id = FnBackgroundsPurge, Text = Lang.L("Dialog.PurgeBackgrounds"), Tip = Lang.L("Dialog.PurgeBackgroundsTip") },
                new() { Id = FnBackgroundsReplaceBlocks, Text = Lang.L("Dialog.ReplaceBlocks"), Tip = Lang.L("Dialog.ReplaceBlocksBgTip") },
            ],
        }),
        (CatSheetSetup, new TreeFunction
        {
            Id = FnBlocks, Text = Lang.L("Dialog.Blocks"), Tip = Lang.L("Dialog.BlocksTip"),
            Options =
            [
                new() { Id = FnBlocksPurge, Text = Lang.L("Dialog.PurgeBlocks"), Tip = Lang.L("Dialog.PurgeBlocksTip") },
                new() { Id = FnBlocksReplace, Text = Lang.L("Dialog.ReplaceBlocks"), Tip = Lang.L("Dialog.ReplaceBlocksTip") },
            ],
        }),
        (CatViewDefaults, new TreeFunction { Id = FnSyncViews, Text = Lang.L("Dialog.SyncViews"), Tip = Lang.L("Dialog.SyncViewsTip") }),
    ];

    private static IEnumerable<(string, bool)> Checks(DraftOptions d) =>
    [
        (FnBackgrounds, d.Backgrounds), (FnBackgroundsPurge, d.BackgroundsPurge), (FnBackgroundsReplaceBlocks, d.BackgroundsReplaceBlocks),
        (FnBlocks, d.Blocks), (FnBlocksPurge, d.BlocksPurge), (FnBlocksReplace, d.BlocksReplace), (FnSyncViews, d.SyncDrawingViews),
    ];

    /// <param name="tree">Kategorien mit ihren Eigenschaften für den Typ des aktiven Dokuments.</param>
    public SyncDialog(string activeName, string activePath, DocKind kind, IReadOnlyList<(string Key, IReadOnlyList<PropertyDef> Rows)> tree,
        MacroConfig cfg, int openCount, int openOtherTypes)
    {
        _kind = kind;
        _activePath = activePath;
        _openCount = openCount;
        _openOtherTypes = openOtherTypes;
        _cfg = cfg;
        _files = cfg.TargetFiles.GetValueOrDefault(kind)?.ToList() ?? new();

        Text = Lang.L("Dialog.Title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Font = new Font("Segoe UI", 9f);
        ShowInTaskbar = false;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); } catch { }

        var bold = new Font(Font, FontStyle.Bold);
        var main = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        main.Controls.Add(new Label
        {
            Text = Lang.T("Dialog.Active", activeName, Lang.L("Kind." + kind)),
            AutoSize = true, UseMnemonic = false, Font = bold, Margin = new Padding(0, 0, 0, 8),
        });

        // --- Richtung, Quelle bzw. Ziele ---
        var dir = new GroupBox { Text = Lang.L("Dialog.Direction"), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 4, 8, 8) };
        var grid = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, Dock = DockStyle.Fill };
        for (int i = 0; i < 4; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        int row = 0;
        void Span(Control c, int col, int span) { grid.Controls.Add(c, col, row); grid.SetColumnSpan(c, span); }

        Span(_rbTarget, 0, 4); row++;
        _txtSource.Margin = new Padding(24, 3, 3, 3);
        Span(_txtSource, 0, 3);
        grid.Controls.Add(_btnSource, 3, row); row++;
        Span(_rbSource, 0, 4); row++;

        _rbOpen.Text = Lang.T("Dialog.TargetOpen", openCount);
        // eigene Gruppe (eigener Container), damit die Unterauswahl die Richtung nicht abwählt
        var sub = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = new Padding(18, 0, 0, 0) };
        for (int i = 0; i < 3; i++) sub.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var rb in new[] { _rbOpen, _rbFolder, _rbFiles }) rb.Margin = new Padding(6, 5, 6, 0);
        sub.Controls.Add(_rbOpen, 0, 0);
        sub.SetColumnSpan(_rbOpen, 3);
        sub.Controls.Add(_rbFolder, 0, 1);
        var folderCell = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        folderCell.Controls.Add(_txtFolder);
        folderCell.Controls.Add(_chkSub);
        _chkSub.Margin = new Padding(6, 5, 0, 0);
        sub.Controls.Add(folderCell, 1, 1);
        sub.Controls.Add(_btnFolder, 2, 1);
        sub.Controls.Add(_rbFiles, 0, 2);
        sub.Controls.Add(_txtFiles, 1, 2);
        sub.Controls.Add(_btnFiles, 2, 2);
        Span(sub, 0, 4); row++;
        dir.Controls.Add(grid);
        main.Controls.Add(dir);

        _rbTarget.CheckedChanged += (_, _) => UpdateEnabled();
        _rbSource.CheckedChanged += (_, _) => UpdateEnabled();
        foreach (var rb in new[] { _rbOpen, _rbFolder, _rbFiles })
            rb.CheckedChanged += (s, _) =>
            {
                if (s is RadioButton { Checked: true } && !_loading) _rbSource.Checked = true;
                UpdateEnabled();
            };
        _btnSource.Click += (_, _) => BrowseSource();
        _btnFolder.Click += (_, _) => BrowseFolder();
        _btnFiles.Click += (_, _) => BrowseFiles();
        _txtSource.TextChanged += (_, _) => { UpdateShared(); RefreshInfo(); };
        _txtFolder.TextChanged += (_, _) => RefreshInfo();
        _chkSub.CheckedChanged += (_, _) => RefreshInfo();
        _tip.SetToolTip(_btnSource, Lang.L("Dialog.BrowseSource"));
        _tip.SetToolTip(_btnFolder, Lang.L("Dialog.BrowseFolder"));
        _tip.SetToolTip(_btnFiles, Lang.L("Dialog.BrowseFiles"));
        if (openOtherTypes > 0) _tip.SetToolTip(_rbOpen, Lang.T("Dialog.OpenOtherTypes", openOtherTypes));

        // --- Kategorien und Einstellungen ---
        main.Controls.Add(new Label { Text = Lang.L("Dialog.Categories"), AutoSize = true, Font = bold, Margin = new Padding(0, 10, 0, 2) });
        _tree.Load(tree, cfg.Last.Excluded.GetValueOrDefault(kind) ?? new List<string>(), kind == DocKind.Draft ? DraftFunctions() : null);
        _tree.SelectionChanged += (_, _) => { UpdateOptions(); RefreshInfo(); };
        main.Controls.Add(_tree);

        var listButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        var btnAll = new Button { Text = Lang.L("Dialog.All"), AutoSize = true };
        var btnNone = new Button { Text = Lang.L("Dialog.None"), AutoSize = true };
        btnAll.Click += (_, _) => _tree.SetAll(true);
        btnNone.Click += (_, _) => _tree.SetAll(false);
        _btnSave.Click += (_, _) => SaveSet();
        _cmbSet.Margin = new Padding(3, 4, 3, 3);
        _cmbSet.TextChanged += (_, _) => _btnSave.Enabled = _cmbSet.Text.Trim().Length > 0;
        _cmbSet.SelectionChangeCommitted += (_, _) => BeginInvoke(ApplySet);
        _tip.SetToolTip(_cmbSet, Lang.L("Dialog.SetTip"));
        _tip.SetToolTip(_btnSave, Lang.L("Dialog.SaveSetTip"));
        listButtons.Controls.Add(btnAll);
        listButtons.Controls.Add(btnNone);
        listButtons.Controls.Add(_btnSave);
        listButtons.Controls.Add(_cmbSet);
        listButtons.Controls.Add(_lblCount);
        main.Controls.Add(listButtons);
        FillSets(LastDisplay);

        // --- Ergebnisprotokoll ---
        _chkResult.Margin = new Padding(3, 8, 3, 0);
        main.Controls.Add(_chkResult);
        _tip.SetToolTip(_chkResult, Lang.L("Dialog.ShowResultTip"));

        main.Controls.Add(_lblWarn);

        // --- Buttons ---
        var btnOk = new Button { Text = Lang.L("Dialog.Ok"), AutoSize = true };
        var btnCancel = new Button { Text = Lang.L("Dialog.Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        btnOk.Click += (_, _) => OnOk();
        AcceptButton = btnOk;
        CancelButton = btnCancel;
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = false, Height = 36, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(btnCancel);
        buttons.Controls.Add(btnOk);
        main.Controls.Add(buttons);

        // "…" der Quelldatei bündig unter den "…" der Ziele
        int subRight = sub.Margin.Left + sub.GetPreferredSize(Size.Empty).Width;
        _txtSource.Width = Math.Max(_txtSource.Width, subRight - _btnSource.Width - _btnSource.Margin.Horizontal - _txtSource.Margin.Horizontal);

        // gemeinsame Breite
        int width = Math.Max(_tree.Width, dir.GetPreferredSize(Size.Empty).Width);
        dir.MinimumSize = new Size(width, 0);
        _tree.Width = width;
        buttons.Width = width;
        _lblWarn.Size = new Size(width, TextRenderer.MeasureText("Ag", _lblWarn.Font).Height + 4);
        Controls.Add(main);

        // --- Vorbelegung aus der Konfiguration ---
        _txtSource.Text = cfg.SourceFiles.GetValueOrDefault(kind) ?? string.Empty;
        _txtFolder.Text = cfg.TargetFolder ?? (Path.GetDirectoryName(activePath) ?? string.Empty);
        _chkSub.Checked = cfg.IncludeSubfolders;
        if (kind == DocKind.Draft) _tree.SetFunctions(Checks(cfg.Draft));
        _chkResult.Checked = cfg.ShowResult;
        UpdateFilesText();
        _rbTarget.Checked = cfg.Direction == SyncDirection.ActiveIsTarget;
        _rbSource.Checked = cfg.Direction == SyncDirection.ActiveIsSource;
        _loading = true;
        (cfg.TargetMode switch { TargetMode.Folder => _rbFolder, TargetMode.Files => _rbFiles, _ => _rbOpen }).Checked = true;
        _loading = false;
        UpdateEnabled();
    }

    // ------------------------------------------------------------------ Dateitypen

    /// <summary>Typ der Quelldatei, wenn das aktive Dokument Ziel ist (null = unbekannt).</summary>
    private DocKind? SourceKind => SourcePath.Length > 0 ? SeDoc.KindOf(SourcePath) : null;

    private static string FilterFor(DocKind kind) => $"{Lang.L("Kind." + kind)} (*{SeDoc.Extension(kind)})|*{SeDoc.Extension(kind)}";

    /// <summary>Quelldatei: bei 3D-Dokumenten alle 3D-Typen (gemeinsame Einstellungen), bei Zeichnungen nur Zeichnungen.</summary>
    private string SourceFilter
    {
        get
        {
            if (!_kind.Is3D()) return FilterFor(_kind);
            var kinds = new[] { DocKind.Part, DocKind.SheetMetal, DocKind.Assembly };
            var all = string.Join(";", kinds.Select(k => "*" + SeDoc.Extension(k)));
            return $"{Lang.L("Dialog.Kinds3D")} ({all})|{all}|" + string.Join("|", kinds.Select(FilterFor));
        }
    }

    /// <summary>Nicht gemeinsame Einstellungen ausgrauen, wenn aus einem anderen 3D-Typ übernommen wird.</summary>
    private void UpdateShared()
    {
        var src = Direction == SyncDirection.ActiveIsTarget ? SourceKind : null;
        if (src is { } s && s != _kind && DocKinds.CanPull(s, _kind))
        {
            var reason = Lang.T("Dialog.NotShared", Lang.L("Kind." + s));
            _tree.SetDisabled(def => def.AppliesTo(s) ? null : reason);
        }
        else _tree.SetDisabled(_ => null);
    }

    /// <summary>„Einzelne Zeichnungsansichten synchronisieren“ nur mit gewählten Zeichnungsansicht-Vorgaben.</summary>
    private void UpdateOptions()
    {
        if (_kind != DocKind.Draft) return;
        bool views = _tree.Selected.Any(DraftExtras.IsViewDefault);
        var reason = Lang.L("Dialog.SyncViewsNeedsDefaults");
        _tree.SetFunctionDisabled(id => id == FnSyncViews && !views ? reason : null);
    }

    private void UpdateEnabled()
    {
        bool target = _rbTarget.Checked;
        _txtSource.Enabled = target;
        _txtFolder.Enabled = _chkSub.Enabled = !target && _rbFolder.Checked;
        _txtFiles.Enabled = !target && _rbFiles.Checked;
        // Unterauswahl und "…" bleiben anklickbar (wählen dabei die Richtung), sind bei "Ziel" nur grau beschriftet
        foreach (var rb in new[] { _rbOpen, _rbFolder, _rbFiles }) rb.ForeColor = target ? SystemColors.GrayText : SystemColors.ControlText;
        UpdateShared();
        UpdateOptions();
        RefreshInfo();
    }

    private void UpdateFilesText()
    {
        _txtFiles.Text = _files.Count == 0 ? string.Empty : Lang.T("Dialog.FilesSummary", _files.Count, string.Join(", ", _files.Select(Path.GetFileName)));
        _tip.SetToolTip(_txtFiles, string.Join(Environment.NewLine, _files));
    }

    private void RefreshInfo()
    {
        var (cats, total, props, enabled) = _tree.Counts;
        _lblCount.Text = Lang.T("Dialog.Selected", cats, total, props, enabled);
        _lblWarn.Text = Validate(out bool blocking) ?? string.Empty;
        _lblWarn.ForeColor = blocking ? Color.DarkRed : SystemColors.GrayText;
        _tip.SetToolTip(_lblWarn, _lblWarn.Text);
    }

    // ------------------------------------------------------------------ Auswahlsets

    private static string LastDisplay => Lang.L("Dialog.LastSelection");

    private static string Display(string name) => name == MacroConfig.LastSelection ? LastDisplay : name;

    private string KeyOf(string text) =>
        string.Equals(text, LastDisplay, StringComparison.OrdinalIgnoreCase) || text == MacroConfig.LastSelection
            ? MacroConfig.LastSelection
            : _cfg.SelectionSets.Keys.FirstOrDefault(k => string.Equals(k, text, StringComparison.OrdinalIgnoreCase)) ?? text;

    private void FillSets(string text)
    {
        _cmbSet.BeginUpdate();
        _cmbSet.Items.Clear();
        _cmbSet.Items.Add(LastDisplay);
        foreach (var n in _cfg.SelectionSets.Keys.Where(k => k != MacroConfig.LastSelection).OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase))
            _cmbSet.Items.Add(n);
        _cmbSet.EndUpdate();
        _cmbSet.Text = text;
    }

    private void ApplySet()
    {
        var key = KeyOf(_cmbSet.Text.Trim());
        if (!_cfg.SelectionSets.TryGetValue(key, out var set)) return;
        _tree.ApplyExcluded(set.Excluded.GetValueOrDefault(_kind) ?? new List<string>());
        if (_kind == DocKind.Draft && set.Draft is { } draft) _tree.SetFunctions(Checks(draft));
    }

    private void SaveSet()
    {
        var text = _cmbSet.Text.Trim();
        if (text.Length == 0) return;
        var key = KeyOf(text);
        if (_cfg.SelectionSets.ContainsKey(key)
            && MessageBox.Show(this, Lang.T("Dialog.OverwriteSet", Display(key)), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (!_cfg.SelectionSets.TryGetValue(key, out var set)) _cfg.SelectionSets[key] = set = new SelectionSet();
        set.Excluded[_kind] = _tree.ExcludedKeys.ToList();
        if (_kind == DocKind.Draft) set.Draft = DraftChecks;
        if (_cfg.Save() is { } error)
        {
            MessageBox.Show(this, Lang.T("Err.ConfigSave", error), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        FillSets(Display(key));
    }

    // ------------------------------------------------------------------ Prüfen

    /// <summary>Hinweis für die Warnzeile bzw. Fehlermeldung beim Bestätigen (null = in Ordnung).</summary>
    private string? Validate(out bool blocking)
    {
        blocking = true;
        if (_tree.Selected.Count == 0 && !_tree.AnyFunctionActive) return Lang.T("Msg.NoCategory");
        if (Direction == SyncDirection.ActiveIsTarget)
        {
            if (SourcePath.Length == 0) return Lang.T("Msg.SourceRequired");
            if (!File.Exists(SourcePath)) return Lang.T("Msg.FileMissing", SourcePath);
            if (SourceKind is not { } src || !DocKinds.CanPull(src, _kind))
                return Lang.T("Msg.WrongType", Path.GetFileName(SourcePath), _kind.Is3D() ? Lang.L("Dialog.Kinds3D") : Lang.L("Kind." + _kind));
            if (string.Equals(Path.GetFullPath(SourcePath), _activePath, StringComparison.OrdinalIgnoreCase)) return Lang.T("Msg.SourceIsActive");
            blocking = false;
            if (src != _kind)
            {
                var (_, _, props, enabled) = _tree.Counts;
                return Lang.T("Dialog.CrossKindInfo", Lang.L("Kind." + src), props, enabled);
            }
            return null;
        }
        switch (TargetMode)
        {
            case TargetMode.OpenDocuments:
                if (_openCount == 0) return Lang.T("Msg.NoOpenTargets");
                blocking = false;
                return _openOtherTypes > 0 ? Lang.T("Dialog.OpenOtherTypes", _openOtherTypes) : null;
            case TargetMode.Folder:
                if (Folder.Length == 0 || !Directory.Exists(Folder)) return Lang.T("Msg.FolderMissing", Folder);
                try
                {
                    var files = SyncEngine.FilesInFolder(Folder, _kind, IncludeSubfolders, out int others);
                    files.RemoveAll(f => string.Equals(f, _activePath, StringComparison.OrdinalIgnoreCase));
                    if (files.Count == 0) return Lang.T("Msg.FolderEmpty", Lang.L("Kind." + _kind));
                    blocking = false;
                    return Lang.T("Dialog.FolderInfo", files.Count, others);
                }
                catch (Exception ex) { return ex.Message; }
            default:
                if (_files.Count == 0) return Lang.T("Msg.FilesRequired");
                int wrong = _files.Count(f => SeDoc.KindOf(f) != _kind);
                blocking = false;
                return wrong > 0 ? Lang.T("Dialog.FilesWrongType", wrong) : null;
        }
    }

    private void BrowseSource()
    {
        using var dlg = new OpenFileDialog { Filter = SourceFilter, Title = Lang.L("Dialog.BrowseSource"), CheckFileExists = true };
        if (File.Exists(SourcePath)) { dlg.InitialDirectory = Path.GetDirectoryName(SourcePath); dlg.FileName = Path.GetFileName(SourcePath); }
        else if (Path.GetDirectoryName(_activePath) is { Length: > 0 } d) dlg.InitialDirectory = d;
        if (dlg.ShowDialog(this) == DialogResult.OK) { _txtSource.Text = dlg.FileName; _rbTarget.Checked = true; }
    }

    private void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog { Description = Lang.L("Dialog.BrowseFolder"), UseDescriptionForTitle = true };
        if (Directory.Exists(Folder)) dlg.InitialDirectory = Folder;
        if (dlg.ShowDialog(this) == DialogResult.OK) { _txtFolder.Text = dlg.SelectedPath; _rbFolder.Checked = true; }
    }

    private void BrowseFiles()
    {
        // Stapelbetrieb: nur Dateien gleichen Typs
        using var dlg = new OpenFileDialog { Filter = FilterFor(_kind), Title = Lang.L("Dialog.BrowseFiles"), Multiselect = true, CheckFileExists = true };
        var first = _files.FirstOrDefault(File.Exists);
        dlg.InitialDirectory = first is not null ? Path.GetDirectoryName(first) : Path.GetDirectoryName(_activePath);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _files = dlg.FileNames.ToList();
            UpdateFilesText();
            _rbFiles.Checked = true;
            RefreshInfo();
        }
    }

    private void OnOk()
    {
        var msg = Validate(out bool blocking);
        if (msg is not null && blocking)
        {
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>Ergebnisanzeige mit kopierbarem Protokoll.</summary>
public sealed class ResultForm : Form
{
    public ResultForm(string title, string text)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(760, 460);
        MinimizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9f);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); } catch { }
        var box = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9f), Text = text.Replace("\n", Environment.NewLine).Replace("\r\r", "\r"),
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, Anchor = AnchorStyles.Right };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, Padding = new Padding(6) };
        bar.Controls.Add(ok);
        Controls.Add(box);
        Controls.Add(bar);
        AcceptButton = ok;
        CancelButton = ok;
        Shown += (_, _) => { box.SelectionStart = 0; box.SelectionLength = 0; ok.Focus(); };
    }
}
