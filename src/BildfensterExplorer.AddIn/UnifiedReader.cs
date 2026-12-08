using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using BildfensterExplorer.Core.Reflection;
using BildfensterExplorer.Core.Scripts;
using BildfensterExplorer.Core.Model;
using Siemens.Engineering;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HmiUnified.UI;
using Siemens.Engineering.HmiUnified.UI.Base;
using Siemens.Engineering.HmiUnified.UI.Controls;
using Siemens.Engineering.HmiUnified.UI.Dynamization;
using Siemens.Engineering.HmiUnified.UI.Dynamization.Script;
using Siemens.Engineering.HmiUnified.UI.Events;
using Siemens.Engineering.HmiUnified.UI.ScreenGroup;
using Siemens.Engineering.HmiUnified.UI.Screens;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;

namespace BildfensterExplorer.AddIn
{
    /// <summary>
    /// Liest per Openness die Bildstruktur einer WinCC-Unified-Software in das Core-Rohmodell.
    /// Nur lesend; Aufruf ausschließlich innerhalb von ExclusiveAccess und aus einem Thread.
    /// Engineering-Objekte werden nur als Parameter/lokale Variablen verwendet, nie gespeichert.
    /// </summary>
    internal static class UnifiedReader
    {
        /// <summary>
        /// HMI-Software zum ausgewählten Objekt: die Software selbst, oder per
        /// <c>DeviceItem.GetService&lt;SoftwareContainer&gt;().Software</c> in Gerät/Geräteelement (rekursiv).
        /// </summary>
        public static List<HmiSoftware> FindSoftware(IEngineeringObject selected)
        {
            var result = new List<HmiSoftware>();
            switch (selected)
            {
                case HmiSoftware sw:
                    result.Add(sw);
                    break;
                case Device device:
                    foreach (DeviceItem item in device.DeviceItems) Collect(item, result);
                    break;
                case DeviceItem deviceItem:
                    Collect(deviceItem, result);
                    break;
            }
            return result;
        }

        private static void Collect(DeviceItem item, List<HmiSoftware> result)
        {
            var container = item.GetService<SoftwareContainer>();
            if (container?.Software is HmiSoftware sw && !result.Contains(sw)) result.Add(sw);
            foreach (DeviceItem child in item.DeviceItems) Collect(child, result);
        }

        /// <summary>Projektname über die Parent-Kette (nur zur Anzeige).</summary>
        public static string ProjectName(IEngineeringObject obj)
        {
            for (var p = obj; p != null; p = p.Parent)
            {
                if (p is Project project) return project.Name;
            }
            return null;
        }

        /// <summary>Liest alle Bilder inkl. Bildgruppen. Gibt null zurück, wenn der Benutzer abbricht.</summary>
        public static HmiDeviceModel Read(HmiSoftware software, string projectName, ExclusiveAccess access)
        {
            var model = new HmiDeviceModel
            {
                DeviceName = software.Name,
                Source = string.IsNullOrEmpty(projectName) ? null : "Projekt " + projectName,
                StartScreen = software.RuntimeSettings?.StartScreen,
            };

            var screens = new List<KeyValuePair<HmiScreen, string>>();
            foreach (HmiScreen screen in software.Screens) screens.Add(new KeyValuePair<HmiScreen, string>(screen, string.Empty));
            foreach (HmiScreenGroup group in software.ScreenGroups) CollectGroup(group, group.Name, screens);

            for (var i = 0; i < screens.Count; i++)
            {
                if (access.IsCancellationRequested) return null;
                // Kein access.Text-Update: Bei TIA.ReadOnly wirft der Setter
                // "The operation is not permitted in a read-only context" (in TIA V21 so beobachtet).
                model.Screens.Add(ReadScreen(screens[i].Key, screens[i].Value, model.ReadIssues));
            }
            return model;
        }

        private static void CollectGroup(HmiScreenGroup group, string path, List<KeyValuePair<HmiScreen, string>> screens)
        {
            foreach (HmiScreen screen in group.Screens) screens.Add(new KeyValuePair<HmiScreen, string>(screen, path));
            foreach (HmiScreenGroup sub in group.Groups) CollectGroup(sub, path + "/" + sub.Name, screens);
        }

