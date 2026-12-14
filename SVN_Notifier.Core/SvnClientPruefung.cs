using System.Diagnostics;

namespace CHD.SVN_Notifier;

/// <summary>Prüft die Version der konfigurierten EXE, unabhängig von zusätzlich installierten SVN-Programmen.</summary>
internal static class SvnClientPruefung
{
    private static readonly Version Warnschwelle = new(1, 9, 0);

    /// <summary>Warnt vor sehr alten Clientgenerationen, ohne eine aktuelle Zielversion vorzugeben oder SVN zu sperren.</summary>
    internal static string? LeseWarnung(string pfad, int sprache)
    {
        var info = FileVersionInfo.GetVersionInfo(pfad);
        // Ohne auswertbare Versionsressource lässt sich kein veralteter Client nachweisen.
        if (info.FileMajorPart == 0) return null;
        var version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
        if (version >= Warnschwelle) return null;
        return sprache == 1
                ? $"Der eingestellte SVN-Kommandozeilenclient ist sehr alt: Version {version}.\n\n{pfad}\n\nBitte aktualisiere den SVN-Client oder prüfe den SVN-Pfad in den Einstellungen. Eine zusätzlich installierte TortoiseSVN-Version ändert diesen Pfad nicht automatisch. Der ältere Client bleibt nutzbar."
                : $"The configured SVN command-line client is very old: version {version}.\n\n{pfad}\n\nPlease update the SVN client or check the SVN path in Settings. Installing another TortoiseSVN version does not change this path automatically. The older client remains usable.";
    }
}
