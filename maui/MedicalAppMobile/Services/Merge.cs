using System.Globalization;
using Microsoft.Data.Sqlite;

namespace MedicalAppMobile.Services;

public class SyncReport
{
    public int PatientsAdded, PatientsUpdated, PatientsDeleted;
    public int ConsultationsAdded, ConsultationsUpdated, ConsultationsDeleted;
    public int DocumentsAdded, DocumentsUpdated, DocumentsDeleted;
    public int IdsRenumbered;
    public List<string> Sources { get; } = new();

    public bool Changed =>
        PatientsAdded + PatientsUpdated + PatientsDeleted +
        ConsultationsAdded + ConsultationsUpdated + ConsultationsDeleted +
        DocumentsAdded + DocumentsUpdated + DocumentsDeleted > 0;

    public void Add(SyncReport o)
    {
        PatientsAdded += o.PatientsAdded; PatientsUpdated += o.PatientsUpdated; PatientsDeleted += o.PatientsDeleted;
        ConsultationsAdded += o.ConsultationsAdded; ConsultationsUpdated += o.ConsultationsUpdated; ConsultationsDeleted += o.ConsultationsDeleted;
        DocumentsAdded += o.DocumentsAdded; DocumentsUpdated += o.DocumentsUpdated; DocumentsDeleted += o.DocumentsDeleted;
        IdsRenumbered += o.IdsRenumbered;
        Sources.AddRange(o.Sources);
    }

    public string Describe()
    {
        var lines = new List<string>();
        void L(string label, int a, int u, int d)
        {
            if (a + u + d == 0) return;
            var p = new List<string>();
            if (a > 0) p.Add(a + " ajout(s)");
            if (u > 0) p.Add(u + " modification(s)");
            if (d > 0) p.Add(d + " suppression(s)");
            lines.Add("- " + label + " : " + string.Join(", ", p));
        }
        L("Patients", PatientsAdded, PatientsUpdated, PatientsDeleted);
        L("Consultations", ConsultationsAdded, ConsultationsUpdated, ConsultationsDeleted);
        L("Documents", DocumentsAdded, DocumentsUpdated, DocumentsDeleted);
        if (IdsRenumbered > 0)
            lines.Add("- " + IdsRenumbered + " patient(s) ont re\u00e7u un nouveau num\u00e9ro de dossier (num\u00e9ro d\u00e9j\u00e0 utilis\u00e9 sur ce poste)");
        return string.Join("\n", lines);
    }
}

// Fusion ligne par ligne : copie exacte de la fusion de l'application de bureau (SyncService.MergeInto)
public static class Merge
{
    private static readonly string[] Tables = { "Patients", "Consultations", "Documents" };

    private static SqliteConnection Open(string path, bool readOnly) => Store.Open(path, readOnly);

    private static int Cmp(string? a, string? b) => string.CompareOrdinal(a ?? "", b ?? "");

    private static SqliteCommand Cmd(SqliteConnection cn, SqliteTransaction? tx, string sql)
    {
        var c = cn.CreateCommand();
        c.CommandText = sql;
        c.Transaction = tx;
        return c;
    }

    private static int Exec(SqliteConnection cn, SqliteTransaction tx, string sql, params (string Name, object? Value)[] ps)
    {
        using var c = Cmd(cn, tx, sql);
        foreach (var (n, v) in ps) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return c.ExecuteNonQuery();
    }

    private static List<string> Columns(SqliteConnection cn, SqliteTransaction? tx, string table)
    {
        var cols = new List<string>();
        using var c = Cmd(cn, tx, $"PRAGMA table_info({table})");
        using var r = c.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return cols;
    }

