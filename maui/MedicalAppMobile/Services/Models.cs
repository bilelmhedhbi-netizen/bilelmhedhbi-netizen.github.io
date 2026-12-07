using System.Globalization;

namespace MedicalAppMobile.Services;

public class Patient
{
    public int Id;
    public string Nom = "", Prenom = "";
    public DateTime? DateNaissance;
    public string? Telephone, Origine, Antecedents, Sexe;
    public double? Creatinine;
    public int? AgeSaisi;
    public DateTime? AgeSaisiLe;
    public DateTime? Derniere;   // date de la derniere consultation ou visite

    public string NomAffiche => (Nom ?? "").Trim().ToUpper(CultureInfo.CurrentCulture);
    public string PrenomAffiche
    {
        get
        {
            var ch = (Prenom ?? "").Trim().ToCharArray();
            for (int i = 0; i < ch.Length; i++)
                if (i == 0 || ch[i - 1] == ' ' || ch[i - 1] == '-') ch[i] = char.ToUpper(ch[i], CultureInfo.CurrentCulture);
            return new string(ch);
        }
    }
    public string NomComplet => (NomAffiche + " " + PrenomAffiche).Trim();

    public int? Age
    {
        get
        {
            if (DateNaissance.HasValue) return FullYears(DateNaissance.Value, DateTime.Today);
            if (AgeSaisi.HasValue) return AgeSaisi.Value + Math.Max(0, FullYears((AgeSaisiLe ?? DateTime.Today).Date, DateTime.Today));
            return null;
        }
    }

    private static int FullYears(DateTime from, DateTime to)
    {
        var y = to.Year - from.Year;
        if (to.Month < from.Month || (to.Month == from.Month && to.Day < from.Day)) y--;
        return y;
    }
}

public class Consultation
{
    public int Id, PatientId;
    public DateTime Date;
    public string Notes = "";
    public bool Visite, ADistance, Controle, Creditee;
    public string Clinique = "", Chambre = "";
    public decimal? Especes, Remboursement;
    public bool Ecg, Echo, Holter, Bs, Catheter, Hd;

    public decimal Total => (Especes ?? 0) + (Remboursement ?? 0);
    public string Actes
    {
        get
        {
            var a = new List<string>();
            if (Ecg) a.Add("ECG"); if (Echo) a.Add("Écho"); if (Holter) a.Add("Holter");
            if (Bs) a.Add("BS"); if (Catheter) a.Add("Cathéter"); if (Hd) a.Add("HD");
            return string.Join(", ", a);
        }
    }
}

public class Document
{
    public int Id, PatientId, Type;
    public string Titre = "", Contenu = "";
    public DateTime Date;
    public string? CachetCode;

    public static readonly string[] Types = { "Ordonnance", "Lettre", "Échographie", "Lettre d'hospitalisation", "Bilan", "Profil tensionnel" };
    public string TypeLabel => Type >= 0 && Type < Types.Length ? Types[Type] : "Document";
}
