using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Consultation ou visite : date, type, clinique, notes, actes, honoraires. Enregistree aussi en revenant en arriere.
public class ConsultationEditPage : ContentPage
{
    private readonly Consultation? _c;
    private readonly int _pid;
    private bool _done;
    private readonly Func<bool> _commit;

    public ConsultationEditPage(Consultation? c, int pid, bool visite, DateTime? day)
    {
        _c = c; _pid = pid;
        bool isNew = c == null;
        var p = Store.FindPatient(pid);
        Title = (isNew ? (visite ? "Nouvelle visite" : "Nouvelle consultation") : (c!.Visite ? "Visite" : "Consultation")) + (p != null ? " · " + p.NomAffiche : "");

        var when = c?.Date ?? (day.HasValue ? day.Value.Date + DateTime.Now.TimeOfDay : DateTime.Now);
        var dp = Theme.Date(when.Date);
        var tp = new TimePicker { Time = new TimeSpan(when.Hour, when.Minute, 0), Format = "HH:mm", TextColor = Theme.Text, BackgroundColor = Theme.Input, FontSize = 15 };
        var vVis = Theme.Check("Visite", c?.Visite ?? visite, out var cbVis, Theme.Visit);
        var vDist = Theme.Check("À distance", c?.ADistance ?? false, out var cbDist);
        var vCtrl = Theme.Check("Contrôle", c?.Controle ?? false, out var cbCtrl);
        var cli = Theme.E(c?.Clinique, "Clinique");
        var cha = Theme.E(c?.Chambre, "Chambre");
        var vCred = Theme.Check("Créditée (soldée)", c?.Creditee ?? false, out var cbCred, Theme.Visit);
        var recent = Store.Consultations.Where(x => x.Visite && x.Clinique.Trim().Length > 0).OrderByDescending(x => x.Date)
            .Select(x => x.Clinique.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();
        var chips = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var r in recent) { var name = r; var pill = Theme.Pill(name, Theme.Visit, () => cli.Text = name); pill.Margin = new Thickness(0, 0, 6, 6); chips.Add(pill); }
        var visBox = new VerticalStackLayout { Spacing = 8, IsVisible = cbVis.IsChecked, Children = { Theme.Cols(10, Theme.Field("CLINIQUE", cli), Theme.Field("CHAMBRE", cha)), chips, vCred } };
        cbVis.CheckedChanged += (_, e) => visBox.IsVisible = e.Value;

        var notes = Theme.Ed(c?.Notes, 220);
        var aEcg = Theme.Check("ECG", c?.Ecg ?? false, out var cbEcg);
        var aEcho = Theme.Check("Échographie", c?.Echo ?? false, out var cbEcho);
        var aHol = Theme.Check("Holter", c?.Holter ?? false, out var cbHol);
        var aBs = Theme.Check("BS", c?.Bs ?? false, out var cbBs);
        var aCat = Theme.Check("Cathéter", c?.Catheter ?? false, out var cbCat);
        var aHd = Theme.Check("HD", c?.Hd ?? false, out var cbHd);
        var esp = Theme.E(c?.Especes is decimal e0 ? Fmt.Money(e0).Replace(" ", "").Replace(" ", "") : "", "Espèces", Keyboard.Numeric);
        var remb = Theme.E(c?.Remboursement is decimal r0 ? Fmt.Money(r0).Replace(" ", "").Replace(" ", "") : "", "Remboursement", Keyboard.Numeric);

        var origDate = new DateTime(when.Year, when.Month, when.Day, when.Hour, when.Minute, 0);
        var origNotes = c?.Notes ?? "";

        _commit = () =>
        {
            var d = ((DateTime?)dp.Date ?? DateTime.Today).Date + ((TimeSpan?)tp.Time ?? TimeSpan.Zero);
            var txt = notes.Text ?? "";
            decimal? ve = Fmt.ParseMoney(esp.Text), vr = Fmt.ParseMoney(remb.Text);
            bool anyAct = cbEcg.IsChecked || cbEcho.IsChecked || cbHol.IsChecked || cbBs.IsChecked || cbCat.IsChecked || cbHd.IsChecked;
            if (_c == null && txt.Trim().Length == 0 && ve == null && vr == null && !anyAct && !cbCtrl.IsChecked && !(cbVis.IsChecked && (cli.Text ?? "").Trim().Length > 0))
                return false;
            var x = _c ?? new Consultation { PatientId = _pid };
            var before = Snapshot(x);
            if (_c == null || d != origDate) { x.Date = d; x.DateRaw = Store.LocalIso(d); }
            x.Visite = cbVis.IsChecked; x.ADistance = cbDist.IsChecked; x.Controle = cbCtrl.IsChecked;
            if (x.Visite) { x.Clinique = (cli.Text ?? "").Trim(); x.Chambre = (cha.Text ?? "").Trim(); x.Creditee = cbCred.IsChecked; }
            if (txt != origNotes) { x.Notes = txt.Trim(); x.NotesRaw = txt.Trim().Length > 0 ? Rtf.ToRtf(txt.TrimEnd()) : null; }
            x.Ecg = cbEcg.IsChecked; x.Echo = cbEcho.IsChecked; x.Holter = cbHol.IsChecked; x.Bs = cbBs.IsChecked; x.Catheter = cbCat.IsChecked; x.Hd = cbHd.IsChecked;
            x.Especes = ve; x.Remboursement = vr;
            if (_c != null && Snapshot(x) == before) return false;
            Store.Save(x);
            return true;
        };

        var v = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 12 };
        v.Add(Theme.Cols(10, Theme.Field("DATE", dp), Theme.Field("HEURE", tp)));
        v.Add(new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Children = { vVis, vDist, vCtrl } });
        v.Add(visBox);
        v.Add(Theme.Field("NOTES", notes));
        v.Add(Theme.Field("ACTES RÉALISÉS", new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            Children = { aEcg, aEcho, aHol, aBs, aCat, aHd }
        }.Also(g => { int i = 0; foreach (var ch in g.Children.OfType<View>().ToList()) { Grid.SetColumn(ch, i % 3); Grid.SetRow(ch, i / 3); i++; } })));
        v.Add(Theme.Cols(10, Theme.Field("ESPÈCES", esp), Theme.Field("REMBOURSEMENT", remb)));
        v.Add(Theme.Cols(10,
            Theme.Btn("Annuler", async () => { _done = true; await Navigation.PopAsync(); }),
            Theme.Primary("Enregistrer", async () =>
            {
                _done = true;
                try { if (_commit()) Native.Toast("Enregistré"); }
                catch (Exception ex) { _done = false; await DisplayAlert("Erreur", ex.Message, "OK"); return; }
                await Navigation.PopAsync();
            })));
        if (!isNew)
            v.Add(Theme.Danger(c!.Visite ? "Supprimer cette visite" : "Supprimer cette consultation", async () =>
            {
                if (!await DisplayAlert("Supprimer", "Supprimer définitivement ?", "Supprimer", "Annuler")) return;
                _done = true;
                Store.Delete(c);
                Native.Toast("Supprimée");
                await Navigation.PopAsync();
            }));
        Content = new ScrollView { Content = v };
    }

    private static string Snapshot(Consultation x) => string.Join("|", x.DateRaw, x.Visite, x.ADistance, x.Controle, x.Clinique, x.Chambre, x.Creditee, x.NotesRaw,
        x.Ecg, x.Echo, x.Holter, x.Bs, x.Catheter, x.Hd, x.Especes, x.Remboursement);

    // Retour arriere : la saisie est enregistree (comme sur l'application web)
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_done) return;
        _done = true;
        try { if (_commit()) Native.Toast("Enregistré"); } catch (Exception ex) { Native.Toast("Non enregistré : " + ex.Message); }
    }
}

public static class ViewExt
{
    public static T Also<T>(this T v, Action<T> a) { a(v); return v; }
}
