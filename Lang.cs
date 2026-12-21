using System.Runtime.InteropServices;

namespace Kovaram;

/// <summary>
/// Langue de l'interface. Les textes sont écrits côte à côte (français, anglais) dans le code :
/// <c>L.T("Vider", "Empty")</c>. Le changement de langue reconstruit la fenêtre.
/// </summary>
public static class L
{
    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();

    public static bool En { get; private set; }

    /// <summary>Code de la langue active : « fr » ou « en ».</summary>
    public static string Code => En ? "en" : "fr";

    /// <summary>Applique la préférence (« fr », « en » ou vide = langue de Windows).</summary>
    public static void Apply(string? preference)
    {
        string pref = (preference ?? "").Trim().ToLowerInvariant();
        if (pref == "en")
        {
            En = true;
            return;
        }
        if (pref == "fr")
        {
            En = false;
            return;
        }

        try
        {
            // LANG_FRENCH = 0x0C (langue primaire = 10 bits de poids faible).
            En = (GetUserDefaultUILanguage() & 0x3FF) != 0x0C;
        }
        catch
        {
            En = false;
        }
    }

    public static string T(string fr, string en) => En ? en : fr;
}
