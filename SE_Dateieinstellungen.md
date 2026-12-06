# Solid Edge 2025 – Einstellungen, die in der Datei gespeichert werden

Stand: 15.11.2026, ergänzt 06.12.2026 (Durchsicht *Datei › Einstellungen › Optionen*, Abschnitt 12; Nachweis an Baugruppen-Kopie, Abschnitt 13) · Solid Edge 2025 (225.00.00.114) · ermittelt per COM-API an den Testdateien im Ordner `test` (nicht veröffentlicht)

## Zweck und Vorgehen

Gesucht sind die Einstellungen, die **nicht global** (Registry/Benutzerprofil) gelten, sondern **pro Datei** gespeichert werden (Einzelteil `.par`/`.psm`, Baugruppe `.asm`, Zeichnung `.dft`). Diese Einstellungen werden beim Öffnen einer Datei aus der Datei übernommen und überschreiben die globale Vorgabe.

Die Testdateien wurden nacheinander per COM geöffnet (ohne zu speichern) und ausgelesen:

1. Alle 494 Parameter aus `ApplicationGlobalConstants` (`Application.GetGlobalParameter`) wurden je aktiver Datei gelesen. Parameter, deren Wert sich **mit der aktiven Datei ändert**, stammen aus der Datei.
2. Die Objekte an der Datei selbst wurden ausgelesen: `GetGlobalParameter` am Dokument, `FilePreferences`, `UnitsOfMeasure`, Formatvorlagen-Sammlungen, `SheetSetup`, `ViewStyles`, Dokumenteigenschaften.

Testdateien:

| Kürzel | Datei |
|---|---|
| PAR | `KTN_261114K1000_Klotz mit Loch.par` |
| ASM | `KTN_261114K1001_Turm mit Loch.asm` |
| DFT‑INT | `KTN_261114K1000_Klotz mit Loch_INT.dft` |
| DFT‑KTN | `KTN_261114K1000_Klotz mit Loch_KTN.dft` |
| DFT‑SE | `KTN_261114K1000_Klotz mit Loch_SE.dft` |
| DFT‑Turm | `KTN_261114K1001_Turm mit Loch.dft` |

### Legende

Spalten **PAR / ASM / DFT**: ✓ = wird in diesem Dateityp gespeichert, – = gibt es in diesem Dateityp nicht.

Spalte **Nachweis**:

- **D** – nachgewiesen: Der Wert unterscheidet sich zwischen den Testdateien.
- **I** – indirekt nachgewiesen: Der `ApplicationGlobal`-Parameter liefert nur bei aktiver Datei des passenden Typs einen Wert (sonst `-1` oder leer), also liest Solid Edge ihn aus der Datei.
- **A** – laut API dateigebunden (Eigenschaft oder Methode am Dokument-Objekt), in den Testdateien aber gleich.
- **?** – Zuordnung plausibel, aber nicht verifiziert.

---

## 1. Einheiten

HMI: *Datei › Einstellungen › Optionen › Einheiten* (alle Umgebungen)
API: `Document.UnitsOfMeasure` → je Eintrag `Type` (`UnitTypeConstants`), `Units`, `Precision`

Alle Einheiten-Typen werden mit **Einheit und Genauigkeit** in jeder Datei gespeichert. **PAR ✓ · ASM ✓ · DFT ✓ · Nachweis D**

Werte, die sich zwischen den Testdateien unterscheiden (Rohwerte der API, Einheit als Code):

| Einheitentyp | PAR | ASM | DFT‑INT | DFT‑KTN | DFT‑SE | DFT‑Turm |
|---|---|---|---|---|---|---|
| Länge (1) – Genauigkeit | 2 | 2 | 2 | 2 | **3** | 2 |
| Winkel (2) – Einheit | 6 | 6 | 1 | 1 | 1 | 1 |
| Dichte (16) – Einheit | 4 | 4 | 7 | 7 | 7 | 7 |
| Wärmekapazität (30) – Einheit | 2 | 2 | 1 | 1 | 1 | 1 |
| Volumen (56) – Genauigkeit | 3 | 3 | 2 | 2 | 2 | 2 |
| Skalar (58) – Genauigkeit | 3 | 3 | 2 | 2 | 2 | 2 |

Vorhandene Typen in allen Dateien: Länge, Winkel, Masse, Temperatur, Winkelbeschleunigung, Winkelgeschwindigkeit, Fläche, Wärmeausdehnungskoeffizient, Dichte, Energie, Wärmeübergangskoeffizient, Kraft, Kraft/Fläche, Frequenz, Wärmekapazität, Wärmestrom/Fläche, Wärmestrom/Länge, Linearbeschleunigung, Geschwindigkeit, Masse/Länge, Leistung, Wärmeleitfähigkeit, Volumen, Skalar, Drehmoment, Energiedichte, Druck, Wärmeerzeugung, Temperaturgradient.

Für Zeichnungen kommt pro Blatt noch die Papiereinheit hinzu (siehe Abschnitt 6).

---

## 2. Formatvorlagen (Styles)

HMI: *Start/Ansicht › Formatvorlage* (Dialog „Formatvorlage“) bzw. *Datei › Einstellungen › Formatvorlagen*
API: Sammlungen am Dokument; Import über `Document.ImportStyles` / `ImportStyles2`

Alle Formatvorlagen gehören zur Datei. Eine neue Datei bekommt sie aus der Vorlage (Template), danach sind sie unabhängig.

| Formatvorlagen-Typ | API-Sammlung | PAR | ASM | DFT | Nachweis |
|---|---|---|---|---|---|
| Bemaßung | `DimensionStyles` | ✓ | ✓ | ✓ | D (DFT‑SE: 5 Stile ISO/ANSI; übrige DFT: 9 Stile inkl. DIN, DIN‑Koordinaten, DIN‑Position) |
| Text (Absatz) | `TextStyles` | ✓ | ✓ | ✓ | D (DFT‑SE: 1; übrige DFT: „Normal“, „Normal 2,5“) |
| Zeichen | `TextCharStyles` | ✓ | ✓ | ✓ | D |
| Linie | `LinearStyles` | ✓ | ✓ | ✓ | D (DFT‑SE: 11; übrige DFT: 14) |
| Füllung | `FillStyles` | ✓ | ✓ | ✓ | D (PAR 6, ASM 5, DFT 40) |
| Schraffurmuster | `HatchPatternStyles` | ✓ | ✓ | ✓ | D |
| Fläche (Farbe/Material/Textur) | `FaceStyles` | ✓ | ✓ | – | D (PAR 60, ASM 105) |
| Ansicht (3D-Darstellung) | `ViewStyles` | ✓ | ✓ | – | D (PAR 7, ASM 10) → Abschnitt 3 |
| Zeichnungsansicht | `DrawingViewStyles` | – | – | ✓ | D (DFT‑SE: „ISO (mm)“; übrige DFT: „DIN“) |
| Tabelle (Stückliste, Änderungshistorie …) | `TableStyles` | – | – | ✓ | D (DFT‑SE: 1; übrige DFT: 4) |
| Strichart | `DashStyles` | – | – | ✓ | A |
| SmartFrame | `SmartFrame2dStyles` | – | – | ✓ | A |
| Ebenen (Layer) | `Layers` (Blatt bzw. Dokument) | ✓ | ✓ | ✓ | A |

