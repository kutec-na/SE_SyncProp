using SolidEdgeFramework;

namespace SE_SyncProp;

/// <summary>
/// Hintergrund und Beleuchtung der aktiven Ansichtsformatvorlage (Einzelteil, Blechteil, Baugruppe), die nur über
/// Methoden erreichbar sind: Farbverlauf (Get/SetGradientBackground, Get/SetGradientColor), Lichtquellen
/// (NumLights, Get/SetLight…, AddLight/DeleteLight) und Skybox (Ausrichtung, Bilddateien der Seiten).
/// API-Namen: Window.View.ViewStyle.GetGradientBackground | GetLights | GetSkybox.
/// </summary>
public sealed class ViewStyleMethodAccessor : Accessor
{
    public required string Method { get; init; }

    private const int GradientColors = 8, SkyboxSides = 6;

    private static ViewStyle Style(SeDoc d) =>
        Com.Get(d.View, "ViewStyle") as ViewStyle ?? throw new InvalidOperationException("ViewStyle");

    public override object? Read(SeDoc d)
    {
        var vs = Style(d);
        switch (Method)
        {
            case "GetGradientBackground":
            {
                vs.GetGradientBackground(out var type, out int c1, out int c2, out var x, out var y);
                var list = new List<object?> { (int)type, c1, c2, x, y };
                for (int i = 0; i < GradientColors; i++)
                    try { list.Add(vs.GetGradientColor(i)); } catch { list.Add(null); }
                return list.ToArray();
            }
            case "GetLights":
            {
                int n = vs.NumLights;
                var list = new List<object?> { n };
                for (int i = 0; i < n; i++)
                {
                    vs.GetLight(i, out float r, out float g, out float b, out float theta, out float phi);
                    vs.GetLightFlags(i, out int flags);
                    vs.GetLightIntensity(i, out float intensity);
                    list.AddRange([r, g, b, theta, phi, flags, intensity]);
                }
                return list.ToArray();
            }
            case "GetSkybox":
            {
                vs.GetSkyboxOrientation(out float dx, out float dy, out float dz, out float ux, out float uy, out float uz, out float fov);
                var list = new List<object?> { dx, dy, dz, ux, uy, uz, fov };
                for (int i = 0; i < SkyboxSides; i++)
                    try { list.Add(vs.GetSkyboxSideFilename(i)); } catch { list.Add(null); }
                return list.ToArray();
            }
        }
        throw new NotSupportedException(Method);
    }

    public override void Write(SeDoc d, object? value)
    {
        var v = value as object?[] ?? throw new ArgumentException(nameof(value));
        var vs = Style(d);
        int I(int i) => Convert.ToInt32(v[i], System.Globalization.CultureInfo.InvariantCulture);
        float F(int i) => Convert.ToSingle(v[i], System.Globalization.CultureInfo.InvariantCulture);
        switch (Method)
        {
            case "GetGradientBackground":
                vs.SetGradientBackground((SeGradientType)I(0), I(1), I(2), v[3] ?? Type.Missing, v[4] ?? Type.Missing);
                for (int i = 0; i < GradientColors && 5 + i < v.Length; i++)
                    if (v[5 + i] is not null)
                        try { vs.SetGradientColor(i, I(5 + i)); } catch { /* nur bei benutzerdefiniertem Verlauf */ }
                return;
            case "GetLights":
            {
                int want = I(0), have = vs.NumLights;
                while (have < want) { vs.AddLight(0f, 0f, 0f, 0f, 0f, out _); have = vs.NumLights; if (have >= want) break; }
                while (have > want) { vs.DeleteLight(have - 1); have = vs.NumLights; }
                for (int i = 0; i < want; i++)
                {
                    int o = 1 + i * 7;
                    // Reihenfolge wichtig: SetLightIntensity setzt die Farbe auf Grau, SetLight setzt die Flags zurück
                    vs.SetLightIntensity(i, F(o + 6));
                    vs.SetLight(i, F(o), F(o + 1), F(o + 2), F(o + 3), F(o + 4));
                    vs.SetLightFlags(i, I(o + 5));
                }
                return;
            }
            case "GetSkybox":
                // Quelle ohne Skybox (z. B. Baugruppe mit Skybox-Typ „undefiniert“): nichts übertragen
                if (Enumerable.Range(0, Math.Min(7, v.Length)).All(i => F(i) == 0f)
                    && v.Skip(7).All(f => string.IsNullOrEmpty(f as string))) return;
                vs.SetSkyboxOrientation(F(0), F(1), F(2), F(3), F(4), F(5), F(6));
                for (int i = 0; i < SkyboxSides && 7 + i < v.Length; i++)
                {
                    var file = v[7 + i] as string;
                    if (string.IsNullOrEmpty(file)) vs.SkyboxClear(i);
                    else vs.SetSkyboxSideFilename(i, file);
                }
                return;
        }
        throw new NotSupportedException(Method);
    }

    public override bool TryModify(SeDoc d, out object? before, out object? after, out string? note)
    {
        note = null;
        before = Read(d);
        var v = ((object?[])before!).ToArray();
        switch (Method)
        {
            case "GetGradientBackground": v[1] = Convert.ToInt32(v[1]) == 0x00FF00 ? 0x0000FF : 0x00FF00; break;
            case "GetLights" when v.Length > 1 + 7: v[1 + 7 + 6] = Convert.ToSingle(v[1 + 7 + 6]) > 0.5f ? 0.2f : 0.8f; break;
            case "GetSkybox": v[6] = Convert.ToSingle(v[6]) + 0.1f; break;
            default: after = before; note = Lang.T("Test.ValueIgnored", Value.Format(before)); return false;
        }
        try { Write(d, v); } catch (Exception ex) { after = before; note = ex.Message; return false; }
        after = Read(d);
        return !Value.Equal(before, after);
    }
}
