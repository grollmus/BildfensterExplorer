Du entwickelst ein TIA Portal Add-In für TIA Portal V21 in C# (.NET Framework 4.8) in Visual Studio Code.
Lies zuerst CLAUDE.md und den Skill .claude/skills/tia-addin.

## Ziel
Add-In "Bildfenster-Explorer": Rechtsklick auf ein WinCC-Unified-Gerät (Gerät, Geräteelement oder
HMI-Software) in der Projektnavigation → "Bildfenster-Explorer › Bildstruktur analysieren".
Das Add-In liest:
- alle Bilder (inkl. Bildgruppen, rekursiv),
- deren Bildobjekte und Bildfenster (HmiScreenWindow, Eigenschaften .Screen/.ScreenName, Dynamisierungen),
- die Ereignisskripte von Bildern und Bildobjekten (EventHandlers und PropertyEventHandlers).

Daraus baut es einen Baum ab dem Startbild (HmiSoftware.RuntimeSettings.StartScreen):
Bild → Bildfenster → angezeigtes Bild → … Faceplate-Container sind Blätter mit eigenem Objektpfad.

Ergebnis:
1. HTML-Bericht (eine Datei, ohne Internetzugriff): grafischer Baum wie im Beispiel
   (Bilder = Kästen, Bildfenster = Verbindungsbeschriftung, Objekte = Blätter),
   pro Knoten Button "Pfad kopieren" mit absolutem Unified-Pfad (~/Fenster/Fenster/Objekt),
   relative Pfade zu einem wählbaren Bezugsbild, Skriptbeispiele (ChangeScreen, SetPropertyValue), Suche.
2. JSON-Export desselben Modells (mit schemaVersion; dient als Testdaten/Fixture).
Beide Dateien nach %TEMP%\BildfensterExplorer, Bericht im Standardbrowser öffnen.

## Fachregeln für Pfade (WinCC Unified)
- Pfade bestehen NUR aus Bildfenster- und Objektnamen, getrennt durch "/". Bildnamen stehen nie im Pfad.
- "~/" = oberstes Bildfenster, "./" = eigenes Bildfenster, "../" = übergeordnetes Bildfenster,
  ohne Präfix = Objekt im eigenen Bild, "/Name" = Popup.
- Ein Bild kann in mehreren Bildfenstern vorkommen → modelliere Instanzen, nicht nur Bilder.
- Max. 14 kaskadierte Bildfenster; erkenne Zyklen.
- HmiScreenWindow.Screen kann dynamisiert sein → als "dynamisch" markieren, nicht als fest annehmen.

## Bildwechsel und Wurzelbild (aus dem TIA-Test gelernt)
- Das Startbild ist oft nur ein Begrüßungsbild; das eigentliche Layout mit den Bildfenstern wird per
  ChangeScreen ins oberste Bildfenster geladen. Deshalb:
  - Jedes Bild ist als Wurzel wählbar (Auswahlfeld im Bericht). Reihenfolge: Startbild, dann Bilder, die
    (transitiv) per ChangeScreen ins oberste Bildfenster geladen werden, dann Bilder mit Bildfenstern, dann der Rest.
  - Ereignisskripte auswerten: HMIRuntime.UI.SysFct.ChangeScreen, ChangeScreenByNumber, OpenScreenInPopup.
    Funktionslisten liegen in TIA ebenfalls als JavaScript vor. Auch GlobalDefinitionAreaScriptCode lesen.
  - ChangeScreen-Ziele erscheinen im Baum als Alternativen im Ziel-Bildfenster (gestrichelt, "↪ ChangeScreen",
    Aufrufer im Tooltip) und werden selbst weiter aufgelöst. Leere Bildfenster, die nur per ChangeScreen
    befüllt werden, sind keine Warnung.
  - Popups in eigenem Abschnitt; "Nicht erreichbare Bilder" = weder in einem Bildfenster noch per Bildwechsel.