---

## 3. Darstellung: Ansichtsformatvorlagen (Ansicht › Formatvorlage)

HMI: Multifunktionsleiste *Ansicht › Gruppe Formatvorlage* (nur PAR/PSM/ASM)
API: `Document.ViewStyles` (benannte Stile), `Window.View.ViewStyle` (aktive Darstellung des Fensters), `Document.SetReflectivePlane` …

Die benannten Ansichtsformatvorlagen liegen in der Datei. Die Schalter der Gruppe *Formatvorlage* ändern die **aktive Darstellung des Fensters**. Diese wird mit der Datei gespeichert und kann vom benannten Stil abweichen. Beispiel: In PAR ist der Stil „Leicht“ aktiv, aber mit Perspektive = 1, obwohl der gespeicherte Stil „Leicht“ Perspektive = 0 hat.

| HMI-Element (Ansicht › Formatvorlage) | API (ViewStyle/Dokument) | PAR | ASM | DFT | Nachweis / Wert PAR ↔ ASM |
|---|---|---|---|---|---|
| Ansichtsformatvorlagen (Auswahl) | `View.Style`, `ViewStyle.StyleName` | ✓ | ✓ | – | D: „Leicht“ ↔ „Rendering“ |
| Bodenspiegelung | `ViewStyle.FloorReflection`, `Get/SetReflectivePlane`, `Get/SetReflectivePlaneTransparency` | ✓ | ✓ | – | D: 0 ↔ 1 |
| Bodenschatten | `ViewStyle.FloorShadow` | ✓ | ✓ | – | A |
| Hohe Qualität | `ViewStyle.HighQuality` | ✓ | ✓ | – | D: 0 ↔ 1 |
| Perspektive (inkl. Brennweite) | `ViewStyle.Perspective`, `FocalLength` | ✓ | ✓ | – | D: 1 ↔ 0, 50 ↔ 35 |
| Ansichtsüberschreibungen | `ViewStyle.AllowOverrides` | ✓ | ✓ | – | A |
| Hintergrund / Skybox | `BackgroundType`, `BackgroundImageFile`, `SkyboxType` | ✓ | ✓ | – | D: Verlauf 222222→FFFFFE ↔ 004B87→C0C0C0, Skybox 2 ↔ −1 |
| Beleuchtung | `NumLights`, `Ambient*` | ✓ | ✓ | – | D: 8 ↔ 3 Lichter |
| Render-Modus, Silhouetten, Reflexionen, Texturen, Bumpmaps, Schatten, Tiefenabdunklung, Antialiasing | `RenderMode`, `Silhouettes`, `Reflections`, `Textures`, `Bumpmaps`, `CastShadows`, `DropShadow`, `DepthFading`, `Antialias*` | ✓ | ✓ | – | A |
| Benannte Ansichten (Ansichtsausrichtungen) | `Document.NamedViews` | ✓ | ✓ | ✓ | A |
| Formatvorlage (Dialog) | → Abschnitt 2 | ✓ | ✓ | ✓ | D |
| Ansichtsformatvorlage (Dialog) | `ViewStyles` | ✓ | ✓ | – | D |
| Farbmanager | → Abschnitt 4 | ✓ | ✓ | – | A |
| Teil färben | → Abschnitt 4 | ✓ | ✓ | – | A |
| Aufkleber | `Document.Decals` | ✓ | ✓ | – | A |
| Einfarbige Kanten, Bildschärfe, Facettenkanten anzeigen | `ApplicationGlobal…DefaultSharpness`, `AutoSharpen*` | – | – | – | **global**: gleich in allen Dateien, keine Eigenschaft am Dokument gefunden (?) |

---

## 4. Farbmanager, Basisformatvorlagen, Teilefarben

HMI: *Ansicht › Formatvorlage › Farbmanager*, *Teil färben*, Konstruktions-/Flächenfarben
API: `PartDocument.Get/SetBaseStyle(PartBaseStylesConstants)`, `AssemblyDocument.Get/SetBaseStyle(AssemblyBaseStylesConstants)`, `AssemblyDocument.Apply/GetFeatureStyleOverride`

| Einstellung | PAR | ASM | DFT | Nachweis |
|---|---|---|---|---|
| Basisformatvorlage Teil/Baugruppe | ✓ | ✓ | – | A |
| Basisformatvorlage Konstruktionskörper | ✓ | ✓ | – | A |
| Basisformatvorlage Gewindezylinder | ✓ | ✓ | – | A |
| Basisformatvorlage Kurven | ✓ | ✓ | – | A |
| Basisformatvorlage Schweißnaht | ✓ | ✓ | – | A |
| Basisformatvorlage Schnittflächen | ✓ | ✓ | – | A |
| Flächen-/Feature-Farben („Teil färben“) | ✓ | ✓ (Überschreibungen je Vorkommen) | – | A |
| Farbmanager-Optionen „Individuelle Teile-Formatvorlagen verwenden“, „Flächenfarben anzeigen“ … | ? | ? | – | ? – liegen als `ApplicationGlobal…ColorManager*` vor, in den Testdateien gleich |

---

## 5. Bemaßungsstil-Zuordnung

HMI: *Datei › Einstellungen › Optionen › Bemaßungsformatvorlage* (Zuordnung je Elementtyp)
API: `Application.Get/SetGlobalParameter(seApplicationGlobalUseDimensionStyleElementMap…)`, wirkt auf das aktive Dokument

**PAR ✓ · ASM ✓ · DFT ✓ · Nachweis D**

