using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Honoraires : periode, filtre du lundi, totaux, graphique (especes, remboursement, visites), detail des actes
public class HonorairesPage : ContentPage
{
    private readonly VerticalStackLayout _root = new() { Padding = new Thickness(12, 10), Spacing = 8 };
    private int _unit = 1, _type, _shown = 100;
    private bool _monday, _empty, _unpaid, _visible;
    private DateTime _anchor = DateTime.Today, _from = DateTime.Today.AddDays(-30), _to = DateTime.Today;
    private string _q = "", _tip = "";

    public HonorairesPage()
    {
        Title = "Honoraires";
        Content = new ScrollView { Content = _root };
        Store.Changed += () => { if (_visible) Build(); };
    }

    protected override void OnAppearing() { base.OnAppearing(); _visible = true; Build(); }
    protected override void OnDisappearing() { base.OnDisappearing(); _visible = false; }

    private (DateTime From, DateTime To) Period() => _unit == 3 ? (_from <= _to ? (_from, _to) : (_to, _from)) : Fmt.Range(_anchor, _unit);

    private void Build()
    {
        _root.Children.Clear();
        _root.Add(Theme.Seg(new[] { "Semaine", "Mois", "Année", "Perso" }, _unit, i =>
        {
            if (i == 3 && _unit != 3) { var rr = Fmt.Range(_anchor, _unit); _from = rr.From; _to = rr.To; }
            else if (_unit == 3 && i != 3) _anchor = _from;
            _unit = i; _shown = 100; _tip = ""; Build();
        }));
        if (_unit == 3)
        {
            var f = Theme.Date(_from); var t = Theme.Date(_to);
            f.DateSelected += (_, _) => { _from = ((DateTime?)f.Date ?? _from).Date; _tip = ""; Build(); };
            t.DateSelected += (_, _) => { _to = ((DateTime?)t.Date ?? _to).Date; _tip = ""; Build(); };
            _root.Add(Theme.Cols(10, Theme.Field("DU", f), Theme.Field("AU", t)));
        }
        else _root.Add(VisitesPage.NavBar(Fmt.RangeLabel(_anchor, _unit), d => { _anchor = Fmt.Shift(_anchor, _unit, d); _shown = 100; _tip = ""; Build(); }, () => { _anchor = DateTime.Today; _tip = ""; Build(); }));
        var mon = Theme.Btn("Lundi", () => { _monday = !_monday; _shown = 100; _tip = ""; Build(); }, _monday ? Theme.Accent : null, _monday ? Theme.AccentDark : null, 13);
        mon.HorizontalOptions = LayoutOptions.Start;
        _root.Add(mon);

        var r = Period();
        bool Mon(Consultation c) => !_monday || c.Date.DayOfWeek == DayOfWeek.Monday;
        var per = Store.Consultations.Where(c => c.Date.Date >= r.From && c.Date.Date <= r.To && !Calc.HiddenInFees(c) && Mon(c)).ToList();
        int span = (int)(r.To - r.From).TotalDays + 1;
        var pr = _unit == 3 ? (r.From.AddDays(-span), r.From.AddDays(-1)) : Fmt.Range(Fmt.Shift(_anchor, _unit, -1), _unit);
        var prevTotal = Store.Consultations.Where(c => c.Date.Date >= pr.Item1 && c.Date.Date <= pr.Item2 && Mon(c)).Sum(c => c.Total);

        decimal total = 0, cT = 0, vT = 0, cE = 0, cR = 0, vE = 0, vR = 0; int cN = 0, vN = 0, sans = 0;
        foreach (var c in per)
        {
            decimal e = c.Especes ?? 0, rb = c.Remboursement ?? 0, fee = e + rb;
            total += fee; if (fee <= 0) sans++;
            if (c.Visite) { vN++; vT += fee; vE += e; vR += rb; } else { cN++; cT += fee; cE += e; cR += rb; }
        }
        var unpaid = per.Where(c => c.Visite && !c.Creditee && c.Total > 0).ToList();

        // Totaux
        var big = new VerticalStackLayout { Spacing = 2 };
        big.Add(Theme.L("RECETTES DE LA PÉRIODE", 11, Theme.Muted, true));
        big.Add(Theme.L(Fmt.Dt(total), 26, Theme.Text, true));
        if (prevTotal > 0)
        {
            var pct = (int)Math.Round((total - prevTotal) / prevTotal * 100);
            big.Add(Theme.L((pct >= 0 ? "▲ +" : "▼ ") + pct + " % par rapport à la période précédente", 12, pct >= 0 ? Theme.Accent : Theme.Error));
        }
        else if (total > 0) big.Add(Theme.L("Aucune recette sur la période précédente", 12, Theme.Muted));
        big.Add(Theme.L(Fmt.Plural(per.Count, "acte", "actes") + (sans > 0 ? " · " + sans + " sans montant" : "") + (_monday ? " · lundis uniquement" : ""), 12, Theme.Muted));
        _root.Add(Theme.Card(big));
        var visK = new VerticalStackLayout { Spacing = 2, Children = { Theme.L("VISITES (" + vN + ")", 11, Theme.Muted, true), Theme.L(Fmt.Money(vT), 18, Theme.Visit, true), Theme.L("Esp. " + Fmt.Money(vE) + " · Remb. " + Fmt.Money(vR), 11, Theme.Muted) } };
        if (unpaid.Count > 0)
        {
            var u = Theme.L("Non soldé : " + Fmt.Dt(unpaid.Sum(c => c.Total)) + " · " + Fmt.Plural(unpaid.Count, "visite", "visites"), 12, Theme.Warn, true);
            Theme.OnTap(u, () => { _unpaid = true; _type = 2; _empty = false; _shown = 100; Build(); });
            visK.Add(u);
        }
        else if (vN > 0) visK.Add(Theme.L("Tout est soldé", 12, Theme.Muted));
        _root.Add(Theme.Cols(8,
            Theme.Card(new VerticalStackLayout { Spacing = 2, Children = { Theme.L("CONSULTATIONS (" + cN + ")", 11, Theme.Muted, true), Theme.L(Fmt.Money(cT), 18, Theme.Accent, true), Theme.L("Esp. " + Fmt.Money(cE) + " · Remb. " + Fmt.Money(cR), 11, Theme.Muted) } }),
            Theme.Card(visK)));

        _root.Add(Chart(r, per));
        Detail(per);
    }