        private static ScreenModel ReadScreen(HmiScreen screen, string groupPath, List<string> issues)
        {
            var result = new ScreenModel { Name = screen.Name, GroupPath = groupPath };
            ReadCalls(screen, null, result, issues);
            foreach (HmiScreenItemBase item in screen.ScreenItems)
            {
                var model = new ScreenItemModel { Name = item.Name, TypeName = item.GetType().Name, Kind = ScreenItemKind.Object };
                switch (item)
                {
                    case HmiScreenWindow window:
                        model.Kind = ScreenItemKind.ScreenWindow;
                        // HmiScreenWindow.Screen und .ScreenName sind beide String (per Reflection geprüft).
                        // Doku: Screen = "Reference to a screen to be shown", ScreenName = "Name is taken from the current screen when read".
                        // VERIFY: ob sich Screen und ScreenName in TIA je unterscheiden; bis dahin Screen, sonst ScreenName.
                        model.ScreenName = !string.IsNullOrWhiteSpace(window.Screen) ? window.Screen : window.ScreenName;
                        var dynamization = ScreenDynamization(window);
                        if (dynamization != null)
                        {
                            model.ScreenDynamic = true;
                            model.DynamizationType = dynamization.Value.ToString();
                        }
                        break;
                    case HmiFaceplateContainer faceplate:
                        model.Kind = ScreenItemKind.FaceplateContainer;
                        model.ContainedType = faceplate.ContainedType;
                        break;
                }
                result.Items.Add(model);
                ReadCalls(item, item.Name, result, issues);
            }
            return result;
        }

        /// <summary>
        /// Bildwechsel-Aufrufe aus den Ereignisskripten eines Bildes bzw. Bildobjekts.
        /// <c>EventHandlers</c> hat je Objekttyp eine eigene Composition (z. B. HmiButtonEventHandlerComposition) ohne
        /// gemeinsame Basis; daher per Reflection. Die Elemente haben <c>EventType</c> (Enum) und <c>Script</c> (<see cref="IHmiScript"/>),
        /// per Reflection in V21 geprüft. <c>PropertyEventHandlers</c> (Eigenschaftsänderung) ist in <see cref="UIBase"/> typisiert.
        /// </summary>
        private static void ReadCalls(object owner, string source, ScreenModel result, List<string> issues)
        {
            try
            {
                // Nicht Type.GetProperty: HmiCircleSegment, HmiEllipseSegment, HmiSlider und HmiToggleSwitch überdecken
                // EventHandlers der Basisklasse (new) → AmbiguousMatchException. PropertyLookup nimmt die abgeleitete.
                if (PropertyLookup.GetValue(owner, "EventHandlers") is IEnumerable handlers)
                {
                    foreach (var h in handlers)
                    {
                        var ev = PropertyLookup.GetValue(h, "EventType")?.ToString();
                        AddCalls(PropertyLookup.GetValue(h, "Script") as IHmiScript, source, ev, result);
                    }
                }
                if (owner is UIBase ui)
                {
                    foreach (PropertyEventHandler h in ui.PropertyEventHandlers)
                        AddCalls(h.Script, source, h.PropertyName + ":" + h.EventType, result);
                }
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                issues.Add($"Skripte von \"{result.Name}{(source == null ? "" : " / " + source)}\" nicht lesbar: {inner.GetType().Name}: {inner.Message}");
            }
        }

        private static void AddCalls(IHmiScript script, string source, string eventName, ScreenModel result)
        {
            if (script == null) return;
            result.Calls.AddRange(ScreenCallParser.Parse(script.ScriptCode, source, eventName));
            result.Calls.AddRange(ScreenCallParser.Parse(script.GlobalDefinitionAreaScriptCode, source, eventName + " (global)"));
        }

        /// <summary>Dynamisierung der Bild-Eigenschaft eines Bildfensters, sonst null.</summary>
        private static DynamizationType? ScreenDynamization(HmiScreenWindow window)
        {
            foreach (DynamizationBase d in window.Dynamizations)
            {
                // VERIFY: Wert von DynamizationBase.PropertyName für die Bild-Eigenschaft ("Screen" oder "ScreenName").
                if (string.Equals(d.PropertyName, "Screen", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(d.PropertyName, "ScreenName", StringComparison.OrdinalIgnoreCase))
                {
                    return d.DynamizationType;
                }
            }
            return null;
        }
    }
}
