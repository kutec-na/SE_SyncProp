# SE_SyncProp

Solid Edge Makro (C#, .NET 9): **Dateieinstellungen** (in der Datei gespeicherte Einstellungen wie Einheiten,
Formatvorlagen, Bemaßungsstil-Zuordnung, Zeichnungsnormen, Hintergrund/Beleuchtung, physikalische Eigenschaften …)
zwischen Dokumenten synchronisieren. Zeichnungen zusätzlich: **Hintergrundblätter**, **Blöcke** und
**Zeichnungsansichten**.

- Übertragen auf viele Dokumente (Stapel): nur **gleicher Typ** (`.par` → `.par`, `.asm` → `.asm`, `.dft` → `.dft` …).
- Übernehmen in das aktive Dokument: bei 3D-Dokumenten auch **aus einem anderen 3D-Typ** (Teil ↔ Blech ↔ Baugruppe);
  dann werden nur die Einstellungen übertragen, die für beide Typen gelten.

## Dialog

- **Richtung**
  - *Aktives Dokument ist Ziel* – Einstellungen aus einer gewählten Datei übernehmen (bei 3D-Dokumenten bietet die
    Dateiauswahl alle 3D-Typen an, Zeichnungen nur Zeichnungen).
  - *Aktives Dokument ist Quelle* – Einstellungen übertragen auf
    1. alle geöffneten Dokumente gleichen Typs,
    2. alle Dokumente gleichen Typs in einem Ordner (optional mit Unterordnern) oder
    3. eine Mehrfachauswahl von Dateien.
- **Kategorien und Einstellungen** als Baum, aufklappbar zur Auswahl einzelner Einstellungen. Bedienen lässt sich
  nur An- und Abhaken: Anhaken schaltet den Eintrag und **alle Ebenen darunter** an, Abhaken alle aus (ein gemischter
  Eintrag wird angehakt). *Gemischt* stellt der Baum nur dar – automatisch, sobald irgendwo darunter die Auswahl
  uneinheitlich ist (z. B. eine abgewählte Unteroption in der 3. Ebene: Funktion und Kategorie zeigen *gemischt*);
  eingestellt wird dann einzeln in den unteren Ebenen. Hinter der Kategorie steht „vollständig gewählt/gesamt“.
  Kommt die Quelle aus einem anderen 3D-Typ, sind Einstellungen ohne Gegenstück im Zieltyp ausgegraut
  (z. B. *Physikalische Eigenschaften* bei Baugruppe → Teil).
- **Zusatzfunktionen für Zeichnungen** stehen **rot** am Anfang ihrer Kategorie im Baum, ihre Unteroptionen eine
  Ebene tiefer (nur bedienbar, wenn die Funktion gewählt ist):
  - *Blatt einrichten / Hintergrundblätter*
    - *Hintergrundblätter übertragen/ersetzen* – alle Hintergrundblätter der Quelle in das Ziel kopieren
      (gleichnamige werden ohne Rückfrage ersetzt, inklusive Blattgröße). Danach bekommt jedes Zeichnungsblatt das
      erste übertragene Hintergrundblatt gleichen Formats; ohne Treffer bleibt die bisherige Zuordnung.
      - *Ursprüngliche Hintergrundblätter bereinigen*: Hintergrundblätter des Ziels, die es in der Quelle nicht gibt,
        löschen. Zeichnungsblätter, deren Hintergrund dadurch wegfällt, erhalten keinen Hintergrund.
      - *Blöcke mit dem selben Namen ersetzen* (Standard): von den Hintergrundblättern verwendete Blöcke werden
        ersetzt. Aus: vorhandene Blöcke bleiben unverändert, fehlende werden kopiert.
    - *Blöcke übertragen/ersetzen* – alle Blöcke der Quelle in das Ziel.
      - *Ursprüngliche Blöcke bereinigen*: Blöcke löschen, die es in der Quelle nicht gibt.
      - *Blöcke mit dem selben Namen ersetzen*: vorhandene ersetzen (sonst bleiben sie unverändert).
  - *Zeichnungsansicht-Vorgaben*
    - *Einzelne Zeichnungsansichten synchronisieren* – jede Zeichnungsansicht aller Blätter und jeder Körper/jedes
      Bauteil darin (verdeckte Kanten, von anderen Teilen verdeckte Kanten, Tangentenkanten, Schnittschraffur,
      Füllung aus Teil …) wird mit den bisherigen Zeichnungsansicht-Vorgaben verglichen: was ihnen entspricht, bekommt
      die neue Vorgabe; abweichend eingestellte Werte gelten als vom Anwender geändert und bleiben (im Protokoll
      aufgeführt). Nur verfügbar (sonst grau), wenn Ansichtsvorgaben gewählt sind (Kategorie
      *Zeichnungsansicht-Vorgaben*, dazu Rippen-/Wechselschraffur aus *Zeichnungsnormen*).

  Kategorie-Häkchen und *Alle/Keine* schalten Funktionen **und ihre Unteroptionen** mit – Anhaken der Kategorie
  wählt also auch *Bereinigen*. Abhaken einer Funktion schaltet ihre Unteroptionen aus. Auswahlsets speichern die
  Funktionen mit.
