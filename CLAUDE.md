# Bildfenster-Explorer – Regeln für Claude

TIA Portal Add-In für **TIA Portal V21** (C#, .NET Framework 4.8). Es analysiert die Bildstruktur eines
WinCC-Unified-Geräts (Startbild → Bildfenster → angezeigtes Bild → …, inkl. Bildobjekte und
Faceplate-Container) und erzeugt einen HTML-Bericht mit kopierbaren Unified-Pfaden für
`ChangeScreen` / `SetPropertyValue` sowie einen JSON-Export.

- Ausführlicher Auftrag: `docs/PROMPT.md`
- Gewünschte Darstellung: `docs/bildstruktur-beispiel.png`
- Vorgehen beim Anlegen, Bauen, Testen, Ausliefern: Skill `.claude/skills/tia-addin` – **immer befolgen.**

## Umgebung (Entwicklungsrechner)
- TIA Portal V21: `C:\Program Files\Siemens\Automation\Portal V21`
- Openness-Assemblies und ihre XML-Doku: `C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48`
- Add-In DevTools 5.0.4 (Vorlagen-Paket + VS-Code-Erweiterung). Projekte mit `--TIAVersion V21` anlegen
  (Standard der Vorlage ist V21.1).
- Zusätzlich zu den Vorlagen-Referenzen: `Siemens.Engineering.WinCCUnified.dll` (Private=False).

## Struktur
```
src/BildfensterExplorer.AddIn/      net48, Siemens-Referenzen, Config.xml, Menü + Openness → Modell
src/BildfensterExplorer.Core/       ohne Siemens-Referenzen: Modell, Baum, Pfade, HTML/JSON
tests/BildfensterExplorer.Core.Tests/  xUnit, läuft ohne TIA
tests/fixtures/                     JSON-Modelle (Beispiel aus dem Screenshot, später echte Exporte)
docs/
```

## Belegte Unified-API (V21, aus `Siemens.Engineering.WinCCUnified.xml`)
| Zweck | API | Namespace |
|---|---|---|
| HMI-Software | `DeviceItem.GetService<SoftwareContainer>().Software as HmiSoftware` | `Siemens.Engineering.HmiUnified` |
| Startbild | `HmiSoftware.RuntimeSettings.StartScreen` (String) | `…HmiUnified.RuntimeSettings` |
| Bilder | `HmiSoftware.Screens`, `HmiSoftware.ScreenGroups` → `HmiScreenGroup.Screens/.Groups` (rekursiv) | `…UI.Screens`, `…UI.ScreenGroup` |
| Bildobjekte | `HmiScreen.ScreenItems` → `HmiScreenItemBase` (`.Name`, `.Visible`) | `…UI.Base` |
| Bildfenster | `HmiScreenWindow` (`.ScreenName`, `.Screen`, `.ScreenNumber`, `.System`, `.EventHandlers`) | `…UI.Screens` |
| Faceplates | `HmiFaceplateContainer` (Blatt mit eigenem Objektpfad) | `…UI.Controls` |
| Ereignisse | `<Objekt>.EventHandlers[i].Script.ScriptCode` (immer JavaScript, auch bei Funktionslisten) | `…UI.Events`, `…UI.Dynamization.Script` |
| Dynamisierungen | `UIBase.Dynamizations` → `DynamizationBase` (`.PropertyName`, `.DynamizationType`) | `…UI.Dynamization` |

Per Reflection geprüft (V21): `HmiScreenWindow.Screen` und `.ScreenName` sind beide `String`;
`HmiFaceplateContainer.ContainedType` (`String`, aus `HmiContainerBase`); `DynamizationType` = None, Tag, Script,
ResourceList, Flashing, Expression, TagParameter; `HmiScreenItemBase.Dynamizations` (aus `UIBase`).
Ereignisse: `EventHandlers` hat je Objekttyp eine eigene Composition ohne gemeinsame Basis (→ Reflection über
`Core.Reflection.PropertyLookup`, nicht `Type.GetProperty`: HmiCircleSegment, HmiEllipseSegment, HmiSlider und
HmiToggleSwitch überdecken `EventHandlers` der Basisklasse mit `new` → sonst `AmbiguousMatchException`);
Elemente haben `.EventType` (Enum) und `.Script` (`IHmiScript`: `ScriptCode`, `GlobalDefinitionAreaScriptCode`).
`UIBase.PropertyEventHandlers` → `PropertyEventHandler` (`.PropertyName`, `.EventType` Change/QualityCodeChange, `.Script`)
ist typisiert; `HmiScreen` und `HmiScreenItemBase` erben von `UIBase`.
Offen (`// VERIFY`): Unterschied `Screen`/`ScreenName` in der Praxis; Wert von
`DynamizationBase.PropertyName` für die Bild-Eigenschaft ("Screen" oder "ScreenName") (beide `UnifiedReader.cs`);
`ChangeScreen` ohne Pfad/`null` = eigenes Bildfenster? (`StructureBuilder.Navigation.cs`);
Argumentreihenfolge `OpenScreenInPopup(popupName, screenName, …)` (`ScreenCallParser.cs`).

## Bauen / Testen
- `dotnet test` (Root) – Core-Tests; schreibt Beispielberichte nach `tests/…/bin/Debug/net11.0/berichte/`.
- VS Code: Workspace = Repo-Root. Task „build debug“ (erster Build-Task, legt `bin/debug` für die
  Siemens-Erweiterung an) → `.addin` unter `src/BildfensterExplorer.AddIn/bin/Debug/`.
- Kein .NET Framework 4.8 Developer Pack installiert: Referenzassemblies kommen per NuGet (SDK-Automatik).
Alles, was nicht in dieser Tabelle oder der XML-Doku belegt ist: `// VERIFY:` und nachfragen.

## Fachregeln für Unified-Pfade
- Pfade bestehen nur aus Bildfenster- und Objektnamen, getrennt durch `/`. **Bildnamen stehen nie im Pfad.**
- `~/` oberstes Bildfenster · `./` eigenes Bildfenster · `../` übergeordnetes Bildfenster ·
  ohne Präfix = Objekt im eigenen Bild · `/Name` = Popup.
- Systemfunktionen im Skript: `HMIRuntime.UI.SysFct.ChangeScreen("Bild", "<Bildfensterpfad>")`,
  `HMIRuntime.UI.SysFct.SetPropertyValue("<Objektpfad>", "Eigenschaft", Wert)`.
- Ein Bild kann in mehreren Bildfenstern vorkommen → Instanzen modellieren, nicht nur Bilder.
- Max. 14 kaskadierte Bildfenster; Zyklen erkennen; dynamisierte `Screen`-Eigenschaft als „dynamisch“ markieren.

## Arbeitsteilung
- **Claude:** Core vollständig entwickeln und mit `dotnet test` absichern; AddIn-Schicht schreiben und mit
  `dotnet build` bauen (erzeugt die `.addin`). Kann TIA Portal nicht bedienen.
- **Mensch:** F5 in VS Code („Debug TIA Portal Add-In“), Test im Unified-Testprojekt, Fehlermeldungen aus
  dem Inspektorfenster „Allgemein > Info“ und JSON-Exporte zurückgeben.
- Jeder Fehler aus TIA wird zuerst als Unit-Test mit Fixture nachgestellt.

## Regeln
- Berechtigung `TIA.ReadOnly`. Weitere Berechtigungen in `Config.xml` nur nach Rückfrage.
- Keine Engineering-Objekte als Membervariablen, nur `TiaPortal`. Zugriffe in `ExclusiveAccess`.
  Bei ReadOnly kein `ExclusiveAccess.Text = …` (wirft „not permitted in a read-only context“), Text nur im Konstruktor.
- Kleine Schritte; nach jedem grünen Testlauf committen.
- Am Ende jeder Aufgabe: Bericht nach Skill-Schritt 7 inkl. konkreter TIA-Testanleitung.
