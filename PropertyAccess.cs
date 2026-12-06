using System.Globalization;
using System.Text.RegularExpressions;

using SeApplication = SolidEdgeFramework.Application;

namespace SE_SyncProp;

/// <summary>
/// Lesen, Schreiben und Übertragen einer Eigenschaft der CSV. Welche Klasse zuständig ist,
/// ergibt sich aus dem Muster des API-Namens (siehe <see cref="Create"/>).
/// </summary>
public abstract class Accessor
{
    public required PropertyDef Def { get; init; }

    /// <summary>Grund, warum die Eigenschaft nicht übertragen werden kann (null = möglich).</summary>
    public virtual string? NotSupported => null;

    /// <summary>Übertragung liest die gespeicherte Quelldatei (ungespeicherte Änderungen der Quelle fehlen).</summary>
    public virtual bool NeedsSavedSource => false;

    /// <summary>Braucht das aktive Dokument (Application.Get/SetGlobalParameter).</summary>
    public virtual bool NeedsActivation => false;

    public abstract object? Read(SeDoc d);

    public virtual void Write(SeDoc d, object? value) =>
        throw new NotSupportedException(NotSupported ?? Lang.T("Err.NotWritable"));

    /// <summary>
    /// Wert der Quelle in das Ziel übertragen. Viele Einstellungen wirken nur auf das aktive Dokument
    /// (auch über Dokument.Get/SetGlobalParameter und FilePreferences), daher wird vor dem Lesen die Quelle
    /// und vor dem Schreiben das Ziel aktiviert. Für viele Einstellungen: <see cref="Capture"/> + <see cref="Apply"/>.
    /// </summary>
    public void Sync(SeDoc source, SeDoc target)
    {
        if (!source.IsActive) source.Activate();
        var v = Capture(source);
        if (!target.IsActive) target.Activate();
        Apply(source, target, v);
    }

    /// <summary>Wert der (aktiven) Quelle lesen.</summary>
    public virtual object? Capture(SeDoc source) => Read(source);

    /// <summary>Gelesenen Wert in das (aktive) Ziel schreiben; gleiche Werte werden nicht geschrieben.</summary>
    public virtual void Apply(SeDoc source, SeDoc target, object? captured)
    {
        if (Value.Equal(captured, SafeRead(target))) return;
        Write(target, captured);
    }

    private object? SafeRead(SeDoc d) { try { return Read(d); } catch { return new object(); } }

    /// <summary>Andere gültige Werte (nur für Tests).</summary>
    public virtual IEnumerable<object?> Alternatives(SeDoc d, object? current) => Value.Variants(current);

    /// <summary>Für Tests: Wert im Dokument verändern. true, wenn sich der gelesene Wert geändert hat.</summary>
    public virtual bool TryModify(SeDoc d, out object? before, out object? after, out string? note)
    {
        note = null;
        before = Read(d);
        foreach (var candidate in Alternatives(d, before).Take(8))
        {
            try { Write(d, candidate); }
            catch (Exception ex) { note = ex.Message; continue; }
            after = Read(d);
            if (!Value.Equal(before, after)) { note = null; return true; }
            note ??= Lang.T("Test.ValueIgnored", Value.Format(candidate));
        }
        after = before;
        return false;
    }

    // ------------------------------------------------------------------ Fabrik

    private static readonly Regex RxUnit = new(@"^Document\.UnitsOfMeasure\.Item\((\w+)\.(\w+)\)\.(Units|Precision)$");
    private static readonly Regex RxStyles = new(@"^(?:Document|DraftDocument)\.(\w+Styles)$");
    private static readonly Regex RxLayers = new(@"^Document\.Layers$");
    private static readonly Regex RxViewMethod = new(@"^Window\.View\.ViewStyle\.(GetGradientBackground|GetLights|GetSkybox)$");
    private static readonly Regex RxView = new(@"^Window\.View\.(?:(Style)|ViewStyle\.(\w+))$");
    private static readonly Regex RxReflective = new(@"^PartDocument\.GetReflectivePlane(Transparency)?$");
    private static readonly Regex RxBaseStyle = new(@"^(?:Part|Assembly)Document\.GetBaseStyle\((\w+)\.(\w+)\)$");
    private static readonly Regex RxAppGlobal = new(@"^Application\.GetGlobalParameter\((\w+)\.(\w+)\)$");
    private static readonly Regex RxDocGlobal = new(@"^(?:Part|SheetMetal|Assembly|Draft|Weldment)Document\.GetGlobalParameter\((\w+)\.(\w+)\)$");
    private static readonly Regex RxSheet = new(@"^DraftDocument\.Sheets\.Item\(i\)\.(?:(SheetSetup)\.)?(\w+)$");
    private static readonly Regex RxProp = new(@"^(?:Part|SheetMetal|Assembly|Draft)Document\.((?:FilePreferences\.)?\w+)$");
    private static readonly Regex RxCollection = new(@"^(?:Document|AssemblyDocument|DraftDocument)\.(NamedViews|Decals|Zones|SheetGroups|Sections\.BackgroundSection\.Sheets)$");
    private static readonly Regex RxActiveStyle = new(@"^(?:Document|DraftDocument)\.(\w+Styles)\.Active$");
    private static readonly Regex RxIndexedPref = new(@"^DraftDocument\.FilePreferences\.(\w+)\((\w+)\.(\w+)\)$");
    private static readonly Regex RxMethodPair = new(@"^(DraftDocument\.GetSymbolFileOrigin|AssemblyDocument\.ItemNumbers\.GetItemNumberPreferences)$");