- **Alle / Keine / Speichern / Auswahlset**: Die aktuelle Auswahl lässt sich unter einem Namen speichern
  (Name ins Feld schreiben oder aus der Liste wählen, dann *Speichern*; ein vorhandener Name wird nach Rückfrage
  überschrieben). Ein Set aus der Liste stellt seine Auswahl wieder her. *Letzte Auswahl* gibt es immer; sie wird
  bei jedem Lauf aktualisiert und beim nächsten Start wiederhergestellt.
- **Ergebnisprotokoll anzeigen** – Zusammenfassung nach dem Lauf; bei Warnungen oder Fehlern erscheint sie immer.

Das Protokoll (je Dokument OK/Fehler, Einzelfehler je Einstellung, Ergebnis der Zusatzfunktionen, übersprungene
Dokumente, nicht übertragbare Einstellungen) steht zusätzlich in `SE_SyncProp.log` neben der EXE.

Ablauf je Ziel: öffnen (falls nicht geöffnet) → Einstellungen übertragen → Zusatzfunktionen → nur vom Makro
geöffnete Ziele speichern und schließen. **Bereits geöffnete Dokumente (auch das aktive) werden nicht gespeichert**:
Ergebnis prüfen und speichern, oder zum Verwerfen ohne Speichern schließen. Fehler bei einzelnen Einstellungen oder Dateien brechen den Lauf nicht ab.
Dokumente anderen Typs werden übersprungen und protokolliert, schreibgeschützte ebenfalls.

### Hinweise zur API

- „Hintergrund ersetzen“ der Oberfläche entspricht `Sheet.ReplaceBackground(Datei, Blattname)`. Die Methode ersetzt
  gleichnamige Blöcke immer und hat keine Option dafür. Ist *Blöcke mit dem selben Namen ersetzen* aus, sichert das
  Makro die betroffenen Blöcke vorher und stellt sie danach wieder her. Die Blattgröße überträgt die Methode nicht;
  das Makro setzt sie selbst.
- Hintergrund und Beleuchtung von Teil/Blech/Baugruppe (Farbverlauf, Lichtquellen, Skybox) sind keine Eigenschaften,
  sondern nur über Methoden der Ansichtsformatvorlage erreichbar (`Get/SetGradientBackground`, `Get/SetLight…`,
  `Get/SetSkybox…`). Deshalb fehlten sie früher in der CSV. Sie stehen jetzt in der Kategorie
  *Hintergrund / Beleuchtung (Ansicht)*.

## Eigenschaftsliste (CSV)

`SE_Dateieinstellungen.csv` (Trennzeichen `;`, UTF‑8; im Projekt im Hauptverzeichnis, Herleitung und Nachweise in
[SE_Dateieinstellungen.md](SE_Dateieinstellungen.md)) liegt neben der EXE; Pfad über `PropertyFile` in den
Einstellungen änderbar. Fehlt sie, wird die eingebettete Fassung verwendet. Benötigte Spalten:
`API_Name`, `Kategorie`, `Beschreibung`, `PAR_PSM`, `ASM`, `DFT`; optional `einschließen`
(`0` = Einstellung wird nicht übertragen, `1`/leer = wird übertragen).
Die Testergebnisspalten (`Getestet` … `Bemerkung`) werden vom Makro ignoriert.

Der API-Name bestimmt, wie gelesen/geschrieben wird:

| Muster | Übertragung |
|---|---|
| `Document.UnitsOfMeasure.Item(UnitTypeConstants.x).Units/Precision` | Einheit/Genauigkeit des Einheitentyps |
| `Document.LinearStyles` | je Name Breite, Einheit, Farbe, Strichart kopieren, fehlende anlegen (kein Import, siehe Bericht) |
| `Document.<…>Styles.Active`, `DraftDocument.DrawingViewStyles.Active` | aktive Formatvorlage per Name (muss im Ziel vorhanden sein – ggf. die Sammlung mit übertragen, sie steht in der CSV davor) |
| `Document.<…>Styles` | `ImportStyles2` (Bemaßung, Text, Linie, Füllung, Schraffur, Zeichnungsansicht, Tabelle) bzw. `ImportStyles(Datei)` (Flächen-, Ansichtsformatvorlagen) – gleichnamige werden ersetzt |
| `Document.Layers` | fehlende Ebenen anlegen (Zeichnung: je Blatt) |
| `Window.View.Style`, `Window.View.ViewStyle.x` | aktive Darstellung des ersten Fensters |
| `Window.View.ViewStyle.GetGradientBackground` / `GetLights` / `GetSkybox` | Farbverlauf, Lichtquellen bzw. Skybox der aktiven Ansichtsformatvorlage (Methodenzugriff) |
| `PartDocument.GetReflectivePlane[Transparency]` | Spiegelebenen/Transparenz |
| `…Document.GetBaseStyle(…)` | Basisformatvorlage per Name (Flächenformatvorlage muss im Ziel vorhanden sein) |
| `Application.GetGlobalParameter(…)` | Ziel wird aktiviert, dann `SetGlobalParameter` |
| `…Document.GetGlobalParameter(…)` | `SetGlobalParameter` am Dokument |
| `DraftDocument.Sheets.Item(i).[SheetSetup.]x` | je Arbeitsblatt in gleicher Reihenfolge |
| `…Document.x`, `DraftDocument.FilePreferences.x` | Eigenschaft setzen |
| `DraftDocument.FilePreferences.x(Enum.Wert)` | parametrisierte Eigenschaft (Zuordnung der Zeichnungsansichts-Formatvorlagen `DVStyleNameFromTable`, Kantenstile `DVEdgeStyleName`) |
| `DraftDocument.GetSymbolFileOrigin`, `AssemblyDocument.ItemNumbers.GetItemNumberPreferences` | Methodenpaar `Get…`/`Set…` (Symbol-Ursprung; Positionsnummern: Modus, Schweiß-Unterbaugruppen, Start, Inkrement) |
| `NamedViews`, `Decals`, `Zones`, `SheetGroups`, `Get…`-Methoden ohne Gegenstück | nicht übertragbar (wird gemeldet) |

Hintergrundblätter und Blöcke werden nicht über die CSV, sondern über die Zusatzfunktionen übertragen.

## Sprache und Einstellungen

| Datei | Inhalt |
|---|---|
| `SE_SyncProp.settings.json` | vom Anwender: `Language` (`DE`/`EN`, Gruppe in der Sprachdatei), `PropertyFile`, `RespectIncludeColumn`, `WriteLogFile` |
| `SE_SyncProp.config.json` | vom Dialog gespeichert: Richtung, Zielart, letzte Quelldatei/Zieldateien je Typ, letzter Ordner, Unterordner, Auswahlsets (`SelectionSets`, abgewählte Einstellungen je Typ und Zusatzfunktionen der Zeichnung, `@Letzte Auswahl` = letzte Auswahl), Zusatzfunktionen (`Draft`), `ShowResult` |
| `SE_SyncProp.lang.json` | alle Texte, je Sprache eine Gruppe; `Category.<Name>` übersetzt die CSV-Kategorien |

Beide JSON-Dateien werden beim ersten Start mit Standardwerten angelegt. Abgewählte Kategorien aus älteren
Versionen werden beim ersten Start in die *Letzte Auswahl* übernommen. Sprachmechanik wie SE_RenderDrawing:
fehlende Sprache/Texte → Englisch, Standardtexte sind zusätzlich in der EXE eingebettet, `_maxLength` kürzt Beschriftungen.

## Bauen

```bash
dotnet publish SE_SyncProp.csproj -c Release -r win-x64 --self-contained false -o publish
```

Voraussetzung: .NET 9 Desktop Runtime (x64). Das Verzeichnis der EXE muss beschreibbar sein (Konfiguration, Protokoll).
Das Programmsymbol `SE_SyncProp.ico` (in Solid Edge als Symbol des Makros sichtbar) wird mit
`python tools/make_icon.py SE_SyncProp.ico vorschau.png` erzeugt (benötigt Pillow).

## In Solid Edge einbinden

- Einmalig: **Extras → Makro ausführen** und `publish\SE_SyncProp.exe` wählen.
- Dauerhaft: **Datei → Einstellungen → Anpassen**, Kategorie **Makros**, `SE_SyncProp.exe` in die Multifunktionsleiste
  oder Schnellzugriffsleiste ziehen (in jeder Umgebung: Teil, Blech, Baugruppe, Zeichnung). Das Symbol stammt aus der EXE.

## Kommandozeile (Tests / Stapel)

