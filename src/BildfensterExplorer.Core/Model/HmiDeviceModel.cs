using System.Collections.Generic;

namespace BildfensterExplorer.Core.Model
{
    /// <summary>
    /// Rohdaten eines WinCC-Unified-Geräts, so wie sie aus TIA gelesen werden.
    /// Dieses Modell wird vom Add-In befüllt und 1:1 als JSON exportiert (Testdaten/Fixtures).
    /// Es enthält keine abgeleiteten Informationen (Baum, Pfade).
    /// </summary>
    public sealed class HmiDeviceModel
    {
        /// <summary>Format-Version des JSON-Exports.</summary>
        public int SchemaVersion { get; set; } = 2;

        /// <summary>Name des Geräts bzw. der HMI-Software (nur zur Anzeige).</summary>
        public string DeviceName { get; set; }

        /// <summary>Optionale Herkunftsangabe (z. B. Projektname), nur zur Anzeige.</summary>
        public string Source { get; set; }

        /// <summary>Name des Startbilds (<c>HmiSoftware.RuntimeSettings.StartScreen</c>).</summary>
        public string StartScreen { get; set; }

        /// <summary>Alle Bilder des Geräts inkl. der Bilder aus Bildgruppen.</summary>
        public List<ScreenModel> Screens { get; set; } = new List<ScreenModel>();

        /// <summary>Probleme beim Lesen aus TIA, die die Analyse nicht abbrechen (z. B. nicht lesbare Skripte).</summary>
        public List<string> ReadIssues { get; set; } = new List<string>();
    }

    /// <summary>Ein Bild (<c>HmiScreen</c>).</summary>
    public sealed class ScreenModel
    {
        public string Name { get; set; }

        /// <summary>Bildgruppen-Pfad, z. B. "Anlage/Bereich_1"; leer, wenn das Bild nicht in einer Gruppe liegt.</summary>
        public string GroupPath { get; set; }

        /// <summary>Bildobjekte in der Reihenfolge aus TIA.</summary>
        public List<ScreenItemModel> Items { get; set; } = new List<ScreenItemModel>();

        /// <summary>
        /// Bildwechsel-Aufrufe (ChangeScreen, OpenScreenInPopup …) aus den Ereignisskripten des Bildes und seiner Objekte.
        /// </summary>
        public List<ScreenCallModel> Calls { get; set; } = new List<ScreenCallModel>();
    }

    /// <summary>Ein Systemfunktionsaufruf zum Bildwechsel in einem Ereignisskript.</summary>
    public sealed class ScreenCallModel
    {
        /// <summary>Objekt, an dem das Ereignis projektiert ist; leer = das Bild selbst.</summary>
        public string Source { get; set; }

        /// <summary>Ereignis, z. B. "Tapped", "Loaded" oder "ProcessValue:Change".</summary>
        public string Event { get; set; }

        /// <summary>Funktionsname, z. B. "ChangeScreen", "ChangeScreenByNumber", "OpenScreenInPopup".</summary>
        public string Function { get; set; }

        /// <summary>Bildname als Literal; null, wenn er im Skript berechnet wird.</summary>
        public string Screen { get; set; }

        /// <summary>
        /// ChangeScreen: Bildfensterpfad; OpenScreenInPopup: Popup-Name. null = Argument fehlt bzw. null.
        /// </summary>
        public string Window { get; set; }

        /// <summary>Das Bildfenster-/Popup-Argument ist kein Literal (berechnet).</summary>
        public bool WindowComputed { get; set; }

        /// <summary>Aufruftext aus dem Skript (gekürzt), zur Anzeige.</summary>
        public string Code { get; set; }
    }

    /// <summary>Art eines Bildobjekts, soweit für die Bildstruktur relevant.</summary>
    public enum ScreenItemKind
    {
        /// <summary>Beliebiges Bildobjekt (Blatt im Baum).</summary>
        Object,

        /// <summary>Bildfenster (<c>HmiScreenWindow</c>), zeigt ein weiteres Bild an.</summary>
        ScreenWindow,

        /// <summary>Faceplate-Container (<c>HmiFaceplateContainer</c>), Blatt mit eigenem Objektpfad.</summary>
        FaceplateContainer,
    }

    /// <summary>Ein Bildobjekt (<c>HmiScreenItemBase</c>).</summary>
    public sealed class ScreenItemModel
    {
        public string Name { get; set; }

        public ScreenItemKind Kind { get; set; }

        /// <summary>Openness-Typname, z. B. "HmiButton" (nur zur Anzeige).</summary>
        public string TypeName { get; set; }

        /// <summary>Nur Bildfenster: projektiertes Bild (<c>HmiScreenWindow.Screen</c>).</summary>
        public string ScreenName { get; set; }

        /// <summary>Nur Bildfenster: Die Bild-Eigenschaft ist dynamisiert, das projektierte Bild ist nur der Startwert.</summary>
        public bool ScreenDynamic { get; set; }

        /// <summary>Nur Bildfenster: Art der Dynamisierung (z. B. "Tag", "Script"), wenn <see cref="ScreenDynamic"/>.</summary>
        public string DynamizationType { get; set; }

        /// <summary>Nur Faceplate-Container: enthaltener Faceplate-Typ (<c>HmiContainerBase.ContainedType</c>).</summary>
        public string ContainedType { get; set; }
    }
}