    public static Accessor Create(PropertyDef def)
    {
        var api = def.ApiName.Trim();
        Match m;
        if ((m = RxUnit.Match(api)).Success) return new UnitAccessor { Def = def, EnumType = m.Groups[1].Value, Member = m.Groups[2].Value, Property = m.Groups[3].Value };
        if ((m = RxActiveStyle.Match(api)).Success) return new ActiveStyleAccessor { Def = def, Collection = m.Groups[1].Value };
        if ((m = RxIndexedPref.Match(api)).Success) return new IndexedPreferenceAccessor { Def = def, Property = m.Groups[1].Value, EnumType = m.Groups[2].Value, Member = m.Groups[3].Value };
        if ((m = RxMethodPair.Match(api)).Success) return new MethodPairAccessor { Def = def, Method = m.Groups[1].Value };
        if ((m = RxStyles.Match(api)).Success)
            return m.Groups[1].Value == "LinearStyles"
                ? new LinearStylesAccessor { Def = def }
                : new StyleCollectionAccessor { Def = def, Collection = m.Groups[1].Value };
        if (RxLayers.IsMatch(api)) return new LayersAccessor { Def = def };
        if ((m = RxViewMethod.Match(api)).Success) return new ViewStyleMethodAccessor { Def = def, Method = m.Groups[1].Value };
        if ((m = RxView.Match(api)).Success) return new ViewAccessor { Def = def, Property = m.Groups[1].Success ? "Style" : m.Groups[2].Value, OnViewStyle = !m.Groups[1].Success };
        if ((m = RxReflective.Match(api)).Success) return new ReflectivePlaneAccessor { Def = def, Transparency = m.Groups[1].Success };
        if ((m = RxBaseStyle.Match(api)).Success) return new BaseStyleAccessor { Def = def, EnumType = m.Groups[1].Value, Member = m.Groups[2].Value };
        if ((m = RxAppGlobal.Match(api)).Success) return new AppGlobalAccessor { Def = def, EnumType = m.Groups[1].Value, Member = m.Groups[2].Value };
        if ((m = RxDocGlobal.Match(api)).Success) return new DocGlobalAccessor { Def = def, EnumType = m.Groups[1].Value, Member = m.Groups[2].Value };
        if ((m = RxSheet.Match(api)).Success) return new SheetAccessor { Def = def, OnSetup = m.Groups[1].Success, Property = m.Groups[2].Value };
        if ((m = RxCollection.Match(api)).Success) return new NamesAccessor { Def = def, Path = m.Groups[1].Value };
        if ((m = RxProp.Match(api)).Success && !Regex.IsMatch(m.Groups[1].Value, @"^Get[A-Z]"))
            return new PropertyAccessor { Def = def, Path = m.Groups[1].Value };
        return new UnsupportedAccessor { Def = def, Reason = Lang.T("Err.ApiNotSupported") };
    }
}

// ====================================================================== Einheiten

public sealed class UnitAccessor : Accessor
{
    public required string EnumType { get; init; }
    public required string Member { get; init; }
    public required string Property { get; init; }

    private object Unit(SeDoc d)
    {
        int type = Com.Constant(EnumType, Member);
        var units = Com.Get(d.Doc, "UnitsOfMeasure") ?? throw new InvalidOperationException("UnitsOfMeasure");
        foreach (var u in Com.Items(units))
            if (Convert.ToInt32(Com.Get(u, "Type"), CultureInfo.InvariantCulture) == type) return u;
        throw new InvalidOperationException(Lang.T("Err.UnitMissing", Member));
    }

    public override object? Read(SeDoc d) => Com.Get(Unit(d), Property);
    public override void Write(SeDoc d, object? value) => Com.Set(Unit(d), Property, Convert.ToInt32(value, CultureInfo.InvariantCulture));
}

// ====================================================================== Formatvorlagen

/// <summary>
/// Linien-Formatvorlagen: je Name Breite, Einheit, Farbe und Strichart kopieren, fehlende anlegen
/// (wie SE_SyncTemplate/SolidEdgeSync). Kein ImportStyles2: der Import ersetzt Linienstile, auf die z. B.
/// Bemaßungsstile verweisen – danach stürzt Solid Edge beim Speichern ab (RPC_E_SERVERFAULT).
/// </summary>
public sealed class LinearStylesAccessor : Accessor
{
    // typisierte Schnittstelle wie SolidEdgeSync: DashType ist bei durchgezogenen Linien null und muss als null
    // zurückgeschrieben werden ("" bzw. VT_EMPTY über spätes Binden → E_INVALIDARG)
    private sealed record Style(string Name, double Width, SolidEdgeFramework.StyleUnitsConstant Units, int Color, string? DashType);

