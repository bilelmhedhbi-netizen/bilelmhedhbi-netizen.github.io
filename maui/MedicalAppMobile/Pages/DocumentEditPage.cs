using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Document du dossier : type, titre, date, contenu ; impression / PDF avec ou sans cachet. Enregistre aussi en revenant en arriere.
public class DocumentEditPage : ContentPage
{
    private Document? _d;
    private readonly int _pid;
    private bool _done;
    private readonly Func<bool> _commit;

    public DocumentEditPage(Document? d, int pid, int type)
    {
        _d = d; _pid = pid;
        var p = Store.FindPatient(pid);
        Title = (d == null ? "Nouveau document" : "Document") + (p != null ? " · " + p.NomAffiche : "");

        var typeP = new Picker { ItemsSource = Document.Types.ToList(), SelectedIndex = d?.Type ?? type, TextColor = Theme.Text, BackgroundColor = Theme.Input };
        var titre = Theme.E(d?.Titre ?? Document.DefaultTitle(type), "Titre");
        var dp = Theme.Date((d?.Date ?? DateTime.Now).Date);
        bool wasRtf = d != null && Rtf.IsRtf(d.ContenuRaw);
        var orig = d?.Contenu ?? (type == 5 ? Document.ProfilTexte : "");
        var body = Theme.Ed(orig, 280);
        var code = Theme.L(d?.CachetCode ?? "", 15, Color.FromArgb("#7EA6FF"), true);
        code.IsVisible = d?.CachetCode != null;
        var vStamp = Theme.Check("Apposer le cachet", d?.CachetCode != null, out var cbStamp);

        int lastType = typeP.SelectedIndex;
        typeP.SelectedIndexChanged += (_, _) =>
        {
            int nt = typeP.SelectedIndex;
            if (nt < 0) return;
            if ((titre.Text ?? "").Trim().Length == 0 || titre.Text == Document.DefaultTitle(lastType) || titre.Text == Document.Types[Math.Max(0, lastType)]) titre.Text = Document.DefaultTitle(nt);
            var cur = (body.Text ?? "").Trim();
            if (cur.Length == 0 || cur == (lastType == 5 ? Document.ProfilTexte : "")) body.Text = nt == 5 ? Document.ProfilTexte : "";
            lastType = nt;
        };

        _commit = () =>
        {
            var txt = body.Text ?? "";
            if (_d == null && txt.Trim().Length == 0) return false;
            var x = _d ?? new Document { PatientId = _pid };
            var before = string.Join("|", x.Type, x.Titre, x.DateRaw, x.ContenuRaw);
            x.Type = Math.Max(0, typeP.SelectedIndex);
            x.Titre = (titre.Text ?? "").Trim().Length > 0 ? titre.Text!.Trim() : Document.DefaultTitle(x.Type);
            var day = ((DateTime?)dp.Date ?? DateTime.Today).Date;
            if (_d == null) { x.Date = day + DateTime.Now.TimeOfDay; x.DateRaw = Store.LocalIso(x.Date); }
            else if (day != x.Date.Date) { x.Date = day + x.Date.TimeOfDay; x.DateRaw = Store.LocalIso(x.Date); }
            if (_d == null || txt != orig) { x.Contenu = txt; x.ContenuRaw = wasRtf ? Rtf.ToRtf(txt) : txt; }
            if (_d != null && string.Join("|", x.Type, x.Titre, x.DateRaw, x.ContenuRaw) == before) return false;
            Store.Save(x);
            _d = x; orig = txt;
            return true;
        };

        var v = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 12 };
        v.Add(code);
        v.Add(Theme.Cols(10, Theme.Field("TYPE", typeP), Theme.Field("DATE", dp)));
        v.Add(Theme.Field("TITRE", titre));
        v.Add(Theme.Field("CONTENU", body));
        v.Add(Theme.Cols(10, vStamp, Theme.Btn("Imprimer / PDF", async () =>
        {
            if ((body.Text ?? "").Trim().Length == 0) { Native.Toast("Le document est vide"); return; }
            bool stamp = cbStamp.IsChecked;
            if (stamp && Prefs.CachetLines.Length == 0) { await DisplayAlert("Cachet", "Remplis d'abord le cachet dans Réglages.", "OK"); return; }
            try
            {
                _commit();
                var x = _d!;
                var who = x.PatientId > 0 ? Store.PatientName(x.PatientId) : (x.PatientNom ?? "");
                string? stampHtml = null;
                if (stamp)
                {
                    x.CachetCode ??= Cachet.NewCode();
                    x.CachetHash = Cachet.Hash(x.Titre, x.ContenuRaw);
                    x.CachetAt = DateTime.Now.ToString("O");
                    Store.Save(x);
                    code.Text = x.CachetCode; code.IsVisible = true;
                    stampHtml = Cachet.StampHtml(x.CachetCode);
                }
                Native.Print(Html.Page(x.Type == 0 ? "ord" : "libre", x.Titre, x.Titre, who, x.Date, Rtf.ToText(x.ContenuRaw), stampHtml), x.Titre);
                if (stamp) Native.Toast("Cachet : " + x.CachetCode);
            }
            catch (Exception ex) { await DisplayAlert("Impression", ex.Message, "OK"); }
        })));
        v.Add(Theme.Cols(10,
            Theme.Btn("Annuler", async () => { _done = true; await Navigation.PopAsync(); }),
            Theme.Primary("Enregistrer", async () =>
            {
                _done = true;
                try { if (_commit()) Native.Toast("Enregistré"); }
                catch (Exception ex) { _done = false; await DisplayAlert("Erreur", ex.Message, "OK"); return; }
                await Navigation.PopAsync();
            })));
        if (d != null)
            v.Add(Theme.Danger("Supprimer ce document", async () =>
            {
                if (!await DisplayAlert("Supprimer", "Supprimer ce document ?", "Supprimer", "Annuler")) return;
                _done = true;
                Store.Delete(d);
                Native.Toast("Supprimé");
                await Navigation.PopAsync();
            }));
        Content = new ScrollView { Content = v };
    }

    private bool _shown;
    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_shown) _done = false;     // retour depuis l'ecran d'impression
        _shown = true;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_done) return;
        _done = true;
        try { if (_commit()) Native.Toast("Enregistré"); } catch (Exception ex) { Native.Toast("Non enregistré : " + ex.Message); }
    }
}
