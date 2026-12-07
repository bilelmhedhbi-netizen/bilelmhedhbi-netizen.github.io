using System.Globalization;
using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Liste des patients : recherche (nom, prenom, n de dossier, telephone), tri, creation, synchronisation
public class PatientsPage : ContentPage
{
    private readonly SearchBar _search;
    private readonly CollectionView _list;
    private readonly Label _status;
    private readonly ActivityIndicator _busy;
    private int _sort = Preferences.Get("sort", 0);     // 0 derniere consultation, 1 A-Z, 2 creation
    private bool _first = true;

    public PatientsPage()
    {
        Title = "Patients";
        ToolbarItems.Add(new ToolbarItem("+ Patient", null, async () => await Navigation.PushAsync(new PatientEditPage(null))));
        ToolbarItems.Add(new ToolbarItem("Synchroniser", null, async () => await SyncRunner.RunAsync(true)));

        _search = new SearchBar
        {
            Placeholder = "Nom, prénom, n° de dossier ou téléphone",
            BackgroundColor = Theme.Input, TextColor = Theme.Text, PlaceholderColor = Theme.Muted, CancelButtonColor = Theme.Muted
        };
        _search.TextChanged += (_, _) => Refresh();

        _status = Theme.L("", 12, Theme.Muted);
        _busy = new ActivityIndicator { Color = Theme.Accent, IsRunning = false, IsVisible = false, HeightRequest = 20, WidthRequest = 20 };
        var sortBtn = Theme.Btn(SortLabel(), () => { }, null, null, 12);
        sortBtn.Padding = new Thickness(10, 2);
        sortBtn.MinimumHeightRequest = 30;
        sortBtn.Clicked += (_, _) => { _sort = (_sort + 1) % 3; Preferences.Set("sort", _sort); sortBtn.Text = SortLabel(); Refresh(); };

        _list = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemTemplate = new DataTemplate(() =>
            {
                var name = new Label { FontSize = 16, TextColor = Theme.Text, FontAttributes = FontAttributes.Bold };
                name.SetBinding(Label.TextProperty, nameof(Row.Name));
                var sub = new Label { FontSize = 12, TextColor = Theme.Muted };
                sub.SetBinding(Label.TextProperty, nameof(Row.Sub));
                var warn = new Label { Text = "!", FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Theme.Warn, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 16, 0) };
                warn.SetBinding(IsVisibleProperty, nameof(Row.NoFees));
                var stack = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(16, 11), Children = { name, sub } };
                var line = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
                line.Add(stack, 0, 0); line.Add(warn, 1, 0);
                var cell = new VerticalStackLayout { Children = { line, new BoxView { HeightRequest = 1, Color = Theme.Border } } };
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (s, _) => { if (((BindableObject)s!).BindingContext is Row r) await Navigation.PushAsync(new PatientPage(r.P)); };
                cell.GestureRecognizers.Add(tap);
                return cell;
            }),
            EmptyView = Theme.L("Aucun patient. Touche « Synchroniser » pour recevoir la base du PC.", 14, Theme.Muted)
        };

        var top = new Grid
        {
            Padding = new Thickness(12, 6),
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }
        };
        top.Add(_status, 0, 0); top.Add(_busy, 1, 0); top.Add(sortBtn, 2, 0);
        _status.VerticalOptions = LayoutOptions.Center;

        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        grid.Add(_search, 0, 0); grid.Add(top, 0, 1); grid.Add(_list, 0, 2);
        Content = grid;

        Store.Changed += Refresh;
        SyncRunner.Status += msg => MainThread.BeginInvokeOnMainThread(() =>
        {
            _busy.IsVisible = _busy.IsRunning = SyncRunner.Busy;
            _status.Text = msg;
        });
    }

    private string SortLabel() => _sort switch { 1 => "Tri : A→Z", 2 => "Tri : création", _ => "Tri : récents" };

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_first) return;
        _first = false;
        if (Store.Patients.Count == 0 && Store.HasData)
        {
            try { await Task.Run(Store.Load); } catch (Exception ex) { _status.Text = "Base illisible : " + ex.Message; }
        }
        Refresh();
        if (Preferences.Get("connected", false)) await SyncRunner.RunAsync(false);
    }

    private void Refresh()
    {
        var tokens = Norm(_search.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var digits = new string((_search.Text ?? "").Where(char.IsDigit).ToArray());
        var noFees = NoFees();
        IEnumerable<Patient> q = Store.Patients.Where(p =>
            tokens.Length == 0 || tokens.All(t => Norm(p.Nom + " " + p.Prenom + " " + p.Id).Contains(t)) ||
            (digits.Length > 3 && new string((p.Telephone ?? "").Where(char.IsDigit).ToArray()).Contains(digits)));
        q = _sort switch
        {
            1 => q.OrderBy(p => p.NomAffiche, StringComparer.Create(Fmt.Fr, true)).ThenBy(p => p.PrenomAffiche, StringComparer.Create(Fmt.Fr, true)),
            2 => q.OrderByDescending(p => p.CreatedAt ?? "").ThenByDescending(p => p.Id),
            _ => q.OrderByDescending(p => p.Derniere ?? DateTime.MinValue).ThenByDescending(p => p.Id)
        };
        _list.ItemsSource = q.Take(300).Select(p => new Row(p, noFees.Contains(p.Id))).ToList();
        if (!SyncRunner.Busy)
        {
            var last = Preferences.Get("lastSync", "");
            _status.Text = Store.Patients.Count + " patients" + (last.Length > 0 ? " · synchro " + last : "") + (Store.Dirty ? " · modifications à envoyer" : "");
        }
    }

    // Patients dont la derniere consultation n'a aucun honoraire saisi (sauf a distance ou controle)
    private static HashSet<int> NoFees()
    {
        var set = new HashSet<int>();
        foreach (var g in Store.Consultations.GroupBy(c => c.PatientId))
        {
            var c = g.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).First();
            if (c.Especes == null && c.Remboursement == null && !c.ADistance && !c.Controle) set.Add(g.Key);
        }
        return set;
    }

    public static string Norm(string? s)
    {
        var d = (s ?? "").Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    public class Row
    {
        public Patient P { get; }
        public bool NoFees { get; }
        public Row(Patient p, bool noFees) { P = p; NoFees = noFees; }
        public string Name => P.NomComplet;
        public string Sub => "n° " + P.Id + (P.Sexe == "F" ? " · F" : P.Sexe == "M" ? " · H" : "") + (P.Age is int a ? " · " + a + " ans" : "") +
                             (P.Derniere is DateTime d ? " · vu le " + d.ToString("dd/MM/yyyy") : "");
    }
}
