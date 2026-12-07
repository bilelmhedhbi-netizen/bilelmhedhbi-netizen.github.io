using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Reglages : synchronisation, impression (en-tete, pied de page, format), cachet et verification d'un code
public class SettingsPage : ContentPage
{
    private readonly VerticalStackLayout _root = new() { Padding = new Thickness(14, 12), Spacing = 12 };
    private readonly Label _sync = Theme.L("", 13, Theme.Muted);

    public SettingsPage()
    {
        Title = "Réglages";
        Content = new ScrollView { Content = _root };
        SyncRunner.Status += _ => MainThread.BeginInvokeOnMainThread(UpdateSync);
        Build();
    }

    protected override void OnAppearing() { base.OnAppearing(); UpdateSync(); }

    private void UpdateSync()
    {
        var last = Preferences.Get("lastSync", "");
        _sync.Text = (last.Length > 0 ? "Dernière synchronisation : " + last : "Jamais synchronisé") +
                     (SyncRunner.LastMessage.Length > 0 ? "\n" + SyncRunner.LastMessage : "") +
                     "\n" + Store.Patients.Count + " patients · " + Store.Consultations.Count + " consultations · " + Store.Documents.Count + " documents" +
                     (Store.Dirty ? "\nDes modifications attendent d'être envoyées." : "");
    }

