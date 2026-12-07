using System.Globalization;
using MedicalAppMobile.Services;

namespace MedicalAppMobile.Pages;

// Dossier patient (lecture) : en-tete, consultations et visites (plus recentes d'abord), documents
public class PatientPage : ContentPage
{
    private readonly Patient _p;
    private readonly VerticalStackLayout _body = new() { Spacing = 10 };
    private bool _docs;
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public PatientPage(Patient p)
    {
        _p = p;
        Title = p.NomComplet;
        var root = new VerticalStackLayout { Padding = new Thickness(14, 12), Spacing = 14 };
        root.Add(Header());
        root.Add(Tabs());
        root.Add(_body);
        Content = new ScrollView { Content = root };
        Fill();
    }

    private View Header()
    {
        var v = new VerticalStackLayout { Spacing = 8 };
        v.Add(new HorizontalStackLayout
        {
            Spacing = 8,
            Children = { Theme.L(_p.NomAffiche, 22, Theme.Text, true), Theme.L(_p.PrenomAffiche, 22, Theme.Accent) }
        });
        var info = new List<string>();
        if (_p.Sexe == "F") info.Add("Femme"); else if (_p.Sexe == "M") info.Add("Homme");
        if (_p.Age is int a) info.Add(a + " ans");
        if (!string.IsNullOrWhiteSpace(_p.Origine)) info.Add("Origine : " + _p.Origine!.Trim());
        info.Add("Dossier n° " + _p.Id);
        v.Add(Theme.L(string.Join(" · ", info), 14, Theme.Muted));
        if (!string.IsNullOrWhiteSpace(_p.Telephone)) v.Add(Phone(_p.Telephone!.Trim()));

        var tiles = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 10 };
        if (_p.Creatinine is double cr)
            tiles.Add(Tile("CRÉATININE", cr.ToString("0.#", Fr) + " µmol/L", (cr / 8.84).ToString("0.#", Fr) + " mg/L", Theme.Text), 0, 0);
        var dfg = Renal.CkdEpi2021(_p.Creatinine, _p.Age, _p.Sexe);
        if (dfg is double g)
            tiles.Add(Tile("DFG · CKD-EPI 2021", Math.Round(g) + " mL/min", "Stade " + Renal.Stage(g), g < 60 ? Theme.Warn : Theme.Accent), 1, 0);
        if (tiles.Children.Count > 0) v.Add(tiles);