| Argument | Bedeutung |
|---|---|
| `--doc <pfad>` | bereits geöffnetes Dokument statt des aktiven |
| `--from <datei>` | aktives Dokument ist Ziel, Einstellungen aus dieser Datei (3D: auch anderer 3D-Typ) |
| `--to-open` / `--to-folder <ordner>` / `--to-files <a;b>` | aktives Dokument ist Quelle, Ziele gleichen Typs |
| `--subfolders` | mit Unterordnern (bei `--to-folder`) |
| `--categories <a;b>` | ganze Kategorien (CSV-Name oder Anzeigename) |
| `--set <name>` | gespeichertes Auswahlset; ohne `--categories`/`--set` gilt die *Letzte Auswahl* |
| `--all-properties` | auch Einstellungen mit `einschließen` = 0 |
| `--backgrounds` [`--bg-purge`] [`--bg-keep-blocks`] | Zeichnung: Hintergrundblätter übertragen (bereinigen / gleichnamige Blöcke nicht ersetzen) |
| `--blocks` [`--blocks-purge`] [`--blocks-replace`] | Zeichnung: Blöcke übertragen (bereinigen / gleichnamige ersetzen) |
| `--sync-views` | Zeichnung: Zeichnungsansichten auf die neuen Vorgaben setzen |
| `--no-dialog` | ohne Dialog, Protokoll auf stdout |
| `--list` | Kategorien und Einstellungen des aktiven Dokuments mit Zugriffsart ausgeben |

Exit-Code: `0` OK, `1` Fehler, `2` abgebrochen, `3` Fehler bei einzelnen Einstellungen/Dateien.

## Tests der Einstellungen

`SE_SyncProp.Tests` (Konsole) testet jede Einstellung der CSV gegen ein laufendes Solid Edge:

Die Testdokumente liegen in `test\` (nicht im Repository: eigene `.par`/`.psm`/`.asm`/`.dft` dort ablegen),
die Ergebnisse gehen in die `SE_Dateieinstellungen.csv` im Projektverzeichnis (`--csv` für eine andere Liste,
`--dir` für einen anderen Testordner).

1. erster Lauf: Testdokumente aus `test\` nach `test\_backup\` sichern; jeder weitere Lauf: aus der Sicherung
   wiederherstellen (vorher und nachher), Kopien `*_Kopie.*` löschen. Für Blechteile wird einmalig
   `SyncTest_Blech.psm` aus der Standardvorlage angelegt.
2. je Typ Kopie des Originals anlegen; je Einstellung: Wert im Original ändern → mit der Makro-Logik auf die Kopie
   übertragen → Wert in der Kopie prüfen. Ändert sich die Kopie schon ohne Übertragung mit, ist der Wert nicht
   dateigebunden.
3. beide speichern, schließen, neu öffnen und erneut vergleichen.
4. Ergebnisspalten und `einschließen` (Empfehlung, Begründung in `Bemerkung`) in die CSV schreiben,
   Statistik nach `test\SE_SyncProp_Statistik.md`.

```bash
dotnet run --project SE_SyncProp.Tests -- [--dir <testordner>] [--csv <liste>] [--filter <regex>] [--kinds PAR,PSM,ASM,DFT] [--include-only] [--no-csv]
```

`--filter` testet einzelne Einstellungen (Regex auf API-Name, Beschreibung oder Kategorie); nur deren Zeilen
werden in der CSV aktualisiert. `--include-only` testet nur Zeilen mit `einschließen` ≠ 0.

## Dateien

- `Program.cs` – Ablauf, Verbindung zu Solid Edge, Kommandozeile
- `SyncDialog.cs` – Dialog (Richtung, Quelle/Ziele, Auswahlbaum mit Zusatzfunktionen, Auswahlsets) und Ergebnisfenster
- `CategoryTree.cs` – Baumansicht mit dreistufigen Kategorie-Häkchen und Zusatzfunktionen (rot, mit Unteroptionen)
- `SyncEngine.cs` – Quelle/Ziele öffnen, übertragen, Zusatzfunktionen aufrufen, vom Makro geöffnete speichern, protokollieren
- `DraftExtras.cs` – Zeichnung: Hintergrundblätter, Blöcke, Zeichnungsansichten synchronisieren
- `PropertyAccess.cs` – Lesen/Schreiben je Art der Einstellung (aus dem API-Namen abgeleitet)
- `ViewStyleAccess.cs` – Hintergrund/Beleuchtung der Ansichtsformatvorlage (Methodenzugriff)
- `PropertyCatalog.cs` – CSV lesen, Kategorien je Dokumenttyp, gemeinsame Einstellungen der 3D-Typen
- `SeDoc.cs` – Dokument/Typ, spätes Binden an COM, Werte formatieren/vergleichen
- `MacroConfig.cs` – Einstellungen, Konfiguration und Auswahlsets (JSON)
- `Lang.cs`, `SE_SyncProp.lang.json` – Übersetzungen (DE, EN, erweiterbar)
- `SE_SyncProp.ico`, `tools/make_icon.py` – Programmsymbol
- `SE_SyncProp.Tests/` – Testlauf der Einstellungen

## Lizenz

MIT – siehe [LICENSE](LICENSE).
