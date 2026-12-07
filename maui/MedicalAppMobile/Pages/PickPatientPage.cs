using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Nouvelle visite : date, puis patient existant ou nouveau
public class PickPatientPage : ContentPage
{
    private readonly VerticalStackLayout _list = new() { Spacing = 0 };
    private readonly DatePicker _date;
    private readonly SearchBar _q;

    public PickPatientPage(DateTime day)
    {
        Title = "Nouvelle visite";
        _date = Theme.Date(day);
        _q = new SearchBar { Placeholder = "Rechercher un patient", BackgroundColor = Theme.Input, TextColor = Theme.Text, PlaceholderColor = Theme.Muted };
        _q.TextChanged += (_, _) => Fill();
        var nom = Theme.E("", "Nom", Keyboard.Create(KeyboardFlags.CapitalizeCharacter));
        var prenom = Theme.E("", "Prénom", Keyboard.Create(KeyboardFlags.CapitalizeWord));
        var newBox = new VerticalStackLayout { Spacing = 8, IsVisible = false };
        newBox.Add(Theme.Cols(10, nom, prenom));
        newBox.Add(Theme.Primary("Créer le patient et continuer", () =>
        {
            var n = (nom.Text ?? "").Trim(); var pr = (prenom.Text ?? "").Trim();
            if (n.Length == 0 || pr.Length == 0) { Native.Toast("Nom et prénom obligatoires"); return; }
            var p = new Patient { Nom = n, Prenom = pr };
            Store.Save(p);
            Pick(p.Id);
        }));
        var v = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 10 };
        v.Add(Theme.Field("DATE", _date));
        v.Add(_q);
        v.Add(_list);
        v.Add(Theme.Btn("+ Nouveau patient", () => newBox.IsVisible = !newBox.IsVisible));
        v.Add(newBox);
        Content = new ScrollView { Content = v };
        Fill();
    }

    private void Fill()
    {
        _list.Children.Clear();
        var tokens = PatientsPage.Norm(_q.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var list = Store.Patients.Where(p => tokens.Length == 0 || tokens.All(t => PatientsPage.Norm(p.Nom + " " + p.Prenom + " " + p.Id).Contains(t)))
            .OrderByDescending(p => p.Derniere ?? DateTime.MinValue).ToList();
        foreach (var p in list.Take(30))
        {
            var row = new VerticalStackLayout
            {
                Padding = new Thickness(4, 10), Spacing = 2,
                Children = { Theme.L(p.NomComplet, 16, Theme.Text, true), Theme.L("n° " + p.Id + (p.Derniere is DateTime d ? " · vu le " + Fmt.Day(d) : ""), 12, Theme.Muted) }
            };
            var id = p.Id;
            Theme.OnTap(row, () => Pick(id));
            _list.Add(row);
            _list.Add(new BoxView { HeightRequest = 1, Color = Theme.Border });
        }
        if (list.Count > 30) _list.Add(Theme.L((list.Count - 30) + " autres : précise la recherche.", 13, Theme.Muted));
        if (list.Count == 0) _list.Add(Theme.L("Aucun patient trouvé.", 13, Theme.Muted));
    }

    private async void Pick(int pid)
    {
        var day = ((DateTime?)_date.Date ?? DateTime.Today).Date;
        await Navigation.PushAsync(new ConsultationEditPage(null, pid, true, day));
        Navigation.RemovePage(this);
    }
}