        if (!string.IsNullOrWhiteSpace(_p.Antecedents))
            v.Add(Theme.Card(new VerticalStackLayout { Spacing = 4, Children = { Theme.L("ANTÉCÉDENTS", 11, Theme.Muted, true), Theme.L(_p.Antecedents!.Trim(), 14) } }));
        return v;
    }

    private View Phone(string tel)
    {
        var b = new Button { Text = "Appeler " + tel, BackgroundColor = Theme.Input, TextColor = Theme.Text, FontSize = 14, HorizontalOptions = LayoutOptions.Start, Padding = new Thickness(14, 6) };
        b.Clicked += (_, _) => { try { PhoneDialer.Default.Open(tel); } catch { } };
        return b;
    }

    private static View Tile(string title, string value, string sub, Color color) => Theme.Card(new VerticalStackLayout
    {
        Spacing = 2,
        Children = { Theme.L(title, 11, Theme.Muted, true), Theme.L(value, 18, color, true), Theme.L(sub, 12, Theme.Muted) }
    });

    private View Tabs()
    {
        var cons = new Button { Text = "Consultations", CornerRadius = 6, FontSize = 14 };
        var docs = new Button { Text = "Documents", CornerRadius = 6, FontSize = 14 };
        void Paint()
        {
            cons.BackgroundColor = _docs ? Theme.Input : Theme.Accent; cons.TextColor = _docs ? Theme.Text : Theme.AccentDark;
            docs.BackgroundColor = _docs ? Theme.Accent : Theme.Input; docs.TextColor = _docs ? Theme.AccentDark : Theme.Text;
        }
        cons.Clicked += (_, _) => { _docs = false; Paint(); Fill(); };
        docs.Clicked += (_, _) => { _docs = true; Paint(); Fill(); };
        Paint();
        var g = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        g.Add(cons, 0, 0); g.Add(docs, 1, 0);
        return g;
    }

    private void Fill()
    {
        _body.Children.Clear();
        if (_docs)
        {
            var docs = Store.Documents.Where(d => d.PatientId == _p.Id).OrderByDescending(d => d.Date).ToList();
            if (docs.Count == 0) _body.Add(Theme.L("Aucun document.", 14, Theme.Muted));
            foreach (var d in docs) _body.Add(DocCard(d, true));
            return;
        }

        var cons = Store.Consultations.Where(c => c.PatientId == _p.Id).OrderByDescending(c => c.Date).ToList();
        if (cons.Count == 0) _body.Add(Theme.L("Aucune consultation.", 14, Theme.Muted));
        var docsByDay = Store.Documents.Where(d => d.PatientId == _p.Id).GroupBy(d => d.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
        var shownDocDays = new HashSet<DateTime>();
        foreach (var c in cons)
        {
            var v = new VerticalStackLayout { Spacing = 8 };
            var head = new HorizontalStackLayout { Spacing = 8 };
            head.Add(Theme.L(c.Date.ToString("dd/MM/yyyy", Fr), 15, c.Visite ? Theme.Visit : Theme.Accent, true));
            if (c.Visite) head.Add(Theme.Chip("Visite" + (c.Clinique.Length > 0 ? " · " + c.Clinique : "") + (c.Chambre.Length > 0 ? " · ch. " + c.Chambre : ""), Theme.Visit));
            if (c.ADistance) head.Add(Theme.Chip("À distance", Color.FromArgb("#8DB8DE")));
            if (c.Controle) head.Add(Theme.Chip("Contrôle", Color.FromArgb("#B9ADE6")));
            v.Add(head);
            var meta = new List<string>();
            if (c.Total > 0) meta.Add(c.Total.ToString("0.###", Fr) + " DT" + (c.Visite ? (c.Creditee ? " · soldée" : " · non soldée") : ""));
            if (c.Actes.Length > 0) meta.Add(c.Actes);
            if (meta.Count > 0) v.Add(Theme.L(string.Join(" · ", meta), 13, Theme.Muted));
            if (c.Notes.Length > 0) v.Add(Theme.L(c.Notes, 15));
            if (docsByDay.TryGetValue(c.Date.Date, out var dd) && shownDocDays.Add(c.Date.Date))
                foreach (var d in dd.Where(x => x.Type != 5)) v.Add(DocCard(d, false));
            _body.Add(Theme.Card(v, c.Visite ? Theme.Visit.WithAlpha(0.5f) : null));
        }
    }

    private View DocCard(Document d, bool full)
    {
        var text = d.Contenu;
        if (!full && d.Type != 0 && d.Type != 4)
        {
            var lines = text.Split('\n').Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count > 6) text = string.Join("\n", lines.Take(3)) + "\n…\n" + string.Join("\n", lines.Skip(lines.Count - 3));
        }
        var v = new VerticalStackLayout { Spacing = 4 };
        v.Add(Theme.L(d.TypeLabel.ToUpper(Fr) + (full ? " · " + d.Date.ToString("dd/MM/yyyy", Fr) : "") + (d.CachetCode != null ? " · " + d.CachetCode : ""), 11, Theme.Muted, true));
        if (full && d.Titre.Length > 0 && d.Titre != d.TypeLabel) v.Add(Theme.L(d.Titre, 14, Theme.Text, true));
        if (text.Length > 0) v.Add(Theme.L(text, 14));
        return new Border
        {
            Content = v, BackgroundColor = Theme.Input, Stroke = Theme.Border, StrokeThickness = 1, Padding = new Thickness(10, 8),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 }
        };
    }
}