    private static SolidEdgeFramework.LinearStyles Styles(SeDoc d) =>
        Com.Get(d.Doc, "LinearStyles") as SolidEdgeFramework.LinearStyles ?? throw new InvalidOperationException("LinearStyles");

    private static IEnumerable<SolidEdgeFramework.LinearStyle> Items(SeDoc d) =>
        Com.Items(Styles(d)).OfType<SolidEdgeFramework.LinearStyle>();

    /// <summary>In Sammlungsreihenfolge (übergeordnete wie „Normal“ zuerst): Solid Edge bildet die Beschreibung
    /// eines Stils beim Setzen relativ zum übergeordneten Stil.</summary>
    private static List<Style> ReadAll(SeDoc d) =>
        Items(d).Select(s => new Style(s.Name ?? string.Empty, s.Width, s.Units, s.Color, s.DashType)).ToList();

    public override object? Read(SeDoc d)
    {
        var all = ReadAll(d).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return $"{all.Count}: " + string.Join(", ", all.Select(s =>
            $"{s.Name}={Value.Format(s.Width)}/{s.Units}/{s.Color}/{s.DashType}"));
    }

    public override object? Capture(SeDoc source) => ReadAll(source);

    public override void Apply(SeDoc source, SeDoc target, object? captured)
    {
        var styles = Styles(target);
        var existing = Items(target).ToDictionary(s => s.Name ?? string.Empty, StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var src in (List<Style>)captured!)
        {
            try
            {
                if (!existing.TryGetValue(src.Name, out var dst))
                {
                    dst = styles.Add(src.Name, existing.ContainsKey("Normal") ? "Normal" : string.Empty)
                          ?? throw new InvalidOperationException(src.Name);
                    existing[src.Name] = dst;
                }
                // immer setzen, Reihenfolge wie SolidEdgeSync (Beschreibung wird dabei neu gebildet)
                dst.Width = src.Width;
                dst.Units = src.Units;
                dst.Color = src.Color;
                dst.DashType = src.DashType!;
            }
            catch (Exception ex) { errors.Add($"{src.Name}: {ex.Message}"); }
        }
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));
    }

    public override bool TryModify(SeDoc d, out object? before, out object? after, out string? note)
    {
        note = null;
        before = Read(d);
        if (Items(d).FirstOrDefault() is { } first) first.Width += 0.0001;
        after = Read(d);
        return !Value.Equal(before, after);
    }
}

/// <summary>Sammlung von Formatvorlagen. Übertragen = Import aus der Quelle (gleichnamige werden ersetzt).</summary>
public sealed class StyleCollectionAccessor : Accessor
{
    public required string Collection { get; init; }

    /// <summary>Formatvorlagentyp für ImportStyles2 (null = nur über ImportStyles aus der Datei).</summary>
    private string? StyleType => Collection switch
    {
        "DimensionStyles" => "igDimensionStyle",
        "TextStyles" or "TextCharStyles" => "igTextStyle",
        "LinearStyles" => "igLineStyle",
        "FillStyles" => "igFillStyle",
        "HatchPatternStyles" => "igHatchStyle",
        "DrawingViewStyles" => "igDrawingViewStyle",
        "TableStyles" => "igTableStyle",
        _ => null,
    };

    private bool ImportFromFile => StyleType is null && Collection is "FaceStyles" or "ViewStyles";

    public override string? NotSupported =>
        StyleType is null && !ImportFromFile ? Lang.T("Err.StyleImportNotSupported", Collection) : null;

    public override bool NeedsSavedSource => ImportFromFile;

    private object Styles(SeDoc d) => Com.Get(d.Doc, Collection) ?? throw new InvalidOperationException(Collection);

    public override object? Read(SeDoc d)
    {
        var names = Com.Names(Styles(d));
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return $"{names.Count}: {string.Join(", ", names)}";
    }

    public override object? Capture(SeDoc source) => null; // Import liest direkt aus der Quelle

    public override void Apply(SeDoc source, SeDoc target, object? captured)
    {
        if (NotSupported is { } reason) throw new NotSupportedException(reason);
        if (StyleType is { } type)
        {
            Com.Call(target.Doc, "ImportStyles2", Com.Constant("seStyleTypeConstants", type), true, source.Doc);
            return;
        }
        if (string.IsNullOrEmpty(source.FullName) || !File.Exists(source.FullName))
            throw new InvalidOperationException(Lang.T("Err.SourceNotSaved"));
        Com.Call(target.Doc, "ImportStyles", source.FullName, true);
    }

