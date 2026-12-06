using SolidEdgeDraft;

using SeApplication = SolidEdgeFramework.Application;

namespace SE_SyncProp;

/// <summary>
/// Zusatzfunktionen für Zeichnungen: Hintergrundblätter und Blöcke übertragen, Zeichnungsansichten auf die
/// übertragenen Zeichnungsansicht-Vorgaben zurücksetzen. Alle Schritte protokollieren Fehler und laufen weiter.
/// </summary>
public static class DraftExtras
{
    // ------------------------------------------------------------------ Zeichnungsansichten

    private enum ViewClass { Orthographic, Pictorial, Section }

    /// <summary>
    /// Einstellung einer Zeichnungsansicht (<c>OnMember</c> = false) bzw. eines Körpers/Bauteils der Ansicht
    /// (<c>DrawingView.ModelMembers</c>, <c>OnMember</c> = true) ← Vorgabe der Datei (DraftDocument.FilePreferences)
    /// je Ansichtsart. Die Darstellung (verdeckte Kanten, Tangentenkanten, Schraffur …) steht an den Körpern;
    /// die <c>Defaults_…</c> der Ansicht gelten für später hinzukommende Teile.
    /// </summary>
    private sealed record ViewRule(string Property, string Ortho, string? Pictorial = null, string? Section = null,
        bool OnMember = false, bool DetailOnly = false)
    {
        public string PrefFor(ViewClass c) => c switch
        {
            ViewClass.Pictorial => Pictorial ?? Ortho,
            ViewClass.Section => Section ?? Ortho,
            _ => Ortho,
        };
        public IEnumerable<string> Prefs => new[] { Ortho, Pictorial, Section }.OfType<string>();
    }

    private const string Hidden = "DVShowHiddenEdgesInOrthographicViews", HiddenPic = "DVShowHiddenEdgesInPictorialViews", HiddenSec = "DVShowHiddenEdgesInSectionViews";
    private const string HiddenOther = "DVShowHiddenOtherEdgesInOrthographicViews", HiddenOtherPic = "DVShowHiddenOtherEdgesInPictorialViews";
    private const string Tangent = "DVShowTangentEdgesInOrthographicViews", TangentPic = "DVShowTangentEdgesInPictorialViews";

    private static readonly ViewRule[] Rules =
    [
        // Ansicht: Vorgaben für neue Teile und ansichtsweite Schalter
        new("Defaults_ShowHiddenEdges", Hidden, HiddenPic, HiddenSec),
        new("Defaults_ShowEdgesHiddenByOtherParts", HiddenOther, HiddenOtherPic),
        new("ShowEdgesHiddenByOtherParts", HiddenOther, HiddenOtherPic),
        new("Defaults_ShowTangentEdges", Tangent, TangentPic),
        new("Defaults_ShowEdgesHiddenTangentEdgesSelfHidden", "DVShowHiddenTangentEdges"),
        new("Defaults_ShowEdgesHiddenTangentEdgesHiddenByOtherParts", "DVShowHiddenOtherTangentEdges"),
        new("Defaults_ShowTubeCenterlines", "DVShowTubeCenterlines"),
        new("Defaults_ShowSectionHatch", "DVShowFillStyleInSectionViews"),
        new("Defaults_DeriveSectionHatchStyleNameFromPart", "DVDeriveFillStyleFromPart"),
        new("Defaults_SolidFillSectionWeldBeads", "DVSolidFillSectionWeldBeads"),
        new("Defaults_EnableAlternatingHatchAngle", "DVEnableAlternatingHatchAngle"),
        new("Defaults_EnableAlternatingHatchSpacing", "DVEnableAlternatingHatchSpacing"),
        new("HatchRibsInSectionViews", "DVHatchRibsInSectionViews"),
        new("CroppedVHL", "DVCroppedEdgeProcessing"),
        new("IncludePMIDimensions", "DVIncludePMIDimensions"),
        new("IncludePMIAnnotations", "DVIncludePMIAnnotations"),
        new("ReferenceComponentsByConfigurations", "DVReferenceComponentsByConfigurations"),
        new("DisplayBorder", "DVShowDetailViewBorders", DetailOnly: true),
        // Körper/Bauteile der Ansicht: tatsächliche Darstellung
        new("ShowHiddenEdges", Hidden, HiddenPic, HiddenSec, OnMember: true),
        new("ShowEdgesHiddenByOtherParts", HiddenOther, HiddenOtherPic, OnMember: true),
        new("ShowTangentEdges", Tangent, TangentPic, OnMember: true),
        new("ShowEdgesHiddenTangentEdgesSelfHidden", "DVShowHiddenTangentEdges", OnMember: true),
        new("ShowEdgesHiddenTangentEdgesHiddenByOtherParts", "DVShowHiddenOtherTangentEdges", OnMember: true),
        new("ShowSectionHatch", "DVShowFillStyleInSectionViews", OnMember: true),
        new("ShowFill", "DVShowFillStyleInSectionViews", OnMember: true),
        new("DeriveFillStyleFromPart", "DVDeriveFillStyleFromPart", OnMember: true),
    ];

