using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace BildfensterExplorer.Core.Output
{
    /// <summary>Dateinamen für Bericht und JSON-Export.</summary>
    public static class ReportFiles
    {
        /// <summary>Basisname ohne Endung, z. B. "Bildstruktur_HMI_RT_1_20261207_181500".</summary>
        public static string BaseName(string deviceName, DateTime time)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (var c in (deviceName ?? string.Empty).Trim())
                sb.Append(invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c);
            var name = sb.Length == 0 ? "Geraet" : sb.ToString();
            if (name.Length > 60) name = name.Substring(0, 60);
            return "Bildstruktur_" + name + "_" + time.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        }
    }
}
