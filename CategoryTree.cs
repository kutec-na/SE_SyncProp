using System.Windows.Forms.VisualStyles;

namespace SE_SyncProp;

/// <summary>Zusatzfunktion im Baum (z. B. „Hintergrundblätter übertragen/ersetzen“) mit optionalen Unteroptionen.</summary>
public sealed class TreeFunction
{
    public required string Id { get; init; }
    public required string Text { get; init; }
    public string? Tip { get; init; }
    public List<TreeFunction> Options { get; init; } = new();
}

/// <summary>
/// Kategorien und ihre Eigenschaften als Baum mit Kontrollkästchen. Der Anwender kann nur an- und abhaken:
/// Anhaken eines Knotens schaltet alle Ebenen darunter an, Abhaken alle aus (ein gemischter Knoten wird angehakt).
/// „Gemischt“ wird nur angezeigt – automatisch, sobald die Auswahl irgendwo darunter uneinheitlich ist (über alle
/// Ebenen, z. B. eine abgewählte Unteroption macht Funktion und Kategorie gemischt).
/// Nicht übertragbare Eigenschaften (z. B. beim Übernehmen aus einem anderen Dokumenttyp) werden grau dargestellt
/// und zählen nicht zur Auswahl; ihr Haken bleibt erhalten. Zusatzfunktionen stehen rot am Anfang ihrer Kategorie,
/// ihre Unteroptionen eine Ebene tiefer; Unteroptionen sind nur bei gewählter Funktion bedienbar, eine abgewählte
/// Funktion schaltet sie aus.
/// </summary>
public sealed class CategoryTree : TreeView
{
    private const int Unchecked = 0, Checked = 1, Mixed = 2, Disabled = 3;
    private const string FnPrefix = "\u0001fn|";

    /// <summary>Schriftfarbe der Zusatzfunktionen (wie Hinweise/Fehler im Dialog).</summary>
    public static readonly Color FunctionColor = Color.DarkRed;

    private readonly Dictionary<string, bool> _checked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _fnChecked = new(StringComparer.Ordinal);
    private Func<PropertyDef, string?> _disabledReason = _ => null;
    private Func<string, string?> _fnDisabledReason = _ => null;
    private bool _updating;

    /// <summary>Funktion bzw. Unteroption (Option: <see cref="Parent"/> gesetzt).</summary>
    private sealed record FnTag(TreeFunction Fn, TreeFunction? Parent);

    /// <summary>Auswahl wurde geändert (Haken, Alle/Keine, Auswahlset, gesperrte Eigenschaften).</summary>
    public event EventHandler? SelectionChanged;

    public CategoryTree()
    {
        ShowNodeToolTips = true;
        HideSelection = false;
        FullRowSelect = true;
        ShowLines = true;
        ShowRootLines = true;
        StateImageList = CreateStateImages(96);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (DeviceDpi != 96)
        {
            StateImageList = CreateStateImages(DeviceDpi);
            RefreshStates();
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        StateImageList = CreateStateImages(DeviceDpi);
        RefreshStates();
    }

    private static ImageList CreateStateImages(int dpi)
    {
        int size = Math.Max(16, 16 * dpi / 96);
        var list = new ImageList { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
        foreach (var state in new[]
                 {
                     CheckBoxState.UncheckedNormal, CheckBoxState.CheckedNormal, CheckBoxState.MixedNormal,
                     CheckBoxState.UncheckedDisabled, CheckBoxState.CheckedDisabled, CheckBoxState.MixedDisabled,
                 })
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                var glyph = CheckBoxRenderer.GetGlyphSize(g, state);
                CheckBoxRenderer.DrawCheckBox(g, new Point((size - glyph.Width) / 2, (size - glyph.Height) / 2), state);
            }
            list.Images.Add(bmp);
        }
        return list;
    }

    // ------------------------------------------------------------------ Inhalt

