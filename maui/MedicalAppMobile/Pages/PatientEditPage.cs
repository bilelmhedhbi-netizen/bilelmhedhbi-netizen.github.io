using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Creation / modification d'un patient
public class PatientEditPage : ContentPage
{
    private readonly Patient? _p;

    public PatientEditPage(Patient? p)
    {
        _p = p;
        Title = p == null ? "Nouveau patient" : "Modifier le patient";
        var nom = Theme.E(p?.Nom, "Nom", Keyboard.Create(KeyboardFlags.CapitalizeCharacter));
        var prenom = Theme.E(p?.Prenom, "Prénom", Keyboard.Create(KeyboardFlags.CapitalizeWord));
        var sexe = new Picker { ItemsSource = new List<string> { "—", "Homme", "Femme" }, TextColor = Theme.Text, BackgroundColor = Theme.Input, SelectedIndex = p?.Sexe == "M" ? 1 : p?.Sexe == "F" ? 2 : 0 };
        var tel = Theme.E(p?.Telephone, "Téléphone", Keyboard.Telephone);
        var orig = Theme.E(p?.Origine, "Origine");
        var hasDn = new CheckBox { IsChecked = p?.DateNaissance != null, Color = Theme.Accent };
        var dn = Theme.Date(p?.DateNaissance ?? new DateTime(1970, 1, 1));
        dn.IsEnabled = hasDn.IsChecked;
        hasDn.CheckedChanged += (_, e) => dn.IsEnabled = e.Value;
        var age = Theme.E(p != null && p.DateNaissance == null && p.Age is int ageVal ? ageVal.ToString() : "", "Âge", Keyboard.Numeric);
        var cr = Theme.E(p?.Creatinine is double crVal ? Fmt.Num(crVal) : "", "Créatinine", Keyboard.Numeric);
        var unit = new Picker { ItemsSource = new List<string> { "µmol/L", "mg/L" }, SelectedIndex = 0, TextColor = Theme.Text, BackgroundColor = Theme.Input };
        var ant = Theme.Ed(p?.Antecedents, 100);

        var v = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 12 };
        v.Add(Theme.Field("NOM", nom));
        v.Add(Theme.Field("PRÉNOM", prenom));
        v.Add(Theme.Cols(10, Theme.Field("SEXE", sexe), Theme.Field("TÉLÉPHONE", tel)));
        v.Add(Theme.Field("ORIGINE", orig));
        v.Add(Theme.Cols(10,
            Theme.Field("DATE DE NAISSANCE", new HorizontalStackLayout { Spacing = 2, Children = { hasDn, dn } }),
            Theme.Field("OU ÂGE (DATE INCONNUE)", age)));
        v.Add(Theme.Cols(10, Theme.Field("CRÉATININE", cr), Theme.Field("UNITÉ", unit)));
        v.Add(Theme.Field("ANTÉCÉDENTS", ant));

        v.Add(Theme.Cols(10,
            Theme.Btn("Annuler", async () => await Navigation.PopAsync()),
            Theme.Primary("Enregistrer", async () =>
            {
                var n = (nom.Text ?? "").Trim(); var pr = (prenom.Text ?? "").Trim();
                if (n.Length == 0 || pr.Length == 0) { Native.Toast("Nom et prénom obligatoires"); return; }
                var x = _p ?? new Patient();
                x.Nom = n; x.Prenom = pr;
                x.Sexe = sexe.SelectedIndex == 1 ? "M" : sexe.SelectedIndex == 2 ? "F" : null;
                x.Telephone = Null(tel.Text); x.Origine = Null(orig.Text); x.Antecedents = Null(ant.Text);
                if (hasDn.IsChecked)
                {
                    x.DateNaissance = ((DateTime?)dn.Date ?? DateTime.Today).Date;
                    x.AgeSaisi = null; x.AgeSaisiLe = null;
                }
                else
                {
                    x.DateNaissance = null;
                    if (int.TryParse((age.Text ?? "").Trim(), out var ag))
                    {
                        if (x.AgeSaisi != ag || x.AgeSaisiLe == null || x.Age != ag) { x.AgeSaisi = ag; x.AgeSaisiLe = DateTime.Today; }
                    }
                    else { x.AgeSaisi = null; x.AgeSaisiLe = null; }
                }
                var crv = Fmt.ParseDouble(cr.Text);
                if (crv.HasValue && unit.SelectedIndex == 1) crv = Math.Round(crv.Value * 8.84, 1);
                x.Creatinine = crv;
                bool isNew = x.Id == 0;
                try { Store.Save(x); }
                catch (Exception ex) { await DisplayAlert("Erreur", ex.Message, "OK"); return; }
                Native.Toast("Enregistré");
                if (isNew)
                {
                    await Navigation.PushAsync(new PatientPage(x));
                    Navigation.RemovePage(this);
                }
                else await Navigation.PopAsync();
            })));

        if (p != null)
            v.Add(Theme.Danger("Supprimer ce patient", async () =>
            {
                int n = Store.Consultations.Count(c => c.PatientId == p.Id);
                if (!await DisplayAlert("Supprimer", "Supprimer " + p.NomComplet + " et ses " + n + " consultation(s) ?", "Supprimer", "Annuler")) return;
                Store.Delete(p);
                Native.Toast("Patient supprimé");
                await Navigation.PopToRootAsync();
            }));

        Content = new ScrollView { Content = v };
    }

    private static string? Null(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
