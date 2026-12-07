using System.Globalization;
using Microsoft.Data.Sqlite;

namespace MedicalAppMobile.Services;

// Base locale (meme format que le PC) : lecture, saisie et modification hors ligne.
// Chaque modification porte un identifiant (Uid) et une date (UpdatedAt) pour la fusion avec le PC.
public static class Store
{
    public static string DbPath => Path.Combine(FileSystem.AppDataDirectory, "medical.db");
    public static bool HasData => File.Exists(DbPath);

    public static List<Patient> Patients { get; private set; } = new();
    public static List<Consultation> Consultations { get; private set; } = new();
    public static List<Document> Documents { get; private set; } = new();

    // Previent les pages ouvertes qu'une donnee a change (toujours sur le fil principal)
    public static event Action? Changed;
    public static void NotifyChanged() => MainThread.BeginInvokeOnMainThread(() => Changed?.Invoke());

    public static bool Dirty
    {
        get => Preferences.Get("dirty", false);
        set => Preferences.Set("dirty", value);
    }

    private static readonly object Gate = new();

    public static SqliteConnection Open(string path, bool readOnly = false)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite, Pooling = false }.ToString();
        var cn = new SqliteConnection(cs);
        cn.Open();
        return cn;
    }

    // Remplace la base locale par une base recue du PC (premiere synchronisation)
    public static void Replace(byte[] bytes)
    {
        var tmp = DbPath + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        using (var cn = Open(tmp, true))
        {
            using var cmd = cn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Patients";
            cmd.ExecuteScalar();
        }
        lock (Gate) File.Move(tmp, DbPath, true);
    }

    public static void Wipe()
    {
        lock (Gate)
        {
            foreach (var s in new[] { "", "-wal", "-shm", "-journal" })
                try { File.Delete(DbPath + s); } catch { }
        }
        Patients = new(); Consultations = new(); Documents = new();
        Dirty = false;
    }

    // ---- schema : colonnes ajoutees au fil des versions du PC
    private static readonly (string Table, string Col, string Decl)[] Cols =
    {
        ("Patients", "Sexe", "TEXT"), ("Patients", "Creatinine", "REAL"), ("Patients", "AgeSaisi", "INTEGER"), ("Patients", "AgeSaisiLe", "TEXT"),
        ("Patients", "Origine", "TEXT"), ("Patients", "Uid", "TEXT"), ("Patients", "UpdatedAt", "TEXT"),
        ("Consultations", "ActeEcg", "INTEGER DEFAULT 0"), ("Consultations", "ActeEchographie", "INTEGER DEFAULT 0"), ("Consultations", "ActeHolter", "INTEGER DEFAULT 0"),
        ("Consultations", "ActeBs", "INTEGER DEFAULT 0"), ("Consultations", "ActeCatheter", "INTEGER DEFAULT 0"), ("Consultations", "ActeHd", "INTEGER DEFAULT 0"),
        ("Consultations", "ADistance", "INTEGER DEFAULT 0"), ("Consultations", "Controle", "INTEGER DEFAULT 0"), ("Consultations", "HonorairesEspeces", "REAL"),
        ("Consultations", "HonorairesRemboursement", "REAL"), ("Consultations", "Visite", "INTEGER DEFAULT 0"), ("Consultations", "Clinique", "TEXT"),
        ("Consultations", "Chambre", "TEXT"), ("Consultations", "Creditee", "INTEGER DEFAULT 0"), ("Consultations", "Uid", "TEXT"), ("Consultations", "UpdatedAt", "TEXT"),
        ("Documents", "CachetCode", "TEXT"), ("Documents", "CachetHash", "TEXT"), ("Documents", "CachetAt", "TEXT"), ("Documents", "PatientNom", "TEXT"),
        ("Documents", "Uid", "TEXT"), ("Documents", "UpdatedAt", "TEXT")
    };

    public static void EnsureSchema(SqliteConnection cn)
    {
        Exec(cn, "CREATE TABLE IF NOT EXISTS Deleted (Uid TEXT PRIMARY KEY, Kind TEXT NOT NULL, DeletedAt TEXT NOT NULL)");
        Exec(cn, "CREATE TABLE IF NOT EXISTS Meta (Name TEXT PRIMARY KEY, Val TEXT)");
        var have = new Dictionary<string, HashSet<string>>();
        foreach (var t in new[] { "Patients", "Consultations", "Documents" }) have[t] = new HashSet<string>(ColumnsOf(cn, t), StringComparer.OrdinalIgnoreCase);
        foreach (var (t, c, d) in Cols)
            if (!have[t].Contains(c)) { Exec(cn, $"ALTER TABLE {t} ADD COLUMN {c} {d}"); have[t].Add(c); }
    }

    public static List<string> ColumnsOf(SqliteConnection cn, string table)
    {
        var cols = new List<string>();
        using var c = cn.CreateCommand();
        c.CommandText = $"PRAGMA table_info({table})";
        using var r = c.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return cols;
    }

    private static void Exec(SqliteConnection cn, string sql)
    {
        using var c = cn.CreateCommand();
        c.CommandText = sql;
        c.ExecuteNonQuery();
    }

    // ---- lecture
    public static void Load()
    {
        if (!HasData) { Patients = new(); Consultations = new(); Documents = new(); return; }
        List<Patient> pats; List<Consultation> cons; List<Document> docs;
        lock (Gate)
        {
            using var cn = Open(DbPath);
            EnsureSchema(cn);
            cons = Read(cn, "Consultations", r =>
            {
                var notes = r.Str("Notes");
                return new Consultation
                {
                    Id = r.Int("Id"), PatientId = r.Int("PatientId"), Uid = r.Str("Uid"), CreatedAt = r.Str("CreatedAt"),
                    DateRaw = r.Str("Date") ?? "", Date = r.Date("Date") ?? DateTime.MinValue,
                    NotesRaw = notes, Notes = Rtf.ToText(notes), Visite = r.Bool("Visite"), ADistance = r.Bool("ADistance"), Controle = r.Bool("Controle"),
                    Creditee = r.Bool("Creditee"), Clinique = r.Str("Clinique") ?? "", Chambre = r.Str("Chambre") ?? "",
                    Especes = r.Dec("HonorairesEspeces"), Remboursement = r.Dec("HonorairesRemboursement"),
                    Ecg = r.Bool("ActeEcg"), Echo = r.Bool("ActeEchographie"), Holter = r.Bool("ActeHolter"), Bs = r.Bool("ActeBs"),
                    Catheter = r.Bool("ActeCatheter"), Hd = r.Bool("ActeHd")
                };
            });
            docs = Read(cn, "Documents", r =>
            {
                var raw = r.Str("Contenu") ?? "";
                return new Document
                {
                    Id = r.Int("Id"), PatientId = r.Int("PatientId"), Uid = r.Str("Uid"), CreatedAt = r.Str("CreatedAt"), PatientNom = r.Str("PatientNom"),
                    Type = r.Int("Type"), Titre = r.Str("Titre") ?? "", ContenuRaw = raw, Contenu = Rtf.ToText(raw),
                    DateRaw = r.Str("Date") ?? "", Date = r.Date("Date") ?? DateTime.MinValue,
                    CachetCode = r.Str("CachetCode"), CachetHash = r.Str("CachetHash"), CachetAt = r.Str("CachetAt")
                };
            });
            pats = Read(cn, "Patients", r => new Patient
            {
                Id = r.Int("Id"), Uid = r.Str("Uid"), CreatedAt = r.Str("CreatedAt"), Nom = r.Str("Nom") ?? "", Prenom = r.Str("Prenom") ?? "",
                DateNaissance = r.Date("DateNaissance"), Telephone = r.Str("Telephone"), Origine = r.Str("Origine"), Antecedents = r.Str("Antecedents"),
                Sexe = r.Str("Sexe"), Creatinine = r.Dbl("Creatinine"), AgeSaisi = r.IntN("AgeSaisi"), AgeSaisiLe = r.Date("AgeSaisiLe")
            });
        }
        Patients = pats; Consultations = cons; Documents = docs;
        RefreshLastSeen();
    }

    public static void RefreshLastSeen()
    {
        var last = Consultations.Where(c => !c.ADistance).GroupBy(c => c.PatientId).ToDictionary(g => g.Key, g => g.Max(c => c.Date));
        foreach (var p in Patients) p.Derniere = last.TryGetValue(p.Id, out var d) ? d : null;
    }

    public static Patient? FindPatient(int id) => Patients.FirstOrDefault(p => p.Id == id);
    public static string PatientName(int id) => FindPatient(id)?.NomComplet ?? "?";

    // ---- ecriture
    public static string NowUtc() => DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    public static string NewUid() => Guid.NewGuid().ToString("N");
    public static string LocalIso(DateTime local) => new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(local)).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture);
    public static string DayIso(DateTime d) => d.Date.ToString("yyyy-MM-dd'T'00:00:00.0000000", CultureInfo.InvariantCulture);

    private static object V(object? o) => o ?? DBNull.Value;
    private static object V(decimal? d) => d.HasValue ? (object)(double)d.Value : DBNull.Value;
    private static int B(bool b) => b ? 1 : 0;

    private static long Write(string table, int id, Dictionary<string, object> vals, string? uid, string? createdAt)
    {
        lock (Gate)
        {
            using var cn = Open(DbPath);
            EnsureSchema(cn);
            using var cmd = cn.CreateCommand();
            vals["UpdatedAt"] = NowUtc();
            if (id == 0)
            {
                vals["Uid"] = uid ?? NewUid();
                vals["CreatedAt"] = createdAt ?? NowUtc();
                var names = vals.Keys.ToList();
                cmd.CommandText = $"INSERT INTO {table} ({string.Join(",", names)}) VALUES ({string.Join(",", names.Select((_, i) => "@p" + i))}); SELECT last_insert_rowid();";
                for (int i = 0; i < names.Count; i++) cmd.Parameters.AddWithValue("@p" + i, vals[names[i]]);
                var newId = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                Dirty = true;
                return newId;
            }
            if (uid == null) vals["Uid"] = NewUid();
            var keys = vals.Keys.ToList();
            cmd.CommandText = $"UPDATE {table} SET {string.Join(",", keys.Select((k, i) => k + "=@p" + i))} WHERE Id=@id";
            for (int i = 0; i < keys.Count; i++) cmd.Parameters.AddWithValue("@p" + i, vals[keys[i]]);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
            Dirty = true;
            return id;
        }
    }

    public static void Save(Patient p)
    {
        var v = new Dictionary<string, object>
        {
            ["Nom"] = p.Nom, ["Prenom"] = p.Prenom,
            ["DateNaissance"] = p.DateNaissance.HasValue ? (object)DayIso(p.DateNaissance.Value) : DBNull.Value,
            ["Telephone"] = V(p.Telephone), ["Origine"] = V(p.Origine), ["Antecedents"] = V(p.Antecedents), ["Sexe"] = V(p.Sexe),
            ["Creatinine"] = p.Creatinine.HasValue ? (object)p.Creatinine.Value : DBNull.Value,
            ["AgeSaisi"] = p.AgeSaisi.HasValue ? (object)p.AgeSaisi.Value : DBNull.Value,
            ["AgeSaisiLe"] = p.AgeSaisiLe.HasValue ? (object)DayIso(p.AgeSaisiLe.Value) : DBNull.Value
        };
        bool isNew = p.Id == 0;
        if (isNew) { p.Uid = NewUid(); p.CreatedAt = NowUtc(); }
        p.Id = (int)Write("Patients", p.Id, v, p.Uid, p.CreatedAt);
        if (isNew) Patients.Insert(0, p);
        AfterWrite();
    }

    public static void Save(Consultation c)
    {
        var v = new Dictionary<string, object>
        {
            ["PatientId"] = c.PatientId, ["Date"] = c.DateRaw, ["Notes"] = V(c.NotesRaw),
            ["ActeEcg"] = B(c.Ecg), ["ActeEchographie"] = B(c.Echo), ["ActeHolter"] = B(c.Holter), ["ActeBs"] = B(c.Bs), ["ActeCatheter"] = B(c.Catheter), ["ActeHd"] = B(c.Hd),
            ["ADistance"] = B(c.ADistance), ["Controle"] = B(c.Controle), ["HonorairesEspeces"] = V(c.Especes), ["HonorairesRemboursement"] = V(c.Remboursement),
            ["Visite"] = B(c.Visite), ["Clinique"] = c.Clinique.Trim().Length > 0 ? (object)c.Clinique.Trim() : DBNull.Value,
            ["Chambre"] = c.Chambre.Trim().Length > 0 ? (object)c.Chambre.Trim() : DBNull.Value, ["Creditee"] = B(c.Creditee)
        };
        bool isNew = c.Id == 0;
        if (isNew) { c.Uid = NewUid(); c.CreatedAt = NowUtc(); }
        c.Id = (int)Write("Consultations", c.Id, v, c.Uid, c.CreatedAt);
        if (isNew) Consultations.Add(c);
        RefreshLastSeen();
        AfterWrite();
    }

    public static void Save(Document d)
    {
        var v = new Dictionary<string, object>
        {
            ["PatientId"] = d.PatientId, ["PatientNom"] = V(d.PatientNom), ["Type"] = d.Type, ["Titre"] = d.Titre, ["Contenu"] = d.ContenuRaw, ["Date"] = d.DateRaw,
            ["CachetCode"] = V(d.CachetCode), ["CachetHash"] = V(d.CachetHash), ["CachetAt"] = V(d.CachetAt)
        };
        bool isNew = d.Id == 0;
        if (isNew) { d.Uid = NewUid(); d.CreatedAt = NowUtc(); }
        d.Id = (int)Write("Documents", d.Id, v, d.Uid, d.CreatedAt);
        if (isNew) Documents.Add(d);
        AfterWrite();
    }

    // Hospitalisation creditee / soldee (plusieurs visites a la fois)
    public static void SetCreditee(IEnumerable<Consultation> visits, bool value)
    {
        lock (Gate)
        {
            using var cn = Open(DbPath);
            EnsureSchema(cn);
            using var tx = cn.BeginTransaction();
            foreach (var c in visits)
            {
                using var cmd = cn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE Consultations SET Creditee=@v, UpdatedAt=@u WHERE Id=@id";
                cmd.Parameters.AddWithValue("@v", B(value));
                cmd.Parameters.AddWithValue("@u", NowUtc());
                cmd.Parameters.AddWithValue("@id", c.Id);
                cmd.ExecuteNonQuery();
                c.Creditee = value;
            }
            tx.Commit();
            Dirty = true;
        }
        AfterWrite();
    }

    // Suppression : memorisee (table Deleted) pour etre propagee au PC
    public static void Delete(Patient p)
    {
        lock (Gate)
        {
            using var cn = Open(DbPath);
            EnsureSchema(cn);
            using var tx = cn.BeginTransaction();
            Tomb(cn, tx, "Consultations", "PatientId", p.Id);
            Tomb(cn, tx, "Documents", "PatientId", p.Id);
            Tomb(cn, tx, "Patients", "Id", p.Id);
            Run(cn, tx, "DELETE FROM Consultations WHERE PatientId=@v", p.Id);
            Run(cn, tx, "DELETE FROM Documents WHERE PatientId=@v", p.Id);
            Run(cn, tx, "DELETE FROM Patients WHERE Id=@v", p.Id);
            tx.Commit();
            Dirty = true;
        }
        Patients.Remove(p);
        Consultations = Consultations.Where(c => c.PatientId != p.Id).ToList();
        Documents = Documents.Where(d => d.PatientId != p.Id).ToList();
        AfterWrite();
    }

    public static void Delete(Consultation c)
    {
        DeleteRow("Consultations", c.Id);
        Consultations.Remove(c);
        RefreshLastSeen();
        AfterWrite();
    }

    public static void Delete(Document d)
    {
        DeleteRow("Documents", d.Id);
        Documents.Remove(d);
        AfterWrite();
    }

    private static void DeleteRow(string table, int id)
    {
        lock (Gate)
        {
            using var cn = Open(DbPath);
            EnsureSchema(cn);
            using var tx = cn.BeginTransaction();
            Tomb(cn, tx, table, "Id", id);
            Run(cn, tx, $"DELETE FROM {table} WHERE Id=@v", id);
            tx.Commit();
            Dirty = true;
        }
    }

    private static void Tomb(SqliteConnection cn, SqliteTransaction tx, string table, string column, int value)
    {
        using var t = cn.CreateCommand();
        t.Transaction = tx;
        t.CommandText = $"INSERT OR REPLACE INTO Deleted (Uid, Kind, DeletedAt) SELECT Uid, '{table}', @now FROM {table} WHERE {column}=@v AND Uid IS NOT NULL";
        t.Parameters.AddWithValue("@now", NowUtc());
        t.Parameters.AddWithValue("@v", value);
        t.ExecuteNonQuery();
    }

    private static void Run(SqliteConnection cn, SqliteTransaction tx, string sql, int v)
    {
        using var c = cn.CreateCommand();
        c.Transaction = tx;
        c.CommandText = sql;
        c.Parameters.AddWithValue("@v", v);
        c.ExecuteNonQuery();
    }

    private static void AfterWrite()
    {
        NotifyChanged();
        SyncRunner.Soon();
    }

    // Copie de la base pour l'envoi vers Drive (avec l'identite du telephone)
    public static string ExportCopy(string phoneId)
    {
        var tmp = Path.Combine(FileSystem.CacheDirectory, "envoi-" + Guid.NewGuid().ToString("N") + ".db");
        lock (Gate)
        {
            using var cn = Open(DbPath);
            EnsureSchema(cn);
            using var c = cn.CreateCommand();
            c.CommandText = "VACUUM INTO @p";
            c.Parameters.AddWithValue("@p", tmp);
            c.ExecuteNonQuery();
        }
        using (var cn = Open(tmp))
        {
            foreach (var (n, val) in new[] { ("LastWriter", phoneId), ("LastWriterName", "Téléphone") })
            {
                using var c = cn.CreateCommand();
                c.CommandText = "INSERT INTO Meta (Name, Val) VALUES (@n, @v) ON CONFLICT(Name) DO UPDATE SET Val=excluded.Val";
                c.Parameters.AddWithValue("@n", n);
                c.Parameters.AddWithValue("@v", val);
                c.ExecuteNonQuery();
            }
        }
        SqliteConnection.ClearAllPools();
        return tmp;
    }

    public static void MergeFrom(string remotePath, SyncReport total)
    {
        lock (Gate)
        {
            using (var cn = Open(DbPath)) EnsureSchema(cn);
            total.Add(Merge.Into(DbPath, remotePath));
        }
    }

    // ---- lecture tolerante : une colonne absente donne une valeur vide
    public sealed class Row
    {
        private readonly SqliteDataReader _r;
        private readonly Dictionary<string, int> _ix;
        public Row(SqliteDataReader r, Dictionary<string, int> ix) { _r = r; _ix = ix; }
        private object? Val(string c) => _ix.TryGetValue(c, out var i) && !_r.IsDBNull(i) ? _r.GetValue(i) : null;
        public string? Str(string c) => Val(c) is object o ? Convert.ToString(o, CultureInfo.InvariantCulture) : null;
        public int Int(string c) => IntN(c) ?? 0;
        public int? IntN(string c) => Val(c) switch { null => null, long l => (int)l, double d => (int)d, var o => int.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), out var x) ? x : null };
        public bool Bool(string c) => (IntN(c) ?? 0) != 0;
        public double? Dbl(string c) => Val(c) switch { null => null, double d => d, long l => l, var o => double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null };
        public decimal? Dec(string c) => Dbl(c) is double d ? (decimal)d : null;
        public DateTime? Date(string c) => Fmt.ParseDate(Str(c));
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
