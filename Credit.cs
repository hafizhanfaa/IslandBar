using System.Reflection;

namespace IslandBar;

/// <summary>Kredit pembuat dari metadata assembly; ok = nama pembuat masih sama dengan aslinya.</summary>
internal static class Credit
{
    const string Author = "HFA";

    public static (string Text, bool Ok) Get()
    {
        string who = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "";
        bool ok = who == Author;
        return (Tr.T("Dibuat oleh ", "Made by ") + (who.Length > 0 ? who : Author), ok);
    }
}
