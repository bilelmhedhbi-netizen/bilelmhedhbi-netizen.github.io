using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Dossier patient : en-tete, actions (consultation, visite, documents), consultations et visites, documents
public class PatientPage : ContentPage
{
    private Patient _p;
    private readonly VerticalStackLayout _root = new() { Padding = new Thickness(14, 12), Spacing = 12 };
    private bool _docs;
    private static bool _asc;

    public PatientPage(Patient p)
    {
        _p = p;
        Title = p.NomComplet;
        ToolbarItems.Add(new ToolbarItem("Modifier", null, async () => await Navigation.PushAsync(new PatientEditPage(_p))));
        Content = new ScrollView { Content = _root };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Store.Changed += OnChanged;
        OnChanged();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Store.Changed -= OnChanged;
    }

    private void OnChanged()
    {
        var p = Store.FindPatient(_p.Id);
        if (p == null) { if (Navigation.NavigationStack.LastOrDefault() == this) _ = Navigation.PopAsync(); return; }   // patient supprime
        _p = p;
        Title = p.NomComplet;
        Build();
    }

    private void Build()
    {
        _root.Children.Clear();
        _root.Add(Header());
        _root.Add(Actions());
        var cons = Store.Consultations.Where(c => c.PatientId == _p.Id).ToList();
        var docs = Store.Documents.Where(d => d.PatientId == _p.Id).OrderByDescending(d => d.Date).ToList();
        _root.Add(Theme.Seg(new[] { "Consultations (" + cons.Count + ")", "Documents (" + docs.Count + ")" }, _docs ? 1 : 0, i => { _docs = i == 1; Build(); }));
        if (_docs) FillDocs(docs); else FillCons(cons);
    }

    private View Header()
    {
        var v = new VerticalStackLayout { Spacing = 8 };
        v.Add(new HorizontalStackLayout { Spacing = 8, Children = { Theme.L(_p.NomAffiche, 22, Theme.Text, true), Theme.L(_p.PrenomAffiche, 22, Theme.Accent) } });
        var info = new List<string>();
        if (_p.Sexe == "F") info.Add("Femme"); else if (_p.Sexe == "M") info.Add("Homme");
        if (_p.Age is int a) info.Add(a + " ans");
        if (_p.DateNaissance is DateTime dn) info.Add("né(e) le " + Fmt.Day(dn));
        if (!string.IsNullOrWhiteSpace(_p.Origine)) info.Add("Origine : " + _p.Origine!.Trim());
        info.Add("Dossier n° " + _p.Id);
        v.Add(Theme.L(string.Join(" · ", info), 14, Theme.Muted));
        if (!string.IsNullOrWhiteSpace(_p.Telephone))
        {
            var tel = _p.Telephone!.Trim();
            var b = Theme.Btn("Appeler " + tel, () => { try { PhoneDialer.Default.Open(tel); } catch { } });
            b.HorizontalOptions = LayoutOptions.Start;
            v.Add(b);
        }

        var tiles = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10 };
        if (_p.Creatinine is double cr)
            tiles.Add(Tile("CRÉATININE", Fmt.Num(cr) + " µmol/L", Fmt.Num(Math.Round(cr / 8.84, 1)) + " mg/L", Theme.Text), 0, 0);
        var dfg = Renal.CkdEpi2021(_p.Creatinine, _p.Age, _p.Sexe);
        if (dfg is double g)
            tiles.Add(Tile("DFG · CKD-EPI 2021", Math.Round(g) + " mL/min", "Stade " + Renal.Stage(g), g < 60 ? Theme.Warn : Theme.Accent), 1, 0);
        if (tiles.Children.Count > 0) v.Add(tiles);
        if (dfg != null)
            v.Add(Theme.L("DFG = 142 × min(Scr/κ ; 1)^α × max(Scr/κ ; 1)^−1,200 × 0,9938^âge × 1,012 (si femme), en mL/min/1,73 m². Scr en mg/dL (µmol/L ÷ 88,4) ; κ = 0,7 (F) ou 0,9 (H) ; α = −0,241 (F) ou −0,302 (H).", 11, Theme.Muted));