| Elementtyp | PAR | ASM | DFT‑INT | DFT‑KTN | DFT‑SE | DFT‑Turm |
|---|---|---|---|---|---|---|
| Linear, Radial, Durchmesser (alle Varianten), Winkel, Fase | ISO (mm) | ISO (mm) | DIN | DIN | ISO (mm) | DIN |
| Koordinaten, Winkelkoordinaten | ISO (mm) | ISO (mm) | DIN‑Koordinaten | DIN‑Koordinaten | ISO (mm) | DIN‑Koordinaten |
| Positionsnummer (Balloon) | ISO (mm) | ISO (mm) | DIN‑Position | DIN‑Position | ISO (mm) | DIN‑Position |
| Mittellinie, Mittelkreuz, Lochkreis, Legenden, Hinweislinien, Verbinder, Oberflächensymbole, Schweißsymbole, Kantenzustand, Bezugsrahmen/-punkte/-stellen, Form-/Lagetoleranz, Blockbeschriftung | ISO (mm) | ISO (mm) | DIN | DIN | ISO (mm) | DIN |

Ob der Schalter „Bemaßungsstil-Zuordnung verwenden“ (`seApplicationGlobalUseDimensionStyleMapping`) auch in der Datei liegt, ist offen. Er war in allen Testdateien gleich (?).

---

## 6. Zeichnung: Blatt einrichten und Hintergrundblätter

HMI: *Datei › Einstellungen › Blatt einrichten*, Hintergrundansicht (*Ansicht › Hintergrund*)
API: `Sheet.SheetSetup`, `Sheet.Background`, `Sections.BackgroundSection.Sheets`

**nur DFT · Nachweis D**

| Einstellung | API | DFT‑INT | DFT‑KTN | DFT‑SE | DFT‑Turm |
|---|---|---|---|---|---|
| Blattgröße (Option, Breite × Höhe) | `SheetSizeOption`, `SheetWidth`, `SheetHeight` | A3 quer | A3 quer | **A2** | A3 quer |
| Zugeordnetes Hintergrundblatt | `Sheet.Background`, `BackgroundVisible` | A3-quer | A3-quer | A2-Blatt | A3-quer |
| Maßstab | `ScaleOption`, `IsManualSheetScale`, `DefaultDrawingViewScaleOption`, `DrawingViewForSheetScale` | −1 | −1 | −1 | **7** |
| Papiereinheit / Genauigkeit (Rohwerte) | `PaperUnits`, `PaperUnitsPrecision` | 1 / 2 | 1 / 2 | 1 / **3** | 1 / 2 |
| Ränder | `Top/Bottom/Left/RightMargin` | 0 | 0 | 0 | 0 |
| Erste Seitennummer | `FirstPageNumber` | 1 | 1 | 1 | 1 |
| Standard-Textmaßstab | `Sheet.DefaultTextScale` | 1 | 1 | 1 | 1 |
| Hintergrundblätter (Anzahl/Formate) | `Sections.BackgroundSection.Sheets` | 6 (A4 hoch … A0 quer) | 6 | **4** (A4 … A1 „‑Blatt“) | **7** (inkl. „Stückliste“) |
| Blattgruppen separat nummerieren | `FilePreferences.NumberSheetGroupsSeparately` | False | False | False | False |

Die Einrichtung gilt je Blatt, auch für Arbeits-, Hintergrund- und 2D‑Modellblätter.

---

## 7. Zeichnung: Zeichnungsnormen und Vorgaben für Zeichnungsansichten

HMI: *Datei › Einstellungen › Optionen › Zeichnungsnormen* und *› Zeichnungsansicht* (bzw. Assistent-Vorgaben)
API: `DraftDocument.FilePreferences.*` sowie `Application.GetGlobalParameter` mit aktivem DFT

**nur DFT**

### 7.1 Zeichnungsnormen

| Einstellung | API | Werte INT / KTN / SE / Turm | Nachweis |
|---|---|---|---|
| Projektionswinkel (1./3. Winkel) | `FilePreferences.DVProjectionAngle` (A); `…ProjectionAngleDraft` (?) | 0 / 0 / 0 / 0 | A |
| Gewindedarstellung | `FilePreferences.DVThreadDisplayMode`, `…ThreadDisplayMode` | 1 (in 3D: −1) | I |
| Kantenzustand-Norm | `…EdgeConditionDraft` | 0 (in 3D: −1) | I |
| Schweißsymbol-Norm | `…WeldSymbolsDraft` | 0 (in 3D: −1) | I |
| Normteile (Hardware) in Schnittansichten schneiden | `…CutHardwareSectionViews` | 1 (in 3D: −1) | I |
| Rippen in Schnittansichten schraffieren | `FilePreferences.DVHatchRibsInSectionViews`, `…HatchRibsSectionViews` | F / F / **T** / F | D |
| Detailansicht-Hüllkurve als Kreis | `FilePreferences.DVDetailEnvelopeDisplayAsCircle` | F | A |
| Abwechselnder Schraffurwinkel / -abstand | `DVEnableAlternatingHatchAngle`, `DVEnableAlternatingHatchSpacing` | T | A |

### 7.2 Vorgaben für Zeichnungsansichten (Kanten, Darstellung)

