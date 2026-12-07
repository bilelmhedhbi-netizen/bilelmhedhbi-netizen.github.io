namespace MedicalAppMobile.Services;

// DFG CKD-EPI 2021 (sans coefficient ethnique), creatinine en micromol/L : meme calcul que l'application de bureau
public static class Renal
{
    public static double? CkdEpi2021(double? creatUmolL, int? age, string? sexe)
    {
        if (creatUmolL is not double creat || creat <= 0) return null;
        if (age is not int a || a < 18) return null;
        if (sexe != "M" && sexe != "F") return null;
        bool f = sexe == "F";
        double ratio = creat / 88.4 / (f ? 0.7 : 0.9);
        return 142.0 * Math.Pow(Math.Min(ratio, 1.0), f ? -0.241 : -0.302) * Math.Pow(Math.Max(ratio, 1.0), -1.200)
               * Math.Pow(0.9938, a) * (f ? 1.012 : 1.0);
    }

    public static string Stage(double dfg) =>
        dfg >= 90 ? "G1" : dfg >= 60 ? "G2" : dfg >= 45 ? "G3a" : dfg >= 30 ? "G3b" : dfg >= 15 ? "G4" : "G5";
}
