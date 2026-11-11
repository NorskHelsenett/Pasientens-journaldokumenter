namespace FileFormatConversionLibrary;

using System.Collections.Concurrent;
using PdfSharp.Fonts;

/// <summary>
/// Resolves fonts for PDFsharp from the operating system's font folders.
/// PDFsharp 6 (Core build) has no font lookup of its own outside Windows, so without a
/// resolver every PDF rendering fails on Linux/macOS.
/// Requested families are mapped to the first installed file of a metric-compatible
/// alternative, e.g. "Courier New" falls back to Liberation Mono (Alpine: apk add font-liberation).
/// </summary>
public sealed class SystemFontResolver : IFontResolver
{
    private static readonly object InitLock = new();
    private static volatile bool _registered;

    /// <summary>Registers this resolver with PDFsharp once per process. Safe to call repeatedly.</summary>
    public static void EnsureRegistered()
    {
        if (_registered)
            return;

        lock (InitLock)
        {
            if (_registered)
                return;

            // Another component may already have installed a resolver; keep that one.
            GlobalFontSettings.FontResolver ??= new SystemFontResolver();
            _registered = true;
        }
    }

    private enum Style { Regular, Bold, Italic, BoldItalic }

    private sealed record FontFamilyFiles(
        string[] Regular, string[] Bold, string[] Italic, string[] BoldItalic)
    {
        public string[] For(Style style) => style switch
        {
            Style.Bold => Bold,
            Style.Italic => Italic,
            Style.BoldItalic => BoldItalic,
            _ => Regular,
        };
    }

    // Windows, macOS, then Liberation (metric compatible, SIL OFL), then DejaVu.
    private static readonly FontFamilyFiles Monospace = new(
        ["cour.ttf", "Courier New.ttf", "LiberationMono-Regular.ttf", "DejaVuSansMono.ttf"],
        ["courbd.ttf", "Courier New Bold.ttf", "LiberationMono-Bold.ttf", "DejaVuSansMono-Bold.ttf"],
        ["couri.ttf", "Courier New Italic.ttf", "LiberationMono-Italic.ttf", "DejaVuSansMono-Oblique.ttf"],
        ["courbi.ttf", "Courier New Bold Italic.ttf", "LiberationMono-BoldItalic.ttf", "DejaVuSansMono-BoldOblique.ttf"]);

    private static readonly FontFamilyFiles Serif = new(
        ["times.ttf", "Times New Roman.ttf", "LiberationSerif-Regular.ttf", "DejaVuSerif.ttf"],
        ["timesbd.ttf", "Times New Roman Bold.ttf", "LiberationSerif-Bold.ttf", "DejaVuSerif-Bold.ttf"],
        ["timesi.ttf", "Times New Roman Italic.ttf", "LiberationSerif-Italic.ttf", "DejaVuSerif-Italic.ttf"],
        ["timesbi.ttf", "Times New Roman Bold Italic.ttf", "LiberationSerif-BoldItalic.ttf", "DejaVuSerif-BoldItalic.ttf"]);

    private static readonly FontFamilyFiles SansSerif = new(
        ["arial.ttf", "Arial.ttf", "LiberationSans-Regular.ttf", "DejaVuSans.ttf"],
        ["arialbd.ttf", "Arial Bold.ttf", "LiberationSans-Bold.ttf", "DejaVuSans-Bold.ttf"],
        ["ariali.ttf", "Arial Italic.ttf", "LiberationSans-Italic.ttf", "DejaVuSans-Oblique.ttf"],
        ["arialbi.ttf", "Arial Bold Italic.ttf", "LiberationSans-BoldItalic.ttf", "DejaVuSans-BoldOblique.ttf"]);

    private static readonly Dictionary<string, FontFamilyFiles> Families = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Courier New"] = Monospace,
        ["Courier"] = Monospace,
        ["Consolas"] = Monospace,
        ["Liberation Mono"] = Monospace,
        ["monospace"] = Monospace,
        ["Times New Roman"] = Serif,
        ["Times"] = Serif,
        ["Liberation Serif"] = Serif,
        ["serif"] = Serif,
        // Anything not listed (Arial, Verdana, Tahoma, Segoe UI, ...) uses SansSerif.
    };

    private static readonly string[] FontDirectories =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Fonts), // C:\Windows\Fonts
        "/usr/share/fonts",
        "/usr/local/share/fonts",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".fonts"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/fonts"),
        "/System/Library/Fonts",
        "/Library/Fonts",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Fonts"),
    ];

    // file name (case-insensitive) -> full path, built once on first use
    private readonly Lazy<Dictionary<string, string>> _installedFonts = new(IndexInstalledFonts);
    private readonly ConcurrentDictionary<string, byte[]> _fontData = new();

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var family = Families.GetValueOrDefault(familyName, SansSerif);
        var wanted = (isBold, isItalic) switch
        {
            (true, true) => Style.BoldItalic,
            (true, false) => Style.Bold,
            (false, true) => Style.Italic,
            _ => Style.Regular,
        };

        if (FindFile(family.For(wanted)) is { } exact)
            return new FontResolverInfo(exact);

        // Style variant not installed: let PDFsharp simulate bold/italic from the regular face.
        if (FindFile(family.Regular) is { } regular)
            return new FontResolverInfo(regular, mustSimulateBold: isBold, mustSimulateItalic: isItalic);

        throw new InvalidOperationException(
            $"No font file found for '{familyName}'. Looked for {string.Join(", ", family.Regular)} in " +
            $"{string.Join(", ", FontDirectories.Where(d => d.Length > 0))}. " +
            "On Alpine Linux install one with 'apk add font-liberation'.");
    }

    // faceName is the full path chosen in ResolveTypeface.
    public byte[]? GetFont(string faceName) => _fontData.GetOrAdd(faceName, File.ReadAllBytes);

    private string? FindFile(string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (_installedFonts.Value.TryGetValue(candidate, out var path))
                return path;
        }

        return null;
    }

    private static Dictionary<string, string> IndexInstalledFonts()
    {
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };

        foreach (var directory in FontDirectories)
        {
            if (directory.Length == 0 || !Directory.Exists(directory))
                continue;

            foreach (var file in Directory.EnumerateFiles(directory, "*.ttf", options))
                index.TryAdd(Path.GetFileName(file), file); // first directory wins
        }

        return index;
    }
}