        if (!string.IsNullOrWhiteSpace(_p.Antecedents))
            v.Add(Theme.Card(new VerticalStackLayout { Spacing = 4, Children = { Theme.L("ANTÉCÉDENTS", 11, Theme.Muted, true), Theme.L(_p.Antecedents!.Trim(), 14) } }));
        return v;
    }

    private static View Tile(string title, string value, string sub, Color color) => Theme.Card(new VerticalStackLayout
    {
        Spacing = 2,
        Children = { Theme.L(title, 11, Theme.Muted, true), Theme.L(value, 18, color, true), Theme.L(sub, 12, Theme.Muted) }
    });

    private View Actions()
    {
        var v = new VerticalStackLayout { Spacing = 8 };
        v.Add(Theme.Cols(8,
            Theme.Primary("+ Consultation", () => Go(new ConsultationEditPage(null, _p.Id, false, null))),
            Theme.Btn("+ Visite", () => Go(new ConsultationEditPage(null, _p.Id, true, null)), Theme.Visit, Theme.AccentDark)));
        View Col(string caption, params (string Text, int Type)[] items)
        {
            var s = new VerticalStackLayout { Spacing = 6 };
            s.Add(Theme.L(caption, 11, Theme.Muted, true));
            foreach (var (t, ty) in items) { var b = Theme.Btn(t, () => Go(new DocumentEditPage(null, _p.Id, ty)), null, null, 12); b.Padding = new Thickness(4, 6); s.Add(b); }
            return s;
        }
        v.Add(Theme.Cols(8,
            Col("PRESCRIPTIONS", ("+ Ordonnance", 0), ("+ Bilan", 4)),
            Col("EXAMENS", ("+ Échographie", 2), ("+ Profil tens.", 5)),
            Col("COURRIERS", ("+ Lettre", 1), ("+ Lettre hosp.", 3))));
        return v;
    }

    private async void Go(Page page) => await Navigation.PushAsync(page);

    private void FillCons(List<Consultation> cons)
    {
        if (cons.Count == 0) { _root.Add(Theme.L("Aucune consultation.", 14, Theme.Muted)); return; }
        cons = (_asc ? cons.OrderBy(c => c.Date) : cons.OrderByDescending(c => c.Date)).ToList();
        if (cons.Count > 1)
        {
            var sb = Theme.Btn(_asc ? "↑ Plus ancien d'abord" : "↓ Plus récent d'abord", () => { _asc = !_asc; Build(); }, null, null, 12);
            sb.HorizontalOptions = LayoutOptions.End;
            _root.Add(sb);
        }
        var six = Calc.StayIndex();
        var shownStay = new HashSet<string>();
        var docsByDay = Store.Documents.Where(d => d.PatientId == _p.Id && d.Type != 5).GroupBy(d => d.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
        var shownDocDays = new HashSet<DateTime>();
        foreach (var c in cons)
        {
            if (c.Visite && six.TryGetValue(c.Id, out var sy) && shownStay.Add(sy.Key)) _root.Add(StayBanner(sy));
            var v = new VerticalStackLayout { Spacing = 6 };
            var head = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
            var date = Theme.L(Fmt.DayTime(c.Date), 15, c.Visite ? Theme.Visit : Theme.Accent, true);
            date.Margin = new Thickness(0, 0, 8, 4);
            head.Add(date);
            if (c.Visite) head.Add(Spaced(Theme.Chip("Visite", Theme.Visit)));
            if (c.ADistance) head.Add(Spaced(Theme.Chip("À distance", Theme.Distance)));
            if (c.Controle) head.Add(Spaced(Theme.Chip("Contrôle", Theme.Ctrl)));
            v.Add(head);
            if (c.Visite && c.Lieu.Length > 0) v.Add(Theme.L(c.Lieu, 13, Theme.Muted));
            if (c.Notes.Length > 0) v.Add(Theme.L(c.Notes, 15));
            var meta = new List<string>();
            if (c.Actes.Length > 0) meta.Add(c.Actes);
            if (c.Especes is decimal e && e != 0) meta.Add("Esp. " + Fmt.Money(e));
            if (c.Remboursement is decimal r && r != 0) meta.Add("Remb. " + Fmt.Money(r));
            if (c.Visite && c.Total > 0) meta.Add(c.Creditee ? "soldée" : "non soldée");
            if (meta.Count > 0) v.Add(Theme.L(string.Join(" · ", meta), 13, Theme.Muted));
            if (docsByDay.TryGetValue(c.Date.Date, out var dd) && shownDocDays.Add(c.Date.Date))
                foreach (var d in dd) v.Add(DocCard(d, false));
            var card = Theme.Card(v, c.Visite ? Theme.Visit.WithAlpha(0.5f) : null);
            var cc = c;
            Theme.OnTap(card, () => Go(new ConsultationEditPage(cc, _p.Id, cc.Visite, null)));
            _root.Add(card);
        }
    }

    private static View Spaced(View v) { v.Margin = new Thickness(0, 0, 6, 4); return v; }

    private View StayBanner(Stay s)
    {
        var top = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        top.Add(Theme.L("Hospitalisation" + (s.Clinique.Length > 0 ? " · " + s.Clinique : ""), 14, Theme.Visit, true), 0, 0);
        top.Add(CredPill(s), 1, 0);
        var when = s.Start == s.End ? "le " + Fmt.Day(s.Start) : "du " + Fmt.Day(s.Start) + " au " + Fmt.Day(s.End);
        var sub = when + " · " + Fmt.Plural(s.Visits.Count, "visite", "visites") + (s.Visits.Count >= 2 && s.Total > 0 ? " · Honoraires : " + Fmt.Dt(s.Total) : "");
        return new Border
        {
            Content = new VerticalStackLayout { Spacing = 4, Children = { top, Theme.L(sub, 13, Theme.Muted) } },
            BackgroundColor = Theme.Visit.WithAlpha(0.12f), Stroke = Theme.Visit, StrokeThickness = 1, Padding = new Thickness(12, 8),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }
        };
    }

    public static View CredPill(Stay s) => Theme.Pill(s.Creditee ? "✓ Créditée" : "Non créditée", s.Creditee ? Theme.Accent : Theme.Warn,
        () => { var nv = !s.Creditee; Store.SetCreditee(s.Visits, nv); Native.Toast(nv ? "Hospitalisation créditée" : "Hospitalisation non créditée"); }, s.Creditee);

    private void FillDocs(List<Document> docs)
    {
        if (docs.Count == 0) { _root.Add(Theme.L("Aucun document.", 14, Theme.Muted)); return; }
        foreach (var d in docs)
        {
            var card = DocCard(d, true);
            var dd = d;
            Theme.OnTap(card, () => Go(new DocumentEditPage(dd, _p.Id, dd.Type)));
            _root.Add(card);
        }
    }

    // Apercu : bilans et ordonnances en entier, autres documents : 3 premieres et 3 dernieres lignes
    private View DocCard(Document d, bool full)
    {
        var text = d.Contenu;
        if (!full && d.Type != 0 && d.Type != 4)
        {
            var lines = text.Split('\n').Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count > 6) text = string.Join("\n", lines.Take(3)) + "\n…\n" + string.Join("\n", lines.Skip(lines.Count - 3));
        }
        var v = new VerticalStackLayout { Spacing = 4 };
        v.Add(Theme.L(d.TypeLabel.ToUpper(Fmt.Fr) + (full ? " · " + Fmt.Day(d.Date) : "") + (d.CachetCode != null ? " · " + d.CachetCode : ""), 11, Theme.Muted, true));
        if (full && d.Titre.Length > 0 && d.Titre != d.TypeLabel) v.Add(Theme.L(d.Titre, 14, Theme.Text, true));
        if (text.Length > 0) v.Add(Theme.L(text, 14));
        var b = new Border
        {
            Content = v, BackgroundColor = Theme.Input, Stroke = Theme.Border, StrokeThickness = 1, Padding = new Thickness(10, 8),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 }
        };
        return b;
    }
}