| Einstellung | API (`FilePreferences.…`) | INT | KTN | SE | Turm | Nachweis |
|---|---|---|---|---|---|---|
| Verdeckte Kanten in orthogonalen Ansichten | `DVShowHiddenEdgesInOrthographicViews` | F | **T** | **T** | F | D |
| Verdeckte Kanten anderer Teile (orthogonal) | `DVShowHiddenOtherEdgesInOrthographicViews` | F | **T** | **T** | F | D |
| Verdeckte Kanten in Schnittansichten | `DVShowHiddenEdgesInSectionViews` | F | F | **T** | F | D |
| Verdeckte Kanten in Verbinderansichten | `DVShowHiddenEdgesInConnectorViews` | F | F | **T** | F | D |
| Füllstil aus Teil übernehmen | `DVDeriveFillStyleFromPart` | F | **T** | **T** | F | D |
| Ursprünge von Verformungs-Features anzeigen | `DVShowDeformationFeatureOrigins` | F | **T** | **T** | F | D |
| Verdeckte Kanten in isometrischen Ansichten (eigene / andere) | `DVShowHiddenEdgesInPictorialViews`, `DVShowHiddenOtherEdgesInPictorialViews` | F | F | F | F | A |
| Tangentenkanten orthogonal / isometrisch | `DVShowTangentEdgesInOrthographicViews`, `DVShowTangentEdgesInPictorialViews` | F / T | | | | A |
| Verdeckte Tangentenkanten (eigene / andere) | `DVShowHiddenTangentEdges`, `DVShowHiddenOtherTangentEdges` | F | | | | A |
| Mittellinien, Rohrmittellinien, Begrenzungskanten, Flusslinien | `DVShowCenterlines`, `DVShowTubeCenterlines`, `DVShowBoundaryEdges`, `DVShowFlowlines` | T | | | | A |
| Füllung in Schnittansichten, Schweißnähte im Schnitt, Schweißnähte massiv füllen | `DVShowFillStyleInSectionViews`, `DVShowFillStyleInSectionWeldBeads`, `DVSolidFillSectionWeldBeads` | T | | | | A |
| Kanten an Schnittebenen-Eckpunkten | `DVShowEdgesOfCuttingPlaneVertices` | T | | | | A |
| Gewinde nur in Schnittansichten | `DVShowThreadsInSectionOnlyViews` | F | | | | A |
| Rahmen von Detailansichten | `DVShowDetailViewBorders` | F | | | | A |
| Profile von Verformungs-Features | `DVShowDeformationFeatureProfiles` | T | | | | A |
| Biegerichtung aus Ansicht ableiten | `DVDeriveBendDirectionFromView` | T | | | | A |
| Referenzdarstellung aus Baugruppe | `DVDeriveReferenceFromAssembly`, `…DeriveDisplayAsReference` | T | | | | I |
| Zugeschnittene Kanten verarbeiten / nur innerhalb überlappender Zuschnittgrenzen | `DVCroppedEdgeProcessing`, `…OnlyGenerateEdgesInsideOverlappingCroppedBoundaries`, `…UseDrawingViewShowCroppingEdges` | T | | | | I |
| Konfigurationsänderungen machen Ansichten veraltet | `DVConfigChangesMakeViewsOutOfDate`, `…AsmConfigurationChangesDrawingView` | T | | | | I |
| Komponenten nach Konfiguration referenzieren | `DVReferenceComponentsByConfigurations` | F | | | | A |
| PMI-Bemaßungen / PMI-Anmerkungen übernehmen | `DVIncludePMIDimensions`, `DVIncludePMIAnnotations` | T / F | | | | A |
| Maße bei Ansichtserzeugung abrufen | `DVRetrieveDimensionsOnViewCreation` | F | | | | A |
| Assoziativität abgerufener Maße beibehalten | `MaintainAssociativityForRetrievedDimensions` | F | F | **T** | F | D |
| Multicore-Ansichtsberechnung | `DVEnableMultiCoreDrawingViewProcessing` | T | | | | A |
| Nagelbrett: weiße Drähte darstellen als (Farbe) | `DVNailboardSetDisplayWhiteWiresAs` | 16750882 | | | | A |
| Automatische Maßstabswahl | `…_AutoScalePreference` | T (in 3D: F) | | | | ? (unterscheidet sich nur nach Umgebung) |

Leere Zellen: gleicher Wert wie INT.

### 7.3 Kantenstile und Beschriftung von Zeichnungsansichten

| Einstellung | API (`ApplicationGlobal…`) | INT | KTN | SE | Turm | Nachweis |
|---|---|---|---|---|---|---|
| Linienstil sichtbare / verdeckte / Tangentenkanten | `VisibleEdgeStyle`, `HiddenEdgeStyle`, `TangentEdgeStyle` | Sichtbar / Verdeckt / Tangente | = | = | = | I |
| … dasselbe für Referenzteile aus der Baugruppe | `VisibleEdgesStyleFromAsm`, `HiddenEdgeStyleFromAsm`, `TangentEdgeStyleFromAsm` | SichtbarReferenz … | = | = | = | I |
| Explosions-Flusslinien | `ExplodedFlowLineStyle` | Phantom | = | = | = | I |
| Begrenzungskanten | `BoundaryEdgesStyle` | Normal | = | = | = | I |
| Biegelinie aufwärts / abwärts (Abwicklung) | `BendupCenterlineStyle`, `BendDownCenterlineStyle` | Mittellinie | = | **Sichtbar** | Mittellinie | D |
| Ursprungskanten / Profilkanten (Abwicklung) | `OriginEdgeStyle`, `ProfileEdgeStyle` | Mittellinie | = | **Visible / Center** | Mittellinie | D |
| Text Biegung aufwärts / abwärts | `FilePreferences.BendUpString`, `BendDownString` | Aufwärts / Abwärts | = | **Up / Down** | = | D |
| Blocknamen Schwerpunkt / Koordinatensystem | `FilePreferences.CenterOfMassBlockName`, `CoordinateSystemBlockName` | leer | leer | **COM** | leer | D |
| Ansichtsbeschriftung: Blattnummer, Maßstab, Drehwinkel | `ShowSheetNumberParentAnnotation`, `ShowDrawingViewScale`, `ShowRotationAngle` | T | T | **F** | T | D |

---

## 8. Zeichnung: Raster und Bearbeitungs-Einstellungen

### 8.1 Raster

HMI: *Skizzieren › Raster › Raster-Optionen*
API: `FilePreferences.GRID*`

| Einstellung | API | DFT (alle Testdateien) | Nachweis |
|---|---|---|---|
| Rasterwinkel | `GRIDAngle` | 0 | A |
| Hauptlinienabstand | `GRIDMajorLine` | 0,05 m | A |
| Unterteilungen | `GRIDMinorSpaces` | 5 | A |
| Anzeigemodus Raster | `GRIDDisplayGridMode` | 0 | A |
| Fangmodus | `GRIDSnapToGridMode` | 0 | A |

Die Schalter *Raster anzeigen*, *Am Raster fangen*, *Koordinatenanzeige* und *Rasterfarben* (`ApplicationGlobalGRID_Draft_*`) sind dagegen **global je Umgebung**. Sie unterscheiden sich nur zwischen 3D und Zeichnung, nicht zwischen den Zeichnungen.

### 8.2 Auswahl und Beziehungen

HMI: Auswahlwerkzeug-Filter (*Start › Auswählen*), *Beziehungsgriffe*, *Ausrichtungsanzeige* usw.
API: `DraftDocument.Get/SetGlobalParameter(DraftGlobalConstants)` und Dokumenteigenschaften

