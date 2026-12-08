# Bildfenster-Explorer

Add-In für **TIA Portal V21**, das die Bildstruktur eines **WinCC-Unified**-Geräts analysiert und als
interaktiven HTML-Bericht darstellt. Für jedes Bildfenster und jedes Bildobjekt liefert der Bericht den
Unified-Pfad, den Skripte für `ChangeScreen` und `SetPropertyValue` brauchen. Ein Klick kopiert den Pfad.

> **Hinweis:** Die Nutzung erfolgt auf eigene Gefahr. Lesen Sie vor dem Einsatz den
> [Haftungsausschluss](DISCLAIMER.md). Dieses Projekt steht in keiner Verbindung zur Siemens AG.

## Was das Add-In kann

- **Bildstruktur als Baum:** Der Baum beginnt beim Startbild. Darunter folgen die Bildfenster, das darin
  angezeigte Bild, dessen Bildfenster und so weiter. Er enthält die Bildobjekte und die Faceplate-Container.
  Ein Bild, das in mehreren Bildfenstern vorkommt, erscheint als eigene Instanz an jeder Stelle.
- **Kopierbare Unified-Pfade:** Für jeden Knoten zeigt der Bericht den absoluten Pfad (`~/…`). Zusätzlich
  zeigt er den Pfad relativ zu einem frei wählbaren Bezugsbild (`./`, `../`). Fertige Skriptzeilen gibt es
  ebenfalls, zum Beispiel:
  ```js
  HMIRuntime.UI.SysFct.ChangeScreen("Anlagenbild", "~/sw_Inhalt");
  HMIRuntime.UI.SysFct.SetPropertyValue("~/sw_Inhalt/Meldeanzeige_1", "Visible", true);
  ```
- **Bildwechsel aus Skripten:** Das Add-In wertet die Ereignisskripte von Bildern und Bildobjekten aus.
  Es erkennt `ChangeScreen`, `ChangeScreenByNumber` und `OpenScreenInPopup`. Bilder, die per Bildwechsel in ein
  Bildfenster geladen werden, erscheinen im Baum als Alternativen. Popups stehen in einem eigenen Abschnitt.
- **Beliebiges Wurzelbild:** Jedes Bild kann Ausgangspunkt der Darstellung sein. Das hilft, wenn das Startbild
  nur ein Begrüßungsbild ist und das eigentliche Layout per Bildwechsel geladen wird.
- **Hinweise:** Der Bericht meldet unter anderem:
  - zyklische Bildfenster,
  - Verschachtelungen tiefer als 14 Ebenen,
  - leere Bildfenster,
  - dynamisierte Bild-Eigenschaften,
  - berechnete Bildnamen,
  - Bilder, die von keinem Bild aus erreichbar sind.
- **Suche** nach Bild-, Bildfenster- und Objektnamen.
- **JSON-Export** der gelesenen Struktur, zum Beispiel für eigene Auswertungen.

Der Bericht ist eine einzelne HTML-Datei ohne externe Abhängigkeiten. Er funktioniert offline in jedem
aktuellen Browser.

### Regeln für Unified-Pfade

| Schreibweise | Bedeutung |
|---|---|
| `~/sw_Inhalt` | Bildfenster `sw_Inhalt` im obersten Bild |
| `./` | eigenes Bildfenster |
| `../` | übergeordnetes Bildfenster |
| `Taste_1` | Objekt im eigenen Bild |
| `/Hilfe` | Popup `Hilfe` |

Ein Pfad besteht nur aus Bildfenster- und Objektnamen. Bildnamen stehen nie im Pfad.

## Voraussetzungen

**Zum Benutzen:**

- TIA Portal **V21** mit WinCC Unified (Unified PC oder Unified Comfort Panel)
- Freigabe von Add-Ins in TIA Portal (Task Card „Add-Ins“)

**Zum Bauen:**

- Windows mit installiertem TIA Portal V21. Der Build liest den Installationspfad aus der Registry und
  referenziert die Openness-Assemblies unter `<TIA>\PublicAPI\V21\net48`.