    // ---- graphique : une barre par jour, mois ou annee selon la periode
    private View Chart((DateTime From, DateTime To) r, List<Consultation> per)
    {
        int span = (int)(r.To - r.From).TotalDays + 1;
        char mode = _unit <= 1 ? 'j' : _unit == 2 ? 'm' : (span <= 45 ? 'j' : span <= 370 ? 'm' : 'a');
        var bins = new List<string>();
        if (mode == 'j') for (var d = r.From; d <= r.To && bins.Count < 400; d = d.AddDays(1)) bins.Add(d.ToString("yyyy-MM-dd"));
        else if (mode == 'm') for (var d = new DateTime(r.From.Year, r.From.Month, 1); d <= r.To && bins.Count < 400; d = d.AddMonths(1)) bins.Add(d.ToString("yyyy-MM"));
        else for (int y = r.From.Year; y <= r.To.Year; y++) bins.Add(y.ToString());
        var groups = bins.ToDictionary(k => k, k => new Bin { Key = k });
        foreach (var c in per)
        {
            var k = mode == 'j' ? c.Date.ToString("yyyy-MM-dd") : mode == 'm' ? c.Date.ToString("yyyy-MM") : c.Date.Year.ToString();
            if (!groups.TryGetValue(k, out var g)) continue;
            g.N++;
            if (c.Visite) { g.Vis += c.Total; g.VN++; } else { g.Esp += c.Especes ?? 0; g.Remb += c.Remboursement ?? 0; }
        }
        var list = bins.Select(k => groups[k]).ToList();
        string LongLabel(string k) => mode == 'j' ? Fmt.Cap(DateTime.Parse(k).ToString("dddd d MMMM yyyy", Fmt.Fr)) : mode == 'm' ? Fmt.MonthLabel(DateTime.Parse(k + "-01")) : k;
        string ShortLabel(string k) => mode == 'j' ? k.Substring(8) + "/" + k.Substring(5, 2) : mode == 'm' ? new DateTime(int.Parse(k[..4]), int.Parse(k.Substring(5, 2)), 1).ToString("MMM yy", Fmt.Fr) : k;

        int n = list.Count;
        float gap = n <= 12 ? 8 : 4, bw = n <= 12 ? 26 : n <= 31 ? 18 : 10;
        var drawable = new BarChart { Bins = list, Gap = gap, BarWidth = bw, Short = ShortLabel, Selected = _tip };
        var gv = new GraphicsView { Drawable = drawable, HeightRequest = 200, WidthRequest = Math.Max(320, n * (bw + gap) + 16) };
        var tip = new VerticalStackLayout { Spacing = 2 };
        void ShowTip()
        {
            tip.Children.Clear();
            var g = list.FirstOrDefault(b => b.Key == _tip);
            if (g == null) { tip.Add(Theme.L("Touche une barre pour voir le détail.", 12, Theme.Muted)); return; }
            tip.Add(Theme.L(LongLabel(g.Key), 14, Theme.Text, true));
            if (g.N == 0) { tip.Add(Theme.L("Aucun acte", 12, Theme.Muted)); return; }
            tip.Add(Theme.L("Espèces : " + Fmt.Dt(g.Esp), 13, Theme.Esp));
            tip.Add(Theme.L("Remboursement : " + Fmt.Dt(g.Remb), 13, Theme.Remb));
            tip.Add(Theme.L("Visites" + (g.VN > 0 ? " (" + g.VN + ")" : "") + " : " + Fmt.Dt(g.Vis), 13, Theme.Visit));
            tip.Add(Theme.L("Total : " + Fmt.Dt(g.Esp + g.Remb + g.Vis) + " · " + Fmt.Plural(g.N, "acte", "actes"), 13, Theme.Text, true));
        }
        gv.StartInteraction += (_, e) =>
        {
            if (e.Touches.Length == 0) return;
            int i = (int)((e.Touches[0].X - 6 + gap / 2) / (bw + gap));
            if (i < 0 || i >= n) return;
            _tip = _tip == list[i].Key ? "" : list[i].Key;
            drawable.Selected = _tip;
            gv.Invalidate();
            ShowTip();
        };
        ShowTip();
        var scroll = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = gv, HorizontalScrollBarVisibility = ScrollBarVisibility.Never };
        int lastIdx = list.FindLastIndex(b => b.Esp + b.Remb + b.Vis > 0);
        if (lastIdx > 0) scroll.Loaded += async (_, _) => { try { await scroll.ScrollToAsync(Math.Max(0, 6 + lastIdx * (bw + gap) - 200), 0, false); } catch { } };
        var legend = new HorizontalStackLayout { Spacing = 14, Children = { Theme.L("■ Espèces", 12, Theme.Esp), Theme.L("■ Remboursement", 12, Theme.Remb), Theme.L("■ Visites", 12, Theme.Visit) } };
        return Theme.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children = { Theme.L("Recettes par " + (mode == 'j' ? "jour" : mode == 'm' ? "mois" : "année"), 14, Theme.Text, true), scroll, legend, tip }
        });
    }

    public sealed class Bin { public string Key = ""; public decimal Esp, Remb, Vis; public int N, VN; }

    private sealed class BarChart : IDrawable
    {
        public List<Bin> Bins = new();
        public float Gap, BarWidth;
        public Func<string, string> Short = k => k;
        public string Selected = "";

        public void Draw(ICanvas canvas, RectF rect)
        {
            float H = rect.Height - 26;
            decimal max = Bins.Count == 0 ? 0 : Bins.Max(b => b.Esp + b.Remb + b.Vis);
            int n = Bins.Count;
            int step = Math.Max(1, (int)Math.Ceiling(34 / (BarWidth + Gap)));
            canvas.FontSize = 10;
            canvas.FontColor = Theme.Muted;
            if (max <= 0) { canvas.DrawString("Aucune recette sur cette période", 0, H / 2 - 10, rect.Width, 20, Microsoft.Maui.Graphics.HorizontalAlignment.Center, Microsoft.Maui.Graphics.VerticalAlignment.Center); }
            for (int i = 0; i < n; i++)
            {
                var b = Bins[i];
                float x = 6 + i * (BarWidth + Gap), y = H;
                if (b.Key == Selected) { canvas.FillColor = Colors.White.WithAlpha(0.08f); canvas.FillRoundedRectangle(x - Gap / 2, 0, BarWidth + Gap, H + 4, 4); }
                if (max > 0)
                    foreach (var (val, col) in new[] { (b.Esp, Theme.Esp), (b.Remb, Theme.Remb), (b.Vis, Theme.Visit) })
                    {
                        float hh = (float)(val / max) * (H - 18);
                        if (hh <= 0) continue;
                        y -= hh;
                        canvas.FillColor = col;
                        canvas.FillRoundedRectangle(x, y, BarWidth, hh, 3);
                    }
                if (i % step == 0)
                    canvas.DrawString(Short(b.Key), x - 14, H + 6, BarWidth + 28, 16, Microsoft.Maui.Graphics.HorizontalAlignment.Center, Microsoft.Maui.Graphics.VerticalAlignment.Top);
            }
        }
    }

    // ---- detail des actes
    private void Detail(List<Consultation> per)
    {
        var tokens = PatientsPage.Norm(_q).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = per.Where(c =>
        {
            if (_type == 1 && c.Visite) return false;
            if (_type == 2 && !c.Visite) return false;
            if (_empty && c.Total > 0) return false;
            if (_unpaid && !(c.Visite && !c.Creditee && c.Total > 0)) return false;
            if (tokens.Length > 0) { var nm = PatientsPage.Norm(Store.PatientName(c.PatientId)); if (!tokens.All(t => nm.Contains(t))) return false; }
            return true;
        }).OrderByDescending(c => c.Date).ToList();

        _root.Add(Theme.L(_unpaid ? "Visites non soldées" : _empty ? "Actes sans montant" : "Détail des actes", 17, Theme.Text, true));
        _root.Add(Theme.L(Fmt.Plural(rows.Count, "acte", "actes") + (rows.Count > 0 ? " · " + Fmt.Dt(rows.Sum(c => c.Total)) : ""), 13, Theme.Muted));
        _root.Add(Theme.Seg(new[] { "Tout", "Consult.", "Visites" }, _type, i => { _type = i; _shown = 100; Build(); }));
        _root.Add(Theme.Cols(6,
            Theme.Btn("Sans montant", () => { _empty = !_empty; _shown = 100; Build(); }, _empty ? Theme.Accent : null, _empty ? Theme.AccentDark : null, 12),
            Theme.Btn("Non soldées", () => { _unpaid = !_unpaid; if (_unpaid) { _type = 2; _empty = false; } _shown = 100; Build(); }, _unpaid ? Theme.Warn : null, _unpaid ? Theme.AccentDark : null, 12)));
        var search = new SearchBar { Text = _q, Placeholder = "Rechercher un patient", BackgroundColor = Theme.Input, TextColor = Theme.Text, PlaceholderColor = Theme.Muted };
        search.SearchButtonPressed += (_, _) => { _q = search.Text ?? ""; _shown = 100; Build(); };
        search.TextChanged += (_, e) => { if (string.IsNullOrEmpty(e.NewTextValue) && _q.Length > 0) { _q = ""; Build(); } };
        _root.Add(search);
        if (rows.Count == 0)
        {
            _root.Add(Theme.L(_unpaid ? "Aucune visite non soldée sur cette période." : _empty ? "Aucun acte sans montant sur cette période." : "Aucun acte sur cette période.", 14, Theme.Muted));
            return;
        }
        var six = Calc.StayIndex();
        var stayRows = new Dictionary<string, int>();
        foreach (var c in rows) if (c.Visite && six.TryGetValue(c.Id, out var sy)) stayRows[sy.Key] = stayRows.GetValueOrDefault(sy.Key) + 1;
        DateTime? curDay = null;
        int shown = 0;
        foreach (var c in rows)
        {
            if (shown >= _shown) break;
            if (curDay != c.Date.Date)
            {
                curDay = c.Date.Date;
                var day = rows.Where(x => x.Date.Date == c.Date.Date).ToList();
                _root.Add(Theme.Group(Fmt.DayLabel(c.Date) + " · " + Fmt.Plural(day.Count, "acte", "actes") + " · " + Fmt.Dt(day.Sum(x => x.Total))));
            }
            _root.Add(Row(c, six, stayRows));
            shown++;
        }
        if (shown < rows.Count) _root.Add(Theme.Btn("Afficher plus (" + (rows.Count - shown) + " restants)", () => { _shown += 100; Build(); }));
    }

    private View Row(Consultation c, Dictionary<int, Stay> six, Dictionary<string, int> stayRows)
    {
        var g = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        g.Add(Theme.L(c.Date.ToString("HH:mm"), 13, Theme.Muted), 0, 0);
        var mid = new VerticalStackLayout { Spacing = 2, Children = { Theme.L(Store.PatientName(c.PatientId), 15, Theme.Text, true) } };
        var sub = new List<string>();
        if (c.Visite) sub.Add(c.Lieu.Length > 0 ? "Visite · " + c.Lieu : "Visite");
        if (c.ADistance) sub.Add("À distance");
        if (c.Controle) sub.Add("Contrôle");
        if (c.Actes.Length > 0) sub.Add(c.Actes);
        if (sub.Count > 0) mid.Add(Theme.L(string.Join(" · ", sub), 12, Theme.Muted));
        Stay? sy = c.Visite && six.TryGetValue(c.Id, out var s0) ? s0 : null;
        if (sy != null && stayRows.GetValueOrDefault(sy.Key) >= 2) mid.Add(Theme.L("Hospitalisation : " + Fmt.Dt(sy.Total) + " · " + Fmt.Plural(sy.Visits.Count, "visite", "visites"), 12, Theme.Visit));
        g.Add(mid, 1, 0);
        var right = new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.End };
        if (c.Total > 0)
        {
            var amt = Theme.L(Fmt.Dt(c.Total), 14, c.Visite ? (c.Creditee ? Theme.VisitSoft : Theme.Visit) : Theme.Accent, true);
            amt.HorizontalTextAlignment = TextAlignment.End;
            right.Add(amt);
            var parts = new List<string>();
            if ((c.Especes ?? 0) != 0) parts.Add("Esp. " + Fmt.Money(c.Especes!.Value));
            if ((c.Remboursement ?? 0) != 0) parts.Add("Remb. " + Fmt.Money(c.Remboursement!.Value));
            var pl = Theme.L(string.Join(" · ", parts), 11, Theme.Muted); pl.HorizontalTextAlignment = TextAlignment.End;
            right.Add(pl);
            if (c.Visite)
            {
                var visits = sy != null ? sy.Visits : new List<Consultation> { c };
                var paid = Theme.L(c.Creditee ? "Soldée" : "Non soldée", 12, c.Creditee ? Theme.Muted : Theme.Warn, true);
                paid.TextDecorations = TextDecorations.Underline; paid.HorizontalTextAlignment = TextAlignment.End;
                Theme.OnTap(paid, () => { var nv = !visits.All(v => v.Creditee); Store.SetCreditee(visits, nv); Native.Toast(nv ? "Soldée" : "Non soldée"); });
                right.Add(paid);
            }
        }
        else right.Add(Theme.L("Sans montant", 13, Theme.Error, true));
        g.Add(right, 2, 0);
        var stroke = c.Visite ? (c.Creditee ? Theme.VisitSoft : Theme.Visit) : Theme.Border;
        var card = Theme.Card(g, stroke.WithAlpha(c.Visite ? 0.6f : 1f));
        Theme.OnTap(card, async () => await Navigation.PushAsync(new ConsultationEditPage(c, c.PatientId, c.Visite, null)));
        return card;
    }
}