    private const string PrefPrefix = "DraftDocument.FilePreferences.";

    /// <summary>Gehört die Eigenschaft zu den Vorgaben, die auf Zeichnungsansichten wirken?</summary>
    public static bool IsViewDefault(PropertyDef def) =>
        def.ApiName.StartsWith(PrefPrefix, StringComparison.Ordinal)
        && Rules.Any(r => r.Prefs.Contains(def.ApiName[PrefPrefix.Length..]));

    /// <summary>Werte der gewählten Ansichtsvorgaben des (aktiven) Dokuments.</summary>
    public static Dictionary<string, object?> ReadViewDefaults(SeDoc d, IEnumerable<PropertyDef> selected)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var fp = Com.Get(d.Doc, "FilePreferences");
        if (fp is null) return result;
        foreach (var def in selected.Where(IsViewDefault))
        {
            var name = def.ApiName[PrefPrefix.Length..];
            try { result[name] = Com.Get(fp, name); } catch { /* nicht lesbar → Regel entfällt */ }
        }
        return result;
    }

    private static ViewClass? Classify(DrawingViewTypeConstants t) => t switch
    {
        DrawingViewTypeConstants.igPrincipleView or DrawingViewTypeConstants.igAuxiliaryView
            or DrawingViewTypeConstants.igDetailView or DrawingViewTypeConstants.igBrokenView => ViewClass.Orthographic,
        DrawingViewTypeConstants.igIsometricView or DrawingViewTypeConstants.igUserView => ViewClass.Pictorial,
        DrawingViewTypeConstants.igXSectionView or DrawingViewTypeConstants.igIsoXSectionView
            or DrawingViewTypeConstants.igRevolvedSectionView => ViewClass.Section,
        _ => null,
    };

    /// <summary>Körper/Bauteile einer Ansicht mit eigener Darstellung (rekursiv, ohne reine Gruppierungsknoten).</summary>
    private static IEnumerable<ModelMember> Members(ModelMembers? members)
    {
        if (members is null) yield break;
        foreach (ModelMember mm in members)
        {
            ModelMemberDisplayTypeConstants display;
            try { display = mm.DisplayType; } catch { display = ModelMemberDisplayTypeConstants.seUndefinedDisplay; }
            if (display != ModelMemberDisplayTypeConstants.seUndefinedDisplay) yield return mm;
            ModelMembers? children = null;
            try { children = mm.ModelMembers; } catch { }
            foreach (var c in Members(children)) yield return c;
        }
    }

    /// <summary>
    /// Zeichnungsansichten aller Arbeitsblätter mit den neuen Vorgaben synchronisieren: jede Einstellung der Ansicht
    /// und ihrer Körper, die der alten Vorgabe entspricht, erhält die neue Vorgabe. Abweichende Einstellungen gelten
    /// als vom Anwender gesetzt und bleiben unverändert.
    /// </summary>
    public static void SyncDrawingViews(SeDoc target, Dictionary<string, object?> before, Dictionary<string, object?> after,
        List<string> log, ref int failed)
    {
        var changedPrefs = after.Where(a => before.TryGetValue(a.Key, out var b) && !Value.Equal(a.Value, b)).Select(a => a.Key).ToHashSet();
        if (changedPrefs.Count == 0) { log.Add("    " + Lang.T("Log.ViewsNoChange")); return; }
        int views = 0, changed = 0, settings = 0, manual = 0;
        const int MaxKeptLines = 50;
        var kept = new List<string>();
        var memberRules = Rules.Where(r => r.OnMember).ToList();
        foreach (var sheet in SheetAccessor.WorkingSheets(target))
        {
            foreach (var dvObj in Com.Items(Com.Get(sheet, "DrawingViews")!))
            {
                views++;
                string name = Com.NameOf(dvObj) ?? "?";
                try
                {
                    var dv = (DrawingView)dvObj;
                    var cls = Classify(dv.DrawingViewType);
                    if (cls is null) continue;
                    // erst alle Werte lesen, dann schreiben: manche Eigenschaften hängen zusammen
                    // (z. B. setzt Defaults_ShowEdgesHiddenByOtherParts auch ShowEdgesHiddenByOtherParts der Ansicht)
                    var pending = new List<(object Obj, ViewRule Rule, object? Value)>();
                    void Check(object obj, ViewRule rule, string where)
                    {
                        var pref = rule.PrefFor(cls.Value);
                        if (!changedPrefs.Contains(pref)) return;
                        object? current;
                        try { current = Com.Get(obj, rule.Property); } catch { return; } // bei diesem Objekt nicht vorhanden
                        if (Value.Equal(current, after[pref])) return; // entspricht schon der neuen Vorgabe (Solid Edge überträgt manche selbst)
                        if (Value.Equal(current, before[pref])) { pending.Add((obj, rule, after[pref])); return; }
                        manual++;
                        if (kept.Count < MaxKeptLines) kept.Add("      " + Lang.T("Log.ViewKept", where, rule.Property, Value.Format(current), Value.Format(before[pref])));
                    }
                    foreach (var rule in Rules.Where(r => !r.OnMember))
                    {
                        if (rule.DetailOnly && dv.DrawingViewType != DrawingViewTypeConstants.igDetailView) continue;
                        Check(dv, rule, name);
                    }
                    ModelMembers? members = null;
                    try { members = dv.ModelMembers; } catch { }
                    foreach (var mm in Members(members))
                    {
                        string where = name;
                        try { where += " / " + mm.ComponentName; } catch { }
                        foreach (var rule in memberRules) Check(mm, rule, where);
                    }
                    int n = 0;
                    foreach (var (obj, rule, value) in pending)
                    {
                        // durch eine vorherige Änderung schon gesetzt?
                        try { if (Value.Equal(Com.Get(obj, rule.Property), value)) { n++; continue; } } catch { }
                        Com.Set(obj, rule.Property, value);
                        n++;
                    }
                    if (n == 0) continue;
                    settings += n;
                    changed++;
                    try { dv.Update(); }
                    catch (Exception ex) { log.Add("    " + Lang.T("Log.ViewUpdateFailed", name, ex.Message)); }
                }
                catch (Exception ex)
                {
                    failed++;
                    log.Add("    " + Lang.T("Log.ViewFailed", name, ex.Message));
                }
            }
        }
        log.Add("    " + Lang.T("Log.ViewsSynced", changed, views, settings, manual));
        log.AddRange(kept);
        if (manual > kept.Count) log.Add("      " + Lang.T("Log.ViewKeptMore", manual - kept.Count));
    }

    // ------------------------------------------------------------------ Hintergrundblätter

    private static List<Sheet> BackgroundSheets(DraftDocument d) => d.Sections.BackgroundSection.Sheets.Cast<Sheet>().ToList();

    private static bool SameSize(Sheet a, Sheet b)
    {
        var sa = a.SheetSetup; var sb = b.SheetSetup;
        return Math.Abs(sa.SheetWidth - sb.SheetWidth) < 1e-6 && Math.Abs(sa.SheetHeight - sb.SheetHeight) < 1e-6;
    }

    /// <summary>Namen der Blöcke, die auf den Hintergrundblättern vorkommen.</summary>
    private static HashSet<string> BlocksOnBackgrounds(DraftDocument d)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sh in BackgroundSheets(d))
            foreach (BlockOccurrence bo in sh.BlockOccurrences)
                try { names.Add(bo.Block.Name); } catch { }
        return names;
    }

    /// <summary>
    /// Alle Hintergrundblätter der Quelle in das Ziel kopieren („Hintergrund ersetzen“ = Sheet.ReplaceBackground;
    /// gleichnamige werden überschrieben), danach jedem Arbeitsblatt das erste importierte Hintergrundblatt gleichen
    /// Formats zuweisen. ReplaceBackground ersetzt gleichnamige Blöcke immer; ohne <see cref="DraftOptions.BackgroundsReplaceBlocks"/>
    /// werden die Blöcke des Ziels danach aus einer Sicherungskopie wiederhergestellt.
    /// </summary>
    public static void TransferBackgrounds(SeApplication app, SeDoc source, SeDoc target, DraftOptions opt, List<string> log, ref int failed)
    {
        var src = (DraftDocument)source.Doc;
        var tgt = (DraftDocument)target.Doc;
        string srcFile = source.FullName;
        if (string.IsNullOrEmpty(srcFile) || !File.Exists(srcFile)) { failed++; log.Add("    " + Lang.T("Err.SourceNotSaved")); return; }

        // Blöcke des Ziels sichern, die der Import überschreiben würde
        string? backup = null;
        var keepBlocks = new List<string>();
        if (!opt.BackgroundsReplaceBlocks)
        {
            var existing = tgt.Blocks.Cast<Block>().Select(b => b.Name).ToHashSet(StringComparer.Ordinal);
            keepBlocks = BlocksOnBackgrounds(src).Where(existing.Contains).ToList();
            if (keepBlocks.Count > 0)
            {
                backup = Path.Combine(Path.GetTempPath(), $"SE_SyncProp_{Guid.NewGuid():N}.dft");
                try { tgt.SaveCopyAs(backup); }
                catch (Exception ex) { failed++; log.Add("    " + Lang.T("Log.BackupFailed", ex.Message)); backup = null; keepBlocks.Clear(); }
            }
        }

        var targetSheets = BackgroundSheets(tgt).ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        var imported = new List<Sheet>();
        int added = 0, replaced = 0;
        foreach (var s in BackgroundSheets(src))
        {
            try
            {
                bool exists = targetSheets.TryGetValue(s.Name, out var t);
                t ??= tgt.Sheets.AddSheet(s.Name, SheetSectionTypeConstants.igBackgroundSection, Type.Missing, Type.Missing);
                t.ReplaceBackground(srcFile, s.Name);
                // ReplaceBackground übernimmt das Blattformat nicht
                var from = s.SheetSetup; var to = t.SheetSetup;
                try { to.SheetSizeOption = from.SheetSizeOption; } catch { }
                try { to.SheetWidth = from.SheetWidth; to.SheetHeight = from.SheetHeight; } catch { }
                imported.Add(t);
                if (exists) replaced++; else added++;
            }
            catch (Exception ex)
            {
                failed++;
                log.Add("    " + Lang.T("Log.BackgroundFailed", s.Name, ex.Message));
            }
        }

        if (backup is not null)
        {
            try { RestoreBlocks(app, target, backup, keepBlocks, log, ref failed); }
            finally { try { File.Delete(backup); } catch { } }
        }

        // Arbeitsblätter umstellen; zu löschende Hintergründe ohne passendes Format → kein Hintergrund
        var importedNames = imported.Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toDelete = opt.BackgroundsPurge
            ? BackgroundSheets(tgt).Where(s => !importedNames.Contains(s.Name)).ToList()
            : new List<Sheet>();
        var deleteNames = toDelete.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int switched = 0, cleared = 0, kept = 0;
        foreach (Sheet ws in tgt.Sections.WorkingSection.Sheets)
        {
            try
            {
                var match = imported.FirstOrDefault(i => SameSize(i, ws));
                string? current = null;
                try { current = ws.Background?.Name; } catch { }
                if (match is not null)
                {
                    if (!string.Equals(current, match.Name, StringComparison.OrdinalIgnoreCase)) { ws.Background = match; switched++; }
                    else kept++;
                }
                else if (current is not null && deleteNames.Contains(current))
                {
                    ws.BackgroundVisible = false;
                    cleared++;
                    log.Add("    " + Lang.T("Log.BackgroundCleared", ws.Name, current));
                }
                else kept++;
            }
            catch (Exception ex)
            {
                failed++;
                log.Add("    " + Lang.T("Log.SheetFailed", ws.Name, ex.Message));
            }
        }

        int deleted = 0;
        foreach (var s in toDelete)
        {
            string n = s.Name;
            try { s.Delete(); deleted++; }
            catch (Exception ex) { failed++; log.Add("    " + Lang.T("Log.BackgroundDeleteFailed", n, ex.Message)); }
        }
        log.Add("    " + Lang.T("Log.Backgrounds", replaced, added, deleted, switched, cleared, kept));
    }

    /// <summary>Blöcke aus der Sicherungskopie des Ziels zurückholen (ersetzt die vom Import überschriebenen).</summary>
    private static void RestoreBlocks(SeApplication app, SeDoc target, string backup, List<string> names, List<string> log, ref int failed)
    {
        var tgt = (DraftDocument)target.Doc;
        DraftDocument? copy = null;
        try
        {
            copy = (DraftDocument)Com.Call(app.Documents, "Open", backup)!;
            var byName = copy.Blocks.Cast<Block>().ToDictionary(b => b.Name, StringComparer.Ordinal);
            int restored = 0;
            foreach (var n in names)
            {
                if (!byName.TryGetValue(n, out var b)) continue;
                try { tgt.Blocks.ReplaceBlock(b); restored++; }
                catch (Exception ex) { failed++; log.Add("    " + Lang.T("Log.BlockFailed", n, ex.Message)); }
            }
            log.Add("    " + Lang.T("Log.BlocksKept", restored));
        }
        catch (Exception ex)
        {
            failed++;
            log.Add("    " + Lang.T("Log.BackupFailed", ex.Message));
        }
        finally
        {
            try { copy?.Close(false); } catch { }
            try { if (!target.IsActive) target.Activate(); } catch { }
        }
    }

    // ------------------------------------------------------------------ Blöcke

    /// <summary>Alle Blöcke der Quelle übertragen: fehlende übernehmen, gleichnamige nur mit Option ersetzen,
    /// mit „Bereinigen“ Blöcke des Ziels löschen, die die Quelle nicht hat.</summary>
    public static void TransferBlocks(SeDoc source, SeDoc target, DraftOptions opt, List<string> log, ref int failed)
    {
        var src = (DraftDocument)source.Doc;
        var tgt = (DraftDocument)target.Doc;
        var existing = tgt.Blocks.Cast<Block>().ToDictionary(b => b.Name, StringComparer.Ordinal);
        var srcNames = new HashSet<string>(StringComparer.Ordinal);
        int added = 0, replaced = 0, kept = 0, deleted = 0;
        foreach (Block b in src.Blocks)
        {
            string n = b.Name;
            srcNames.Add(n);
            try
            {
                if (!existing.ContainsKey(n)) { tgt.Blocks.CopyBlock(b); added++; }
                else if (opt.BlocksReplace) { tgt.Blocks.ReplaceBlock(b); replaced++; }
                else kept++; // CopyBlock würde den vorhandenen Block überschreiben
            }
            catch (Exception ex)
            {
                failed++;
                log.Add("    " + Lang.T("Log.BlockFailed", n, ex.Message));
            }
        }
        if (opt.BlocksPurge)
        {
            foreach (var (n, b) in existing)
            {
                if (srcNames.Contains(n)) continue;
                try
                {
                    int occ = b.OccurrenceCount;
                    b.Delete();
                    deleted++;
                    if (occ > 0) log.Add("    " + Lang.T("Log.BlockDeletedUsed", n, occ));
                }
                catch (Exception ex)
                {
                    failed++;
                    log.Add("    " + Lang.T("Log.BlockDeleteFailed", n, ex.Message));
                }
            }
        }
        log.Add("    " + Lang.T("Log.Blocks", added, replaced, kept, deleted));
    }
}