    private static bool HasTable(SqliteConnection cn, string table)
    {
        using var c = Cmd(cn, null, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@n");
        c.Parameters.AddWithValue("@n", table);
        return Convert.ToInt32(c.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
    }

    private static IEnumerable<Dictionary<string, object?>> Rows(SqliteConnection cn, string table)
    {
        using var c = Cmd(cn, null, $"SELECT * FROM {table}");
        using var r = c.ExecuteReader();
        while (r.Read())
        {
            var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < r.FieldCount; i++) d[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            yield return d;
        }
    }

    private static string? Str(Dictionary<string, object?> r, string key)
        => r.TryGetValue(key, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;

    private static long Lng(Dictionary<string, object?> r, string key)
        => r.TryGetValue(key, out var v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0;

    private static (long Id, string Updated)? FindByUid(SqliteConnection cn, SqliteTransaction tx, string table, string uid)
    {
        using var c = Cmd(cn, tx, $"SELECT Id, UpdatedAt FROM {table} WHERE Uid=@u");
        c.Parameters.AddWithValue("@u", uid);
        using var r = c.ExecuteReader();
        if (!r.Read()) return null;
        return (r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1));
    }

    private static long InsertRow(SqliteConnection cn, SqliteTransaction tx, string table, List<string> cols,
        Dictionary<string, object?> row, long? id, long? patientId, string? uid = null)
    {
        var names = new List<string>();
        var vals = new List<object?>();
        if (id.HasValue) { names.Add("Id"); vals.Add(id.Value); }
        foreach (var c in cols)
        {
            names.Add(c);
            if (c.Equals("PatientId", StringComparison.OrdinalIgnoreCase) && patientId.HasValue) vals.Add(patientId.Value);
            else if (c.Equals("Uid", StringComparison.OrdinalIgnoreCase) && uid != null) vals.Add(uid);
            else vals.Add(row.TryGetValue(c, out var v) ? v : null);
        }
        var ph = string.Join(",", names.Select((_, i) => "@p" + i));
        using var cmd = Cmd(cn, tx, $"INSERT INTO {table} ({string.Join(",", names)}) VALUES ({ph}); SELECT last_insert_rowid();");
        for (int i = 0; i < vals.Count; i++) cmd.Parameters.AddWithValue("@p" + i, vals[i] ?? DBNull.Value);
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void UpdateRow(SqliteConnection cn, SqliteTransaction tx, string table, long id, List<string> cols,
        Dictionary<string, object?> row, long? patientId)
    {
        var sets = new List<string>();
        var vals = new List<object?>();
        foreach (var c in cols)
        {
            sets.Add(c + "=@p" + vals.Count);
            vals.Add(c.Equals("PatientId", StringComparison.OrdinalIgnoreCase) && patientId.HasValue
                ? patientId.Value
                : (row.TryGetValue(c, out var v) ? v : null));
        }
        using var cmd = Cmd(cn, tx, $"UPDATE {table} SET {string.Join(",", sets)} WHERE Id=@id");
        for (int i = 0; i < vals.Count; i++) cmd.Parameters.AddWithValue("@p" + i, vals[i] ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public static SyncReport Into(string localPath, string remotePath)
    {
        var rep = new SyncReport();
        using var rcn = Open(remotePath, true);
        using var lcn = Open(localPath, false);
        using var tx = lcn.BeginTransaction();

        // Colonnes presentes des deux cotes (hors Id)
        var common = new Dictionary<string, List<string>>();
        foreach (var t in Tables)
        {
            var rc = Columns(rcn, null, t);
            common[t] = Columns(lcn, tx, t)
                .Where(c => rc.Contains(c, StringComparer.OrdinalIgnoreCase) && !c.Equals("Id", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        // Suppressions deja connues localement
        var tomb = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var c = Cmd(lcn, tx, "SELECT Uid, DeletedAt FROM Deleted"))
        using (var r = c.ExecuteReader())
            while (r.Read()) tomb[r.GetString(0)] = r.GetString(1);

        // 1. Suppressions faites sur l'autre poste
        if (HasTable(rcn, "Deleted"))
        {
            foreach (var d in Rows(rcn, "Deleted"))
            {
                var uid = Str(d, "Uid"); var kind = Str(d, "Kind"); var at = Str(d, "DeletedAt") ?? "";
                if (uid == null || kind == null || !Tables.Contains(kind)) continue;

                var found = FindByUid(lcn, tx, kind, uid);
                if (found != null && Cmp(found.Value.Updated, at) <= 0)
                {
                    if (kind == "Patients")
                    {
                        rep.ConsultationsDeleted += Exec(lcn, tx, "DELETE FROM Consultations WHERE PatientId=@id", ("@id", found.Value.Id));
                        rep.DocumentsDeleted += Exec(lcn, tx, "DELETE FROM Documents WHERE PatientId=@id", ("@id", found.Value.Id));
                        rep.PatientsDeleted++;
                    }
                    else if (kind == "Consultations") rep.ConsultationsDeleted++;
                    else rep.DocumentsDeleted++;
                    Exec(lcn, tx, $"DELETE FROM {kind} WHERE Id=@id", ("@id", found.Value.Id));
                }

                if (!tomb.TryGetValue(uid, out var old) || Cmp(at, old) > 0)
                {
                    Exec(lcn, tx, "INSERT OR REPLACE INTO Deleted (Uid, Kind, DeletedAt) VALUES (@u,@k,@a)",
                        ("@u", uid), ("@k", kind), ("@a", at));
                    tomb[uid] = at;
                }
            }
        }

        // 2. Patients  (si un meme Uid designe deux lignes creees a des moments differents, ce sont deux personnes : on garde les deux)
        var local = new Dictionary<string, (long Id, string Upd, string Created)>(StringComparer.Ordinal);
        var usedIds = new HashSet<long>();
        using (var c = Cmd(lcn, tx, "SELECT Id, Uid, UpdatedAt, CreatedAt FROM Patients"))
        using (var r = c.ExecuteReader())
            while (r.Read())
            {
                usedIds.Add(r.GetInt64(0));
                if (!r.IsDBNull(1)) local[r.GetString(1)] = (r.GetInt64(0), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3));
            }

        var pidMap = new Dictionary<long, long>();      // Id distant -> Id local
        foreach (var r in Rows(rcn, "Patients"))
        {
            var uid = Str(r, "Uid");
            if (uid == null) continue;
            var upd = Str(r, "UpdatedAt") ?? "";
            var created = Str(r, "CreatedAt") ?? "";
            long rid = Lng(r, "Id");

            if (local.TryGetValue(uid, out var li) && li.Created == created)
            {
                pidMap[rid] = li.Id;
                if (Cmp(upd, li.Upd) > 0)
                {
                    UpdateRow(lcn, tx, "Patients", li.Id, common["Patients"], r, null);
                    rep.PatientsUpdated++;
                }
                continue;
            }

            string? newUid = null;
            if (local.ContainsKey(uid)) newUid = Guid.NewGuid().ToString("N");              // collision d'identifiant
            else if (tomb.TryGetValue(uid, out var tat) && Cmp(tat, upd) >= 0) continue;   // supprime ici apres cette version

            bool free = rid > 0 && !usedIds.Contains(rid);
            long newId = InsertRow(lcn, tx, "Patients", common["Patients"], r, free ? rid : null, null, newUid);
            if (!free) rep.IdsRenumbered++;
            usedIds.Add(newId);
            pidMap[rid] = newId;
            rep.PatientsAdded++;
        }

        // 3. Consultations et documents
        foreach (var table in new[] { "Consultations", "Documents" })
        {
            var idx = new Dictionary<string, (long Id, string Upd, string Created)>(StringComparer.Ordinal);
            using (var c = Cmd(lcn, tx, $"SELECT Id, Uid, UpdatedAt, CreatedAt FROM {table}"))
            using (var r = c.ExecuteReader())
                while (r.Read())
                    if (!r.IsDBNull(1)) idx[r.GetString(1)] = (r.GetInt64(0), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3));

            foreach (var r in Rows(rcn, table))
            {
                var uid = Str(r, "Uid");
                if (uid == null) continue;
                if (!pidMap.TryGetValue(Lng(r, "PatientId"), out var localPid)) continue;    // patient absent ou supprime ici
                var upd = Str(r, "UpdatedAt") ?? "";
                var created = Str(r, "CreatedAt") ?? "";

                if (idx.TryGetValue(uid, out var li) && li.Created == created)
                {
                    if (Cmp(upd, li.Upd) > 0)
                    {
                        UpdateRow(lcn, tx, table, li.Id, common[table], r, localPid);
                        if (table == "Consultations") rep.ConsultationsUpdated++; else rep.DocumentsUpdated++;
                    }
                    continue;
                }

                string? newUid = null;
                if (idx.ContainsKey(uid)) newUid = Guid.NewGuid().ToString("N");
                else if (tomb.TryGetValue(uid, out var tat) && Cmp(tat, upd) >= 0) continue;

                InsertRow(lcn, tx, table, common[table], r, null, localPid, newUid);
                if (table == "Consultations") rep.ConsultationsAdded++; else rep.DocumentsAdded++;
            }
        }

        tx.Commit();
        return rep;
    }
}