- [.NET SDK](https://dotnet.microsoft.com/download) 8 oder neuer. Die Tests laufen derzeit auf .NET 11
  (`net11.0`).
- Die Referenzassemblies für .NET Framework 4.8 lädt das SDK per NuGet. Ein Developer Pack ist nicht nötig.
- Optional: Visual Studio Code mit der C#-Erweiterung und den
  *TIA Portal Add-In DevTools* (ab 5.0.4) zum Debuggen.

## Bauen

```powershell
git clone <Repository-URL>
cd BildfensterExplorer

# Core-Bibliothek testen (läuft ohne TIA Portal)
dotnet test

# Add-In bauen; der Build ruft anschließend den Siemens Add-In Publisher auf
dotnet build src/BildfensterExplorer.AddIn -c Release
```

Das Ergebnis ist `src/BildfensterExplorer.AddIn/bin/Release/BildfensterExplorer.AddIn.addin`.

Ist TIA Portal nicht im Standardpfad installiert oder nicht in der Registry eingetragen, geben Sie den Pfad
selbst an:

```powershell
dotnet build src/BildfensterExplorer.AddIn -c Release `
  /p:TiaPortalLocation="C:\Program Files\Siemens\Automation\Portal V21"
```

Schlägt das Packen fehl, steht die Ursache in `publisher_log.txt` im Ausgabeordner.

In VS Code (Workspace = Repository-Wurzel) baut der Task **build debug** die Debug-Variante. **F5**
(„Debug TIA Portal Add-In“) startet TIA Portal mit angehängtem Debugger.

## Installieren

1. Kopieren Sie die Datei `BildfensterExplorer.AddIn.addin` in einen der Add-In-Ordner:
   - nur für den eigenen Benutzer: `%APPDATA%\Siemens\Automation\Portal V21\UserAddIns`
   - für alle Benutzer des Rechners: `C:\ProgramData\Siemens\Automation\Portal V21\CorporateAddIns`
2. Starten Sie TIA Portal und öffnen Sie die Task Card **Add-Ins**.
3. Aktivieren Sie den **Bildfenster-Explorer** und bestätigen Sie die angeforderten Berechtigungen.

**Angeforderte Berechtigungen** (siehe [Config.xml](src/BildfensterExplorer.AddIn/Config.xml)):

| Berechtigung | Zweck |
|---|---|
| `TIA.ReadOnly` | Projektdaten lesen; das Add-In ändert das Projekt nicht |
| `FileIOPermission` | Bericht und JSON nach `%TEMP%\BildfensterExplorer` schreiben |
| `EnvironmentPermission` | den Pfad von `%TEMP%` ermitteln |
| `ProcessStartPermission` | den Bericht im Standardbrowser öffnen |

## Verwenden

1. Öffnen Sie in TIA Portal ein Projekt mit einem WinCC-Unified-Gerät.
2. Klicken Sie in der Projektnavigation mit der rechten Maustaste auf das Gerät oder seine HMI-Software.
3. Wählen Sie **Bildfenster-Explorer › Bildstruktur analysieren**.
4. Das Add-In liest Bilder, Bildobjekte und Ereignisskripte. Danach meldet es die erzeugten Dateien und öffnet
   den Bericht im Browser. Die Dateien liegen unter:
   ```
   %TEMP%\BildfensterExplorer\Bildstruktur_<Gerät>_<Zeitstempel>.html
   %TEMP%\BildfensterExplorer\Bildstruktur_<Gerät>_<Zeitstempel>.json
   ```

**Im Bericht:**

- **Wurzelbild:** Wählen Sie oben, von welchem Bild aus der Baum aufgebaut wird. Das Startbild ist
  voreingestellt. Danach folgen die Bilder, die per `ChangeScreen` ins oberste Bildfenster geladen werden.
- **Knoten anklicken:** Zeigt Pfad, Typ und Skriptbeispiele. Ein Klick auf **Pfad kopieren** kopiert den Pfad.
- **Bezugsbild:** Damit erzeugt der Bericht relative Pfade (`./`, `../`), etwa für Skripte, die in einem Bild
  innerhalb eines Bildfensters laufen.
- **Grün gestrichelte Bilder** (↪ ChangeScreen) werden nicht statisch angezeigt, sondern per Bildwechsel in das
  Bildfenster geladen. Der Tooltip nennt den Aufrufer.
- **Hinweise:** Am Ende des Berichts stehen Warnungen und Informationen, zum Beispiel Bildwechsel, die nicht
  aufgelöst werden konnten, oder Bilder, die nicht erreichbar sind.

## Grenzen

- Das Add-In erkennt Bildwechsel nur, wenn Bildname und Pfad als fester Text im Aufruf stehen. Berechnete Namen
  meldet es als Hinweis, verfolgt sie aber nicht.
- Aufrufe in globalen Skriptmodulen und in Skript-Dynamisierungen werden nicht ausgewertet.
- Ist die Bild-Eigenschaft eines Bildfensters dynamisiert, markiert der Bericht das Bildfenster als
  „dynamisch“. Er löst den Wert aber nicht auf.
- Unterstützt wird nur TIA Portal V21. Für andere Versionen muss das Add-In-Projekt konvertiert oder neu
  angelegt werden.
- Einige Annahmen zur Unified-Runtime sind im Code mit `// VERIFY:` markiert und noch nicht in der Praxis
  bestätigt (siehe [CLAUDE.md](CLAUDE.md)).

## Projektstruktur

```
src/BildfensterExplorer.AddIn/        .NET Framework 4.8, Openness-Zugriff, Kontextmenü, Config.xml
src/BildfensterExplorer.Core/         ohne Siemens-Referenzen: Modell, Baum, Pfade, Skriptparser, HTML/JSON
tests/BildfensterExplorer.Core.Tests/ xUnit-Tests, laufen ohne TIA Portal
tests/fixtures/                       JSON-Modelle von Beispiel- und Testprojekten
docs/                                 Auftrag und Zielbild der Darstellung
```

Die Add-In-Schicht liest die Daten aus TIA Portal in ein neutrales Modell (`HmiDeviceModel`). Alles Weitere
passiert in `BildfensterExplorer.Core` und ist dort durch Unit-Tests abgedeckt: Baumaufbau, Pfadberechnung,
Auswertung der Skripte und Berichtserzeugung. `dotnet test` schreibt zusätzlich Beispielberichte nach
`tests/BildfensterExplorer.Core.Tests/bin/Debug/net11.0/berichte/`.

## Mitwirken

Fehlerberichte und Pull Requests sind willkommen. Bei Fehlern hilft der JSON-Export des betroffenen Geräts.
Prüfen Sie ihn vorher auf vertrauliche Projektdaten. Neue Fehler werden zuerst als Unit-Test mit Fixture
nachgestellt.

## Lizenz und Haftung

Veröffentlicht unter der [MIT-Lizenz](LICENSE) © 2026 Grollmus München GmbH.
Es gilt der [Haftungsausschluss](DISCLAIMER.md).

SIEMENS, SIMATIC, TIA Portal und WinCC sind Marken der Siemens AG.