| Einstellung | API | DFT (alle) | Nachweis |
|---|---|---|---|
| Auswahlfilter Drahtgeometrie / Beziehungsgriffe / Bemaßung+Anmerkung / Text / Zeichnungsansichten / nur aktive Ebene | `seDraftSelectTool…Filter` (1–6) | T/T/T/T/T/F | A |
| Tabellen: Eigenschaftstext anzeigen | `seDraftTableShowPropertyText` (7) | F | A |
| Beziehungsgriffe anzeigen | `DisplayRelationshipHandles` | T | A |
| Ausrichtungsanzeige | `DisplayAlignmentIndicator` | F | A |
| Beziehungen beibehalten | `MaintainRelationships` | T | A |
| Ausrichtungssatz beibehalten | `MaintainAlignmentSet` | T | A |
| Hintergrundblatt-Geometrie fangbar | `LocateBackgroundSheetGeometry` | F | A |
| Inaktive Zeichnungsansichten | `InactiveDrawingViewMode` | F | A |
| Leere Legenden/Textfelder markieren | `FilePreferences.ShowEmptyCalloutsAndTextBoxesStatus` | T | A |

### 8.3 Viewer-Daten beim Speichern

HMI: *Optionen › Speichern* (Viewer-Daten einschließen)
API: `FilePreferences.ViewerDataIncludeWorkingSheets / …2DModelSheet / …BackgroundSheets`

**nur DFT · Nachweis A:** Arbeitsblätter = T, 2D‑Modellblatt = F, Hintergrundblätter = F

---

## 9. Einzelteil: Material, physikalische Eigenschaften, Modellierung

HMI: *Werkzeuge › Material-Tabelle*, *Prüfen › Physikalische Eigenschaften*, *Optionen › Allgemein* (Modellierungsmodus)
API: `PartDocument.Get/SetGlobalParameter(PartGlobalConstants)` und Dokumenteigenschaften

| Einstellung | API | PAR-Wert | Nachweis |
|---|---|---|---|
| Material | `sePartGlobalMaterial` | Stahl – Edelstahl 1.4301, X5CrNi18‑10 | A |
| Dichte | `sePartGlobalDensity` | 7900 kg/m³ | A |
| Genauigkeit der Dichteberechnung | `sePartGlobalAccuracyForDensity` | 0,99 | A |
| Phys. Eigenschaften beim Speichern aktualisieren | `sePartGlobalUpdatePhysicalPropertiesOnSave` | True | A |
| Phys. Eigenschaften automatisch aktualisieren | `sePartGlobalAutomaticUpdate` | True | A |
| Aktualisierung von Teilekopien | `sePartGlobalPartCopyUpdateMode` | 0 | A |
| Krümmungskamm Dichte / Größe | `sePartGlobalCombMaximumDensity` / `…Magnitude` | (nicht lesbar) | ? |
| Krümmungskämme anzeigen | `ShowCurvatureCombs` | True | A |
| Modellierungsmodus (synchron/sequentiell) | `ModelingMode` | 2 = sequentiell | A |
| Konstruktionskörper sichtbar | `DesignBodyVisible` | True | A |
| Sequentiellen Körper im Synchronmodus anzeigen | `OrderedBodyInSyncVisible` | True | A |
| Beim Speichern aktualisieren | `UpdateOnFileSave` | True | A |
| Live Rules (Einstellungen) | `Get/SetLiveRules` | – | ? |
| Standard-Schnittgröße | `Get/SetDefaultCutSizeValues` | – | ? |

### 9.1 Blechteil (PSM) – keine Testdatei vorhanden

HMI: *Material-Tabelle › Blechstärke*, *Optionen* für Abwicklung
API: `SheetMetalDocument.Get/SetGlobalParameter(SheetMetalGlobalConstants)` → laut API dateigebunden (**A**)

Material, Dichte, Blechstärke, Biegeradius, Freistich Breite/Tiefe, Neutralfaktor, Biegeformel (Standard/benutzerdefiniert/Excel, ProgID), Berechnungsmethode (Biegeabzug/Biegezugabe), Ecken außen/innen in der Abwicklung (Typ und Wert), B‑Splines vereinfachen, automatische Biegefreistiche entfernen, minimale Bogenlänge, Abweichungstoleranz, Darstellung umgeformter Features, Teilekopie-Update, automatisches Update und Update beim Speichern.

### 9.2 Schweißbaugruppe

API: `WeldmentGlobalConstants` → Dichte, Genauigkeit, Dichte der Schweißnaht, Material, Material der Schweißnaht, automatisches Update, Update beim Speichern (**A**). In der ASM zusätzlich `WeldmentAssemblyBeadDensity` und `WeldmentAssemblyBeadMaterial`.

---

## 10. Baugruppe: Vorgaben und Zustand

HMI: *Optionen* der Baugruppe (Rohre, Kabelbaum), *Prüfen › Physikalische Eigenschaften*, Konfigurationen
API: `AssemblyDocument.Get/SetGlobalParameter(AssemblyGlobalConstants)` und Dokumenteigenschaften

| Einstellung | API | ASM-Wert | Nachweis |
|---|---|---|---|
| Rohr: Wandstärke / Biegeradius / Außendurchmesser / minimale gerade Länge | `seAssemblyGlobalTube…` 1–4 | 1 / 10 / 5 / 10 mm | A |
| Rohr-Endbearbeitung: Außen-/Innendurchmesser, Tiefe, Winkel, Radius | `seAssemblyGlobalTubeEndTreatment…` 5–9 | 2,5 / 6 / 2 mm, 45°, 1 mm | A |
| Vorgabe-Dichte und Genauigkeit für Teile | `seAssemblyGlobalDefaultPartDensity`, `…DefaultAccuracyForPartDensity` | 1 / 0,99 | A |
| Kabelbaum: Durchhangkompensation, Bohrungs-/Bündelabstand, Zuschläge Draht/Kabel/Bündel | `seAssemblyGlobalWireHarnessDefault…` 12–17 | 5 / 20 / 10 (vermutl. %) · 5 / 10 / 15 mm | A |
| Phys. Eigenschaften beim Speichern / automatisch aktualisieren | `seAssemblyGlobalUpdatePhysicalPropertiesOnSave`, `…AutomaticUpdate` | False / True | A |
| Einstellbare Baugruppe / einstellbare Rohre | `seAssemblyGlobalAdjustableAsm`, `…AdjustableTubes` | False / False | A |
| Aktive Konfiguration (Anzeigekonfiguration) | `ActiveConfiguration`, `Configurations` | „Standard“ | A |
| Vorherige Ebene ausblenden | `HidePreviousLevel` | False | A |
| Vereinfachte Baugruppe aktiv | `ActivateSimplifiedAssembly`, `IsSimplifyStateActive` | False | A |
| Basisformatvorlagen, Feature-Farbüberschreibungen | → Abschnitt 4 | | A |
| Zonen, Ebenen, benannte Ansichten, Explosionen, Schnittansichten | `Zones`, `Layers`, `NamedViews`, `ExplosionsCount`, `SectionViews` | | A |

