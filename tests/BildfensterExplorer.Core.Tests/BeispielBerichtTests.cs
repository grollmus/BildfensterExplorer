using BildfensterExplorer.Core.Output;
using BildfensterExplorer.Core.Tree;
using static BildfensterExplorer.Core.Tests.Fixtures;

namespace BildfensterExplorer.Core.Tests;

/// <summary>Schreibt Beispielberichte ins Testausgabeverzeichnis (zum Ansehen im Browser).</summary>
public class BeispielBerichtTests
{
    [Fact]
    public void SchreibtBeispielBerichte()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "berichte");
        Directory.CreateDirectory(dir);

        File.WriteAllText(Path.Combine(dir, "beispiel.html"), HtmlReport.Render(Beispiel(), DateTime.Now));

        var sonderfaelle = Device("Start",
            Screen("Start", Win("Kopf", "Kopfzeile"), Win("Inhalt", "Uebersicht"), Win("Inhalt_dyn", "Detail", dynamic: true, dynType: "Tag"),
                Win("Leer", null), Faceplate("Motor_1", "fpMotor V 1.0.2")),
            Screen("Kopfzeile", Obj("Logo", "HmiGraphicView"), Obj("Uhrzeit", "HmiClock")),
            Screen("Uebersicht", Win("Links", "Detail"), Win("Rechts", "Detail"), Win("Zurueck", "Start"), Win("Kaputt", "GibtsNicht")),
            Screen("Detail", Obj("Taster_Ein"), Faceplate("Ventil_1", "fpVentil V 2.0.0")),
            Screen("Popup_Hilfe", Obj("Text_1", "HmiText")));
        sonderfaelle.DeviceName = "HMI_Sonderfaelle";
        File.WriteAllText(Path.Combine(dir, "sonderfaelle.html"), HtmlReport.Render(StructureBuilder.Build(sonderfaelle), DateTime.Now));
        File.WriteAllText(Path.Combine(dir, "sonderfaelle.json"), JsonExport.Write(sonderfaelle));

        Assert.True(File.Exists(Path.Combine(dir, "beispiel.html")));
    }
}
