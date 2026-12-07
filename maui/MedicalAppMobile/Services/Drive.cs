using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MedicalAppMobile.Services;

// Google Drive (portee drive.file) : dossier "MedicalApp" cree par l'application de bureau, instantanes "aaaa-mm-jjThh-mm-ss-mmm.db"
public static class Drive
{
    private const string Api = "https://www.googleapis.com/drive/v3";
    private static readonly Regex Snap = new(@"^\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}-\d{3}\.db$", RegexOptions.IgnoreCase);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static async Task<string> SyncAsync(bool interactive)
    {
        var token = await GoogleAuth.GetTokenAsync(interactive) ?? throw new Exception("Connexion Google refusée ou annulée.");

        var folder = Preferences.Get("folderId", "");
        if (folder.Length == 0)
        {
            var q = "name='MedicalApp' and mimeType='application/vnd.google-apps.folder' and trashed=false";
            using var doc = await GetJson(token, Api + "/files?fields=files(id,name)&q=" + Uri.EscapeDataString(q));
            var files = doc.RootElement.GetProperty("files");
            if (files.GetArrayLength() == 0) throw new Exception("Dossier « MedicalApp » introuvable dans Drive. Lance d'abord la synchronisation (mode API Google) sur le PC.");
            folder = files[0].GetProperty("id").GetString()!;
            Preferences.Set("folderId", folder);
        }

        string? bestId = null, bestName = null;
        string? page = null;
        do
        {
            var q = "'" + folder + "' in parents and trashed=false";
            var url = Api + "/files?pageSize=1000&fields=nextPageToken,files(id,name)&q=" + Uri.EscapeDataString(q) + (page != null ? "&pageToken=" + page : "");
            using var doc = await GetJson(token, url);
            foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
            {
                var name = f.GetProperty("name").GetString() ?? "";
                if (Snap.IsMatch(name) && (bestName == null || string.CompareOrdinal(name, bestName) > 0)) { bestName = name; bestId = f.GetProperty("id").GetString(); }
            }
            page = doc.RootElement.TryGetProperty("nextPageToken", out var np) ? np.GetString() : null;
        } while (page != null);

        if (bestId == null) throw new Exception("Aucune base envoyée par le PC dans le dossier MedicalApp.");
        if (bestName == Preferences.Get("lastSnapshot", "") && Store.HasData) return "Déjà à jour.";

        using var req = new HttpRequestMessage(HttpMethod.Get, Api + "/files/" + bestId + "?alt=media");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await Http.SendAsync(req);
        await Ensure(resp);
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Store.Replace(bytes);
        Preferences.Set("lastSnapshot", bestName);
        Preferences.Set("lastSync", DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
        return "Base du PC reçue (" + bestName!.Substring(0, 16).Replace('T', ' ') + ").";
    }

    private static async Task<JsonDocument> GetJson(string token, string url)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await Http.SendAsync(req);
        await Ensure(resp);
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
    }

    private static async Task Ensure(HttpResponseMessage resp)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync();
        if ((int)resp.StatusCode == 401) GoogleAuth.Forget();
        throw new Exception("Google Drive : " + (int)resp.StatusCode + " " + (body.Length > 160 ? body[..160] : body));
    }
}