    /// <summary>
    /// Baum aufbauen. <paramref name="excluded"/>: abgewählte Eigenschaften (Schlüssel). <paramref name="functions"/>:
    /// Zusatzfunktionen je Kategorie (stehen vor den Eigenschaften; fehlt die Kategorie, wird sie angelegt).
    /// </summary>
    public void Load(IReadOnlyList<(string Key, IReadOnlyList<PropertyDef> Rows)> tree, ICollection<string> excluded,
        IReadOnlyList<(string CategoryKey, TreeFunction Function)>? functions = null)
    {
        BeginUpdate();
        Nodes.Clear();
        _checked.Clear();
        var fnByCat = (functions ?? []).GroupBy(f => f.CategoryKey).ToDictionary(g => g.Key, g => g.Select(f => f.Function).ToList());
        TreeNode Category(string key)
        {
            var cat = new TreeNode(PropertyCatalog.DisplayName(key)) { Tag = key, Name = key };
            foreach (var fn in fnByCat.GetValueOrDefault(key) ?? [])
            {
                var node = new TreeNode(fn.Text) { Tag = new FnTag(fn, null), Name = FnPrefix + fn.Id };
                _fnChecked.TryAdd(fn.Id, false);
                foreach (var opt in fn.Options)
                {
                    _fnChecked.TryAdd(opt.Id, false);
                    node.Nodes.Add(new TreeNode(opt.Text) { Tag = new FnTag(opt, fn), Name = FnPrefix + opt.Id });
                }
                cat.Nodes.Add(node);
                if (node.Nodes.Count > 0) node.Expand(); // Unteroptionen sichtbar, sobald die Kategorie aufgeklappt wird
            }
            return cat;
        }
        foreach (var (key, rows) in tree)
        {
            var cat = Category(key);
            foreach (var def in rows)
            {
                _checked[def.Key] = !excluded.Contains(def.Key);
                cat.Nodes.Add(new TreeNode(def.Description) { Tag = def, Name = def.Key });
            }
            Nodes.Add(cat);
        }
        foreach (var key in fnByCat.Keys.Where(k => !tree.Any(t => t.Key == k)))
            Nodes.Add(Category(key));
        EndUpdate();
        RefreshStates();
    }

    /// <summary>Auswahl aus einem Auswahlset übernehmen.</summary>
    public void ApplyExcluded(ICollection<string> excluded)
    {
        foreach (var k in _checked.Keys.ToList()) _checked[k] = !excluded.Contains(k);
        Changed();
    }

    /// <summary>Grund, warum eine Eigenschaft nicht übertragen werden kann (null = übertragbar).</summary>
    public void SetDisabled(Func<PropertyDef, string?> reason)
    {
        _disabledReason = reason;
        Changed();
    }

    /// <summary>Grund, warum eine Zusatzfunktion nicht verfügbar ist (null = verfügbar). Löst kein <see cref="SelectionChanged"/> aus.</summary>
    public void SetFunctionDisabled(Func<string, string?> reason)
    {
        _fnDisabledReason = reason;
        RefreshStates();
    }

    /// <summary>Haken einer Zusatzfunktion bzw. Unteroption (unabhängig davon, ob sie verfügbar ist).</summary>
    public bool IsChecked(string functionId) => _fnChecked.GetValueOrDefault(functionId);

    /// <summary>Ist die Zusatzfunktion gewählt und verfügbar (Unteroption: auch die übergeordnete Funktion)?</summary>
    public bool IsActive(string functionId)
    {
        if (!IsChecked(functionId) || _fnDisabledReason(functionId) is not null) return false;
        var parent = Functions().FirstOrDefault(f => f.Fn.Id == functionId).Parent;
        return parent is null || IsActive(parent.Id);
    }

    /// <summary>Haken mehrerer Zusatzfunktionen setzen (z. B. aus der Konfiguration oder einem Auswahlset).</summary>
    public void SetFunctions(IEnumerable<(string Id, bool On)> values)
    {
        foreach (var (id, on) in values) _fnChecked[id] = on;
        // abgewählte Funktion → Unteroptionen aus (Abhaken schaltet alle Ebenen darunter aus)
        foreach (var (fn, parent) in Functions().ToList())
            if (parent is not null && !IsChecked(parent.Id)) _fnChecked[fn.Id] = false;
        Changed();
    }

