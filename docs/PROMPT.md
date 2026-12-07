Du entwickelst ein TIA Portal Add-In für TIA Portal V21 in C# (.NET Framework 4.8) in Visual Studio Code.
Lies zuerst CLAUDE.md und den Skill .claude/skills/tia-addin.

## Ziel
Add-In "Bildfenster-Explorer": Rechtsklick auf ein WinCC-Unified-Gerät in der Projektnavigation →
"Bildstruktur analysieren". Das Add-In liest alle Bilder (inkl. Bildgruppen, rekursiv), deren
Bildobjekte und Bildfenster (HmiScreenWindow, Eigenschaften .Screen/.ScreenName) und baut daraus
einen Baum ab dem Startbild (HmiSoftware.RuntimeSettings.StartScreen):
Bild → Bildfenster → angezeigtes Bild → … Faceplate-Container sind Blätter mit eigenem Objektpfad. Ergebnis:
1. HTML-Bericht (eine Datei, ohne Internetzugriff): grafischer Baum wie im Beispiel
   (Bilder = Kästen, Bildfenster = Verbindungsbeschriftung, Objekte = Blätter),
   pro Knoten Button "Pfad kopieren" mit absolutem Unified-Pfad (~/Fenster/Fenster/Objekt).
2. JSON-Export desselben Modells (Testdaten).

## Fachregeln für Pfade (WinCC Unified)
- Pfade bestehen NUR aus Bildfenster- und Objektnamen, getrennt durch "/". Bildnamen stehen nie im Pfad.
- "~/" = oberstes Bildfenster, "./" = eigenes Bildfenster, "../" = übergeordnetes Bildfenster,
  ohne Präfix = Objekt im eigenen Bild, "/Name" = Popup.
- Ein Bild kann in mehreren Bildfenstern vorkommen → modelliere Instanzen, nicht nur Bilder.
- Max. 14 kaskadierte Bildfenster; erkenne Zyklen.
- HmiScreenWindow.Screen kann dynamisiert sein → als "dynamisch" markieren, nicht als fest annehmen.

## Architektur (verbindlich)
- Projekt Core (ohne TIA-Referenzen): Modell, Baumaufbau, Pfadberechnung (absolut + relativ
  zwischen zwei Knoten), HTML- und JSON-Erzeugung. Vollständig mit xUnit getestet.
- Projekt AddIn (net48): nur Menü + Openness-Zugriff → befüllt das Core-Modell.
  ReadOnly-Berechtigung, ExclusiveAccess, keine Engineering-Objekte als Member,
  lange Arbeit nicht im UI-Thread. Bericht in %TEMP% schreiben und im Standardbrowser öffnen
  (Siemens.Engineering.AddIn.Utilities Process.Start; Berechtigungen in Config.xml eintragen).

## Vorgehen
1. Prüfe die Umgebung (dotnet --list-sdks, TIA-Installationspfad, PublicAPI\V21\net48).
   Die API-Referenz sind die XML-Dokudateien neben den DLLs (v. a. Siemens.Engineering.WinCCUnified.xml).
   Rate keine API-Namen: Suche jeden Typ und jede Property dort nach. Was nicht belegt ist,
   kennzeichne mit // VERIFY und frag nach. Typen von Properties stehen nicht in der XML:
   im Zweifel per Reflection auf die DLL prüfen.
2. Lege das Projekt mit den Siemens-Vorlagen 5.0.4 an (dotnet new addin-project --TIAVersion V21
   --TIAAccess ReadOnly, dann addin-project-tree-menu) und ergänze die Referenz auf
   Siemens.Engineering.WinCCUnified.dll (HintPath wie die übrigen, Private=False).
3. Implementiere zuerst Core + Tests mit einem Fixture, das das Beispiel nachbildet:
   ScreenMain[ScreenWindowHeader→ScreenHeader(Button_1),
   ScreenWindowContent_1→ScreenContent_1(Button_2, ScreenWindowContent_2→ScreenContent_2(Button_3, Button_4)),
   ScreenWindowNavigation→ScreenNavigation(Button_5, Button_6)].
   Erwartet z. B.: Pfad zu Button_3 = "~/ScreenWindowContent_1/ScreenWindowContent_2/Button_3";
   relativ von Button_5 zu ScreenWindowContent_2 = "../ScreenWindowContent_1/ScreenWindowContent_2".
4. Dann die AddIn-Schicht. Baue mit `dotnet build`; der Build ruft den Publisher auf und erzeugt die .addin.
5. Sag mir am Ende genau, was ich in TIA testen soll (F5-Debugging, Testprojekt, erwartetes Ergebnis).

Arbeite in kleinen Schritten, committe nach jedem grünen Testlauf, und frag nach,
bevor du Berechtigungen in Config.xml erweiterst.
