using System;
using System.IO;
using System.Linq;
partial class MeterEngine
{
    static string language = "RU";
    static readonly string[][] words = new StreamReader(typeof(MeterEngine).Assembly.GetManifestResourceStream("Desk.strings.txt")).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => x.TrimEnd('\r').Split('|')).OrderByDescending(a => a[0].Length).ToArray();
    static string L(string text)
    {
        if (text == null || string.IsNullOrEmpty(language) || language == "RU") return text;
        int idx = language == "UK" ? 1 : 2;
        foreach (var a in words) if (a.Length == 3 && a[0] == text) return a[idx];
        if (text.All(c => c < 1024)) return text;
        foreach (var a in words)
            if (a.Length == 3 && (a[0].Length > 2 || a[0] is "Вт" or "ГБ") && text.Contains(a[0]))
                text = text.Replace(a[0], a[idx]);
        return text;
    }
}
