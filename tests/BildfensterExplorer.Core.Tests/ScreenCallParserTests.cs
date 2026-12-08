using BildfensterExplorer.Core.Scripts;

namespace BildfensterExplorer.Core.Tests;

public class ScreenCallParserTests
{
    [Fact]
    public void Funktionsliste_WechsleBild()
    {
        // So liefert TIA eine Funktionsliste "WechsleBild" als JavaScript
        var calls = ScreenCallParser.Parse("HMIRuntime.UI.SysFct.ChangeScreen(\"ZENTRALBILD\", \".\");", "Schaltfläche_1", "Tapped");
        var c = Assert.Single(calls);
        Assert.Equal("ChangeScreen", c.Function);
        Assert.Equal("ZENTRALBILD", c.Screen);
        Assert.Equal(".", c.Window);
        Assert.False(c.WindowComputed);
        Assert.Equal("Schaltfläche_1", c.Source);
        Assert.Equal("Tapped", c.Event);
        Assert.Equal("SysFct.ChangeScreen(\"ZENTRALBILD\", \".\")", c.Code);
    }

    [Fact]
    public void MehrereAufrufe_EinfacheAnfuehrungszeichen_OhneUndNullPfad()
    {
        var code = """
            export function Button_1_OnTapped(item, x, y, modifiers, trigger) {
              if (x > 10) {
                HMIRuntime.UI.SysFct.ChangeScreen('Meldungen', '../sw_Anlagenbild');
              } else {
                HMIRuntime.UI.SysFct.ChangeScreen("Start");
              }
              HMIRuntime.UI.SysFct.ChangeScreen("Archiv", null);
            }
            """;
        var calls = ScreenCallParser.Parse(code);
        Assert.Equal(new[] { "Meldungen", "Start", "Archiv" }, calls.Select(c => c.Screen));
        Assert.Equal(new[] { "../sw_Anlagenbild", null, null }, calls.Select(c => c.Window));
        Assert.All(calls, c => Assert.False(c.WindowComputed));
    }

    [Fact]
    public void Kommentare_WerdenIgnoriert_StringsMitKommentarzeichenNicht()
    {
        var code = """
            // HMIRuntime.UI.SysFct.ChangeScreen("Alt1", "~/");
            /* HMIRuntime.UI.SysFct.ChangeScreen("Alt2", "~/"); */
            let url = "http://x/*y";
            HMIRuntime.UI.SysFct.ChangeScreen("Neu", "~/"); // Kommentar
            """;
        var c = Assert.Single(ScreenCallParser.Parse(code));
        Assert.Equal("Neu", c.Screen);
        Assert.Equal("~/", c.Window);
    }

    [Fact]
    public void BerechneteArgumente()
    {
        var calls = ScreenCallParser.Parse("""
            HMIRuntime.UI.SysFct.ChangeScreen(Tags("Bild").Read(), "~/");
            HMIRuntime.UI.SysFct.ChangeScreen("Fest", fenster + "/x");
            HMIRuntime.UI.SysFct.ChangeScreen(`Bild_${nr}`, `~/sw`);
            HMIRuntime.UI.SysFct.ChangeScreen("A" + "B");
            HMIRuntime.UI.SysFct.ChangeScreenByNumber(5, "~/sw_Inhalt");
            """);
        Assert.Equal(5, calls.Count);
        Assert.Null(calls[0].Screen);
        Assert.Equal("~/", calls[0].Window);
        Assert.Equal("Fest", calls[1].Screen);
        Assert.True(calls[1].WindowComputed);
        Assert.Null(calls[2].Screen);
        Assert.Equal("~/sw", calls[2].Window);
        Assert.Null(calls[3].Screen);
        Assert.Equal("ChangeScreenByNumber", calls[4].Function);
        Assert.Null(calls[4].Screen);
        Assert.Equal("~/sw_Inhalt", calls[4].Window);
    }

    [Fact]
    public void OpenScreenInPopup_PopupNameUndBild()
    {
        var c = Assert.Single(ScreenCallParser.Parse(
            "HMIRuntime.UI.SysFct.OpenScreenInPopup(\"Hilfe\", \"POPUP_Hilfe\", true, \"Hilfe, bitte\", 10, 20, false, undefined);"));
        Assert.Equal("OpenScreenInPopup", c.Function);
        Assert.Equal("Hilfe", c.Window);
        Assert.Equal("POPUP_Hilfe", c.Screen);
    }

    [Fact]
    public void Leer_UnvollstaendigOderAndereFunktionen()
    {
        Assert.Empty(ScreenCallParser.Parse(null));
        Assert.Empty(ScreenCallParser.Parse("  "));
        Assert.Empty(ScreenCallParser.Parse("HMIRuntime.UI.SysFct.SetPropertyValue(\"~/x\", \"Visible\", true);"));
        Assert.Empty(ScreenCallParser.Parse("HMIRuntime.UI.SysFct.ChangeScreen(\"Kaputt\", \"~/\""));
        Assert.Empty(ScreenCallParser.Parse("MyChangeScreen(\"X\")"));
    }

    [Fact]
    public void EscapesImLiteral()
    {
        var c = Assert.Single(ScreenCallParser.Parse("HMIRuntime.UI.SysFct.ChangeScreen(\"Bild \\\"1\\\"\", '..\\/x');"));
        Assert.Equal("Bild \"1\"", c.Screen);
        Assert.Equal("../x", c.Window);
    }

    [Fact]
    public void LangerCode_WirdGekuerzt()
    {
        var c = Assert.Single(ScreenCallParser.Parse("HMIRuntime.UI.SysFct.ChangeScreen(\"X\", " + new string(' ', 10) + "\"" + new string('a', 400) + "\")"));
        Assert.True(c.Code.Length <= 200);
        Assert.EndsWith("…", c.Code);
    }
}