    public override bool TryModify(SeDoc d, out object? before, out object? after, out string? note)
    {
        note = null;
        before = Read(d);
        var styles = Styles(d);
        var first = Com.Names(styles).FirstOrDefault() ?? string.Empty;
        string name = "SyncTest " + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture);
        foreach (var args in new[] { new object[] { name, first }, new object[] { name, string.Empty }, new object[] { name } })
        {
            try { Com.Call(styles, "Add", args); }
            catch (Exception ex) { note = ex.Message; continue; }
            after = Read(d);
            if (!Value.Equal(before, after)) { note = null; return true; }
        }
        after = before;
        return false;
    }
}

/// <summary>Ebenen: fehlende Ebenen werden im Ziel angelegt (keine werden gelöscht). Zeichnung: je Arbeitsblatt.</summary>
public sealed class LayersAccessor : Accessor
{
    private static List<object> Owners(SeDoc d) =>
        d.Kind == DocKind.Draft ? SheetAccessor.WorkingSheets(d) : [d.Doc];

    private static string NamesOf(object owner)
    {
        var names = Com.Names(Com.Get(owner, "Layers")!);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", names);
    }

    public override object? Read(SeDoc d)
    {
        var owners = Owners(d);
        return d.Kind == DocKind.Draft ? owners.Select(o => (object?)NamesOf(o)).ToArray() : NamesOf(owners[0]);
    }

    public override void Write(SeDoc d, object? value)
    {
        var owners = Owners(d);
        var values = value as object?[] ?? [value];
        for (int i = 0; i < Math.Min(owners.Count, values.Length); i++)
        {
            var layers = Com.Get(owners[i], "Layers")!;
            var have = new HashSet<string>(Com.Names(layers), StringComparer.OrdinalIgnoreCase);
            foreach (var n in (values[i] as string ?? string.Empty).Split(", ", StringSplitOptions.RemoveEmptyEntries))
                if (have.Add(n)) Com.Call(layers, "Add", n);
        }
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        static string Add(object? s) => s is string t && t.Length > 0 ? t + ", SyncTest" : "SyncTest";
        yield return current is object?[] arr ? arr.Select(x => (object?)Add(x)).ToArray() : Add(current);
    }
}

/// <summary>Nur lesbare Sammlungen (benannte Ansichten, Aufkleber, Zonen, Hintergrundblätter).</summary>
public sealed class NamesAccessor : Accessor
{
    public required string Path { get; init; }

    public override string? NotSupported => Lang.T("Err.CollectionNotSupported");

    public override object? Read(SeDoc d)
    {
        object o = d.Doc;
        foreach (var part in Path.Split('.'))
            o = Com.Get(o, part) ?? throw new InvalidOperationException(part);
        var names = Com.Names(o);
        return $"{names.Count}: {string.Join(", ", names)}";
    }
}

// ====================================================================== Darstellung

/// <summary>Aktive Darstellung des ersten Fensters (View.Style bzw. View.ViewStyle.*).</summary>
public sealed class ViewAccessor : Accessor
{
    public required string Property { get; init; }
    public required bool OnViewStyle { get; init; }

    private object Target(SeDoc d)
    {
        var view = d.View;
        return OnViewStyle ? Com.Get(view, "ViewStyle") ?? throw new InvalidOperationException("ViewStyle") : view;
    }

    public override object? Read(SeDoc d)
    {
        if (!OnViewStyle)
        {
            // View.Style ist meist leer; maßgeblich ist der Name der aktiven Ansichtsformatvorlage
            var vs = Com.Get(d.View, "ViewStyle");
            var name = vs is null ? null : Com.Get(vs, "StyleName") as string;
            return string.IsNullOrEmpty(name) ? Com.Get(d.View, "Style") : name;
        }
        return Com.Get(Target(d), Property);
    }

