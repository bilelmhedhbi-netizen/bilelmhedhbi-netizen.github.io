using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace MedicalAppMobile.Services;

// Reglages d'impression et du cachet (restent sur ce telephone)
public static class Prefs
{
    public static string Get(string k) => Preferences.Get(k, "");
    public static void Set(string k, string v) => Preferences.Set(k, (v ?? "").Trim());
    public static bool A5 => Get("paper") == "A5";

    private static string ImgPath(string which) => Path.Combine(FileSystem.AppDataDirectory, which + ".img");
    public static bool HasImage(string which) => File.Exists(ImgPath(which));
    public static void SaveImage(string which, byte[] bytes, string mime) { File.WriteAllBytes(ImgPath(which), bytes); Preferences.Set(which + "Mime", mime); }
    public static void RemoveImage(string which) { try { File.Delete(ImgPath(which)); } catch { } }
    public static string? ImageDataUri(string which)
    {
        if (!HasImage(which)) return null;
        var mime = Preferences.Get(which + "Mime", "image/png");
        return "data:" + mime + ";base64," + Convert.ToBase64String(File.ReadAllBytes(ImgPath(which)));
    }

    public static string[] CachetLines => new[] { Get("cach1"), Get("cach2"), Get("cach3") }.Where(s => s.Length > 0).ToArray();
}

// Cachet : meme format que le PC (code XXXXX-XXXXX unique, empreinte SHA-256 du titre + contenu)
public static class Cachet
{
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    public static string NewCode()
    {
        var used = new HashSet<string>(Store.Documents.Where(d => d.CachetCode != null).Select(d => d.CachetCode!));
        for (int k = 0; k < 100; k++)
        {
            var sb = new StringBuilder();
            while (sb.Length < 11)
            {
                byte b = RandomNumberGenerator.GetBytes(1)[0];
                if (b >= 248) continue;
                if (sb.Length == 5) sb.Append('-');
                sb.Append(Alphabet[b % Alphabet.Length]);
            }
            if (!used.Contains(sb.ToString())) return sb.ToString();
        }
        throw new Exception("Impossible de générer un code unique.");
    }