    public void SetAll(bool on)
    {
        foreach (var leaf in Leaves().Where(l => IsEnabled(l.Def))) _checked[leaf.Def.Key] = on;
        foreach (var (fn, _) in Functions().ToList())
            if (_fnDisabledReason(fn.Id) is null) _fnChecked[fn.Id] = on;
        Changed();
    }

    // ------------------------------------------------------------------ Ergebnis

    /// <summary>Gewählte und übertragbare Eigenschaften in der Reihenfolge der CSV.</summary>
    public IReadOnlyList<PropertyDef> Selected =>
        Leaves().Where(l => IsEnabled(l.Def) && _checked[l.Def.Key]).Select(l => l.Def).ToList();

    /// <summary>Ist mindestens eine Zusatzfunktion gewählt und verfügbar?</summary>
    public bool AnyFunctionActive => Functions().Any(f => f.Parent is null && IsActive(f.Fn.Id));

    /// <summary>Alle abgewählten Eigenschaften (auch gesperrte) – für Auswahlsets.</summary>
    public IReadOnlyList<string> ExcludedKeys => _checked.Where(c => !c.Value).Select(c => c.Key).ToList();

    /// <summary>Anzahl Kategorien mit mindestens einer gewählten Eigenschaft, Kategorien, gewählte Eigenschaften, übertragbare
    /// (nur Eigenschaften, ohne Zusatzfunktionen).</summary>
    public (int Categories, int CategoriesTotal, int Properties, int PropertiesEnabled) Counts
    {
        get
        {
            int cats = 0, props = 0, enabled = 0, total = 0;
            foreach (TreeNode cat in Nodes)
            {
                int sel = 0, rows = 0;
                foreach (TreeNode n in cat.Nodes)
                {
                    if (n.Tag is not PropertyDef def) continue;
                    rows++;
                    if (!IsEnabled(def)) continue;
                    enabled++;
                    if (_checked[def.Key]) sel++;
                }
                if (rows > 0) total++;
                if (sel > 0) cats++;
                props += sel;
            }
            return (cats, total, props, enabled);
        }
    }

    // ------------------------------------------------------------------ Bedienung

