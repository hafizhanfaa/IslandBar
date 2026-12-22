namespace IslandBar;

/// <summary>Pilih teks Indonesia atau Inggris sesuai pengaturan bahasa.</summary>
internal static class Tr
{
    public static bool En => Settings.Lang == 1;

    public static string T(string id, string en) => En ? en : id;
}
