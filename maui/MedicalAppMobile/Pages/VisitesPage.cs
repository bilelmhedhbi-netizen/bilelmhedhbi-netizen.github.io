using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Visites, hospitalisations et calendrier des visites
public class VisitesPage : ContentPage
{
    private readonly VerticalStackLayout _root = new() { Padding = new Thickness(12, 10), Spacing = 8 };
    private int _mode, _unit = 1;
    private bool _asc = true;
    private DateTime _anchor = DateTime.Today, _sel = DateTime.Today;
    private bool _visible;

    public VisitesPage()
    {
        Title = "Visites";
        ToolbarItems.Add(new ToolbarItem("+ Visite", null, async () => await Navigation.PushAsync(new PickPatientPage(_mode == 2 ? _sel : DateTime.Today))));
        Content = new ScrollView { Content = _root };
        Store.Changed += () => { if (_visible) Build(); };
    }

    protected override void OnAppearing() { base.OnAppearing(); _visible = true; Build(); }
    protected override void OnDisappearing() { base.OnDisappearing(); _visible = false; }

    private void Build()
    {
        _root.Children.Clear();
        _root.Add(Theme.Seg(new[] { "Visites", "Hospitalisations", "Calendrier" }, _mode, i => { _mode = i; Build(); }, Theme.Visit));
        if (_mode == 2) { Calendar(); return; }
        _root.Add(Theme.Seg(new[] { "Semaine", "Mois", "Année", "Tout" }, _unit, i => { _unit = i; Build(); }));
        if (_unit < 3) _root.Add(NavBar(Fmt.RangeLabel(_anchor, _unit), d => { _anchor = Fmt.Shift(_anchor, _unit, d); Build(); }, () => { _anchor = DateTime.Today; Build(); }));
        var r = Fmt.Range(_anchor, _unit);
        var sortBtn = Theme.Btn(_asc ? "↑ Anciennes d'abord" : "↓ Récentes d'abord", () => { _asc = !_asc; Build(); }, null, null, 12);
        var summary = Theme.L("", 13, Theme.Muted);
        summary.VerticalOptions = LayoutOptions.Center;
        var line = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        line.Add(summary, 0, 0); line.Add(sortBtn, 1, 0);
        _root.Add(line);

        if (_mode == 0)
        {
            var rows = Store.Consultations.Where(c => c.Visite && c.Date.Date >= r.From && c.Date.Date <= r.To).OrderBy(c => c.Date).ToList();
            if (!_asc) rows.Reverse();
            summary.Text = Fmt.Plural(rows.Count, "visite", "visites") + " · " + Fmt.Plural(rows.Select(c => c.PatientId).Distinct().Count(), "patient", "patients") + " · " + Fmt.Dt(rows.Sum(c => c.Total));
            string Gk(Consultation c) => _unit == 0 ? c.Date.ToString("yyyy-MM-dd") : _unit == 1 ? Fmt.Monday(c.Date).ToString("yyyy-MM-dd") : c.Date.ToString("yyyy-MM");
            string Gl(Consultation c) => _unit == 0 ? Fmt.DayLabel(c.Date) : _unit == 1 ? "Semaine du " + Fmt.Monday(c.Date).ToString("d MMM", Fmt.Fr) : Fmt.MonthLabel(c.Date);
            string? cur = null;
            foreach (var c in rows)
            {
                var k = Gk(c);
                if (k != cur)
                {
                    cur = k;
                    var grp = rows.Where(x => Gk(x) == k).ToList();
                    var gt = grp.Sum(x => x.Total);
                    _root.Add(Theme.Group(Gl(c) + " · " + Fmt.Plural(grp.Count, "visite", "visites") + (gt > 0 ? " · " + Fmt.Dt(gt) : "")));
                }
                _root.Add(VisitRow(c));
            }
            if (rows.Count == 0) _root.Add(Theme.L("Aucune visite sur cette période.", 14, Theme.Muted));
        }
        else
        {
            var stays = Calc.Stays().Where(s => s.End >= r.From && s.Start <= r.To).OrderBy(s => s.Start).ToList();
            if (!_asc) stays.Reverse();
            int on = stays.Count(s => s.Ongoing);
            summary.Text = Fmt.Plural(stays.Count, "hospitalisation", "hospitalisations") + (on > 0 ? " · " + on + " en cours" : "") + " · " + Fmt.Dt(stays.Sum(s => s.Total));
            string? cur = null;
            foreach (var s in stays)
            {
                if (_unit >= 2) { var k = s.Start.ToString("yyyy-MM"); if (k != cur) { cur = k; _root.Add(Theme.Group(Fmt.MonthLabel(s.Start))); } }
                _root.Add(StayCard(s));
            }
            if (stays.Count == 0) _root.Add(Theme.L("Aucune hospitalisation sur cette période.", 14, Theme.Muted));
        }
    }