    public static string Hash(string? titre, string? contenu)
    {
        string norm = ((titre ?? "").Trim() + "\n" + (contenu ?? "").Trim()).Replace("\r\n", "\n");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(norm)));
    }

    public static string Frag(string? s) => new string((s ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static string StampHtml(string code)
    {
        var ls = Prefs.CachetLines;
        var h = new StringBuilder();
        for (int i = 0; i < ls.Length; i++)
            h.Append("<div style=\"font:" + (i == 0 ? "bold 11.5pt" : "9.5pt") + " 'Segoe UI',Arial,sans-serif;margin-top:" + (i > 0 ? "1.5pt" : "0") + "\">" + Html.E(ls[i]) + "</div>");
        h.Append("<div style=\"font:9pt Consolas,'Courier New',monospace;letter-spacing:.04em;" + (ls.Length > 0 ? "border-top:.5pt solid #1F3A93;margin-top:4pt;padding-top:3pt" : "") + "\">" + Html.E(code) + "</div>");
        return "<div class=\"stamp\" style=\"display:inline-block;color:#1F3A93;text-align:center;min-width:32mm;max-width:70mm\">" +
               "<div style=\"border:1.3pt solid #1F3A93;padding:2pt\"><div style=\"border:.5pt solid #1F3A93;padding:5pt 9pt\">" + h + "</div></div>" +
               "<div style=\"font:italic 7pt 'Segoe UI',Arial,sans-serif;margin-top:2pt\">(signature électronique unique)</div></div>";
    }
}

// Page imprimable (A4 ou A5) : en-tete et pied de page en image, titre, patient, date, texte, cachet ou signature
public static class Html
{
    public static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public static string Page(string kind, string docName, string title, string patient, DateTime date, string body, string? stamp)
    {
        bool a5 = Prefs.A5;
        string W = a5 ? "148mm" : "210mm", H = a5 ? "210mm" : "297mm";
        var hdrImg = Prefs.ImageDataUri("hdr");
        var ftrImg = Prefs.ImageDataUri("ftr");
        string cabNom = Prefs.Get("cabNom"), cabAdr = Prefs.Get("cabAdr"), cabTel = Prefs.Get("cabTel"), lieu = Prefs.Get("lieu"), med = Prefs.Get("medName");
        string head = hdrImg != null ? "<div class=\"hd\"><img src=\"" + hdrImg + "\"></div>"
            : (cabNom + cabAdr + cabTel).Length > 0 ? "<div class=\"hd txt\"><b>" + E(cabNom) + "</b><br>" + E(cabAdr) + (cabTel.Length > 0 ? "<br>Tél. : " + E(cabTel) : "") + "</div>" : "";
        string foot = ftrImg != null ? "<div class=\"ft\"><img src=\"" + ftrImg + "\"></div>" : "";
        string meta = "<div class=\"meta\"><span>" + (patient.Trim().Length > 0 ? "Patient : <b>" + E(patient.Trim()) + "</b>" : "") + "</span><span>" +
                      (lieu.Length > 0 ? E(lieu) + ", le " : "Le ") + Fmt.Day(date) + "</span></div>";
        bool ord = kind == "ord";
        string sign = kind is "ord" or "libre" or "bilan" ? "" : "<div class=\"sig\">" + E(med) + "</div>";
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + E(docName) + "</title><style>@page{size:" + (a5 ? "A5" : "A4") + ";margin:0}html,body{margin:0;padding:0;background:#fff;color:#000}" +
            ".pg{width:" + W + ";min-height:" + H + ";position:relative;box-sizing:border-box;font:12pt/1.5 \"Times New Roman\",Times,serif}.hd img,.ft img{width:100%;display:block}.hd.txt{padding:10mm 16mm 0;text-align:center;font-size:12pt}" +
            ".ft{position:fixed;left:0;right:0;bottom:0;width:" + W + "}.ct{padding:8mm 16mm}.ttl{text-align:center;font-weight:bold;font-size:15pt;letter-spacing:.05em;margin:6mm 0 5mm;text-decoration:underline}" +
            ".meta{display:flex;justify-content:space-between;margin-bottom:8mm;font-size:11.5pt}.bd{white-space:pre-wrap;font-size:" + (ord ? "13pt;line-height:1.9" : "12pt") + "}.sig{margin-top:14mm;text-align:right;padding-right:6mm;font-weight:bold}</style></head><body><div class=\"pg\">" + head +
            "<div class=\"ct\">" + (title.Length > 0 ? "<div class=\"ttl\">" + E(title) + "</div>" : "") + meta + "<div class=\"bd\">" + E(body) + "</div>" +
            (stamp != null ? "<div style=\"text-align:right;margin-top:10mm;page-break-inside:avoid\">" + stamp + "</div>" : sign) + "</div>" + foot + "</div>" +
            "<script>window.onload=function(){var f=document.querySelector('.ft'),c=document.querySelector('.ct');if(f&&c)c.style.paddingBottom=(f.offsetHeight+16)+'px';};</script></body></html>";
    }
}

// Modeles de documents sans dossier patient (onglet Documents)
public sealed class DocModel
{
    public string Id = "", Name = "", Title = "", Label = "";
    public bool Repos;
    public Func<string, string, DateTime?, string> Body = (_, _, _) => "";

    private static string Med() { var m = Prefs.Get("medName"); return m.Length > 0 ? m : "le Docteur ………………"; }
    private static string Who(string n) => n.Trim().Length > 0 ? n.Trim() : "………………………";

    public static readonly DocModel[] All =
    {
        new() { Id = "ord", Name = "Ordonnance", Title = "ORDONNANCE", Label = "Prescription (un médicament par ligne)" },
        new() { Id = "cm", Name = "Certificat médical", Title = "CERTIFICAT MÉDICAL", Label = "Texte du certificat",
            Body = (n, _, _) => "Je soussigné(e), " + Med() + ", certifie avoir examiné ce jour " + Who(n) + " et avoir constaté :\n\n………………………………………\n\nCe certificat est établi à la demande de l'intéressé(e) et remis en main propre pour servir et valoir ce que de droit." },
        new() { Id = "repos", Name = "Certificat de repos", Title = "CERTIFICAT MÉDICAL", Label = "Texte du certificat", Repos = true,
            Body = (n, j, deb) =>
            {
                var nj = j.Trim().Length > 0 ? j.Trim() : "…";
                bool pl = int.TryParse(nj, out var k) && k > 1;
                return "Je soussigné(e), " + Med() + ", certifie que l'état de santé de " + Who(n) + " nécessite un repos de " + nj + " jour" + (pl ? "s" : "") +
                       (deb.HasValue ? " à compter du " + Fmt.Day(deb.Value) : "") + ", sauf complication.\n\nCe certificat est établi à la demande de l'intéressé(e) pour servir et valoir ce que de droit.";
            } },
        new() { Id = "lettre", Name = "Lettre à un confrère", Title = "", Label = "Texte de la lettre",
            Body = (n, _, _) => "Cher confrère,\n\nJe vous adresse " + Who(n) + " pour :\n\n………………………………………\n\nAntécédents et traitement actuel :\n\n………………………………………\n\nJe vous remercie de votre prise en charge et reste à votre disposition.\n\nConfraternellement." },
        new() { Id = "bilan", Name = "Demande de bilan", Title = "DEMANDE D'EXAMENS", Label = "Examens demandés (un par ligne)" },
        new() { Id = "profil", Name = "Profil tensionnel", Title = "PROFIL TENSIONNEL", Label = "Consignes", Body = (_, _, _) => Document.ProfilTexte },
        new() { Id = "libre", Name = "Document libre", Title = "", Label = "Texte" }
    };
}