    public override void Write(SeDoc d, object? value)
    {
        if (OnViewStyle) { Com.Set(Target(d), Property, value); return; }
        var name = value as string ?? throw new ArgumentException(nameof(value));
        var styles = Com.Get(d.Doc, "ViewStyles")!;
        var style = Com.Items(styles).FirstOrDefault(s => string.Equals(Com.NameOf(s), name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(Lang.T("Err.ViewStyleMissing", name));
        try { Com.Set(d.View, "ViewStyle", style); }
        catch { Com.Set(d.View, "Style", name); }
    }

    public override void Apply(SeDoc source, SeDoc target, object? captured)
    {
        // Skybox-Typ „undefiniert“ (-1, z. B. bei Baugruppen ohne Skybox) ist nicht schreibbar: nichts zu übertragen
        if (Property == "SkyboxType" && captured is not null && Convert.ToInt32(captured, System.Globalization.CultureInfo.InvariantCulture) < 0) return;
        base.Apply(source, target, captured);
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        if (!OnViewStyle && Com.Get(d.Doc, "ViewStyles") is { } styles)
            return Com.Names(styles).Where(n => !string.Equals(n, current as string, StringComparison.OrdinalIgnoreCase)).Cast<object?>();
        if (Property == "BackgroundImageFile") return []; // Dateipfad, nicht frei wählbar
        return Value.Variants(current);
    }
}

/// <summary>Bodenspiegelung: Spiegelebenen (oben/rechts/vorne) bzw. deren Transparenz.</summary>
public sealed class ReflectivePlaneAccessor : Accessor
{
    public required bool Transparency { get; init; }

    private static readonly string[] Planes = ["igTopPlane", "igRightPlane", "igFrontPlane"];

    public override object? Read(SeDoc d)
    {
        if (Transparency)
        {
            bool on; int t;
            if (d.Kind == DocKind.SheetMetal) ((SolidEdgePart.SheetMetalDocument)d.Doc).GetReflectivePlaneTransparency(out on, out t);
            else ((SolidEdgePart.PartDocument)d.Doc).GetReflectivePlaneTransparency(out on, out t);
            return new object?[] { on, t };
        }
        var list = new List<object?>();
        foreach (var p in Planes)
        {
            var c = (SolidEdgePart.ReflectivePlaneConstants)Com.Constant("ReflectivePlaneConstants", p);
            bool on; double dist;
            if (d.Kind == DocKind.SheetMetal) ((SolidEdgePart.SheetMetalDocument)d.Doc).GetReflectivePlane(c, out on, out dist);
            else ((SolidEdgePart.PartDocument)d.Doc).GetReflectivePlane(c, out on, out dist);
            list.Add(on);
            list.Add(dist);
        }
        return list.ToArray();
    }

    public override void Write(SeDoc d, object? value)
    {
        var v = value as object?[] ?? throw new ArgumentException(nameof(value));
        if (Transparency)
        {
            bool on = Convert.ToBoolean(v[0], CultureInfo.InvariantCulture); int t = Convert.ToInt32(v[1], CultureInfo.InvariantCulture);
            if (d.Kind == DocKind.SheetMetal) ((SolidEdgePart.SheetMetalDocument)d.Doc).SetReflectivePlaneTransparency(on, t);
            else ((SolidEdgePart.PartDocument)d.Doc).SetReflectivePlaneTransparency(on, t);
            return;
        }
        for (int i = 0; i < Planes.Length; i++)
        {
            var c = (SolidEdgePart.ReflectivePlaneConstants)Com.Constant("ReflectivePlaneConstants", Planes[i]);
            bool on = Convert.ToBoolean(v[2 * i], CultureInfo.InvariantCulture); double dist = Convert.ToDouble(v[2 * i + 1], CultureInfo.InvariantCulture);
            if (d.Kind == DocKind.SheetMetal) ((SolidEdgePart.SheetMetalDocument)d.Doc).SetReflectivePlane(c, on, dist);
            else ((SolidEdgePart.PartDocument)d.Doc).SetReflectivePlane(c, on, dist);
        }
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        if (current is not object?[] v) yield break;
        var a = (object?[])v.Clone();
        if (Transparency) { a[0] = true; a[1] = Convert.ToInt32(v[1], CultureInfo.InvariantCulture) == 40 ? 60 : 40; }
        else { a[0] = !Convert.ToBoolean(v[0], CultureInfo.InvariantCulture); a[1] = Convert.ToDouble(v[1], CultureInfo.InvariantCulture) + 0.01; }
        yield return a;
    }
}

/// <summary>Basisformatvorlagen (Farbmanager). Wert = Name der Flächenformatvorlage; sie muss im Ziel vorhanden sein.</summary>
public sealed class BaseStyleAccessor : Accessor
{
    public required string EnumType { get; init; }
    public required string Member { get; init; }

    private int Constant => Com.Constant(EnumType, Member);

    public override object? Read(SeDoc d)
    {
        SolidEdgeFramework.FaceStyle? fs = null;
        switch (d.Kind)
        {
            case DocKind.Part: ((SolidEdgePart.PartDocument)d.Doc).GetBaseStyle((SolidEdgePart.PartBaseStylesConstants)Constant, out fs); break;
            case DocKind.SheetMetal: ((SolidEdgePart.SheetMetalDocument)d.Doc).GetBaseStyle((SolidEdgePart.PartBaseStylesConstants)Constant, out fs); break;
            case DocKind.Assembly: ((SolidEdgeAssembly.AssemblyDocument)d.Doc).GetBaseStyle((SolidEdgeAssembly.AssemblyBaseStylesConstants)Constant, out fs); break;
            default: throw new NotSupportedException();
        }
        return fs is null ? string.Empty : Com.NameOf(fs) ?? string.Empty;
    }

    public override void Write(SeDoc d, object? value)
    {
        var name = value as string;
        if (string.IsNullOrEmpty(name)) throw new InvalidOperationException(Lang.T("Err.NoBaseStyle"));
        var styles = Com.Get(d.Doc, "FaceStyles")!;
        var fs = Com.Items(styles).FirstOrDefault(s => string.Equals(Com.NameOf(s), name, StringComparison.OrdinalIgnoreCase)) as SolidEdgeFramework.FaceStyle
            ?? throw new InvalidOperationException(Lang.T("Err.FaceStyleMissing", name));
        switch (d.Kind)
        {
            case DocKind.Part: ((SolidEdgePart.PartDocument)d.Doc).SetBaseStyle((SolidEdgePart.PartBaseStylesConstants)Constant, fs); break;
            case DocKind.SheetMetal: ((SolidEdgePart.SheetMetalDocument)d.Doc).SetBaseStyle((SolidEdgePart.PartBaseStylesConstants)Constant, fs); break;
            case DocKind.Assembly: ((SolidEdgeAssembly.AssemblyDocument)d.Doc).SetBaseStyle((SolidEdgeAssembly.AssemblyBaseStylesConstants)Constant, fs); break;
        }
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current) =>
        Com.Names(Com.Get(d.Doc, "FaceStyles")!).Where(n => !string.Equals(n, current as string, StringComparison.OrdinalIgnoreCase)).Take(5);
}

// ====================================================================== Parameter

/// <summary>Application.Get/SetGlobalParameter – wirkt auf das aktive Dokument, daher wird es vorher aktiviert.</summary>
public sealed class AppGlobalAccessor : Accessor
{
    public required string EnumType { get; init; }
    public required string Member { get; init; }

    public override bool NeedsActivation => true;

    private SolidEdgeFramework.ApplicationGlobalConstants Constant => (SolidEdgeFramework.ApplicationGlobalConstants)Com.Constant(EnumType, Member);

    public override object? Read(SeDoc d)
    {
        var c = Constant;
        if (!d.IsActive) d.Activate();
        object v = null!;
        ((SeApplication)d.App).GetGlobalParameter(c, ref v);
        return v;
    }

    public override void Write(SeDoc d, object? value)
    {
        var c = Constant;
        if (!d.IsActive) d.Activate();
        d.App.SetGlobalParameter(c, value);
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        if (current is string s)
        {
            // Zuordnungen und Kantenstile verweisen auf Formatvorlagen gleichen Namens
            string? coll = Member.Contains("DimensionStyle") ? "DimensionStyles" : Member.Contains("Style") ? "LinearStyles" : null;
            if (coll is not null)
                return Com.Names(Com.Get(d.Doc, coll)!).Where(n => !string.Equals(n, s, StringComparison.OrdinalIgnoreCase)).Take(5).Cast<object?>();
        }
        return Value.Variants(current);
    }
}

/// <summary>Dokument.Get/SetGlobalParameter (Teil, Blech, Baugruppe, Zeichnung).</summary>
public sealed class DocGlobalAccessor : Accessor
{
    public required string EnumType { get; init; }
    public required string Member { get; init; }

    public override object? Read(SeDoc d)
    {
        int c = Com.Constant(EnumType, Member);
        object v;
        switch (d.Kind)
        {
            case DocKind.Part: ((SolidEdgePart.PartDocument)d.Doc).GetGlobalParameter((SolidEdgePart.PartGlobalConstants)c, out v); break;
            case DocKind.SheetMetal: ((SolidEdgePart.SheetMetalDocument)d.Doc).GetGlobalParameter((SolidEdgePart.SheetMetalGlobalConstants)c, out v); break;
            case DocKind.Assembly: ((SolidEdgeAssembly.AssemblyDocument)d.Doc).GetGlobalParameter((SolidEdgeAssembly.AssemblyGlobalConstants)c, out v); break;
            case DocKind.Draft: ((SolidEdgeDraft.DraftDocument)d.Doc).GetGlobalParameter((SolidEdgeDraft.DraftGlobalConstants)c, out v); break;
            default: throw new NotSupportedException();
        }
        return v;
    }

    public override void Write(SeDoc d, object? value)
    {
        int c = Com.Constant(EnumType, Member);
        switch (d.Kind)
        {
            case DocKind.Part: ((SolidEdgePart.PartDocument)d.Doc).SetGlobalParameter((SolidEdgePart.PartGlobalConstants)c, value); break;
            case DocKind.SheetMetal: ((SolidEdgePart.SheetMetalDocument)d.Doc).SetGlobalParameter((SolidEdgePart.SheetMetalGlobalConstants)c, value); break;
            case DocKind.Assembly: ((SolidEdgeAssembly.AssemblyDocument)d.Doc).SetGlobalParameter((SolidEdgeAssembly.AssemblyGlobalConstants)c, value); break;
            case DocKind.Draft: ((SolidEdgeDraft.DraftDocument)d.Doc).SetGlobalParameter((SolidEdgeDraft.DraftGlobalConstants)c, value); break;
            default: throw new NotSupportedException();
        }
    }
}

/// <summary>Einfache Eigenschaft am Dokument bzw. an FilePreferences.</summary>
public sealed class PropertyAccessor : Accessor
{
    public required string Path { get; init; }

    private (object Owner, string Name) Resolve(SeDoc d)
    {
        object o = d.Doc;
        var parts = Path.Split('.');
        for (int i = 0; i < parts.Length - 1; i++)
            o = Com.Get(o, parts[i]) ?? throw new InvalidOperationException(parts[i]);
        return (o, parts[^1]);
    }

    public override object? Read(SeDoc d) { var (o, n) = Resolve(d); return Com.Get(o, n); }
    public override void Write(SeDoc d, object? value) { var (o, n) = Resolve(d); Com.Set(o, n, value); }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        if (Path == "ActiveConfiguration" && Com.Get(d.Doc, "Configurations") is { } configs)
            return Com.Names(configs).Where(n => n != current as string).Cast<object?>();
        return Value.Variants(current);
    }
}

// ====================================================================== Zeichnung: Blätter

/// <summary>Eigenschaft je Arbeitsblatt (Sheet bzw. Sheet.SheetSetup); Zuordnung Quelle → Ziel über die Reihenfolge.</summary>
public sealed class SheetAccessor : Accessor
{
    public required bool OnSetup { get; init; }
    public required string Property { get; init; }