- Nur Literale als Bildname/Pfad auflösen; berechnete Werte, nicht auflösbare Pfade, Zyklen und nicht lesbare
  Skripte als Hinweise melden (dedupliziert, nicht pro Instanz).
- Knotenlimits gegen exponentielles Wachstum (pro Baum und für den ganzen Bericht) mit Hinweis.

## Architektur (verbindlich)
- Projekt Core (ohne TIA-Referenzen, netstandard2.0;net48): Modell, Baumaufbau, Pfadberechnung (absolut +
  relativ zwischen zwei Knoten), Skriptparser, HTML- und JSON-Erzeugung. Vollständig mit xUnit getestet.
- Projekt AddIn (net48): nur Menü + Openness-Zugriff → befüllt das Core-Modell.
  ReadOnly-Berechtigung, ExclusiveAccess (Text nur im Konstruktor, bei ReadOnly wirft der Setter),
  keine Engineering-Objekte als Member, alle Openness-Aufrufe aus einem Thread.
  Lesefehler einzelner Objekte sammeln (ReadIssues) statt abzubrechen.
  Bericht in %TEMP% schreiben und im Standardbrowser öffnen
  (Siemens.Engineering.AddIn.Utilities Process.Start; Berechtigungen in Config.xml eintragen).

## Vorgehen
1. Prüfe die Umgebung (dotnet --list-sdks, TIA-Installationspfad, PublicAPI\V21\net48).
   Die API-Referenz sind die XML-Dokudateien neben den DLLs (v. a. Siemens.Engineering.WinCCUnified.xml).
   Rate keine API-Namen: Suche jeden Typ und jede Property dort nach. Was nicht belegt ist,
   kennzeichne mit // VERIFY und frag nach. Typen von Properties stehen nicht in der XML:
   per Reflection prüfen (.claude/skills/tia-addin/reflect.ps1). Belegtes in CLAUDE.md eintragen.
2. Lege das Projekt mit den Siemens-Vorlagen 5.0.4 an (dotnet new addin-project --TIAVersion V21
   --TIAAccess ReadOnly --Author "Grollmus München GmbH", dann addin-project-tree-menu) und ergänze die
   Referenz auf Siemens.Engineering.WinCCUnified.dll (HintPath wie die übrigen, Private=False).
3. Implementiere zuerst Core + Tests mit einem Fixture, das das Beispiel nachbildet:
   ScreenMain[ScreenWindowHeader→ScreenHeader(Button_1),
   ScreenWindowContent_1→ScreenContent_1(Button_2, ScreenWindowContent_2→ScreenContent_2(Button_3, Button_4)),
   ScreenWindowNavigation→ScreenNavigation(Button_5, Button_6)].
   Erwartet z. B.: Pfad zu Button_3 = "~/ScreenWindowContent_1/ScreenWindowContent_2/Button_3";
   relativ von Button_5 zu ScreenWindowContent_2 = "../ScreenWindowContent_1/ScreenWindowContent_2".
   Danach echte JSON-Exporte aus TIA als weitere Fixtures (tests/fixtures), inkl. eines großen Projekts.
4. Dann die AddIn-Schicht. Baue mit `dotnet build`; der Build ruft den Publisher auf und erzeugt die .addin.
5. Sag mir am Ende genau, was ich in TIA testen soll (F5-Debugging, Testprojekt, erwartetes Ergebnis,
   was ich zurückschicken soll).

Arbeite in kleinen Schritten, committe nach jedem grünen Testlauf, und frag nach,
bevor du Berechtigungen in Config.xml erweiterst.

## Veröffentlichung
Das Projekt wird auf dem GitHub der Grollmus München GmbH veröffentlicht: MIT-Lizenz (LICENSE),
Haftungsausschluss (DISCLAIMER.md), README.md (Beschreibung, Bauen, Installieren, Verwenden).
Autor/Firma in Config.xml und den csproj-Dateien: Grollmus München GmbH.