---

## 11. Zur Abgrenzung: global gespeichert (nicht in der Datei)

Diese Parameter waren in allen Testdateien gleich oder unterscheiden sich nur nach **Umgebung** (3D ↔ Zeichnung), nicht nach Datei. Sie liegen in der Registry/im Benutzerprofil (`HKCU\Software\Unigraphics Solutions\Solid Edge\Version 225`):

- **Farben** (*Optionen › Farben*): Hervorhebung, Auswahl, deaktiviert, Griffe, Blattfarbe, Blattregister usw. Sie gelten je Umgebung; z. B. Hervorhebung 3D = 4960255, Zeichnung = 255.
- **Raster-Schalter** (Anzeigen, Fangen, Koordinatenanzeige, Farben) je Umgebung (Draft/Sync/Ordered). Abstand und Winkel des Zeichnungsrasters liegen dagegen in der Datei (8.1).
- *Optionen › Allgemein, Ansicht, Speichern, Dateispeicherorte, Benutzerprofil, Verwaltung*: Autospeichern, Rückgängig-Schritte (`PartandAsmUndoSteps`), Startbildschirm, Darstellungsqualität, Antialiasing, Bildschärfe, Steuerrad, Statusleiste, Vorlagenpfade, Material-Tabelle (Datei), Bohrungs- und Gewindetabellen, Teamcenter/Insight-Einstellungen.
- *Baugruppe öffnen als* (Aktivierung, Vereinfachung, Ausblenden je Baugruppengröße).
- Vorgaben für PDF-Export (`DraftSaveAsPDF*`).

---

## 12. Ergänzung 06.12.2026: Durchsicht des Optionen-Dialogs

**Vorgehen:** Der Dialog *Datei › Einstellungen › Optionen* wurde für jede Umgebung seitenweise ausgelesen (alle Steuerelemente mit Beschriftung und Wert, nur lesen, danach „Abbrechen“). Ausgelesen wurde mit verschiedenen aktiven Dateien: zwei Teilen aus `test\1` (`DIN_433-3.2_Scheibe.par`, `FINDER_…Schütz….par`), einer Baugruppe sowie den Zeichnungen `…_INT.dft` und `…_SE.dft`. Steuerelemente, deren Wert sich mit der aktiven Datei ändert, sind dateigebunden. Danach wurde ihnen per COM die API zugeordnet (Interop-Reflection, `GetGlobalParameter`, Eigenschaften/Methoden am Dokument).

**Seiten, die von der aktiven Datei abhängen:**

- 3D (PAR/ASM): *Einheiten*, *Bemaßungsformatvorlage*, *Zeichnungsvorgaben*
- Zeichnung: *Einheiten*, *Bemaßungsformatvorlage*, *Zeichnungsansichts-Formatvorlage*, *Kantendarstellung*, *Anmerkung*, *Zeichnungsvorgaben*, Teile von *Allgemein*

Alle anderen Seiten sind global: *Allgemein* (größtenteils), *Ansicht*, *Farben*, *Speichern*, *Dateiablagen*, *Benutzerprofil*, *InterPart*, *Verwalten*, *Baugruppe öffnen als*, *Hilfen*, *Formsuche*, *Generativer Entwurf*, *Simulation*, *Datenschutz* und *Zeichnungsansichts-Assistent*.

Die meisten dateigebundenen Steuerelemente standen schon in der Liste (`FilePreferences.DV*`, Kantenstile, Biegezeichenfolgen, Blattnummer/Skalierung/Drehwinkel usw.). **Neu in die CSV aufgenommen (37 Zeilen):**

### 12.1 Aktive Formatvorlagen (Kategorie „Formatvorlagen“)

Die aktive Formatvorlage ist eine Eigenschaft `Active` der Formatvorlagen-Sammlung (ein Name, kein Objekt).

| API | HMI | PAR | ASM | DFT | Nachweis |
|---|---|---|---|---|---|
| `Document.DimensionStyles.Active` | Optionen › Bemaßungsformatvorlage „Aktive Bemaßungsformatvorlage“ und Optionen › Einheiten „Neue aktive Formatvorlage“ | ✓ | ✓ | ✓ | D (DFT‑INT „DIN“, DFT‑SE „ISO (mm)“) |
| `DraftDocument.DrawingViewStyles.Active` | Optionen › Zeichnungsansichts-Formatvorlage „Aktive Zeichnungsansichtsformatvorlage“ | – | – | ✓ | D (DFT‑INT „DIN“, DFT‑SE „ISO (mm)“) |
| `Document.TextStyles.Active` | aktive Textformatvorlage | ✓ | ✓ | ✓ | A |
| `Document.LinearStyles.Active` | aktive Linienformatvorlage | ✓ | ✓ | ✓ | A (PAR „SE_SYSTEM_Solid“, DFT „Sichtbar“) |
| `Document.FillStyles.Active` | Optionen › Kantendarstellung, Füllformatvorlage in Schnittansichten | ✓ | ✓ | ✓ | A |

### 12.2 Zuordnung der Zeichnungsansichts-Formatvorlagen (neue Kategorie „Zeichnungsansichtsstil-Zuordnung“)

HMI: *Optionen › Zeichnungsansichts-Formatvorlage*, Option „Zeichnungsansichts-Formatvorlagenzuordnung verwenden“ mit Tabelle (10 Ansichtstypen).
API: parametrisierte Eigenschaft `DraftDocument.FilePreferences.DVStyleNameFromTable(DrawingViewStyleMappingElementType)`, Werte 0–9: Haupt-/Bildansichten, 2D-Modellansichten, Schnittansichten, Hilfsansichten, Einzelheiten, Schnittverlauf, Ansichtsebene, Umrandung Einzelheit, Nagelbrett, Verbindungsansicht.
**DFT ✓ · Nachweis D** (DFT‑INT überall „DIN“, DFT‑SE überall „ISO (mm)“).

Die vergleichbare Zuordnung für Bemaßungen steht bereits in Abschnitt 5 (`UseDimensionStyleElementMap*`).