    private void Build()
    {
        _root.Children.Clear();

        // Synchronisation
        _root.Add(Theme.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                Theme.L("Google Drive", 16, Theme.Text, true), _sync,
                Theme.Primary("Synchroniser maintenant", async () => await SyncRunner.RunAsync(true)),
                Theme.L("Les modifications faites ici sont envoyées au PC quelques secondes après l'enregistrement (si Internet est disponible), et à chaque synchronisation.", 12, Theme.Muted),
                Theme.Danger("Effacer les données de ce téléphone", async () =>
                {
                    var msg = Store.Dirty ? "Des modifications n'ont pas encore été envoyées au PC et seront perdues.\n\n" : "";
                    if (!await DisplayAlert("Effacer", msg + "Effacer toutes les données de ce téléphone ? Le PC et Google Drive ne sont pas touchés ; une synchronisation recharge tout.", "Effacer", "Annuler")) return;
                    Store.Wipe();
                    Preferences.Remove("lastMerged"); Preferences.Remove("lastSnapshot"); Preferences.Remove("lastFile");
                    Store.NotifyChanged();
                    UpdateSync();
                    Native.Toast("Données effacées");
                })
            }
        }));

        // Impression
        var print = new VerticalStackLayout { Spacing = 8 };
        print.Add(Theme.L("Impression des documents", 16, Theme.Text, true));
        print.Add(Theme.L("Ces réglages restent sur ce téléphone.", 12, Theme.Muted));
        print.Add(Pref("medName", "NOM DU MÉDECIN (CERTIFICATS)", "Dr Prénom NOM"));
        print.Add(Pref("lieu", "VILLE (« TUNIS, LE … »)", ""));
        var paper = new Picker { ItemsSource = new List<string> { "A4", "A5" }, SelectedIndex = Prefs.A5 ? 1 : 0, TextColor = Theme.Text, BackgroundColor = Theme.Input };
        paper.SelectedIndexChanged += (_, _) => Prefs.Set("paper", paper.SelectedIndex == 1 ? "A5" : "A4");
        print.Add(Theme.Field("FORMAT DU PAPIER", paper));
        print.Add(ImageRow("hdr", "EN-TÊTE (IMAGE)"));
        print.Add(ImageRow("ftr", "PIED DE PAGE (IMAGE)"));
        print.Add(Theme.L("Sans image d'en-tête, ces lignes sont imprimées en haut :", 12, Theme.Muted));
        print.Add(Pref("cabNom", "CABINET : NOM", ""));
        print.Add(Pref("cabAdr", "CABINET : ADRESSE", ""));
        print.Add(Pref("cabTel", "CABINET : TÉLÉPHONE", ""));
        _root.Add(Theme.Card(print));

        // Cachet
        var cach = new VerticalStackLayout { Spacing = 8 };
        cach.Add(Theme.L("Cachet", 16, Theme.Text, true));
        cach.Add(Theme.L("Imprimé à la demande sous les documents, avec un code unique par document.", 12, Theme.Muted));
        var preview = Theme.L("", 13, Color.FromArgb("#7EA6FF"));
        preview.HorizontalTextAlignment = TextAlignment.Center;
        void Prev() => preview.Text = Prefs.CachetLines.Length > 0 ? string.Join("\n", Prefs.CachetLines) + "\nXXXXX-XXXXX" : "Remplis au moins le nom.";
        cach.Add(Pref("cach1", "LIGNE 1 (NOM)", "Dr Prénom NOM", Prev));
        cach.Add(Pref("cach2", "LIGNE 2 (SPÉCIALITÉ)", "", Prev));
        cach.Add(Pref("cach3", "LIGNE 3 (LOCALISATION)", "", Prev));
        cach.Add(new Border { Content = preview, Stroke = Color.FromArgb("#7EA6FF"), StrokeThickness = 1, Padding = new Thickness(10, 8), BackgroundColor = Colors.Transparent, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 4 } });
        Prev();
        var q = Theme.E("", "ex. 7K3P", Keyboard.Create(KeyboardFlags.CapitalizeCharacter));
        var res = new VerticalStackLayout { Spacing = 8 };
        q.TextChanged += (_, _) => Search(q.Text, res);
        cach.Add(Theme.Field("VÉRIFIER UN CODE (MÊME PARTIEL)", q));
        cach.Add(res);
        _root.Add(Theme.Card(cach));
    }

    private static View Pref(string key, string label, string placeholder, Action? changed = null)
    {
        var e = Theme.E(Prefs.Get(key), placeholder);
        e.TextChanged += (_, _) => { Prefs.Set(key, e.Text ?? ""); changed?.Invoke(); };
        return Theme.Field(label, e);
    }

    private View ImageRow(string which, string label)
    {
        var holder = new VerticalStackLayout { Spacing = 6 };
        void Fill()
        {
            holder.Children.Clear();
            var row = new HorizontalStackLayout { Spacing = 8 };
            row.Add(Theme.Btn(Prefs.HasImage(which) ? "Changer l'image" : "Choisir une image", async () =>
            {
                try
                {
                    var f = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = label, FileTypes = FilePickerFileType.Images });
                    if (f == null) return;
                    using var s = await f.OpenReadAsync();
                    using var ms = new MemoryStream();
                    await s.CopyToAsync(ms);
                    var mime = string.IsNullOrEmpty(f.ContentType) ? "image/png" : f.ContentType;
                    Prefs.SaveImage(which, ms.ToArray(), mime);
                    Fill();
                }
                catch (Exception ex) { Native.Toast("Image illisible : " + ex.Message); }
            }, null, null, 13));
            if (Prefs.HasImage(which)) row.Add(Theme.Danger("Retirer", () => { Prefs.RemoveImage(which); Fill(); }));
            holder.Add(row);
            if (Prefs.HasImage(which))
            {
                var path = Path.Combine(FileSystem.AppDataDirectory, which + ".img");
                holder.Add(new Image { Source = ImageSource.FromStream(() => File.OpenRead(path)), HeightRequest = 70, Aspect = Aspect.AspectFit, BackgroundColor = Colors.White });
            }
        }
        Fill();
        return Theme.Field(label, holder);
    }

    private static void Search(string? text, VerticalStackLayout box)
    {
        box.Children.Clear();
        var f = Cachet.Frag(text);
        if (f.Length < 3) { box.Add(Theme.L("Saisis au moins 3 caractères du code.", 12, Theme.Muted)); return; }
        var hits = Store.Documents.Where(d => d.CachetCode != null && Cachet.Frag(d.CachetCode).Contains(f))
            .OrderByDescending(d => d.CachetAt ?? "").Take(50).ToList();
        if (hits.Count == 0) { box.Add(Theme.L("Aucun document avec ce code.", 12, Theme.Muted)); return; }
        foreach (var d in hits)
        {
            bool ok = d.CachetHash != null && d.CachetHash == Cachet.Hash(d.Titre, d.ContenuRaw);
            var who = d.PatientId > 0 ? Store.PatientName(d.PatientId) : (d.PatientNom ?? "?");
            var at = Fmt.ParseDate(d.CachetAt);
            box.Add(Theme.Card(new VerticalStackLayout
            {
                Spacing = 3,
                Children =
                {
                    Theme.L(d.CachetCode!, 15, Theme.Text, true),
                    Theme.L(ok ? "✓ Inchangé depuis le cachet" : "⚠ Modifié depuis le cachet", 12, ok ? Theme.Accent : Theme.Warn, true),
                    Theme.L(who + " · " + d.Titre, 13),
                    Theme.L("Document du " + Fmt.Day(d.Date) + (at.HasValue ? " · cacheté le " + Fmt.Day(at.Value) : ""), 12, Theme.Muted)
                }
            }));
        }
    }
}
