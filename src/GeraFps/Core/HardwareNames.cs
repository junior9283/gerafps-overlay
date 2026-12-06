using System.Text.RegularExpressions;

namespace GeraFps.Core;

/// <summary>Encurta nomes comerciais de CPU/GPU para caberem no overlay.</summary>
public static partial class HardwareNames
{
    /// <summary>
    /// "12th Gen Intel(R) Core(TM) i7-12700H" → "Intel Core i7-12700H",
    /// "AMD Ryzen 7 5800H with Radeon Graphics" → "AMD Ryzen 7 5800H",
    /// "NVIDIA GeForce GTX 1650 with Max-Q Design" → "NVIDIA GeForce GTX 1650 Max-Q".
    /// </summary>
    public static string Shorten(string name)
    {
        var parts = NoiseRegex().Replace(name, " ${keep} ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? string.Join(' ', parts) : name.Trim();
    }

    // Cada alternativa some; a parte capturada em "keep" fica.
    [GeneratedRegex(@"\((R|TM)\)|\b\d+(th|st|nd|rd) Gen\b|\b\d+-Core\b|\bProcessor\b|\bCPU\b|@\s*[\d.,]+\s*GHz|\bwith Radeon( \w+)? Graphics\b|\bwith (?<keep>Max-Q) Design\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex NoiseRegex();
}
