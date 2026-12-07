using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Documents sans dossier patient (ordonnance, certificats, courrier) : generation et impression / PDF
public class DocumentsPage : ContentPage
{
    public DocumentsPage()
    {
        Title = "Documents";
        var v = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 10 };
        v.Add(Theme.L("Document rapide, sans dossier patient. Pour un document rangé dans un dossier, ouvre le patient.", 13, Theme.Muted));
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        for (int i = 0; i < DocModel.All.Length; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var m = DocModel.All[i];
            var b = Theme.Btn(m.Name, async () => await Navigation.PushAsync(new DocFormPage(m)));
            b.MinimumHeightRequest = 64;
            grid.Add(b, i % 2, i / 2);
        }
        v.Add(grid);
        Content = new ScrollView { Content = v };
    }
}

public class DocFormPage : ContentPage
{
    private bool _touched, _filling;

    public DocFormPage(DocModel m)
    {
        Title = m.Name;
        var names = Store.Patients.OrderBy(p => p.NomAffiche, StringComparer.Create(Fmt.Fr, true)).Select(p => p.NomComplet).ToList();
        var nom = Theme.E("", "Nom du patient", Keyboard.Create(KeyboardFlags.CapitalizeWord));
        var sugg = new VerticalStackLayout { Spacing = 0 };
        var date = Theme.Date(DateTime.Today);
        var jours = Theme.E("", "Nombre de jours", Keyboard.Numeric);
        var hasDeb = new CheckBox { IsChecked = false, Color = Theme.Accent };
        var debut = Theme.Date(DateTime.Today);
        var body = Theme.Ed(m.Body("", "", null), 300);
        body.TextChanged += (_, _) => { if (!_filling) _touched = true; };

        void Refill()
        {
            if (_touched) return;
            _filling = true;
            body.Text = m.Body(nom.Text ?? "", jours.Text ?? "", hasDeb.IsChecked ? (DateTime?)((DateTime?)debut.Date ?? DateTime.Today).Date : null);
            _filling = false;
        }
        nom.TextChanged += (_, _) =>
        {
            Refill();
            sugg.Children.Clear();
            var q = PatientsPage.Norm(nom.Text);
            if (q.Length < 2) return;
            foreach (var n in names.Where(x => PatientsPage.Norm(x).Contains(q)).Take(5))
            {
                if (n == nom.Text) continue;
                var l = Theme.L(n, 14, Theme.Accent);
                l.Padding = new Thickness(4, 8);
                var nn = n;
                Theme.OnTap(l, () => { nom.Text = nn; sugg.Children.Clear(); });
                sugg.Add(l);
            }
        };
        jours.TextChanged += (_, _) => Refill();
        hasDeb.CheckedChanged += (_, _) => Refill();
        debut.DateSelected += (_, _) => Refill();

        var v = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 12 };
        v.Add(Theme.Field("PATIENT", nom));
        v.Add(sugg);
        v.Add(Theme.Field("DATE", date));
        if (m.Repos)
            v.Add(Theme.Cols(10, Theme.Field("JOURS DE REPOS", jours),
                Theme.Field("À COMPTER DU", new HorizontalStackLayout { Spacing = 2, Children = { hasDeb, debut } })));
        v.Add(Theme.Field(m.Label.ToUpper(Fmt.Fr), body));
        v.Add(Theme.Primary("Imprimer / PDF", () =>
        {
            var text = body.Text ?? "";
            if (text.Trim().Length == 0) { Native.Toast("Le document est vide"); return; }
            try { Native.Print(Html.Page(m.Id, m.Name, m.Title, nom.Text ?? "", ((DateTime?)date.Date ?? DateTime.Today).Date, text, null), m.Name); }
            catch (Exception ex) { Native.Toast("Impression impossible : " + ex.Message); }
        }));
        v.Add(Theme.Btn("Effacer et recommencer", () => { _touched = false; nom.Text = ""; jours.Text = ""; hasDeb.IsChecked = false; Refill(); }));
        Content = new ScrollView { Content = v };
    }
}
