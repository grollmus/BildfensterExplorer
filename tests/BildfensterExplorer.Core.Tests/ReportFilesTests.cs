using BildfensterExplorer.Core.Output;

namespace BildfensterExplorer.Core.Tests;

public class ReportFilesTests
{
    private static readonly DateTime Zeit = new(2026, 12, 7, 18, 15, 0);

    [Theory]
    [InlineData("HMI_RT_1", "Bildstruktur_HMI_RT_1_20261207_181500")]
    [InlineData("PC-System_1 / HMI_RT_1", "Bildstruktur_PC-System_1___HMI_RT_1_20261207_181500")]
    [InlineData("a:b*c?\"<>|", "Bildstruktur_a_b_c______20261207_181500")]
    [InlineData("", "Bildstruktur_Geraet_20261207_181500")]
    [InlineData(null, "Bildstruktur_Geraet_20261207_181500")]
    public void BaseName(string device, string expected) => Assert.Equal(expected, ReportFiles.BaseName(device, Zeit));

    [Fact]
    public void BaseName_WirdGekuerzt() =>
        Assert.Equal("Bildstruktur_" + new string('x', 60) + "_20261207_181500", ReportFiles.BaseName(new string('x', 100), Zeit));
}