    public static View NavBar(string label, Action<int> shift, Action today)
    {
        var g = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }
        };
        var lab = Theme.L(label, 15, Theme.Text, true);
        lab.HorizontalTextAlignment = TextAlignment.Center; lab.VerticalOptions = LayoutOptions.Center;
        g.Add(Theme.Btn("‹", () => shift(-1)), 0, 0);
        g.Add(lab, 1, 0);
        g.Add(Theme.Btn("›", () => shift(1)), 2, 0);
        g.Add(Theme.Btn("Auj.", today, null, null, 12), 3, 0);
        return g;
    }

    private View VisitRow(Consultation c)
    {
        var g = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        g.Add(Theme.L(c.Date.ToString("HH:mm"), 13, Theme.Muted), 0, 0);
        var mid = new VerticalStackLayout { Spacing = 2, Children = { Theme.L(Store.PatientName(c.PatientId), 15, Theme.Text, true) } };
        if (c.Lieu.Length > 0) mid.Add(Theme.L(c.Lieu, 12, Theme.Muted));
        g.Add(mid, 1, 0);
        if (c.Total > 0) g.Add(Theme.L(Fmt.Dt(c.Total), 14, c.Creditee ? Theme.VisitSoft : Theme.Visit, true), 2, 0);
        var card = Theme.Card(g);
        Theme.OnTap(card, async () => await Navigation.PushAsync(new ConsultationEditPage(c, c.PatientId, true, null)));
        return card;
    }

    private View StayCard(Stay s)
    {
        var v = new VerticalStackLayout { Spacing = 4 };
        var top = new Grid { ColumnSpacing = 6, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) } };
        top.Add(Theme.L(Store.PatientName(s.Pid), 15, Theme.Text, true), 0, 0);
        if (s.Ongoing) top.Add(Theme.Pill("En cours", Theme.Accent), 1, 0);
        top.Add(PatientPage.CredPill(s), 2, 0);
        v.Add(top);
        var lieu = string.Join(" · ", new[] { s.Clinique, s.Chambre.Length > 0 ? "ch. " + s.Chambre : "" }.Where(x => x.Length > 0));
        if (lieu.Length > 0) v.Add(Theme.L(lieu, 13, Theme.Muted));
        v.Add(Theme.L("du " + Fmt.Day(s.Start) + " au " + Fmt.Day(s.End) + " · " + Fmt.Plural(s.Days, "jour", "jours") + " · " + Fmt.Plural(s.Visits.Count, "visite", "visites") +
                      (s.Total > 0 ? " · Total : " + Fmt.Dt(s.Total) : ""), 13, Theme.Muted));
        var card = Theme.Card(v, Theme.Visit.WithAlpha(0.4f));
        Theme.OnTap(card, async () => { var p = Store.FindPatient(s.Pid); if (p != null) await Navigation.PushAsync(new PatientPage(p)); });
        return card;
    }

    private void Calendar()
    {
        _root.Add(NavBar(Fmt.MonthLabel(_anchor), d => { _anchor = Fmt.Shift(_anchor, 1, d); _sel = new DateTime(_anchor.Year, _anchor.Month, 1); Build(); },
            () => { _anchor = _sel = DateTime.Today; Build(); }));
        var first = new DateTime(_anchor.Year, _anchor.Month, 1);
        var start = Fmt.Monday(first);
        var cnt = Store.Consultations.Where(c => c.Visite).GroupBy(c => c.Date.Date).ToDictionary(g => g.Key, g => g.Count());
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var names = new[] { "L", "M", "M", "J", "V", "S", "D" };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 7; i++) { var h = Theme.L(names[i], 12, Theme.Muted, true); h.HorizontalTextAlignment = TextAlignment.Center; grid.Add(h, i, 0); }
        int weeks = (int)Math.Ceiling(((first - start).TotalDays + DateTime.DaysInMonth(first.Year, first.Month)) / 7.0);
        for (int w = 0; w < weeks; w++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int k = 0; k < 7; k++)
            {
                var d = start.AddDays(w * 7 + k);
                int n = cnt.TryGetValue(d, out var x) ? x : 0;
                bool inM = d.Month == first.Month, sel = d == _sel, today = d == DateTime.Today;
                var cell = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(0, 6) };
                var num = Theme.L(d.Day.ToString(), 14, inM ? Theme.Text : Theme.Muted, today);
                num.HorizontalTextAlignment = TextAlignment.Center;
                cell.Add(num);
                var dot = Theme.L(n > 0 ? n.ToString() : " ", 11, Theme.Visit, true);
                dot.HorizontalTextAlignment = TextAlignment.Center;
                cell.Add(dot);
                var b = new Border
                {
                    Content = cell, BackgroundColor = sel ? Theme.Selected : Theme.Surface, Stroke = today ? Theme.Accent : Theme.Border, StrokeThickness = 1,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 }, Opacity = inM ? 1 : 0.5
                };
                var dd = d;
                Theme.OnTap(b, () => { _sel = dd; Build(); });
                grid.Add(b, k, w + 1);
            }
        }
        _root.Add(grid);
        var rows = Store.Consultations.Where(c => c.Visite && c.Date.Date == _sel).OrderBy(c => c.Date).ToList();
        _root.Add(Theme.Group(Fmt.DayLabel(_sel) + " · " + Fmt.Plural(rows.Count, "visite", "visites") + (rows.Sum(c => c.Total) > 0 ? " · " + Fmt.Dt(rows.Sum(c => c.Total)) : "")));
        _root.Add(Theme.Btn("+ Ajouter une visite ce jour", async () => await Navigation.PushAsync(new PickPatientPage(_sel)), Theme.Visit, Theme.AccentDark));
        foreach (var c in rows) _root.Add(VisitRow(c));
        var cov = Calc.Stays().Where(s => s.Start <= _sel && _sel <= s.End).ToList();
        if (cov.Count > 0)
        {
            _root.Add(Theme.Group("Hospitalisés ce jour (" + cov.Count + ")"));
            foreach (var s in cov) _root.Add(StayCard(s));
        }
    }
}