    public override string? NotSupported => Property switch
    {
        "DrawingViewForSheetScale" => Lang.T("Err.ObjectReference"),
        "IsManualSheetScale" => Lang.T("Err.NotWritable"),
        _ => null,
    };

    public static List<object> WorkingSheets(SeDoc d)
    {
        try
        {
            var section = Com.Get(Com.Get(d.Doc, "Sections")!, "WorkingSection")!;
            return Com.Items(Com.Get(section, "Sheets")!);
        }
        catch
        {
            return Com.Items(Com.Get(d.Doc, "Sheets")!);
        }
    }

    private static List<object> BackgroundSheets(SeDoc d) =>
        Com.Items(Com.Get(Com.Get(Com.Get(d.Doc, "Sections")!, "BackgroundSection")!, "Sheets")!);

    private object Owner(object sheet) => OnSetup ? Com.Get(sheet, "SheetSetup")! : sheet;

    private object? ReadOne(object sheet)
    {
        if (!OnSetup && Property == "Background")
            return Com.Get(sheet, "Background") is { } bg ? Com.NameOf(bg) : string.Empty;
        var v = Com.Get(Owner(sheet), Property);
        return v is not null && System.Runtime.InteropServices.Marshal.IsComObject(v) ? Com.NameOf(v) ?? "[COM]" : v;
    }

