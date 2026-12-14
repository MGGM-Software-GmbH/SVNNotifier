using System.Diagnostics;
using CHD.SVN_Notifier;

internal static class ExternalTests
{
    /// <summary>Eine wartende Eigenschaftsabfrage zur Auto-Update-Vorbereitung muss den UI-Dispatcher für manuelle Aufträge freihalten.</summary>
    internal static async Task PruefeVorbereitungAsync(string ausgabe, Action<bool, string> pruefe)
    {
        string wurzel = Path.Combine(ausgabe, "external-vorbereitung");
        string externalPfad = Path.Combine(wurzel, "external");
        string zweiterPfad = Path.Combine(wurzel, "zweite");
        Directory.CreateDirectory(Path.Combine(wurzel, ".svn"));
        Directory.CreateDirectory(Path.Combine(externalPfad, ".svn"));
        Directory.CreateDirectory(zweiterPfad);
        File.WriteAllText(Path.Combine(wurzel, ".svn", "wc.db"), "Isolierte Arbeitskopiemarkierung.");
        File.WriteAllText(Path.Combine(externalPfad, ".svn", "wc.db"), "Isolierte External-Markierung.");
        File.WriteAllText(Path.Combine(externalPfad, "hold-auto-properties"), "");
        var eintraege = Config.ReadSvnFolders();
        string svnPfad = Config.SVNpath;
        int zeitlimit = Config.SvnCommandTimeout;
        bool pause = Config.DoPauseAfterApplicationStartup;
        using var warteschlange = new System.Collections.Concurrent.BlockingCollection<Action>();
        var uiThread = new Thread(() => { foreach (var aktion in warteschlange.GetConsumingEnumerable()) aktion(); }) { IsBackground = true };
        uiThread.Start();
        Task AufUi(Action aktion)
        {
            var ende = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            warteschlange.Add(() => { try { aktion(); ende.SetResult(); } catch (Exception fehler) { ende.SetException(fehler); } });
            return ende.Task;
        }
        ApplicationCoordinator? koordinator = null;
        Task prueflauf = Task.CompletedTask;
        try
        {
            Config.SVNpath = Environment.ProcessPath!;
            Config.SvnCommandTimeout = 0;
            Config.DoPauseAfterApplicationStartup = false;
            Config.SaveSvnFolders(new System.ComponentModel.BindingList<SvnItem>
            {
                new(externalPfad, PathType.Directory) { AutoUpdate = true }, new(zweiterPfad, PathType.Directory)
            });
            await AufUi(() =>
            {
                koordinator = new ApplicationCoordinator(aktion => warteschlange.Add(aktion));
                prueflauf = koordinator.PollAsync();
            });
            var frist = DateTime.UtcNow.AddSeconds(15);
            while (!File.Exists(Path.Combine(wurzel, "propget.pid.ready")))
            {
                if (DateTime.UtcNow > frist) throw new TimeoutException("Auto-Update-Eigenschaftsabfrage startet nicht.");
                await Task.Delay(10);
            }
            try
            {
                await AufUi(() =>
                {
                    koordinator!.Suspended = true;
                    koordinator.CheckNow(koordinator.Folders.Single(eintrag => eintrag.Path == zweiterPfad));
                }).WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (TimeoutException) { throw new InvalidOperationException("External-Vorbereitung blockiert den Oberflächenthread."); }
            pruefe(true, "Die Auto-Update-Vorbereitung hält den UI-Dispatcher für manuelle Aufträge frei.");
            await prueflauf.WaitAsync(TimeSpan.FromSeconds(10));
            pruefe(!SvnTools.HasActiveOperations && !SvnTools.TakeCompleted().Any(),
                "Der manuelle Auftrag unterbricht die Eigenschaftsabfrage ohne anschließenden Auto-Update-Start.");
        }
        finally
        {
            File.Delete(Path.Combine(wurzel, "hold-propget"));
            if (koordinator is not null)
            {
                await AufUi(() => koordinator.Suspended = true).WaitAsync(TimeSpan.FromSeconds(10));
                await prueflauf.WaitAsync(TimeSpan.FromSeconds(10));
                await SvnTools.WaitForTrackedOperationsAsync().WaitAsync(TimeSpan.FromSeconds(10));
                SvnTools.TakeCompleted();
                await AufUi(koordinator.Dispose);
            }
            warteschlange.CompleteAdding();
            if (!uiThread.Join(TimeSpan.FromSeconds(10))) throw new TimeoutException("Test-Dispatcher beendet sich nicht.");
            Config.SVNpath = svnPfad;
            Config.SvnCommandTimeout = zeitlimit;
            Config.DoPauseAfterApplicationStartup = pause;
            Config.SaveSvnFolders(eintraege);
        }
    }

    /// <summary>Prüft ausschließlich eigene lokale Repositories mit zusätzlich überwachten Verzeichnis- und Datei-Externals.</summary>
    internal static async Task<int> RunAsync(string ausgabe, string svnVerzeichnis)
    {
        int pruefungen = 0;
        void Pruefe(bool bedingung, string meldung)
        {
            if (!bedingung) throw new InvalidOperationException(meldung);
            pruefungen++;
            Console.WriteLine("External: " + meldung);
        }
        string vorherigerSvnPfad = Config.SVNpath;
        string vorherigerTortoisePfad = Config.TortoiseSVNpath;
        bool vorherigeProtokollpflicht = Config.ChangeLogBeforeUpdate;
        string svn = Path.Combine(svnVerzeichnis, "svn.exe");
        string svnadmin = Path.Combine(svnVerzeichnis, "svnadmin.exe");
        string wurzel = Path.Combine(ausgabe, "externals");
        Directory.CreateDirectory(wurzel);
        string projektRepository = Path.Combine(wurzel, "projekt-repository");
        string bibliothekRepository = Path.Combine(wurzel, "bibliothek-repository");
        string projekt = Path.Combine(wurzel, "Projekt mit Leerzeichen");
        string autor = Path.Combine(wurzel, "autor");
        string separat = Path.Combine(wurzel, "unabhängige Bibliothek");
        await BefehlAsync(svnadmin, "create", projektRepository);
        await BefehlAsync(svnadmin, "create", bibliothekRepository);
        string projektUrl = new Uri(projektRepository + Path.DirectorySeparatorChar).AbsoluteUri.TrimEnd('/');
        string bibliothekUrl = new Uri(bibliothekRepository + Path.DirectorySeparatorChar).AbsoluteUri.TrimEnd('/');
        await BefehlAsync(svn, "checkout", bibliothekUrl, autor);
        Directory.CreateDirectory(Path.Combine(autor, "unterordner"));
        File.WriteAllText(Path.Combine(autor, "unterordner", "inhalt.txt"), "Revision eins");
        File.WriteAllText(Path.Combine(autor, "datei.txt"), "Revision eins");
        await BefehlAsync(svn, "add", Path.Combine(autor, "unterordner"), Path.Combine(autor, "datei.txt"));
        await BefehlAsync(svn, "commit", autor, "-m", "Isolierte External-Testdaten");
        await BefehlAsync(svn, "update", autor);
        string datum = System.Xml.Linq.XDocument.Parse(await BefehlAsync(svn, "info", "--xml", "-r", "1", bibliothekUrl))
            .Descendants("date").Single().Value;
        await BefehlAsync(svn, "checkout", projektUrl, projekt);
        string definition = Path.Combine(wurzel, "externals.txt");
        File.WriteAllText(definition, $"-r 1 {bibliothekUrl}@1 \"Bibliothek fest\"\n"
            + $"\"Bibliothek alt\" -r1 {bibliothekUrl}\n"
            + $"{bibliothekUrl}@1 BibliothekPeg\n-r1 {bibliothekUrl} \"pakete/Bibliothek tief\"\n"
            + $"-r1 {bibliothekUrl} Bibliothek@pin\n-r {{{datum}}} {bibliothekUrl} BibliothekDatum\n"
            + $"{bibliothekUrl} BibliothekAktuell\n");
        await BefehlAsync(svn, "propset", "svn:externals", "--file", definition, projekt);
        await BefehlAsync(svn, "commit", projekt, "-m", "Isolierte External-Definitionen");
        await BefehlAsync(svn, "update", projekt);
        // Datei-Externals müssen aus demselben Repository stammen.
        string dateiDefinition = "-r1 ^/datei.txt datei-extern.txt\n";
        await BefehlAsync(svn, "propset", "svn:externals", "--", dateiDefinition, autor);
        await BefehlAsync(svn, "commit", autor, "-m", "Isoliertes Datei-External");
        await BefehlAsync(svn, "update", autor);
        File.WriteAllText(Path.Combine(autor, "datei.txt"), "Revision drei");
        File.WriteAllText(Path.Combine(autor, "unterordner", "inhalt.txt"), "Revision drei");
        await BefehlAsync(svn, "commit", autor, "-m", "Isolierte neuere Bibliothek");
        await BefehlAsync(svn, "checkout", bibliothekUrl, separat);
        try
        {
            Config.SVNpath = svn;
            var haupt = new SvnItem(projekt, PathType.Directory);
            var unabhaengig = new SvnItem(separat, PathType.Directory);
            Pruefe(SvnTools.GetSvnFolderStatus(haupt) == SvnStatus.NeedUpdate, "Hauptprojekt erkennt das noch nicht aktualisierte ungebundene External.");
            foreach (string name in new[] { "Bibliothek fest", "Bibliothek alt", "BibliothekPeg", "pakete/Bibliothek tief", "Bibliothek@pin", "BibliothekDatum" })
            {
                var external = new SvnItem(Path.Combine(projekt, name), PathType.Directory);
                Pruefe(SvnTools.GetSvnFolderStatus(external) == SvnStatus.UpToDate, name + ": Festgelegte Revision bleibt bei zusätzlicher Überwachung aktuell.");
                Pruefe(SvnTools.GetRepositoryHeadRevision(external) == 1, name + ": Änderungsprotokoll beachtet die Revisionsvorgabe.");
                for (int wiederholung = 0; wiederholung < 2; wiederholung++)
                {
                    Pruefe(SvnTools.BeginUpdateSilently(external), name + ": Separates Update startet.");
                    await SvnTools.WaitForTrackedOperationsAsync();
                    Pruefe(!SvnTools.TakeCompleted().Single().updateError &&
                        File.ReadAllText(Path.Combine(external.Path, "datei.txt")) == "Revision eins", name + ": Separates Update erhält die Revisionsbindung.");
                    await BefehlAsync(svn, "update", projekt);
                    Pruefe(SvnTools.GetSvnFolderStatus(haupt) == SvnStatus.UpToDate && SvnTools.GetSvnFolderStatus(external) == SvnStatus.UpToDate,
                        name + ": Hauptprojekt und External bleiben nach abwechselnden Updates aktuell.");
                }
                var unterordner = new SvnItem(Path.Combine(external.Path, "unterordner"), PathType.Directory);
                var datei = new SvnItem(Path.Combine(unterordner.Path, "inhalt.txt"), PathType.File);
                Pruefe(SvnTools.GetSvnFolderStatus(unterordner) == SvnStatus.UpToDate && SvnTools.GetSvnFolderStatus(datei) == SvnStatus.UpToDate,
                    name + ": Unterordner und Dateien übernehmen dieselbe Revisionsbindung.");
                File.AppendAllText(Path.Combine(external.Path, "datei.txt"), " lokal");
                Pruefe(SvnTools.GetSvnFolderStatus(external) == SvnStatus.UpToDate_Modified && SvnTools.GetSvnFolderStatus(haupt) == SvnStatus.UpToDate_Modified,
                    name + ": Lokale Änderungen bleiben im External und im Hauptprojekt sichtbar.");
                await BefehlAsync(svn, "revert", Path.Combine(external.Path, "datei.txt") + "@");
                if (name is "Bibliothek fest" or "BibliothekDatum")
                {
                    await BefehlAsync(svn, "update", "-r", "3", external.Path);
                    Pruefe(SvnTools.GetSvnFolderStatus(external) == SvnStatus.NeedUpdate, "Ein von der Vorgabe abweichendes External wird erkannt.");
                    Pruefe(SvnTools.BeginUpdateSilently(external), "Die Korrektur eines abweichenden Externals startet.");
                    await SvnTools.WaitForTrackedOperationsAsync();
                    Pruefe(!SvnTools.TakeCompleted().Single().updateError && SvnTools.GetSvnFolderStatus(external) == SvnStatus.UpToDate,
                        "Das separate Update stellt die vorgegebene Revision wieder her.");
                    File.WriteAllText(Path.Combine(external.Path, "record-revision"), "");
                    Config.TortoiseSVNpath = Environment.ProcessPath!;
                    Config.ChangeLogBeforeUpdate = false;
                    Pruefe(SvnTools.Update(external, false) && File.ReadAllText(Path.Combine(external.Path, "revision-call")) == "/rev:1",
                        "Manuelles Aktualisieren übergibt die Revisionsvorgabe an TortoiseSVN.");
                    Pruefe(!SvnTools.TakeCompleted().Any(), "Der abgewartete manuelle Dialog hinterlässt keinen offenen Auftrag.");
                    File.Delete(Path.Combine(external.Path, "record-revision"));
                    File.Delete(Path.Combine(external.Path, "revision-call"));
                }
            }
            var aktuell = new SvnItem(Path.Combine(projekt, "BibliothekAktuell"), PathType.Directory);
            await BefehlAsync(svn, "update", "-r", "1", aktuell.Path);
            Pruefe(SvnTools.GetSvnFolderStatus(aktuell) == SvnStatus.NeedUpdate, "Ein ungebundenes External erkennt neuere Revisionen.");
            Pruefe(SvnTools.BeginUpdateSilently(aktuell), "Ein ungebundenes External kann separat aktualisiert werden.");
            await SvnTools.WaitForTrackedOperationsAsync();
            Pruefe(!SvnTools.TakeCompleted().Single().updateError && SvnTools.GetSvnFolderStatus(aktuell) == SvnStatus.UpToDate,
                "Ein ungebundenes External erreicht den neuesten Stand.");
            Pruefe(SvnTools.GetSvnFolderStatus(unabhaengig) == SvnStatus.UpToDate && SvnTools.GetRepositoryHeadRevision(unabhaengig) == 3,
                "Eine unabhängige Arbeitskopie behält ihren eigenen neuesten Stand.");
            await PruefeGemeinsameUeberwachungAsync(haupt, new SvnItem(Path.Combine(projekt, "Bibliothek fest"), PathType.Directory), Pruefe);
            var dateiExternal = new SvnItem(Path.Combine(autor, "datei-extern.txt"), PathType.File);
            Pruefe(SvnTools.GetSvnFolderStatus(dateiExternal) == SvnStatus.UpToDate && SvnTools.GetRepositoryHeadRevision(dateiExternal) == 1,
                "Ein zusätzlich überwachtes Datei-External beachtet seine relative Definition und Revisionsbindung.");
            Pruefe(SvnTools.BeginUpdateSilently(dateiExternal), "Ein separat überwachtes Datei-External kann aktualisiert werden.");
            await SvnTools.WaitForTrackedOperationsAsync();
            Pruefe(!SvnTools.TakeCompleted().Single().updateError && File.ReadAllText(dateiExternal.Path) == "Revision eins",
                "Das Datei-External bleibt nach dem separaten Update auf der vorgegebenen Revision.");
            string geaendert = File.ReadAllText(definition).Replace("-r 1 ", "-r 3 ");
            var eigenschaftsExternal = new SvnItem(Path.Combine(projekt, "Bibliothek fest"), PathType.Directory);
            await BefehlAsync(svn, "propset", "test:lokal", "Wert", eigenschaftsExternal.Path);
            Pruefe(SvnTools.GetSvnFolderStatus(eigenschaftsExternal) == SvnStatus.UpToDate_Modified,
                "Eine lokale Eigenschaftsänderung wird nicht mit einer eingehenden Änderung verwechselt.");
            await BefehlAsync(svn, "propdel", "test:lokal", eigenschaftsExternal.Path);
            await BefehlAsync(svn, "propset", "svn:externals", "--", File.ReadAllText(definition).Replace("-r 1 ", "-r 2 "), projekt);
            Pruefe(SvnTools.GetSvnFolderStatus(eigenschaftsExternal) == SvnStatus.NeedUpdate,
                "Eine ausschließlich in Repository-Eigenschaften abweichende Vorgabe wird erkannt.");
            Pruefe(SvnTools.BeginUpdateSilently(eigenschaftsExternal), "Das Update einer reinen Eigenschaftsänderung startet.");
            await SvnTools.WaitForTrackedOperationsAsync();
            Pruefe(!SvnTools.TakeCompleted().Single().updateError && SvnTools.GetSvnFolderStatus(eigenschaftsExternal) == SvnStatus.UpToDate,
                "Die reine Eigenschaftsänderung wird übernommen und bleibt anschließend synchronisiert.");
            await BefehlAsync(svn, "propset", "svn:externals", "--", geaendert, projekt);
            var umgebunden = new SvnItem(Path.Combine(projekt, "Bibliothek fest"), PathType.Directory);
            Pruefe(SvnTools.GetSvnFolderStatus(umgebunden) == SvnStatus.NeedUpdate && SvnTools.GetRepositoryHeadRevision(umgebunden) == 3,
                "Eine geänderte External-Vorgabe wird ohne Neustart neu eingelesen.");
            Pruefe(SvnTools.BeginUpdateSilently(umgebunden), "Das Update auf eine geänderte External-Revision startet.");
            await SvnTools.WaitForTrackedOperationsAsync();
            Pruefe(!SvnTools.TakeCompleted().Single().updateError && SvnTools.GetSvnFolderStatus(umgebunden) == SvnStatus.UpToDate,
                "Die geänderte Revisionsvorgabe wird übernommen.");
            string eingebettet = Path.Combine(projekt, "NichtExternal");
            await BefehlAsync(svn, "checkout", "-r", "1", bibliothekUrl, eingebettet);
            Pruefe(SvnTools.GetRepositoryHeadRevision(new SvnItem(eingebettet, PathType.Directory)) == 3,
                "Eine eingebettete unabhängige Arbeitskopie ohne External-Definition behält HEAD.");
            Pruefe(SvnTools.GetSvnFolderStatus(haupt) == SvnStatus.UpToDate_Modified,
                "Eine veraltete eingebettete Arbeitskopie ohne External-Definition löst kein Update des Hauptprojekts aus.");
            Config.SVNpath = Environment.ProcessPath!;
            foreach (string fehler in new[] { "fail-propget", "invalid-propget" })
            {
                string markierung = Path.Combine(projekt, fehler);
                File.WriteAllText(markierung, "");
                Pruefe(SvnTools.GetSvnFolderStatus(umgebunden) == SvnStatus.Error,
                    fehler + ": Eine unlesbare External-Vorgabe wird als Fehler gemeldet.");
                Pruefe(!SvnTools.BeginPreparedUpdateSilently(umgebunden),
                    fehler + ": Eine unlesbare External-Vorgabe verhindert ein Update ohne Revisionsbindung.");
                File.Delete(markierung);
            }
            using (var abbruch = new CancellationTokenSource())
            {
                string markierung = Path.Combine(projekt, "hold-propget");
                File.WriteAllText(markierung, "");
                var pruefung = Task.Run(() => SvnTools.GetSvnFolderStatus(umgebunden, abbruch.Token));
                var frist = DateTime.UtcNow.AddSeconds(15);
                while (!File.Exists(Path.Combine(projekt, "propget.pid.ready")))
                {
                    if (DateTime.UtcNow > frist) throw new TimeoutException("External-Eigenschaftsabfrage startet nicht.");
                    await Task.Delay(10);
                }
                abbruch.Cancel();
                Pruefe(await pruefung.WaitAsync(TimeSpan.FromSeconds(10)) is null,
                    "Eine laufende External-Eigenschaftsabfrage bleibt unterbrechbar.");
                File.Delete(markierung);
            }
            return pruefungen;
        }
        finally
        {
            Config.SVNpath = vorherigerSvnPfad;
            Config.TortoiseSVNpath = vorherigerTortoisePfad;
            Config.ChangeLogBeforeUpdate = vorherigeProtokollpflicht;
        }
    }

    /// <summary>Prüft wiederholte Prüfzyklen mit beiden aktivierten Einträgen und eingeschaltetem Auto-Update.</summary>
    private static async Task PruefeGemeinsameUeberwachungAsync(SvnItem projekt, SvnItem external, Action<bool, string> pruefe)
    {
        var eintraege = Config.ReadSvnFolders();
        bool pause = Config.DoPauseAfterApplicationStartup;
        bool benachrichtigungen = Config.ShowNotifications;
        try
        {
            Config.DoPauseAfterApplicationStartup = false;
            Config.ShowNotifications = true;
            projekt.Enabled = external.Enabled = true;
            projekt.AutoUpdate = external.AutoUpdate = true;
            Config.SaveSvnFolders(new System.ComponentModel.BindingList<SvnItem> { projekt, external });
            using var koordinator = new ApplicationCoordinator(aktion => aktion());
            var meldungen = new List<NotificationRequest>();
            koordinator.NotificationRequested += meldungen.Add;
            for (int zyklus = 0; zyklus < 3; zyklus++)
            {
                foreach (var eintrag in koordinator.Folders) koordinator.CheckNow(eintrag);
                await koordinator.PollAsync().WaitAsync(TimeSpan.FromSeconds(30));
                pruefe(koordinator.Folders.All(eintrag => eintrag.Enabled && eintrag.AutoUpdate && eintrag.Status == SvnStatus.UpToDate)
                    && !SvnTools.HasActiveOperations, "Beide aktivierten Auto-Update-Einträge bleiben im Prüfzyklus " + zyklus + " aktuell.");
                pruefe(meldungen.Count == 0 && koordinator.Errors.Count == 0,
                    "Der gemeinsame Prüfzyklus " + zyklus + " erzeugt keine falschen Update- oder Fehlermeldungen.");
            }
        }
        finally
        {
            Config.DoPauseAfterApplicationStartup = pause;
            Config.ShowNotifications = benachrichtigungen;
            Config.SaveSvnFolders(eintraege);
        }
    }

    /// <summary>Führt SVN nur für die in diesem Test erzeugten Repositories und Arbeitskopien aus.</summary>
    private static async Task<string> BefehlAsync(string programm, params string[] argumente)
    {
        var start = new ProcessStartInfo(programm) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in argumente) start.ArgumentList.Add(argument);
        using var prozess = Process.Start(start)!;
        var ausgabe = prozess.StandardOutput.ReadToEndAsync();
        var fehler = prozess.StandardError.ReadToEndAsync();
        await prozess.WaitForExitAsync();
        if (prozess.ExitCode != 0) throw new InvalidOperationException(await fehler);
        return await ausgabe;
    }
}
