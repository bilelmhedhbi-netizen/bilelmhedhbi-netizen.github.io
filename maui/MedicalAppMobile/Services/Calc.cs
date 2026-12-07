using System.Globalization;

namespace MedicalAppMobile.Services;

// Mise en forme (francais) et lecture des dates de la base
public static class Fmt
{
    public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static DateTime? ParseDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (s.Length > 19 && (s.EndsWith("Z") || s.LastIndexOf('+') > 10 || s.LastIndexOf('-') > 10) &&
            DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
            return dto.LocalDateTime;
        return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    public static string Money(decimal v) => Math.Round(v, 3).ToString("#,0.###", Fr);
    public static string Dt(decimal v) => Money(v) + " DT";
    public static decimal? ParseMoney(string? s)
    {
        s = (s ?? "").Replace(" ", "").Replace(" ", "").Replace(',', '.').Trim();
        if (s.Length == 0) return null;
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
    public static double? ParseDouble(string? s)
    {
        s = (s ?? "").Replace(" ", "").Replace(',', '.').Trim();
        if (s.Length == 0) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
    public static string Num(double v) => v.ToString("0.##", Fr);

    public static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Fr) + s.Substring(1);
    public static string Day(DateTime d) => d.ToString("dd/MM/yyyy", Fr);
    public static string DayTime(DateTime d) => d.ToString("dd/MM/yyyy HH:mm", Fr);
    public static string DayLabel(DateTime d) => Cap(d.ToString("dddd d MMMM", Fr));
    public static string MonthLabel(DateTime d) => Cap(d.ToString("MMMM yyyy", Fr));
    public static string Plural(int n, string one, string many) => n + " " + (n > 1 ? many : one);

    public static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    // Periode : 0 semaine, 1 mois, 2 annee, 3 tout
    public static (DateTime From, DateTime To) Range(DateTime anchor, int unit) => unit switch
    {
        0 => (Monday(anchor), Monday(anchor).AddDays(6)),
        1 => (new DateTime(anchor.Year, anchor.Month, 1), new DateTime(anchor.Year, anchor.Month, 1).AddMonths(1).AddDays(-1)),
        2 => (new DateTime(anchor.Year, 1, 1), new DateTime(anchor.Year, 12, 31)),
        _ => (DateTime.MinValue.Date, DateTime.MaxValue.Date)
    };

    public static DateTime Shift(DateTime anchor, int unit, int dir) => unit switch
    {
        0 => anchor.AddDays(7 * dir),
        2 => new DateTime(anchor.Year + dir, anchor.Month, 1),
        _ => new DateTime(anchor.Year, anchor.Month, 1).AddMonths(dir)
    };

    public static string RangeLabel(DateTime anchor, int unit)
    {
        var r = Range(anchor, unit);
        return unit switch
        {
            0 => "Semaine du " + r.From.ToString("d MMM", Fr) + " au " + r.To.ToString("d MMM yyyy", Fr),
            1 => MonthLabel(anchor),
            2 => anchor.Year.ToString(CultureInfo.InvariantCulture),
            _ => "Toutes les dates"
        };
    }
}

// Hospitalisation : visites a au plus 1 jour d'ecart, meme clinique (ou clinique vide), meme patient
public class Stay
{
    public int Pid;
    public string Key = "";
    public List<Consultation> Visits = new();
    public string Clinique = "", Chambre = "";
    public DateTime Start, End;
    public bool Ongoing;
    public decimal Total;
    public bool Creditee => Visits.All(v => v.Creditee);
    public int Days => (int)(End - Start).TotalDays + 1;
}

public static class Calc
{
    public static List<Stay> Stays()
    {
        var outp = new List<Stay>();
        var today = DateTime.Today;
        foreach (var g in Store.Consultations.Where(c => c.Visite).GroupBy(c => c.PatientId))
        {
            var items = g.OrderBy(c => c.Date).ThenBy(c => c.Id).ToList();
            var grp = new List<Consultation>();
            string key = "";
            void Close()
            {
                if (grp.Count == 0) return;
                var first = grp[0]; var last = grp[^1];
                var s = new Stay
                {
                    Pid = g.Key, Key = g.Key + ":" + first.Id, Visits = grp.ToList(), Clinique = first.Clinique.Trim(), Chambre = last.Chambre.Trim(),
                    Start = first.Date.Date, End = last.Date.Date, Total = grp.Sum(v => v.Total)
                };
                s.Ongoing = s.Start <= today && (today - s.End).TotalDays <= 1;
                outp.Add(s);
                grp = new List<Consultation>();
            }
            foreach (var v in items)
            {
                var k = v.Clinique.Trim().ToLowerInvariant();
                bool suit = grp.Count > 0 && (v.Date.Date - grp[^1].Date.Date).TotalDays <= 1 && (k.Length == 0 || key.Length == 0 || k == key);
                if (suit) { grp.Add(v); if (key.Length == 0) key = k; }
                else { Close(); grp.Add(v); key = k; }
            }
            Close();
        }
        return outp.OrderByDescending(s => s.Start).ToList();
    }

    public static Dictionary<int, Stay> StayIndex()
    {
        var ix = new Dictionary<int, Stay>();
        foreach (var s in Stays()) foreach (var v in s.Visits) ix[v.Id] = s;
        return ix;
    }

    // Consultation a distance ou de controle sans honoraires : non affichee dans Honoraires (comme sur le PC)
    public static bool HiddenInFees(Consultation c) => !c.Visite && (c.ADistance || c.Controle) && c.Total <= 0;
}