    public override object? Read(SeDoc d) => WorkingSheets(d).Select(ReadOne).ToArray();

    public override void Write(SeDoc d, object? value)
    {
        if (NotSupported is { } reason) throw new NotSupportedException(reason);
        var values = value as object?[] ?? [value];
        var sheets = WorkingSheets(d);
        for (int i = 0; i < Math.Min(values.Length, sheets.Count); i++)
        {
            if (Value.Equal(ReadOne(sheets[i]), values[i])) continue;
            if (!OnSetup && Property == "Background")
            {
                var name = values[i] as string;
                var bg = BackgroundSheets(d).FirstOrDefault(s => string.Equals(Com.NameOf(s), name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException(Lang.T("Err.BackgroundMissing", name));
                Com.Set(sheets[i], "Background", bg);
            }
            else Com.Set(Owner(sheets[i]), Property, values[i]);
        }
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        if (current is not object?[] cur || cur.Length == 0) yield break;
        if (!OnSetup && Property == "Background")
        {
            foreach (var n in BackgroundSheets(d).Select(s => Com.NameOf(s)).Where(n => n != cur[0] as string).Take(3))
                yield return cur.Select((_, i) => i == 0 ? n : cur[i]).ToArray();
            yield break;
        }
        var variants = cur.Select(v => Value.Variants(v).ToList()).ToList();
        int max = variants.Max(v => v.Count);
        for (int k = 0; k < max; k++)
            yield return cur.Select((v, i) => k < variants[i].Count ? variants[i][k] : v).ToArray();
    }
}

// ====================================================================== Aktive Formatvorlage, Zuordnungen, Methodenpaare

/// <summary>
/// Aktive Formatvorlage einer Sammlung (<c>DimensionStyles.Active</c>, <c>DrawingViewStyles.Active</c> …), Wert = Name.
/// Die Formatvorlage muss im Ziel vorhanden sein (ggf. vorher die Formatvorlagen-Sammlung mit übertragen).
/// </summary>
public sealed class ActiveStyleAccessor : Accessor
{
    public required string Collection { get; init; }

    private object Styles(SeDoc d) => Com.Get(d.Doc, Collection) ?? throw new InvalidOperationException(Collection);

    public override object? Read(SeDoc d) => Com.Get(Styles(d), "Active");

    public override void Write(SeDoc d, object? value)
    {
        var name = value as string;
        if (string.IsNullOrEmpty(name)) return; // Quelle ohne aktive Formatvorlage: nichts zu setzen
        var styles = Styles(d);
        try { Com.Set(styles, "Active", name); }
        catch (Exception ex)
        {
            if (!Com.Names(styles).Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException(Lang.T("Err.StyleMissing", name, Collection));
            throw new InvalidOperationException(ex.Message, ex);
        }
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current) =>
        Com.Names(Styles(d)).Where(n => !string.Equals(n, current as string, StringComparison.OrdinalIgnoreCase)).Take(5);
}

/// <summary>
/// Parametrisierte Eigenschaft der Zeichnungs-Präferenzen, z. B. <c>FilePreferences.DVStyleNameFromTable(typ)</c>
/// (Zuordnung der Zeichnungsansichts-Formatvorlagen) oder <c>FilePreferences.DVEdgeStyleName(typ)</c> (Kantenstile).
/// </summary>
public sealed class IndexedPreferenceAccessor : Accessor
{
    public required string Property { get; init; }
    public required string EnumType { get; init; }
    public required string Member { get; init; }

    private static object Prefs(SeDoc d) => Com.Get(d.Doc, "FilePreferences") ?? throw new InvalidOperationException("FilePreferences");

    public override object? Read(SeDoc d) => Com.Get(Prefs(d), Property, Com.Constant(EnumType, Member));

    public override void Write(SeDoc d, object? value) => Com.SetIndexed(Prefs(d), Property, Com.Constant(EnumType, Member), value);

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        // Werte sind Namen von Formatvorlagen: Ansichtsformatvorlagen bzw. Linienformatvorlagen
        var coll = Property.Contains("EdgeStyle") ? "LinearStyles" : "DrawingViewStyles";
        if (current is string s && Com.Get(d.Doc, coll) is { } styles)
            return Com.Names(styles).Where(n => !string.Equals(n, s, StringComparison.OrdinalIgnoreCase)).Take(5).Cast<object?>();
        return Value.Variants(current);
    }
}

/// <summary>Einstellungen, die nur über ein Get…/Set…-Methodenpaar mit mehreren Werten erreichbar sind.</summary>
public sealed class MethodPairAccessor : Accessor
{
    public required string Method { get; init; }

    private const int DispEBadIndex = unchecked((int)0x8002000B);

    public override object? Read(SeDoc d)
    {
        switch (Method)
        {
            case "DraftDocument.GetSymbolFileOrigin":
                try
                {
                    double x = 0, y = 0;
                    ((SolidEdgeDraft.DraftDocument)d.Doc).GetSymbolFileOrigin(ref x, ref y);
                    return new object?[] { x, y };
                }
                catch (System.Runtime.InteropServices.COMException ex) when (ex.HResult == DispEBadIndex)
                {
                    return null; // Ursprung nicht gesetzt
                }
            case "AssemblyDocument.ItemNumbers.GetItemNumberPreferences":
            {
                var items = ((SolidEdgeAssembly.AssemblyDocument)d.Doc).ItemNumbers;
                items.GetItemNumberPreferences(out var mode, out bool expand, out int start, out int inc);
                return new object?[] { (int)mode, expand, start, inc };
            }
        }
        throw new NotSupportedException(Method);
    }

    public override void Write(SeDoc d, object? value)
    {
        if (value is null) return; // Quelle ohne Wert (z. B. Symbol-Ursprung nicht gesetzt): nichts zu übertragen
        var v = value as object?[] ?? throw new ArgumentException(nameof(value));
        var ci = CultureInfo.InvariantCulture;
        switch (Method)
        {
            case "DraftDocument.GetSymbolFileOrigin":
                ((SolidEdgeDraft.DraftDocument)d.Doc).SetSymbolFileOrigin(Convert.ToDouble(v[0], ci), Convert.ToDouble(v[1], ci));
                return;
            case "AssemblyDocument.ItemNumbers.GetItemNumberPreferences":
                ((SolidEdgeAssembly.AssemblyDocument)d.Doc).ItemNumbers.SetItemNumberPreferences(
                    (SolidEdgeAssembly.ItemNumberModeConstants)Convert.ToInt32(v[0], ci), Convert.ToBoolean(v[1], ci),
                    Convert.ToInt32(v[2], ci), Convert.ToInt32(v[3], ci));
                return;
        }
        throw new NotSupportedException(Method);
    }

    public override IEnumerable<object?> Alternatives(SeDoc d, object? current)
    {
        switch (Method)
        {
            case "DraftDocument.GetSymbolFileOrigin":
                var o = current as object?[];
                double x = o is null ? 0 : Convert.ToDouble(o[0], CultureInfo.InvariantCulture);
                yield return new object?[] { x + 0.01, 0.02 };
                break;
            case "AssemblyDocument.ItemNumbers.GetItemNumberPreferences" when current is object?[] v:
                yield return new object?[] { v[0], v[1], Convert.ToInt32(v[2], CultureInfo.InvariantCulture) + 4, Convert.ToInt32(v[3], CultureInfo.InvariantCulture) + 1 };
                break;
        }
    }
}

/// <summary>Eigenschaft ohne bekannte Übertragung.</summary>
public sealed class UnsupportedAccessor : Accessor
{
    public required string Reason { get; init; }
    public override string? NotSupported => Reason;
    public override object? Read(SeDoc d) => throw new NotSupportedException(Reason);
}
