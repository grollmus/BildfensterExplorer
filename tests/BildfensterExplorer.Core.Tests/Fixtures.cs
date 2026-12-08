using System.Text.Json;
using System.Text.Json.Serialization;
using BildfensterExplorer.Core.Model;
using BildfensterExplorer.Core.Tree;

namespace BildfensterExplorer.Core.Tests;

/// <summary>Lädt JSON-Fixtures (Format = JSON-Export des Add-Ins) und hilft beim Bauen von Testmodellen.</summary>
internal static class Fixtures
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static HmiDeviceModel Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", name);
        return Parse(File.ReadAllText(path));
    }

    public static HmiDeviceModel Parse(string json) =>
        JsonSerializer.Deserialize<HmiDeviceModel>(json, Options) ?? throw new InvalidDataException("leeres JSON");

    public static ScreenStructure Beispiel() => StructureBuilder.Build(Load("beispiel.json"));

    /// <summary>Erster Knoten mit diesem Namen (Tiefensuche).</summary>
    public static TreeNode Find(this ScreenStructure s, string name, NodeKind? kind = null) =>
        s.Nodes.First(n => n.Name == name && (kind == null || n.Kind == kind));

    public static ScreenModel Screen(string name, params ScreenItemModel[] items) =>
        new() { Name = name, GroupPath = "", Items = items.ToList() };

    public static ScreenItemModel Obj(string name, string type = "HmiButton") =>
        new() { Name = name, Kind = ScreenItemKind.Object, TypeName = type };

    public static ScreenItemModel Win(string name, string screen, bool dynamic = false, string dynType = null) =>
        new() { Name = name, Kind = ScreenItemKind.ScreenWindow, TypeName = "HmiScreenWindow", ScreenName = screen, ScreenDynamic = dynamic, DynamizationType = dynType };

    public static ScreenItemModel Faceplate(string name, string containedType) =>
        new() { Name = name, Kind = ScreenItemKind.FaceplateContainer, TypeName = "HmiFaceplateContainer", ContainedType = containedType };

    /// <summary>Fügt dem Bild einen Bildwechsel-Aufruf hinzu, so wie ihn der Parser aus dem Skript liest.</summary>
    public static ScreenModel Calls(this ScreenModel screen, string source, string script, string eventName = "Tapped")
    {
        screen.Calls.AddRange(Scripts.ScreenCallParser.Parse(script, source, eventName));
        return screen;
    }

    public static HmiDeviceModel Device(string start, params ScreenModel[] screens) =>
        new() { DeviceName = "HMI_Test", StartScreen = start, Screens = screens.ToList() };
}