### 12.3 Kantenstile je Kantentyp (Kategorie „Kantenstile / Ansichtsbeschriftung (Zeichnung)“)

HMI: *Optionen › Kantendarstellung*. API: parametrisierte Eigenschaft `DraftDocument.FilePreferences.DVEdgeStyleName(DrawingViewEdgeStyleMappingEdgeType)`, Werte 0–6: sichtbar, verdeckt, tangential, **Massenschwerpunkt/Koordinatensystem**, Referenz sichtbar/verdeckt/tangential.
Sie liefert dieselben Werte wie die `ApplicationGlobal…EdgeStyle`-Parameter aus Abschnitt 7.3, aber direkt aus der Datei, ohne dass das Dokument aktiv sein muss. Neu ist nur der Typ 3 (Kantenformatvorlage für Massenschwerpunkt und Koordinatensystem). **DFT ✓ · Nachweis A** (in beiden Test-Zeichnungen gleich).

### 12.4 Zeichnungsvorgaben / Normen (Kategorie „Zeichnungsnormen“)

| API (`Application.GetGlobalParameter(…)`) | HMI (Optionen › Zeichnungsvorgaben) | PAR | ASM | DFT | Nachweis |
|---|---|---|---|---|---|
| `seApplicationGlobalDetailEnvelope` | Einzelheit: ANSI / ISO-DIN-JIS / ESKD | – | – | ✓ | I (bei aktivem Teil −1, bei aktiver Zeichnung 1) |
| `seApplicationGlobalUseDetailEnvelopeStandard` | Einzelheit nach Norm | – | – | ✓ | ? |
| `seApplicationGlobalLimitsViewsDraft` | Grenzen und Passung: ANSI- / ISO-DIN-Tabellen | ✓ | ✓ | ✓ | D (BG-Test, Abschnitt 13) |
| `seApplicationGlobalUseISOToleranceTable` | Grenzen und Passung (3D, ändert sich mit) | ✓ | ✓ | – | D (BG-Test) |
| `seApplicationGlobalWeldSymbols` | Schweißsymbole ANSI-ISO-DIN / GOST (3D, ändert sich mit `WeldSymbolsDraft`) | ✓ | ✓ | – | D (BG-Test) |

Korrektur nach dem BG-Test: Die Seite *Zeichnungsvorgaben* in PAR/ASM schreibt auf die Parameter mit der Endung `…Draft` (`EdgeConditionDraft`, `WeldSymbolsDraft`, `LimitsViewsDraft`). Diese sind also nicht nur in Zeichnungen dateigebunden. `seApplicationGlobalLimitsAndFits` und `seApplicationGlobalEdgeCondition` reagieren nicht auf den Dialog. Sie wurden wieder aus der CSV entfernt.

### 12.5 Weitere dateibezogene Methoden/Sammlungen (Kategorie „Blatt einrichten / Hintergrundblätter“)

- `DraftDocument.SheetGroups`: Blattgruppen (Sammlung, Nachweis A).
- `DraftDocument.GetSymbolFileOrigin` / `SetSymbolFileOrigin`: Ursprung, wenn die Zeichnung als Symbol eingefügt wird. In den Testdateien wirft der Aufruf `DISP_E_BADINDEX` (wohl nicht gesetzt), daher Nachweis „?“.

### 12.6 Global, nur zur Abgrenzung aufgenommen (Kategorie „Global (Abgrenzung)“, einschließen = 0)

Diese stehen auf den Zeichnungsseiten, liefern aber auch bei aktivem Teil dieselben Werte, sind also global: `SheetTabDisplayInfo`, `SheetTabDisplayInfoSeparator` (Blattregister-Anzeige), `IncludeDraftViewerData` (Hauptschalter Viewer-Daten), `SaveColorsBlackWhite`, `EnableSheetDistanceDimValue`, `PropertyTextError`, `UseGeometricMatchingOnBlockCopy`.

### 12.7 Gefunden, aber ohne API-Zugriff (nicht in der CSV)

| HMI | Bemerkung |
|---|---|
| Optionen › Einheiten: Einheitensystem MMKS / IPS / MKS / FPS / CGS | kein Parameter gefunden. Wirkt nur als Voreinstellung für die Einzel-Einheiten, die über `UnitsOfMeasure` schon erfasst sind. |
| Optionen › Einheiten: „Aktive Bemaßungsformatvorlage ändern, um sie an Längeneinheiten anzupassen“ | kein Parameter gefunden |
| Optionen › Anmerkung: „Beschriftungsbuchstaben angeben…“, Reihenfolge der Objekterstellung / definierte Objektreihenfolge | kein Parameter gefunden |
| Optionen › Kantendarstellung: „Alle Referenzteile als transparent anzeigen“ | kein Parameter gefunden |

---

## 13. Nachweis an der Baugruppe (06.12.2026): Kopie manipuliert

**Vorgehen:**

1. `test\1\KTN_261114K1001_Turm mit Loch.asm` wurde als `…_Kopie.asm` kopiert, und beide wurden geöffnet.
2. Ausgangszustand: Optionen-Dialog (alle Seiten) und alle 494 `ApplicationGlobal`- sowie 21 `AssemblyGlobal`-Parameter, ausgelesen bei aktivem Original.
3. **Nur in der Kopie** wurden 32 Einstellungen im Optionen-Dialog geändert und mit OK bestätigt: 20 Schalter auf *Baugruppe*, Einheitensystem MMKS→MKS und „Formatvorlage an Längeneinheit anpassen“, aktive Bemaßungsformatvorlage ISO (mm)→ISO (cm), alle drei Normen auf *Zeichnungsvorgaben*, die drei Biegezeichenfolgen auf *Beschriftung* sowie auf *Positionsnummern* das Beibehalten der Nummern mit Start 5 und Inkrement 2.
4. Danach wurde die Kopie gespeichert, geschlossen und neu geöffnet.
5. Dialog und API wurden einmal bei aktiver Kopie und einmal bei aktivem Original ausgelesen.

**Bewertung:** Ist der Wert nur in der Kopie geändert und im Original unverändert, ist die Einstellung **dateigebunden**. Hat er sich auch im Original geändert, ist sie **global**.

### 13.1 Dateigebunden (Nachweis D)

