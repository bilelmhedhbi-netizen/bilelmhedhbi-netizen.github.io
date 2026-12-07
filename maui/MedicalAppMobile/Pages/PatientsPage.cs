using System.Globalization;
using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Liste des patients : recherche (nom, prenom, n de dossier), du plus recemment vu au plus ancien
public class PatientsPage : ContentPage
{
    private readonly SearchBar _search;
    private readonly CollectionView _list;
    private readonly Label _status;
    private readonly ActivityIndicator _busy;
    private bool _syncing;

    public PatientsPage()
    {
        Title = "Patients";
        ToolbarItems.Add(new ToolbarItem("Synchroniser", null, async () => await SyncAsync(true)));

        _search = new SearchBar
        {
            Placeholder = "Nom, prénom ou n° de dossier",
            BackgroundColor = Theme.Input, TextColor = Theme.Text, PlaceholderColor = Theme.Muted, CancelButtonColor = Theme.Muted
        };
        _search.TextChanged += (_, _) => Refresh();

        _status = Theme.L("", 12, Theme.Muted);
        _busy = new ActivityIndicator { Color = Theme.Accent, IsRunning = false, IsVisible = false, HeightRequest = 20, WidthRequest = 20 };

        _list = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemTemplate = new DataTemplate(() =>
            {
                var name = new Label { FontSize = 16, TextColor = Theme.Text, FontAttributes = FontAttributes.Bold };
                name.SetBinding(Label.TextProperty, nameof(Row.Name));
                var sub = new Label { FontSize = 12, TextColor = Theme.Muted };
                sub.SetBinding(Label.TextProperty, nameof(Row.Sub));
                var stack = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(16, 12), Children = { name, sub } };
                var line = new BoxView { HeightRequest = 1, Color = Theme.Border };
                var cell = new VerticalStackLayout { Children = { stack, line } };
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (s, _) => { if (((BindableObject)s!).BindingContext is Row r) await Navigation.PushAsync(new PatientPage(r.P)); };
                cell.GestureRecognizers.Add(tap);
                return cell;
            }),
            EmptyView = Theme.L("Aucun patient. Touche « Synchroniser » pour recevoir la base du PC.", 14, Theme.Muted)
        };

        var top = new Grid
        {
            Padding = new Thickness(12, 8),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            Children = { _status }
        };
        top.Add(_busy, 1, 0);

        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { _search }
        };
        ((Grid)Content).Add(top, 0, 1);
        ((Grid)Content).Add(_list, 0, 2);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Store.Patients.Count == 0 && Store.HasData) { try { Store.Load(); } catch (Exception ex) { _status.Text = "Base illisible : " + ex.Message; } }
        Refresh();
        if (Connectivity.Current.NetworkAccess == NetworkAccess.Internet && Preferences.Get("connected", false)) await SyncAsync(false);
    }

    private async Task SyncAsync(bool interactive)
    {
        if (_syncing) return;
        _syncing = true; _busy.IsVisible = _busy.IsRunning = true;
        try
        {
            var msg = await Drive.SyncAsync(interactive);
            Preferences.Set("connected", true);
            Store.Load();
            Refresh();
            _status.Text = msg;
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { _syncing = false; _busy.IsVisible = _busy.IsRunning = false; }
    }

    private void Refresh()
    {
        var q = Norm(_search.Text);
        var tokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = Store.Patients
            .Where(p => tokens.Length == 0 || tokens.All(t => Norm(p.Nom + " " + p.Prenom + " " + p.Id).Contains(t)))
            .Take(300)
            .Select(p => new Row(p))
            .ToList();
        _list.ItemsSource = rows;
        if (!_syncing)
        {
            var last = Preferences.Get("lastSync", "");
            _status.Text = Store.Patients.Count + " patients" + (last.Length > 0 ? " · synchronisé le " + last : "");
        }
    }

    private static string Norm(string? s)
    {
        var d = (s ?? "").Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    public class Row
    {
        public Patient P { get; }
        public Row(Patient p) { P = p; }
        public string Name => P.NomComplet;
        public string Sub => "n° " + P.Id + (P.Age is int a ? " · " + a + " ans" : "") +
                             (P.Derniere is DateTime d ? " · vu le " + d.ToString("dd/MM/yyyy") : "");
    }
}