    protected override void OnNodeMouseClick(TreeNodeMouseClickEventArgs e)
    {
        base.OnNodeMouseClick(e);
        if (e.Button == MouseButtons.Left && HitTest(e.Location).Location == TreeViewHitTestLocations.StateImage)
            Toggle(e.Node!);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Space && SelectedNode is { } n)
        {
            Toggle(n);
            e.Handled = e.SuppressKeyPress = true;
        }
    }

    /// <summary>Anhaken schaltet den Knoten und alle Ebenen darunter an, Abhaken alle aus; gemischt → an.</summary>
    private void Toggle(TreeNode node)
    {
        if (node.Tag is FnTag { Parent: { } parent } && !IsActive(parent.Id)) return; // Unteroption ohne Funktion
        var items = ItemKeys(node).ToList();
        if (items.Count == 0) return;
        bool on = StateOf(node) != Checked;
        foreach (var k in items) Set(k, on);
        Changed();
    }

    // ------------------------------------------------------------------ intern

    private bool IsEnabled(PropertyDef def) => _disabledReason(def) is null;

    private IEnumerable<(TreeNode Node, PropertyDef Def)> Leaves()
    {
        foreach (TreeNode cat in Nodes)
            foreach (TreeNode n in cat.Nodes)
                if (n.Tag is PropertyDef def) yield return (n, def);
    }

    private IEnumerable<(TreeFunction Fn, TreeFunction? Parent)> Functions()
    {
        foreach (TreeNode cat in Nodes)
            foreach (TreeNode n in cat.Nodes)
                if (n.Tag is FnTag fn)
                {
                    yield return (fn.Fn, null);
                    foreach (TreeNode o in n.Nodes)
                        if (o.Tag is FnTag opt) yield return (opt.Fn, fn.Fn);
                }
    }

    /// <summary>Bedienbare Einträge eines Knotens und aller Ebenen darunter (übertragbare Eigenschaften, verfügbare
    /// Funktionen und Unteroptionen); bestimmt Zustand und Umschalten.</summary>
    private IEnumerable<string> ItemKeys(TreeNode node)
    {
        switch (node.Tag)
        {
            case PropertyDef def:
                if (IsEnabled(def)) yield return def.Key;
                yield break;
            case FnTag fn:
                if (_fnDisabledReason(fn.Fn.Id) is not null) yield break;
                yield return FnPrefix + fn.Fn.Id;
                break;
        }
        foreach (TreeNode n in node.Nodes)
            foreach (var k in ItemKeys(n)) yield return k;
    }

    private bool Get(string itemKey) =>
        itemKey.StartsWith(FnPrefix, StringComparison.Ordinal) ? IsChecked(itemKey[FnPrefix.Length..]) : _checked[itemKey];

    private void Set(string itemKey, bool on)
    {
        if (itemKey.StartsWith(FnPrefix, StringComparison.Ordinal)) _fnChecked[itemKey[FnPrefix.Length..]] = on;
        else _checked[itemKey] = on;
    }

    private int StateOf(TreeNode node)
    {
        var items = ItemKeys(node).ToList();
        if (items.Count == 0) return Disabled;
        int on = items.Count(Get);
        return on == 0 ? Unchecked : on == items.Count ? Checked : Mixed;
    }

    private void Changed()
    {
        RefreshStates();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshStates()
    {
        if (_updating) return;
        _updating = true;
        BeginUpdate();
        try
        {
            foreach (TreeNode cat in Nodes)
            {
                int on = 0, enabled = 0;
                foreach (TreeNode n in cat.Nodes)
                {
                    if (n.Tag is FnTag fn)
                    {
                        bool fnOk = RefreshFunction(n, fn, parentActive: true);
                        foreach (TreeNode o in n.Nodes)
                            if (o.Tag is FnTag opt) RefreshFunction(o, opt, parentActive: fnOk && IsChecked(fn.Fn.Id));
                        if (!fnOk) continue;
                        enabled++;
                        if (StateOf(n) == Checked) on++; // gemischte Funktion zählt nicht als gewählt
                        continue;
                    }
                    var def = (PropertyDef)n.Tag!;
                    var reason = _disabledReason(def);
                    bool c = _checked[def.Key];
                    n.StateImageIndex = reason is null ? (c ? Checked : Unchecked) : (c ? Checked : Unchecked) + 3;
                    n.ForeColor = reason is null ? SystemColors.WindowText : SystemColors.GrayText;
                    n.ToolTipText = reason is null ? def.ApiName : $"{def.ApiName}{Environment.NewLine}{reason}";
                    if (reason is not null) continue;
                    enabled++;
                    if (c) on++;
                }
                int state = StateOf(cat);
                cat.StateImageIndex = state == Disabled ? Unchecked + 3 : state;
                cat.ForeColor = state == Disabled ? SystemColors.GrayText : SystemColors.WindowText;
                cat.Text = $"{PropertyCatalog.DisplayName((string)cat.Tag!)}  ({on}/{enabled})";
            }
        }
        finally
        {
            EndUpdate();
            _updating = false;
        }
    }

    /// <summary>Zustand, Farbe und Tooltip eines Funktionsknotens; true, wenn er bedienbar ist.</summary>
    private bool RefreshFunction(TreeNode node, FnTag tag, bool parentActive)
    {
        var reason = _fnDisabledReason(tag.Fn.Id);
        if (reason is null && !parentActive && tag.Parent is not null) reason = Lang.T("Dialog.OptionNeedsParent", tag.Parent.Text);
        int state = reason is null ? StateOf(node) : IsChecked(tag.Fn.Id) ? Checked : Unchecked;
        node.StateImageIndex = (state == Disabled ? Unchecked : state) + (reason is null ? 0 : 3);
        node.ForeColor = reason is null ? FunctionColor : SystemColors.GrayText;
        var lines = new[] { tag.Fn.Tip, Lang.L("Dialog.FunctionTip"), reason }.Where(s => !string.IsNullOrEmpty(s));
        node.ToolTipText = string.Join(Environment.NewLine, lines);
        return reason is null;
    }
}
