using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BildfensterExplorer.Core.Model;
using BildfensterExplorer.Core.Output;
using BildfensterExplorer.Core.Tree;
using Siemens.Engineering;
using Siemens.Engineering.AddIn;
using Siemens.Engineering.AddIn.Menu;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HW;

namespace BildfensterExplorer.AddIn
{
    /// <summary>
    /// Kontextmenü "Bildfenster-Explorer > Bildstruktur analysieren" auf Geräten, Geräteelementen und HMI-Software.
    /// </summary>
    public sealed class BildstrukturMenu : ContextMenuAddIn
    {
        private const string MenuTitle = "Bildfenster-Explorer";
        private const string ActionText = "Bildstruktur analysieren";

        /// <summary>Einzige Membervariable: TiaPortal (keine Engineering-Objekte als Member).</summary>
        private readonly TiaPortal m_TiaPortal;

        public BildstrukturMenu(TiaPortal tiaPortal) : base(MenuTitle)
        {
            m_TiaPortal = tiaPortal;
        }

        protected override void BuildContextMenuItems(ContextMenuAddInRoot addInRootSubmenu)
        {
            addInRootSubmenu.Items.AddActionItem<IEngineeringObject>(ActionText, OnAnalyze, OnAnalyzeStatus);
        }

        /// <summary>Muss schnell sein (ContextMenuTimeout): nur Typprüfung, kein Durchsuchen der Hardware.</summary>
        private static MenuStatus OnAnalyzeStatus(MenuSelectionProvider<IEngineeringObject> selection)
        {
            var selected = selection.GetSelection<IEngineeringObject>().ToList();
            if (selected.Count != 1) return MenuStatus.Hidden;
            var obj = selected[0];
            return obj is HmiSoftware || obj is Device || obj is DeviceItem ? MenuStatus.Enabled : MenuStatus.Hidden;
        }

        /// <remarks>
        /// Läuft im Add-In-Host-Prozess, nicht im UI-Thread von TIA Portal. Alle Openness-Zugriffe erfolgen in diesem einen
        /// Thread innerhalb von ExclusiveAccess (TIA zeigt dabei einen Fortschrittsdialog mit Abbrechen-Möglichkeit).
        /// Danach wird ohne Openness-Zugriff ausgewertet und geschrieben.
        /// </remarks>
        private void OnAnalyze(MenuSelectionProvider<IEngineeringObject> selection)
        {
            var messages = m_TiaPortal.GetService<MessageBoxProvider>();
            try
            {
                var models = new List<HmiDeviceModel>();
                using (var access = m_TiaPortal.ExclusiveAccess("Bildfenster-Explorer: Bildstruktur wird gelesen …"))
                {
                    var selected = selection.GetSelection<IEngineeringObject>().FirstOrDefault();
                    var softwares = UnifiedReader.FindSoftware(selected);
                    if (softwares.Count == 0)
                    {
                        messages.ShowNotification(NotificationIcon.Information, MenuTitle,
                            "Im ausgewählten Objekt wurde keine WinCC-Unified-Software gefunden.");
                        return;
                    }

                    var project = UnifiedReader.ProjectName(selected);
                    foreach (var sw in softwares)
                    {
                        var model = UnifiedReader.Read(sw, project, access);
                        if (model == null) return; // abgebrochen
                        models.Add(model);
                    }
                }

                var report = new StringBuilder();
                var now = DateTime.Now;
                var dir = Path.Combine(Path.GetTempPath(), "BildfensterExplorer");
                Directory.CreateDirectory(dir);
                foreach (var model in models)
                {
                    var structure = StructureBuilder.Build(model);
                    var baseName = ReportFiles.BaseName(model.DeviceName, now);
                    var htmlPath = Path.Combine(dir, baseName + ".html");
                    var jsonPath = Path.Combine(dir, baseName + ".json");
                    File.WriteAllText(htmlPath, HtmlReport.Render(structure, now), new UTF8Encoding(false));
                    File.WriteAllText(jsonPath, JsonExport.Write(model), new UTF8Encoding(false));

                    OpenInBrowser(htmlPath);

                    var warnings = structure.Findings.Count(f => !f.IsInfo);
                    report.AppendLine(model.DeviceName + ": " + structure.Nodes.Count + " Knoten, " + warnings + " Warnung(en)");
                    report.AppendLine("  " + htmlPath);
                    report.AppendLine("  " + jsonPath);
                }

                messages.ShowNotification(NotificationIcon.Information, MenuTitle, "Bericht erstellt:" + Environment.NewLine + report);
            }
            catch (Exception ex)
            {
                messages.ShowNotification(NotificationIcon.Error, MenuTitle,
                    "Fehler bei der Analyse: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        /// <summary>Öffnet die Datei im Standardprogramm (Browser). Prozessstart nur über Siemens.Engineering.AddIn.Utilities.</summary>
        private static void OpenInBrowser(string path)
        {
            Siemens.Engineering.AddIn.Utilities.Process.Start(path);
        }
    }
}
