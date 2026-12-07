using System.Text;

namespace MedicalAppMobile.Services;

// Texte simple a partir du RTF des notes de consultation (gras, styles, couleurs ignores)
public static class Rtf
{
    private static readonly HashSet<string> SkipGroups = new() { "fonttbl", "colortbl", "stylesheet", "info", "pict", "header", "footer", "listtable", "listoverridetable", "generator" };

    public static string ToText(string? rtf)
    {
        if (string.IsNullOrEmpty(rtf)) return "";
        if (!rtf.TrimStart().StartsWith("{\\rtf", StringComparison.Ordinal)) return rtf;
        Encoding cp;
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); cp = Encoding.GetEncoding(1252); } catch { cp = Encoding.Latin1; }

        var sb = new StringBuilder();
        var skipStack = new Stack<bool>();
        bool skip = false;
        int ucSkip = 1, pendingSkip = 0;
        int i = 0, n = rtf.Length;
        while (i < n)
        {
            char c = rtf[i];
            if (c == '{') { skipStack.Push(skip); i++; continue; }
            if (c == '}') { skip = skipStack.Count > 0 ? skipStack.Pop() : false; i++; continue; }
            if (c == '\r' || c == '\n') { i++; continue; }
            if (c != '\\')
            {
                if (pendingSkip > 0) { pendingSkip--; i++; continue; }
                if (!skip) sb.Append(c);
                i++; continue;
            }
            // Mot de controle
            i++;
            if (i >= n) break;
            char d = rtf[i];
            if (d == '\\' || d == '{' || d == '}') { if (!skip) sb.Append(d); i++; continue; }
            if (d == '\'')
            {
                if (i + 2 < n && int.TryParse(rtf.AsSpan(i + 1, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
                {
                    if (pendingSkip > 0) pendingSkip--;
                    else if (!skip) sb.Append(cp.GetString(new[] { (byte)b }));
                }
                i += 3; continue;
            }
            if (d == '*') { skip = true; i++; continue; }
            if (!char.IsLetter(d)) { i++; continue; }
            int s = i;
            while (i < n && char.IsLetter(rtf[i])) i++;
            var word = rtf.Substring(s, i - s);
            int? arg = null;
            int a0 = i;
            if (i < n && (rtf[i] == '-' || char.IsDigit(rtf[i]))) { i++; while (i < n && char.IsDigit(rtf[i])) i++; if (int.TryParse(rtf.AsSpan(a0, i - a0), out var v)) arg = v; }
            if (i < n && rtf[i] == ' ') i++;
            if (SkipGroups.Contains(word)) { skip = true; continue; }
            if (skip) continue;
            switch (word)
            {
                case "par": case "line": sb.Append('\n'); break;
                case "tab": sb.Append('\t'); break;
                case "uc": ucSkip = arg ?? 1; break;
                case "u":
                    if (arg is int u) { sb.Append((char)(u < 0 ? u + 65536 : u)); pendingSkip = ucSkip; }
                    break;
            }
        }
        var text = sb.ToString().Replace("\r", "");
        while (text.Contains("\n\n\n")) text = text.Replace("\n\n\n", "\n\n");
        return text.Trim();
    }
}