| HMI (Optionen › …) | API | Original | Kopie |
|---|---|---|---|
| Baugruppe › Als anpassbar platzieren, wenn diese BG in einer anderen BG platziert wird | `AssemblyDocument.GetGlobalParameter(seAssemblyGlobalAdjustableAsm)` | False | True |
| Baugruppe › Röhre als anpassbar platzieren | `seAssemblyGlobalAdjustableTubes` (nur aktivierbar, wenn der Schalter darüber gesetzt ist) | – | – |
| Baugruppe › Diese Baugruppe während der Platzierung verteilen | `Application…seApplicationGlobalDisperseAsmPlacePart` (neu) | False | True |
| Einheiten › Einheitensystem MMKS/MKS/… | kein eigener Parameter. Wirkt auf `UnitsOfMeasure` (z. B. Länge 17→15, Fläche 7→5) | MMKS | MKS |
| Bemaßungsformatvorlage › Aktive Bemaßungsformatvorlage | `Document.DimensionStyles.Active` | ISO (mm) | ISO (cm) |
| Zeichnungsvorgaben › Kantenbedingung | `seApplicationGlobalEdgeConditionDraft` | 0 | 1 |
| Zeichnungsvorgaben › Schweißsymbole | `seApplicationGlobalWeldSymbolsDraft` + `seApplicationGlobalWeldSymbols` | 0 | 1 |
| Zeichnungsvorgaben › Grenzen und Passung | `seApplicationGlobalLimitsViewsDraft` + `seApplicationGlobalUseISOToleranceTable` | 1 / True | 0 / False |
| Beschriftung › Zeichenfolgen für Aufwärts-/Abwärts-/unbekannte Biegung | **kein API-Zugriff gefunden** | Aufwärts … | AufTest … |
| Positionsnummern › Positionsnummern beibehalten | `seApplicationGlobalMaintainItemNumbers` (neu) | 0 | 1 |
| Positionsnummern › Modus, Schweiß-Unterbaugruppen erweitern, Start, Inkrement | `AssemblyDocument.ItemNumbers.GetItemNumberPreferences(Mode, Expand, Start, Inc)` / `SetItemNumberPreferences` (neu) | 0, False, 1, 1 | 1, False, 5, 2 |

### 13.2 Global (im Original mit geändert, Nachweis 0)

*Baugruppe*: Drag & Drop aus PathFinder, kein neues Fenster beim Platzieren (`DontCreateNewWndPlacePart`), Beziehungen erhalten (`MaintainRelationships`), vereinfachte Modelle (`UseSimplifiedModels`), Formel für Platzierungsnamen (`UseformulaPlacementName`), Punkte durch Klicken zuordnen (vor ST8), FlashFit-Bewegung, widersprüchliche Beziehungen aufheben, Koordinatensysteme/Referenzebenen von Komponenten anzeigen (`ShowPartReference`), Konstruktionsgeometrie anzeigen, in inaktiven Teilen lokalisieren, Standardplatzierungsnamen (`UseDefaultPlacementName`), autom. Bildlauf (`AutoScrollASMPathfinder`), Beziehungs-PathFinder ausblenden (`AutoHideRelationshipPathfinder`), umgebende Komponenten abblenden, Anzeigezustände beibehalten, Musterteile übernehmen Eigenschaften (`PatternedPartsInherit`).
*Einheiten*: „Aktive Bemaßungsformatvorlage an Längeneinheiten anpassen“.

Diese globalen Einstellungen wurden nach dem Test im Dialog wieder auf den Ausgangszustand gesetzt. Ein erneuter Dialog-Dump stimmt vollständig mit dem Ausgangszustand überein. Als Nebenwirkung hatte „OK“ den globalen Parameter `ReferencePlaneSize` von 0,12 auf 0,127 gesetzt. Er wurde per API auf 0,12 zurückgesetzt.

### 13.3 Hinweise

- `AssemblyGlobal…DefaultPartDensity` lieferte für Original und frisch kopierte Datei unterschiedliche Werte (1 bzw. 1 000 000 000), obwohl beide Dateien gleich waren. Der Wert ist per API also nicht zuverlässig lesbar.
- Die Kopie `test\1\KTN_261114K1001_Turm mit Loch_Kopie.asm` bleibt als Testobjekt mit den geänderten Werten liegen.

---

## Anhang: Tabellarische Fassung

Alle Eigenschaften dieses Protokolls stehen einzeln mit vollständigem API-Namen, Kategorie, Kurzbeschreibung, Testlevel und Dateityp-Zuordnung in [SE_Dateieinstellungen.csv](SE_Dateieinstellungen.csv) (Testlevel: −1 = ?, 0 = global, 1 = A, 2 = I, 3 = D).

## Anhang: API-Kurzreferenz zum Auslesen und Setzen

| Bereich | Lesen / Schreiben |
|---|---|
| Dateiparameter Teil / Blech / Baugruppe / Zeichnung | `doc.GetGlobalParameter(const, out v)` / `doc.SetGlobalParameter(const, v)` |
| Zeichnungs-Präferenzen | `draftDoc.FilePreferences.<Name>` |
| Bemaßungsstil-Zuordnung, Zeichnungsnormen, Kantenstile | `app.GetGlobalParameter(ApplicationGlobalConstants…)` **bei aktivem Zieldokument** |
| Einheiten | `doc.UnitsOfMeasure.Item(i).Units / .Precision` |
| Formatvorlagen übernehmen | `doc.ImportStyles(quellDatei, überschreiben)` / `ImportStyles2(seStyleTypeConstants, …)` |
| Blatt einrichten | `sheet.SheetSetup.*`, `sheet.Background` |
| Ansichtsdarstellung 3D | `doc.ViewStyles`, `app.ActiveWindow.View.Style` / `.ViewStyle.*` |
| Basisformatvorlagen | `doc.GetBaseStyle(const, out FaceStyle)` / `SetBaseStyle` |
| Aktive Formatvorlage | `doc.DimensionStyles.Active`, `draftDoc.DrawingViewStyles.Active`, `TextStyles/LinearStyles/FillStyles.Active` (Name, lesen/schreiben) |
| Ansichtsstil-/Kantenstil-Zuordnung | `draftDoc.FilePreferences.DVStyleNameFromTable(typ)` / `DVEdgeStyleName(typ)` (parametrisierte Eigenschaften) |

Hinweis: `Application.GetGlobalParameter` bezieht sich bei dateigebundenen Parametern auf das **aktive** Dokument. Zum Synchronisieren muss das Zieldokument also vorher aktiviert werden (`doc.Activate()`), und die Werte müssen gesetzt werden, bevor die Datei gespeichert wird.
