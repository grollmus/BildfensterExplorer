---
name: tia-addin
description: TIA Portal Add-Ins (C#, .NET Framework 4.8) in VS Code anlegen, programmieren, bauen, testen und als .addin veröffentlichen – inkl. Openness-Zugriff (z. B. WinCC Unified). Verwenden bei allem rund um TIA Portal Add-In, Openness-Add-In, .addin, Config.xml, Add-In Publisher oder Kontextmenü-Erweiterungen im TIA Portal.
---

# TIA Portal Add-In entwickeln

## 0. Grundsätze
- Zielplattform: **.NET Framework 4.8**, C#, x64. Kein .NET (Core) zur Laufzeit.
- **Rate keine Openness-API.** Typen und Properties nur verwenden, wenn sie in den Assemblies unter
  `<TIA>\PublicAPI\V<xx>\net48` belegt sind. **Erste Quelle sind die XML-Dokudateien neben den DLLs**
  (`Siemens.Engineering.<Bereich>.xml`): per `grep` nach `T:`/`P:`/`M:`-Einträgen suchen.
  Typen von Properties stehen dort nicht: im Zweifel per Reflection auf die DLL oder im Objektbrowser prüfen.
  Zweite Quelle sind Siemens-Beispiele. Sonst `// VERIFY:` kommentieren und den Nutzer fragen.
- Claude kann TIA Portal nicht bedienen. Alles, was ohne TIA testbar ist, gehört in ein eigenes
  Projekt ohne Siemens-Referenzen (Core) mit Unit-Tests. Die Add-In-Schicht bleibt dünn.
- Minimalprinzip bei Berechtigungen: `TIA.ReadOnly`, wenn nichts geschrieben wird.
  Berechtigungen nie ohne Rückfrage erweitern; `UnrestrictedAccess` nur mit Begründung (10–120 Zeichen).

## 1. Umgebung prüfen (zuerst!)
Führe aus und berichte das Ergebnis:
- `dotnet --list-sdks` (aktuelles SDK nötig) und ob das .NET Framework 4.8 Developer Pack installiert ist
- TIA-Installationspfad: Registry `HKLM\SOFTWARE\Siemens\Automation\_InstalledSW\TIAP<xx>\EditionMain`, Wert `Path`
- Inhalt von `<TIA>\PublicAPI\V<xx>\` und `…\net48\` (welche Siemens.Engineering*.dll gibt es?)
- Lage von `Siemens.Engineering.AddIn.Publisher.exe` und `Siemens.Engineering.AddIn.DebugStarter.exe`
- `dotnet new list addin` → sind die Siemens-Vorlagen installiert? Für V21/V21.1 mindestens Version 5.0.4.
- VS Code-Erweiterungen: `ms-dotnettools.csharp` und `Siemens.TIA-Portal-Add-In-DevTools-VSCode`

## 2. Projekt anlegen
- Vorlagen installieren: `dotnet new install Siemens.Engineering.Add-In.DevelopmentTemplates.5.0.4.nupkg`
  (DevTools 5.0.4: V21 und V21.1; ältere Vorlagen wie 2.0.145 kennen nur V18/V19).
- Projekt: `dotnet new addin-project -o <Name> --TIAVersion V21|V21.1 --TIAAccess ReadOnly|ReadWrite --Author "<Autor>" --ProductName "<Anzeigename>"`
  (weitere Parameter: `--Description`, `--UnrestrictedAccess Yes|No`, `--JustificationComment`, `--Namespace`).
- Add-In-Typ hinzufügen (im Projektordner), je nach Einstiegspunkt:
  `addin-project-tree-menu` | `addin-project-library-tree-menu` | `addin-global-library-tree-menu` |
  `addin-devices-and-networks-menu` | `addin-vci-editor` | `addin-vci-import-workflow` | `addin-vci-export-workflow` |
  `addin-cax-export-import-workflow`
- **V21-Assemblies:** `Siemens.Engineering.AddIn.dll` ist durch aufgeteilte Assemblies ersetzt. Die Vorlage
  referenziert aus `<TIA>\PublicAPI\V<xx>\net48\`: `Siemens.Engineering.Base`, `Siemens.Engineering.AddIn.Base`,
  `…AddIn.Step7`, `…AddIn.Utilities`, `…AddIn.Permissions` (jeweils `Private=False`).
  Fachspezifische Assemblies **fehlen in der Vorlage** und werden in derselben Form ergänzt (HintPath, `Private=False`).
  Zuordnung Namespace → Assembly (V21):
  | Bereich | Assembly | Namespace |
  |---|---|---|
  | WinCC Unified | `Siemens.Engineering.WinCCUnified` | `Siemens.Engineering.HmiUnified.*` |
  | WinCC Comfort/Advanced/Professional | `Siemens.Engineering.WinCC` (+ `…WinCC.Extension`) | `Siemens.Engineering.Hmi.*` |
  | STEP 7 | `Siemens.Engineering.Step7` | `Siemens.Engineering.SW.*` |
  | Safety | `Siemens.Engineering.Safety`, `…SafetyValidation` | `Siemens.Engineering.Safety.*`, `…SafetyValidation.*` |
  | CFC / DCC | `Siemens.Engineering.CFC`, `…DCC` | `Siemens.Engineering.SW.FunctionCharts` (CFC), `Siemens.Engineering.MC.Drives` (DCC) |
  | Startdrive, TestSuite, Teamcenter | `Siemens.Engineering.Startdrive`, `…TestSuite`, `…TeamcenterGateway` | `Siemens.Engineering.MC.Drives`, `…TestSuite.*`, `…TeamcenterGateway` |
  | Add-In-Workflows | `…AddIn.Step7` (CAx), `…AddIn.Safety` (Safety-Compile) | `Siemens.Engineering.AddIn.Cax.Workflow`, `…AddIn.SafetyCompile.Workflow` |
- Namespaces bleiben trotz neuer Assemblies: `Siemens.Engineering`, `Siemens.Engineering.AddIn`,
  `Siemens.Engineering.AddIn.Menu`, `Siemens.Engineering.HW`.
- csproj-SDK: `Microsoft.NET.Sdk.WindowsDesktop` mit `UseWindowsForms`. Den TIA-Pfad liest der Build aus der
  Registry (`TIAP21.1`); er lässt sich mit `/p:TiaPortalLocation=…` überschreiben.
- Versionswechsel: `Convert-AddInProject.ps1 <Projektordner> 21.1` (nur innerhalb von V21; aus V20 und älter nicht möglich).
- Empfohlene Struktur:
  ```
  src/<Name>.AddIn/   (net48, Siemens-Referenzen, Config.xml)
  src/<Name>.Core/    (netstandard2.0 oder net48, KEINE Siemens-Referenzen)
  tests/<Name>.Core.Tests/ (xUnit) + tests/fixtures/
  ```

## 3. Programmierregeln (Siemens)
- Provider (z. B. `ProjectTreeAddInProvider`) erhält `TiaPortal` im Konstruktor und liefert in
  `GetContextMenuAddIns()` die `ContextMenuAddIn`-Instanzen.
- `BuildContextMenuItems(...)`: `Items.AddActionItem<T>(text, onClick, onStatus)`; `T` bestimmt, bei
  welchem Objekt der Eintrag erscheint (z. B. `Device`, `Project`, `IEngineeringObject`).
  Bis zu drei Typen möglich (`AddActionItem<Project, Device>`). Ab V20 auch `AddActionItemWithIcon`,
  außerdem `AddActionItemWithCheckBox`.
- Meldungen: `m_TiaPortal.GetService<MessageBoxProvider>().ShowNotification(NotificationIcon.Information, titel, text)`.
- Mehrsprachige Menüs: zweiter Konstruktor `(TiaPortal, CultureInfo)` im Provider; Ressourcen-Assemblies in
  Config.xml unter `AdditionalAssemblies`.
- Status-Callback (`MenuStatus.Enabled/Disabled/Hidden`) muss schnell sein (ContextMenuTimeout, Standard 200 ms).
- **Keine Engineering-Objekte als Membervariablen** (ab V20 bleiben Add-Ins geladen → veraltete Objekte;
  der Publisher lehnt das ab). Nur `TiaPortal` als Member.
- Zugriffe in `using (var ea = tiaPortal.ExclusiveAccess("Text")) { … }`; Schreibzugriffe zusätzlich in
  `ea.Transaction(project, "Text")`.
  Bei `TIA.ReadOnly` den Text nur im Konstruktor übergeben: der Setter `ea.Text = …` wirft
  „The operation is not permitted in a read-only context“ (V21 beobachtet).
- Lange Arbeiten nicht im UI-Thread; nie ein Projekt aus dem Add-In schließen.
- Prozesse nur über `Siemens.Engineering.AddIn.Utilities` starten (`ProcessStartPermission`).
- Keine nativen Assemblies; zusätzliche Assemblies in Config.xml unter `AdditionalAssemblies` aufnehmen.
- Openness ist nicht threadsicher: alle Openness-Aufrufe aus einem Thread.
- WinCC Unified: typisierte Properties bevorzugen; `SetAttribute` auf Unified-Objekten meiden (Absturzberichte).
- WinCC Unified, Skripte: Ereignisse liefern über `.EventHandlers[i].Script.ScriptCode` immer JavaScript, auch bei
  Funktionslisten (z. B. `WechsleBild("X", ".")` → `HMIRuntime.UI.SysFct.ChangeScreen("X", ".");`). Systemfunktionsaufrufe
  daher per Regex auf `HMIRuntime.UI.SysFct.<Name>(` auswerten. `HmiRuntimeSetting.StartScreen` ist ein String.

## 4. Bauen und veröffentlichen
- Build: `dotnet build -c Debug` (VS Code Task "build debug"). Der Build ruft nach `AfterBuild` den Publisher auf:
  `<TIA>\PublicAPI\V<xx>\Siemens.Engineering.AddIn.Publisher.exe -f <OutDir>\Config.xml -l <OutDir>\publisher_log.txt -v -c -t`
  (`-t` setzt die Vorlage ab TIA V20 automatisch).
- Bei Fehlern **immer** `publisher_log.txt` und `build_log.txt` lesen und die Ursache benennen.
- Ergebnis: `<Name>.addin` im Ausgabeordner.

## 5. Testen
- Core: `dotnet test` nach jeder Änderung; nur bei grünen Tests weitermachen.
- Fixtures: echte Daten per JSON-Export aus TIA gewinnen lassen; Fehler aus TIA zuerst als Test nachstellen.
- TIA-Test macht der Mensch. Übergib eine kurze Anleitung:
  1. In VS Code F5 („Debug TIA Portal Add-In“) → TIA startet → Dialog „Debug Add-In“ mit „Ja“ bestätigen.
  2. Testprojekt öffnen, Kontextmenü ausführen, erwartetes Ergebnis.
  3. Fehlermeldungen aus dem Inspektorfenster „Allgemein > Info“ zurückmelden.
- F5 startet `<TIA>\bin\PublicAPI\AddIn\EasyAddIn\Siemens.Engineering.AddIn.DebugStarter.exe` mit der .addin
  und hängt sich an bis zu vier Add-In-Host-Prozesse. Mehrere Add-Ins gleichzeitig debuggen geht nicht.
- Hinweis: Code, der vor dem Anhängen des Debuggers läuft (Menüregistrierung), ist nicht debugbar.
  Notfalls `#if DEBUG System.Diagnostics.Debugger.Launch(); #endif` im Klick-Handler.

## 6. Ausliefern
- `.addin` nach `%APPDATA%\Siemens\Automation\Portal V<xx>\UserAddIns` (Einzelplatz) oder
  `C:\ProgramData\Siemens\Automation\Portal V<xx>\CorporateAddIns` (Unternehmen).
- In TIA in der Task Card „Add-Ins“ aktivieren.
- Unternehmensweit freigeben: „Company Trusted Add-In Certification Tool“ (TIA-DVD 2) → wird automatisch aktiviert.
- Versionswechsel von TIA: Projekt mit `Convert-AddInProject.ps1` der passenden DevTools konvertieren;
  Add-Ins für V20 und älter laufen unter V21 nicht und lassen sich nicht konvertieren (neu anlegen, Code übernehmen).

## 7. Abschluss jeder Aufgabe
Berichte: was gebaut wurde, Testergebnis, Pfad der .addin, offene `// VERIFY`-Stellen,
und die konkrete TIA-Testanleitung für den Nutzer.
