using System.Text.Json;
using BildfensterExplorer.Core.Model;
using BildfensterExplorer.Core.Output;
using static BildfensterExplorer.Core.Tests.Fixtures;

namespace BildfensterExplorer.Core.Tests;

public class JsonExportTests
{
    [Fact]
    public void RoundTrip_Beispiel()
    {
        var original = Load("beispiel.json");
        var json = JsonExport.Write(original);
        var back = Parse(json);
        Assert.Equal(JsonSerializer.Serialize(original, Options), JsonSerializer.Serialize(back, Options));
    }

    [Fact]
    public void RoundTrip_Sonderfaelle()
    {
        var model = Device("Main",
            Screen("Main", Win("Dyn", "X", dynamic: true, dynType: "Script"), Faceplate("F\"1", "fp <Typ> & Co"), Obj("Ä\\Ö\n")));
        model.Source = null;
        var back = Parse(JsonExport.Write(model));
        Assert.Equal(JsonSerializer.Serialize(model, Options), JsonSerializer.Serialize(back, Options));
    }

    [Fact]
    public void Format_CamelCaseEnumsAlsText_KeineHtmlZeichen()
    {
        var model = Device("Main", Screen("Main", Win("W", "</script>")));
        var json = JsonExport.Write(model);
        Assert.Contains("\"kind\": \"ScreenWindow\"", json);
        Assert.Contains("\"startScreen\": \"Main\"", json);
        Assert.DoesNotContain("<", json);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [Fact]
    public void LeeresModell()
    {
        var json = JsonExport.Write(new HmiDeviceModel());
        var back = Parse(json);
        Assert.Empty(back.Screens);
        Assert.Null(back.StartScreen);
    }
}
