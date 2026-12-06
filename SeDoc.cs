using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

using SeApplication = SolidEdgeFramework.Application;
using SeDocument = SolidEdgeFramework.SolidEdgeDocument;
using DocType = SolidEdgeFramework.DocumentTypeConstants;

namespace SE_SyncProp;

/// <summary>Ein Solid-Edge-Dokument mit Typ und Hilfen für Fenster/Aktivierung.</summary>
public sealed class SeDoc
{
    public SeApplication App { get; }
    public SeDocument Doc { get; }
    public DocKind Kind { get; }
    /// <summary>Vom Makro geöffnet (wird danach wieder geschlossen).</summary>
    public bool OpenedByMacro { get; init; }

    public SeDoc(SeApplication app, SeDocument doc, DocKind kind)
    {
        App = app;
        Doc = doc;
        Kind = kind;
    }

    public string FullName { get { try { return Doc.FullName ?? string.Empty; } catch { return string.Empty; } } }
    public string Name
    {
        get
        {
            var f = FullName;
            if (f.Length > 0) return Path.GetFileName(f);
            try { return Com.Get(Doc, "Name") as string ?? "?"; } catch { return "?"; }
        }
    }

    /// <summary>Dokument aktivieren (nötig für Application.Get/SetGlobalParameter).</summary>
    public void Activate()
    {
        try { Com.Call(Doc, "Activate"); }
        catch
        {
            var w = FirstWindow();
            if (w is not null) Com.Call(w, "Activate");
        }
    }

    public bool IsActive
    {
        get
        {
            try { return App.ActiveDocument is SeDocument a && Same(a, Doc); }
            catch { return false; }
        }
    }

    /// <summary>Erstes Fenster des Dokuments oder null.</summary>
    public object? FirstWindow()
    {
        try
        {
            var windows = Com.Get(Doc, "Windows");
            if (windows is null) return null;
            int n = Com.Count(windows);
            return n > 0 ? Com.Item(windows, 1) : null;
        }
        catch { return null; }
    }

    /// <summary>3D-Ansicht (View) des ersten Fensters.</summary>
    public object View => FirstWindow() is { } w && Com.Get(w, "View") is { } v
        ? v
        : throw new InvalidOperationException(Lang.T("Err.NoWindow", Name));

    public static bool Same(SeDocument a, SeDocument b)
    {
        if (ReferenceEquals(a, b)) return true;
        try
        {
            var fa = a.FullName; var fb = b.FullName;
            if (!string.IsNullOrEmpty(fa) && !string.IsNullOrEmpty(fb)) return string.Equals(fa, fb, StringComparison.OrdinalIgnoreCase);
        }
        catch { }
        return Marshal.GetIUnknownForObject(a) == Marshal.GetIUnknownForObject(b);
    }

    /// <summary>Typ eines geöffneten Dokuments; null = nicht unterstützt (z. B. Schweißbaugruppe .pwd).</summary>
    public static DocKind? KindOf(SeDocument d)
    {
        try
        {
            switch (d.Type)
            {
                case DocType.igPartDocument:
                case DocType.igSyncPartDocument: return DocKind.Part;
                case DocType.igSheetMetalDocument:
                case DocType.igSyncSheetMetalDocument: return DocKind.SheetMetal;
                case DocType.igAssemblyDocument:
                case DocType.igSyncAssemblyDocument: return DocKind.Assembly;
                case DocType.igDraftDocument: return DocKind.Draft;
            }
        }
        catch { }
        return null;
    }

    /// <summary>Typ anhand der Dateiendung; null = nicht unterstützt.</summary>
    public static DocKind? KindOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".par" => DocKind.Part,
        ".psm" => DocKind.SheetMetal,
        ".asm" => DocKind.Assembly,
        ".dft" => DocKind.Draft,
        _ => null,
    };

    public static string Extension(DocKind kind) => kind switch
    {
        DocKind.Part => ".par",
        DocKind.SheetMetal => ".psm",
        DocKind.Assembly => ".asm",
        DocKind.Draft => ".dft",
        _ => string.Empty,
    };

    /// <summary>Kurzname für Protokoll und Testergebnis.</summary>
    public static string Short(DocKind kind) => kind switch
    {
        DocKind.Part => "PAR",
        DocKind.SheetMetal => "PSM",
        DocKind.Assembly => "ASM",
        DocKind.Draft => "DFT",
        _ => "?",
    };
}

