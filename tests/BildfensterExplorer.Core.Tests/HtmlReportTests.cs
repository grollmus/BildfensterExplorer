using System.Text.Json;
using System.Text.RegularExpressions;
using BildfensterExplorer.Core.Output;
using BildfensterExplorer.Core.Paths;
using BildfensterExplorer.Core.Tree;
using static BildfensterExplorer.Core.Tests.Fixtures;

namespace BildfensterExplorer.Core.Tests;

public class HtmlReportTests
{
    private static readonly DateTime Zeit = new(2026, 12, 7, 18, 0, 0);

    internal static JsonElement[] EmbeddedNodes(string html, int view = 0)
    {
        var m = Regex.Match(html, "<script type=\"application/json\" id=\"d" + view + "\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(m.Success, "Knotendaten fehlen");
        return JsonDocument.Parse(m.Groups[1].Value).RootElement.EnumerateArray().ToArray();
    }

    [Fact]
    public void Beispiel_EnthaeltAlleKnotenMitPfadUndKopierButton()
    {
        var s = Beispiel();
        var html = HtmlReport.Render(s, Zeit);

        foreach (var n in s.Nodes)
        {
            Assert.Contains($"data-id=\"{n.Id}\"", html);
            Assert.Contains($"data-copy=\"{UnifiedPath.Absolute(n)}\"", html);
        }
        Assert.Contains("data-copy=\"~/ScreenWindowContent_1/ScreenWindowContent_2/Button_3\"", html);
        Assert.Contains("aria-label=\"Pfad kopieren\"", html);
        Assert.Contains("07.12.2026 18:00", html);
        Assert.Contains("Keine Auffälligkeiten", html);
    }

    [Fact]
    public void Beispiel_StrukturBildKastenFensterBeschriftungObjektBlatt()
    {
        var full = HtmlReport.Render(Beispiel(), Zeit);
        var html = full.Substring(full.IndexOf("<div id=\"view\"", StringComparison.Ordinal));
        Assert.Matches("class=\"node screen\"[^>]*><span class=\"nm\">ScreenMain</span>", html);
        Assert.Matches("class=\"edge\"><div class=\"node win st-ok\"[^>]*><span class=\"nm\">ScreenWindowContent_2</span>", html);
        Assert.Matches("class=\"node obj\"[^>]*><span class=\"nm\">Button_6</span>", html);
        // Reihenfolge entspricht dem Baum
        Assert.True(html.IndexOf(">ScreenWindowHeader<", StringComparison.Ordinal) < html.IndexOf(">ScreenHeader<", StringComparison.Ordinal));
        Assert.True(html.IndexOf(">ScreenContent_2<", StringComparison.Ordinal) < html.IndexOf(">ScreenWindowNavigation<", StringComparison.Ordinal));
    }

    [Fact]
    public void OhneExterneRessourcen()
    {
        var html = HtmlReport.Render(Beispiel(), Zeit);
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("https://", html);
        Assert.DoesNotContain("<link", html);
        Assert.DoesNotMatch("<script[^>]+src=", html);
    }

    [Fact]
    public void EingebetteteDaten_ErgebenDieselbenRelativenPfadeWieCore()
    {
        // Das Skript im Bericht rechnet relativ nur über ctx/tgt; hier wird derselbe Algorithmus
        // gegen UnifiedPath.Relative für alle Knotenpaare geprüft.
        var s = Beispiel();
        var data = EmbeddedNodes(HtmlReport.Render(s, Zeit));
        Assert.Equal(s.Nodes.Count, data.Length);

        string Rel(int from, int to)
        {
            var c = data[from].GetProperty("ctx").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var t = data[to].GetProperty("tgt").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var p = 0;
            while (p < c.Length && p < t.Length && c[p] == t[p]) p++;
            var rest = string.Join("/", t.Skip(p).Select(i => data[i].GetProperty("n").GetString()));
            var up = c.Length - p;
            return up == 0 ? (rest.Length > 0 ? rest : "./") : string.Concat(Enumerable.Repeat("../", up)) + rest;
        }

        foreach (var a in s.Nodes)
        foreach (var b in s.Nodes)
            Assert.Equal(UnifiedPath.Relative(a, b), Rel(a.Id, b.Id));

        for (var i = 0; i < data.Length; i++)
        {
            Assert.Equal(UnifiedPath.Absolute(s.Nodes[i]), data[i].GetProperty("abs").GetString());
            Assert.Equal(ScriptSnippets.ForNode(s.Nodes[i]), data[i].GetProperty("js").GetString());
        }
    }

    [Fact]
    public void Namen_WerdenEscaped()
    {
        var s = StructureBuilder.Build(Device("Main",
            Screen("Main", Obj("<b>x</b>"), Win("W\"1", "</script><script>alert(1)</script>"))));
        var html = HtmlReport.Render(s, Zeit);
        Assert.DoesNotContain("<b>x</b>", html);
        Assert.DoesNotContain("<script>alert", html);
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;", html);
        Assert.Equal(Regex.Matches(html, "<script type=\"application/json\"").Count + 1, Regex.Matches(html, "<script").Count);
        Assert.Equal("<b>x</b>", EmbeddedNodes(html)[1].GetProperty("n").GetString());
    }

    [Fact]
    public void Hinweise_DynamischZyklusFehlendUnerreichbar()
    {
        var s = StructureBuilder.Build(Device("A",
            Screen("A", Win("Dyn", "B", dynamic: true, dynType: "Tag"), Win("Weg", "Nix"), Faceplate("FP_1", "fpMotor")),
            Screen("B", Win("Zurueck", "A")),
            Screen("Popup_Info")));
        var html = HtmlReport.Render(s, Zeit);

        Assert.Contains("node win st-ok dyn", html);
        Assert.Contains("<span class=\"badge\">dynamisch</span>", html);
        Assert.Contains("node win st-cycle", html);
        Assert.Contains("ghost cycle", html);
        Assert.Contains("node win st-screennotfound", html);
        Assert.Contains("Nix ?", html);
        Assert.Contains("class=\"node fp\"", html);
        Assert.Contains("<span class=\"ty\">fpMotor</span>", html);
        Assert.Contains("Nicht über Bildfenster erreichbare Bilder (1)", html);
        Assert.Matches("<li><a href=\"#\" data-root=\"\\d+\">Popup_Info</a></li>", html);
        foreach (var f in s.Findings.Where(f => f.Node != null))
            Assert.Contains($"data-goto=\"{f.Node.Id}\"", html);
    }

    [Fact]
    public void OhneStartbild_KeinBaumAberHinweis()
    {
        var html = HtmlReport.Render(StructureBuilder.Build(Device(null, Screen("X"))), Zeit);
        Assert.Contains("Kein Baum", html);
        Assert.Contains("kein Startbild", html);
        Assert.Empty(EmbeddedNodes(html));
    }

    [Fact]
    public void GrosserBaum_IstSchnell()
    {
        // 300 Bilder mit je 50 Objekten, kaskadiert über 14 Ebenen verteilt
        var screens = new List<Model.ScreenModel>();
        for (var i = 0; i < 300; i++)
        {
            var items = Enumerable.Range(0, 50).Select(j => Obj($"Obj_{i}_{j}")).ToList();
            if (i < 299) items.Add(Win($"Win_{i}", $"S{i + 1}"));
            screens.Add(new Model.ScreenModel { Name = $"S{i}", Items = items });
        }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var s = StructureBuilder.Build(new Model.HmiDeviceModel { StartScreen = "S0", Screens = screens });
        var html = HtmlReport.Render(s, Zeit);
        sw.Stop();
        Assert.Contains(s.Findings, f => f.Kind == FindingKind.DepthLimit);
        Assert.True(sw.ElapsedMilliseconds < 3000, $"{sw.ElapsedMilliseconds} ms");
        Assert.NotEmpty(html);
    }
}
