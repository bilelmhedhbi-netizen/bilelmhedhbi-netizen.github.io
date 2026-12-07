using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MedicalAppMobile.Services;

// Google Drive (portee drive.file) : dossier "MedicalApp" du PC, instantanes "aaaa-mm-jjThh-mm-ss-mmm.db".
// Comme sur le PC : on fusionne les instantanes recents des autres postes, puis on envoie le sien s'il y a des modifications.
public static class Drive
{
    private const string Api = "https://www.googleapis.com/drive/v3";
    private const string Up = "https://www.googleapis.com/upload/drive/v3";
    private static readonly Regex Snap = new(@"^\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}-\d{3}\.db$", RegexOptions.IgnoreCase);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static string PhoneId
    {
        get
        {
            var id = Preferences.Get("phoneId", "");
            if (id.Length == 0) { id = "tel-" + Guid.NewGuid().ToString("N"); Preferences.Set("phoneId", id); }
            return id;
        }
    }

    // Cle de comparaison (UTC) deduite du nom, comme sur le PC
    public static string Key(string name)
    {
        var t = DateTime.ParseExact(name.Substring(0, 23), "yyyy-MM-dd'T'HH-mm-ss-fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        return t.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    }

    public static async Task<string> SyncAsync(bool interactive)
    {
        var token = await GoogleAuth.GetTokenAsync(interactive) ?? throw new Exception("Connexion Google refusée ou annulée.");
        var folder = await FolderAsync(token);
        var snaps = await ListAsync(token, folder);

        // Passage de la version lecture seule : derniere base deja recue
        var lastMerged = Preferences.Get("lastMerged", "");
        var oldSnap = Preferences.Get("lastSnapshot", "");
        if (lastMerged.Length == 0 && oldSnap.Length > 0 && Snap.IsMatch(oldSnap)) lastMerged = Key(oldSnap);

        // Premiere fois : copie de la derniere base du PC
        if (!Store.HasData)
        {
            var newest = snaps.LastOrDefault();
            if (newest.Id == null) throw new Exception("Aucune base envoyée par le PC dans le dossier MedicalApp.");
            var bytes = await DownloadAsync(token, newest.Id);
            await Task.Run(() => { Store.Replace(bytes); Store.Load(); });
            Preferences.Set("lastMerged", Key(newest.Name));
            Store.Dirty = false;
            Done();
            return "Base du PC reçue.";
        }

        var total = new SyncReport();
        int legacy = 0;
        var cand = snaps.Where(s => lastMerged.Length == 0 || string.CompareOrdinal(Key(s.Name), lastMerged) > 0).TakeLast(3).ToList();
        foreach (var s in cand)
        {
            var bytes = await DownloadAsync(token, s.Id!);
            var tmp = Path.Combine(FileSystem.CacheDirectory, "recu-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                await File.WriteAllBytesAsync(tmp, bytes);
                bool skipped = await Task.Run(() =>
                {
                    string? writer = null; bool hasUid;
                    using (var cn = Store.Open(tmp, true))
                    {
                        hasUid = Store.ColumnsOf(cn, "Patients").Contains("Uid", StringComparer.OrdinalIgnoreCase);
                        try
                        {
                            using var c = cn.CreateCommand();
                            c.CommandText = "SELECT Val FROM Meta WHERE Name='LastWriter'";
                            writer = c.ExecuteScalar() as string;
                        }
                        catch { }
                    }
                    if (writer == PhoneId) return false;
                    if (!hasUid) return true;
                    Store.MergeFrom(tmp, total);
                    return false;
                });
                if (skipped) legacy++;
                lastMerged = Key(s.Name);
                Preferences.Set("lastMerged", lastMerged);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        var parts = new List<string>();
        int a = total.PatientsAdded + total.ConsultationsAdded + total.DocumentsAdded;
        int u = total.PatientsUpdated + total.ConsultationsUpdated + total.DocumentsUpdated;
        int d = total.PatientsDeleted + total.ConsultationsDeleted + total.DocumentsDeleted;
        parts.Add(a + u + d > 0 ? "Reçu du PC : " + a + " ajout(s), " + u + " modification(s), " + d + " suppression(s)." : "Rien de nouveau venant du PC.");
        if (legacy > 0) parts.Add(legacy + " ancienne sauvegarde ignorée.");
        if (total.Changed) await Task.Run(Store.Load);

        if (Store.Dirty)
        {
            var name = DateTime.Now.ToString("yyyy-MM-dd'T'HH-mm-ss-fff", CultureInfo.InvariantCulture) + ".db";
            Store.Dirty = false;     // une modification faite pendant l'envoi sera envoyee la fois suivante
            string copy = "";
            try
            {
                copy = await Task.Run(() => Store.ExportCopy(PhoneId));
                var id = await UploadAsync(token, folder, name, await File.ReadAllBytesAsync(copy));
                var prev = Preferences.Get("lastFile", "");
                Preferences.Set("lastFile", id);
                var k = Key(name);
                if (string.CompareOrdinal(k, Preferences.Get("lastMerged", "")) > 0) Preferences.Set("lastMerged", k);
                if (prev.Length > 0) { try { await SendAsync(token, HttpMethod.Delete, Api + "/files/" + prev); } catch { } }
                parts.Add("Envoyé vers le PC.");
            }
            catch { Store.Dirty = true; throw; }
            finally { if (copy.Length > 0) try { File.Delete(copy); } catch { } }
        }
        Done();
        return string.Join(" ", parts);
    }

    private static void Done()
    {
        Preferences.Set("connected", true);
        Preferences.Set("lastSync", DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        Store.NotifyChanged();
    }

    private static async Task<string> FolderAsync(string token)
    {
        var folder = Preferences.Get("folderId", "");
        if (folder.Length > 0) return folder;
        var q = "name='MedicalApp' and mimeType='application/vnd.google-apps.folder' and trashed=false";
        using var doc = await GetJson(token, Api + "/files?fields=files(id,name)&q=" + Uri.EscapeDataString(q));
        var files = doc.RootElement.GetProperty("files");
        if (files.GetArrayLength() == 0) throw new Exception("Dossier « MedicalApp » introuvable dans Drive. Lance d'abord la synchronisation (mode API Google) sur le PC.");
        folder = files[0].GetProperty("id").GetString()!;
        Preferences.Set("folderId", folder);
        return folder;
    }

    // Instantanes du dossier, du plus ancien au plus recent
    private static async Task<List<(string? Id, string Name)>> ListAsync(string token, string folder)
    {
        var list = new List<(string? Id, string Name)>();
        string? page = null;
        do
        {
            var q = "'" + folder + "' in parents and trashed=false";
            var url = Api + "/files?pageSize=1000&fields=nextPageToken,files(id,name)&q=" + Uri.EscapeDataString(q) + (page != null ? "&pageToken=" + Uri.EscapeDataString(page) : "");
            using var doc = await GetJson(token, url);
            foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
            {
                var name = f.GetProperty("name").GetString() ?? "";
                if (Snap.IsMatch(name)) list.Add((f.GetProperty("id").GetString(), name));
            }
            page = doc.RootElement.TryGetProperty("nextPageToken", out var np) ? np.GetString() : null;
        } while (page != null);
        return list.OrderBy(s => Key(s.Name), StringComparer.Ordinal).ToList();
    }

    private static async Task<byte[]> DownloadAsync(string token, string id)
    {
        using var resp = await SendAsync(token, HttpMethod.Get, Api + "/files/" + id + "?alt=media");
        return await resp.Content.ReadAsByteArrayAsync();
    }

    private static async Task<string> UploadAsync(string token, string folder, string name, byte[] bytes)
    {
        var meta = "{\"name\":\"" + name + "\",\"parents\":[\"" + folder + "\"]}";
        var content = new MultipartContent("related", "ma" + Guid.NewGuid().ToString("N"));
        content.Add(new StringContent(meta, Encoding.UTF8, "application/json"));
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(file);
        using var resp = await SendAsync(token, HttpMethod.Post, Up + "/files?uploadType=multipart&fields=id,name", content);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetString() ?? "";
    }

    private static async Task<JsonDocument> GetJson(string token, string url)
    {
        using var resp = await SendAsync(token, HttpMethod.Get, url);
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> SendAsync(string token, HttpMethod method, string url, HttpContent? content = null)
    {
        var req = new HttpRequestMessage(method, url) { Content = content };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var resp = await Http.SendAsync(req);
        if (resp.IsSuccessStatusCode) return resp;
        var body = await resp.Content.ReadAsStringAsync();
        if ((int)resp.StatusCode == 401) GoogleAuth.Forget();
        if ((int)resp.StatusCode == 404 && url.Contains("/files?") && url.Contains("in parents")) Preferences.Remove("folderId");
        resp.Dispose();
        throw new Exception("Google Drive : " + (int)resp.StatusCode + " " + (body.Length > 160 ? body[..160] : body));
    }
}

// Lance la synchronisation (bouton, ouverture de l'appli, ou quelques secondes apres une modification)
public static class SyncRunner
{
    public static event Action<string>? Status;
    public static bool Busy { get; private set; }
    private static CancellationTokenSource? _soon;

    public static string LastMessage
    {
        get => Preferences.Get("lastMsg", "");
        private set => Preferences.Set("lastMsg", value);
    }

    public static void Soon()
    {
        if (!Preferences.Get("connected", false)) return;
        _soon?.Cancel();
        var cts = _soon = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(5000, cts.Token); } catch { return; }
            MainThread.BeginInvokeOnMainThread(async () => await RunAsync(false));
        });
    }

    public static async Task RunAsync(bool interactive)
    {
        if (Busy) return;
        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        {
            if (interactive) Report("Hors ligne : les modifications seront envoyées plus tard.");
            return;
        }
        Busy = true;
        Status?.Invoke("Synchronisation…");
        try { Report(await Drive.SyncAsync(interactive)); }
        catch (Exception ex) { Report(ex.Message); }
        finally { Busy = false; Status?.Invoke(LastMessage); }
    }

    private static void Report(string msg)
    {
        LastMessage = msg;
        Status?.Invoke(msg);
    }
}