/// <summary>Spätes Binden (IDispatch) an COM-Objekte und Werte-Hilfen.</summary>
public static class Com
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

    public static object? Get(object o, string name, params object?[] args) =>
        Invoke(o, name, BindingFlags.GetProperty, args);

    public static void Set(object o, string name, object? value) =>
        Invoke(o, name, BindingFlags.SetProperty, [value]);

    /// <summary>Parametrisierte Eigenschaft setzen (z. B. FilePreferences.DVEdgeStyleName(typ) = wert).</summary>
    public static void SetIndexed(object o, string name, object? index, object? value) =>
        Invoke(o, name, BindingFlags.SetProperty, [index, value]);

    public static object? Call(object o, string name, params object?[] args) =>
        Invoke(o, name, BindingFlags.InvokeMethod, args);

    private static object? Invoke(object o, string name, BindingFlags kind, object?[] args)
    {
        try
        {
            return o.GetType().InvokeMember(name, kind | Flags, null, o, args.Length == 0 && kind != BindingFlags.SetProperty ? null : args, CultureInfo.InvariantCulture);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    /// <summary>Methode mit Ausgabeparametern (byref) aufrufen; gibt die Argumente nach dem Aufruf zurück.</summary>
    public static object?[] CallOut(object o, string name, object?[] args, params int[] byRef)
    {
        var mod = new ParameterModifier(args.Length);
        foreach (var i in byRef) mod[i] = true;
        try
        {
            o.GetType().InvokeMember(name, BindingFlags.InvokeMethod | Flags, null, o, args, [mod], CultureInfo.InvariantCulture, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
        return args;
    }

    public static int Count(object collection) => Convert.ToInt32(Get(collection, "Count"), CultureInfo.InvariantCulture);

    public static object Item(object collection, object index)
    {
        try { return Call(collection, "Item", index)!; }
        catch (MissingMethodException) { return Get(collection, "Item", index)!; }
    }

    /// <summary>Elemente einer COM-Sammlung (1-basiert über Count/Item, sonst über den Enumerator).</summary>
    public static List<object> Items(object collection)
    {
        var list = new List<object>();
        try
        {
            int n = Count(collection);
            for (int i = 1; i <= n; i++) list.Add(Item(collection, i));
            return list;
        }
        catch
        {
            list.Clear();
            if (collection is IEnumerable e)
                foreach (var x in e) if (x is not null) list.Add(x);
            return list;
        }
    }

    /// <summary>Name eines Objekts ("Name", bei Flächen-/Ansichtsformatvorlagen "StyleName").</summary>
    public static string? NameOf(object o)
    {
        try { return Get(o, "Name") as string; }
        catch
        {
            try { return Get(o, "StyleName") as string; } catch { return null; }
        }
    }

    /// <summary>Namen aller Elemente einer Sammlung.</summary>
    public static List<string> Names(object collection) =>
        Items(collection).Select(x => NameOf(x) ?? "?").ToList();

    /// <summary>Wert einer Konstanten (Enum der Interop-Bibliotheken) nach Typ- und Elementname.</summary>
    public static int Constant(string enumType, string member)
    {
        foreach (var t in EnumTypes(enumType))
            if (Enum.GetNames(t).Contains(member))
                return Convert.ToInt32(Enum.Parse(t, member), CultureInfo.InvariantCulture);
        if (KnownConstants.TryGetValue(member, out var v)) return v;
        throw new NotSupportedException(Lang.T("Err.UnknownConstant", enumType + "." + member));
    }

    /// <summary>Konstanten, die in der Typbibliothek fehlen, deren Wert aber bekannt ist (Protokoll SE_Dateieinstellungen.md).</summary>
    private static readonly Dictionary<string, int> KnownConstants = new(StringComparer.Ordinal)
    {
        ["seDraftTableShowPropertyText"] = 7,
    };

    private static readonly Assembly[] InteropAssemblies =
    [
        typeof(SolidEdgeFramework.Application).Assembly,
        typeof(SolidEdgePart.PartDocument).Assembly,
        typeof(SolidEdgeAssembly.AssemblyDocument).Assembly,
        typeof(SolidEdgeDraft.DraftDocument).Assembly,
        typeof(SolidEdgeConstants.PartGlobalConstants).Assembly,
        typeof(SolidEdgeFrameworkSupport.DimensionStyles).Assembly,
    ];

    private static IEnumerable<Type> EnumTypes(string name)
    {
        foreach (var a in InteropAssemblies.Distinct())
        {
            Type[] types;
            try { types = a.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t is not null).ToArray()!; }
            foreach (var t in types)
                if (t.IsEnum && t.Name == name) yield return t;
        }
    }
}

/// <summary>Darstellung und Vergleich von Eigenschaftswerten.</summary>
public static class Value
{
    public const string Null = "(leer)";

    public static string Format(object? v)
    {
        switch (v)
        {
            case null: return Null;
            case string s: return s;
            case bool b: return b ? "True" : "False";
            case double d: return d.ToString("G12", CultureInfo.InvariantCulture);
            case float f: return f.ToString("G7", CultureInfo.InvariantCulture);
            case Enum e: return Convert.ToInt64(e, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            case IFormattable x: return x.ToString(null, CultureInfo.InvariantCulture);
            case object?[] arr: return string.Join(" | ", arr.Select(Format));
            case Array arr: return string.Join(" | ", arr.Cast<object?>().Select(Format));
        }
        if (Marshal.IsComObject(v)) return Com.NameOf(v) is { } n ? "[" + n + "]" : "[COM]";
        return v.ToString() ?? Null;
    }

    public static bool Equal(object? a, object? b)
    {
        if (a is object?[] aa && b is object?[] bb)
            return aa.Length == bb.Length && aa.Zip(bb).All(p => Equal(p.First, p.Second));
        if (IsNumber(a) && IsNumber(b))
        {
            double x = Convert.ToDouble(a, CultureInfo.InvariantCulture), y = Convert.ToDouble(b, CultureInfo.InvariantCulture);
            return Math.Abs(x - y) <= 1e-9 * Math.Max(1.0, Math.Max(Math.Abs(x), Math.Abs(y)));
        }
        return Format(a) == Format(b);
    }

    public static bool IsNumber(object? v) => v is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or Enum;

    /// <summary>Andere Werte gleichen Typs (für Tests: einen Wert im Original verändern).</summary>
    public static IEnumerable<object?> Variants(object? v)
    {
        switch (v)
        {
            case bool b: yield return !b; break;
            case short s:
                foreach (var x in new[] { s + 1, s - 1, 1, 0, 2 }) if (x != s) yield return (short)x;
                break;
            case int i:
                if (i > 0xFFFF) { yield return i ^ 0x203040; yield break; } // Farbe (RGB)
                foreach (var x in new[] { i + 1, i - 1, 1, 0, 2, 3 }) if (x != i) yield return x;
                break;
            case uint u: yield return u ^ 0x203040u; break;
            case double d:
                if (d == 0) { yield return 0.001; yield return 1.0; yield return 0.5; }
                else if (d > 0 && d < 1) { yield return d * 0.9; yield return d / 2; yield return d + 0.001; }
                else { yield return d * 1.25; yield return d * 0.8; yield return d + 0.001; yield return 0.5; }
                break;
            case float f: yield return f * 1.25f; yield return f + 1f; break;
            case string s:
                yield return s.Length == 0 ? "SyncTest" : s + "_Sync";
                break;
        }
    }
}
