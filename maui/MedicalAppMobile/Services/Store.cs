using System.Globalization;
using Microsoft.Data.Sqlite;

namespace MedicalAppMobile.Services;

// Copie locale de la base (dernier instantane telecharge depuis Drive) : lue en lecture seule, disponible hors ligne
public static class Store
{
    public static string DbPath => Path.Combine(FileSystem.AppDataDirectory, "medical.db");
    public static bool HasData => File.Exists(DbPath);

    public static List<Patient> Patients { get; private set; } = new();
    public static List<Consultation> Consultations { get; private set; } = new();
    public static List<Document> Documents { get; private set; } = new();

    public static void Replace(byte[] bytes)
    {
        var tmp = DbPath + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        // Verifie que le fichier est lisible avant de remplacer l'ancienne copie
        using (var cn = new SqliteConnection("Data Source=" + tmp + ";Mode=ReadOnly;Pooling=False"))
        {
            cn.Open();
            using var cmd = cn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Patients";
            cmd.ExecuteScalar();
        }
        SqliteConnection.ClearAllPools();
        File.Move(tmp, DbPath, true);
    }

    public static void Load()
    {
        if (!HasData) { Patients = new(); Consultations = new(); Documents = new(); return; }
        using var cn = new SqliteConnection("Data Source=" + DbPath + ";Mode=ReadOnly;Pooling=False");
        cn.Open();

        var cons = Read(cn, "Consultations", r => new Consultation
        {
            Id = r.Int("Id"), PatientId = r.Int("PatientId"), Date = r.Date("Date") ?? DateTime.MinValue,
            Notes = Rtf.ToText(r.Str("Notes")), Visite = r.Bool("Visite"), ADistance = r.Bool("ADistance"), Controle = r.Bool("Controle"),
            Creditee = r.Bool("Creditee"), Clinique = r.Str("Clinique") ?? "", Chambre = r.Str("Chambre") ?? "",
            Especes = r.Dec("HonorairesEspeces"), Remboursement = r.Dec("HonorairesRemboursement"),
            Ecg = r.Bool("ActeEcg"), Echo = r.Bool("ActeEchographie"), Holter = r.Bool("ActeHolter"), Bs = r.Bool("ActeBs"),
            Catheter = r.Bool("ActeCatheter"), Hd = r.Bool("ActeHd")
        });
        var docs = Read(cn, "Documents", r => new Document
        {
            Id = r.Int("Id"), PatientId = r.Int("PatientId"), Type = r.Int("Type"), Titre = r.Str("Titre") ?? "",
            Contenu = Rtf.ToText(r.Str("Contenu")), Date = r.Date("Date") ?? DateTime.MinValue, CachetCode = r.Str("CachetCode")
        });
        var last = cons.GroupBy(c => c.PatientId).ToDictionary(g => g.Key, g => g.Max(c => c.Date));
        var pats = Read(cn, "Patients", r => new Patient
        {
            Id = r.Int("Id"), Nom = r.Str("Nom") ?? "", Prenom = r.Str("Prenom") ?? "", DateNaissance = r.Date("DateNaissance"),
            Telephone = r.Str("Telephone"), Origine = r.Str("Origine"), Antecedents = r.Str("Antecedents"), Sexe = r.Str("Sexe"),
            Creatinine = r.Dbl("Creatinine"), AgeSaisi = r.IntN("AgeSaisi"), AgeSaisiLe = r.Date("AgeSaisiLe")
        });
        foreach (var p in pats) if (last.TryGetValue(p.Id, out var d)) p.Derniere = d;

        Patients = pats.OrderByDescending(p => p.Derniere ?? DateTime.MinValue).ThenByDescending(p => p.Id).ToList();
        Consultations = cons;
        Documents = docs;
    }

    // ---- lecture tolerante : une colonne absente donne une valeur vide
    public sealed class Row
    {
        private readonly SqliteDataReader _r;
        private readonly Dictionary<string, int> _ix;
        public Row(SqliteDataReader r, Dictionary<string, int> ix) { _r = r; _ix = ix; }
        private object? V(string c) => _ix.TryGetValue(c, out var i) && !_r.IsDBNull(i) ? _r.GetValue(i) : null;
        public string? Str(string c) => V(c)?.ToString();
        public int Int(string c) => IntN(c) ?? 0;
        public int? IntN(string c) => V(c) switch { null => null, long l => (int)l, var o => int.TryParse(o.ToString(), out var x) ? x : null };
        public bool Bool(string c) => IntN(c) == 1;
        public double? Dbl(string c) => V(c) switch { null => null, double d => d, long l => l, var o => double.TryParse(o.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null };
        public decimal? Dec(string c) => Dbl(c) is double d ? (decimal)d : null;
        public DateTime? Date(string c)
        {
            var s = Str(c);
            if (string.IsNullOrWhiteSpace(s)) return null;
            if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto) && s.Length > 19 && (s.Contains('+') || s.EndsWith("Z")))
                return dto.LocalDateTime;
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        }
    }

    private static List<T> Read<T>(SqliteConnection cn, string table, Func<Row, T> map)
    {
        var list = new List<T>();
        using var cmd = cn.CreateCommand();
        cmd.CommandText = "SELECT * FROM " + table;
        using var r = cmd.ExecuteReader();
        var ix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < r.FieldCount; i++) ix[r.GetName(i)] = i;
        var row = new Row(r, ix);
        while (r.Read()) list.Add(map(row));
        return list;
    }
}
