using System.Text;
using System.Xml.Linq;

namespace CHD.SVN_Notifier;

/// <summary>Ordnet lokale External-Ziele ihren operativen Revisionen aus svn:externals zu.</summary>
internal static class SvnExternalVorgabe
{
    /// <summary>Berücksichtigt beide SVN-Schreibweisen, zitierte Pfade und die ohne -r wirksame Peg-Revision.</summary>
    internal static bool TryReadRevision(string xml, string ziel, out string? revision)
    {
        revision = null;
        var dokument = XDocument.Parse(xml);
        if (dokument.Root?.Name != "properties") throw new FormatException("Ungültige External-Eigenschaften.");
        string zielpfad = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ziel));
        foreach (var eigentuemer in dokument.Root.Elements("target"))
        {
            string basis = eigentuemer.Attribute("path")?.Value ?? throw new FormatException("External-Eigentümer fehlt.");
            foreach (var eigenschaft in eigentuemer.Elements("property").Where(element => (string?)element.Attribute("name") == "svn:externals"))
            foreach (string zeile in eigenschaft.Value.Split('\n'))
            {
                var teile = Zerlege(zeile.TrimEnd('\r'));
                if (teile.Count == 0) continue;
                string? vorgabe = null;
                for (int index = 0; index < teile.Count; index++)
                {
                    if (!teile[index].StartsWith("-r", StringComparison.Ordinal)) continue;
                    if (vorgabe is not null) throw new FormatException("Mehrfache External-Revision.");
                    if (teile[index] == "-r")
                    {
                        if (index + 1 >= teile.Count) throw new FormatException("External-Revision fehlt.");
                        vorgabe = teile[index + 1];
                        teile.RemoveAt(index + 1);
                    }
                    else vorgabe = teile[index][2..];
                    teile.RemoveAt(index--);
                }
                if (teile.Count != 2) throw new FormatException("Ungültige External-Definition.");
                string adresse;
                string relativ;
                if (IstAdresse(teile[0])) { adresse = teile[0]; relativ = teile[1]; }
                else if (IstAdresse(teile[1])) { adresse = teile[1]; relativ = teile[0]; }
                else throw new FormatException("External-Adresse fehlt.");
                string externalPfad = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(basis, relativ)));
                if (!string.Equals(externalPfad, zielpfad, StringComparison.OrdinalIgnoreCase)) continue;
                if (vorgabe is null)
                {
                    int trennstelle = adresse.LastIndexOf('@');
                    if (trennstelle >= 0 && trennstelle < adresse.Length - 1)
                    {
                        string peg = adresse[(trennstelle + 1)..];
                        if (IstRevision(peg)) vorgabe = peg;
                    }
                }
                if (vorgabe is not null && !IstRevision(vorgabe)) throw new FormatException("Ungültige External-Revision.");
                revision = vorgabe is null or "HEAD" ? null : vorgabe;
                return true;
            }
        }
        return false;
    }

    /// <summary>SVN erlaubt absolute URLs und relativ zur Repository- oder Verzeichnisadresse angegebene URLs.</summary>
    private static bool IstAdresse(string wert) => wert.Contains("://", StringComparison.Ordinal)
        || wert.StartsWith("^/", StringComparison.Ordinal) || wert.StartsWith('/') || wert.StartsWith("../", StringComparison.Ordinal);

    /// <summary>Die eigentliche Auflösung von Datumsrevisionen übernimmt der SVN-Client.</summary>
    private static bool IstRevision(string wert) => wert == "HEAD" ||
        (wert.Length > 0 && wert.All(char.IsAsciiDigit)) || (wert.StartsWith('{') && wert.EndsWith('}'));

    /// <summary>Erhält Leerzeichen in zitierten Pfaden und die von SVN erlaubten maskierten Zeichen.</summary>
    private static List<string> Zerlege(string zeile)
    {
        var teile = new List<string>();
        var teil = new StringBuilder();
        char? zitat = null;
        for (int index = 0; index < zeile.Length; index++)
        {
            char zeichen = zeile[index];
            if (zeichen == '\\' && index + 1 < zeile.Length && (char.IsWhiteSpace(zeile[index + 1]) || zeile[index + 1] is '\\' or '\'' or '"'))
            {
                teil.Append(zeile[++index]);
                continue;
            }
            if (zitat.HasValue)
            {
                if (zeichen == zitat) zitat = null;
                else teil.Append(zeichen);
            }
            else if (zeichen is '\'' or '"') zitat = zeichen;
            else if (zeichen == '#' && teil.Length == 0) break;
            else if (char.IsWhiteSpace(zeichen))
            {
                if (teil.Length > 0) { teile.Add(teil.ToString()); teil.Clear(); }
            }
            else teil.Append(zeichen);
        }
        if (zitat.HasValue) throw new FormatException("Nicht geschlossenes External-Zitat.");
        if (teil.Length > 0) teile.Add(teil.ToString());
        return teile;
    }
}
