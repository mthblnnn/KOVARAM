using System.Drawing;

namespace Kovaram.Memory;

/// <summary>Noms et couleurs repris de la sémantique observée dans RAMMap 1.63.</summary>
public static class PageNames
{
    public static readonly string[] ListNames =
    {
        "Zeroed", "Free", "Standby", "Modified", "Mod No-Write", "Bad", "Active", "Transition",
    };

    public static readonly string[] UseNames =
    {
        "Process Private", "Mapped File", "Shareable", "Page Table",
        "Paged Pool", "Nonpaged Pool", "System PTE", "Session Private",
        "Metafile", "AWE", "Driver Locked", "Kernel Stack",
        "Unused", "Large Page", "Reserved1", "Reserved2",
    };

    public static readonly string[] PriorityNames =
    {
        "Idle", "Very Low", "Low", "Background", "Background", "Normal", "SuperFetch", "SuperFetch",
    };

    // Couleurs extraites de la table de couleurs du binaire RAMMap 1.63 (COLORREF -> RGB).
    public static readonly Color[] UseColors =
    {
        Color.FromArgb(0xEA, 0x00, 0x00), // Process Private
        Color.FromArgb(0xFF, 0xFF, 0x80), // Mapped File
        Color.FromArgb(0xB0, 0xD7, 0xFF), // Shareable
        Color.FromArgb(0xDD, 0xEE, 0xFF), // Page Table
        Color.FromArgb(0xD2, 0xD2, 0xD2), // Paged Pool
        Color.FromArgb(0x80, 0x80, 0x00), // Nonpaged Pool
        Color.FromArgb(0x80, 0x40, 0x00), // System PTE
        Color.FromArgb(0x80, 0x00, 0x00), // Session Private
        Color.FromArgb(0x80, 0x80, 0xFF), // Metafile
        Color.FromArgb(0xFF, 0x80, 0xC0), // AWE
        Color.FromArgb(0x00, 0x00, 0x00), // Driver Locked
        Color.FromArgb(0x80, 0x80, 0x80), // Kernel Stack
        Color.FromArgb(0xFF, 0xC0, 0x80), // Unused
        Color.FromArgb(0x40, 0xFF, 0x80), // Large Page
        Color.FromArgb(0xC0, 0xC0, 0xC0), // Reserved1
        Color.FromArgb(0xA0, 0xA0, 0xA0), // Reserved2
    };

    public static Color ListColor(PageList list) => list switch
    {
        PageList.Zero => Color.FromArgb(0xF2, 0xF2, 0xF2),
        PageList.Free => Color.FromArgb(0xE4, 0xE4, 0xE4),
        PageList.Standby => Color.FromArgb(0xA8, 0xD8, 0xFF),
        PageList.Modified => Color.FromArgb(0xFF, 0xD0, 0x80),
        PageList.ModifiedNoWrite => Color.FromArgb(0xFF, 0xB0, 0x60),
        PageList.Bad => Color.FromArgb(0x60, 0x60, 0x60),
        PageList.Active => Color.FromArgb(0x70, 0xC0, 0x70),
        PageList.Transition => Color.FromArgb(0xC0, 0xC0, 0x60),
        _ => Color.Gray,
    };

    public static string UseName(int use) => use >= 0 && use < UseNames.Length ? UseNames[use] : $"Use {use}";
    public static string ListName(int list) => list >= 0 && list < ListNames.Length ? ListNames[list] : $"List {list}";
    public static string PriorityName(int p) => p >= 0 && p < PriorityNames.Length ? $"{p} - {PriorityNames[p]}" : p.ToString();
}
