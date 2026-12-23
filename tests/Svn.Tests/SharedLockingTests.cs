using System.Diagnostics;
using CHD.SVN_Notifier;

internal static class SharedLockingTests
{
    /// <summary>Prüft die Prozessargumente unabhängig von SVN-Version, Dateisystem und Benutzerkonfiguration.</summary>
    internal static void CheckArguments(Action<bool, string> check)
    {
        foreach (string command in new[] { "status", "info", "propget", "diff" })
        foreach (bool separator in new[] { false, true })
        {
            string[] original = separator
                ? new[] { command, "--non-interactive", "--", "C:\\Test mit @ und Umlauten\\ä@" }
                : new[] { command, "--non-interactive" };
            string[] snapshot = original.ToArray();
            string[] actual = SvnOperationRunner.PrepareArguments(original, true);
            int position = separator ? Array.IndexOf(actual, "--") : actual.Length;
            check(actual[(position - 4)..position].SequenceEqual(new[]
            {
                "--config-option", "config:working-copy:exclusive-locking=false",
                "--config-option", "config:working-copy:exclusive-locking-clients="
            }), command + ": beide Sperroptionen vor dem Optionsabschluss, Separator=" + separator);
            check(actual.Take(position - 4).Concat(actual.Skip(position)).SequenceEqual(snapshot) && original.SequenceEqual(snapshot),
                command + ": Optionen, Ziel und Eingabearray bleiben erhalten.");
        }
        string[] configured = { "status", "--config-option", "config:working-copy:exclusive-locking=true",
            "--config-option", "config:working-copy:exclusive-locking-clients=svn", "--", "target@" };
        string[] corrected = SvnOperationRunner.PrepareArguments(configured, true);
        check(corrected[Array.IndexOf(corrected, "--") - 1] == "config:working-copy:exclusive-locking-clients=",
            "Die Lesevorgabe folgt auch bereits übergebenen Konfigurationsoptionen.");
        foreach (string command in new[] { "update", "commit", "cleanup" })
        {
            string[] original = { command, "--", "target@" };
            check(SvnOperationRunner.PrepareArguments(original, false).SequenceEqual(original), command + ": Schreibargumente unverändert.");
        }
        foreach (string command in new[] { "update", "commit", "cleanup", "log" })
        foreach (bool readOnly in new[] { false, true })
        {
            string[] original = { "/command:" + command, "/path:C:\\Test mit Leerzeichen\\" };
            check(SvnOperationRunner.PrepareArguments(original, readOnly, tortoiseSyntax: true).SequenceEqual(original),
                command + ": TortoiseSVN-Argumente unverändert, readOnly=" + readOnly);
        }
    }

    /// <summary>Vergleicht echte parallele SVN-Prozesse ausschließlich in einem selbst angelegten lokalen Repository.</summary>
    internal static async Task<int> RunRealAsync(string output, string svnDirectory)
    {
        string suffix = OperatingSystem.IsWindows() ? ".exe" : "";
        string svn = Path.Combine(svnDirectory, "svn" + suffix);
        string svnadmin = Path.Combine(svnDirectory, "svnadmin" + suffix);
        string root = Path.Combine(output, "shared-locking");
        if (Directory.Exists(root)) throw new IOException("Das Sperrtestverzeichnis muss neu sein: " + root);
        Directory.CreateDirectory(root);
        int checks = 0;
        void Check(bool success, string description)
        {
            if (!success) throw new InvalidOperationException(description);
            checks++;
            Console.WriteLine("SQLite-Sperrprobe: " + description);
        }
        string normal = Path.Combine(root, "normal-config");
        Directory.CreateDirectory(normal);
        // Kurzes Wartefenster für neue Clients; ältere SVN-Versionen verwenden ihr eigenes Zeitlimit.
        File.WriteAllText(Path.Combine(normal, "config"), "[working-copy]\nexclusive-locking=false\nexclusive-locking-clients=\nbusy-timeout=250\n");
        string repository = Path.Combine(root, "repository");
        string workingCopy = Path.Combine(root, "Arbeitskopie ä@");
        await RequireSuccessAsync(svnadmin, new[] { "create", repository });
        string url = new Uri(repository + Path.DirectorySeparatorChar).AbsoluteUri;
        await RequireSuccessAsync(svn, new[] { "checkout", "--config-dir", normal, "--", url, workingCopy });
        for (int index = 0; index < 1200; index++)
            File.WriteAllText(Path.Combine(workingCopy, $"file-{index:D5}.txt"), "Isolierte Sperrprobe.\n");
        await RequireSuccessAsync(svn, new[] { "add", "--force", "--config-dir", normal, "--", workingCopy + "@" });
        await RequireSuccessAsync(svn, new[] { "commit", "-m", "Isolierte Sperrprobe", "--config-dir", normal, "--", workingCopy + "@" });
        Console.WriteLine("SVN-Sperrtestclient: " + (await RequireSuccessAsync(svn, new[] { "--version", "--quiet", "--config-dir", normal })).Trim());

        foreach (var setting in new[] { (Name: "boolean", Boolean: true, Clients: false), (Name: "clients", Boolean: false, Clients: true), (Name: "both", Boolean: true, Clients: true) })
        {
            string config = Path.Combine(root, setting.Name + "-config");
            Directory.CreateDirectory(config);
            string configPath = Path.Combine(config, "config");
            string configText = $"[working-copy]\nexclusive-locking={setting.Boolean.ToString().ToLowerInvariant()}\nexclusive-locking-clients={(setting.Clients ? "other, svn" : "")}\nbusy-timeout=250\n";
            File.WriteAllText(configPath, configText);
            foreach (string[] command in new[]
            {
                new[] { "info", "--xml" }, new[] { "propget", "svn:externals", "--xml", "--recursive" },
                new[] { "diff", "--summarize", "--xml", "--ignore-properties", "--notice-ancestry", "-r", "BASE:HEAD" },
                new[] { "diff", "--properties-only", "-r", "BASE:HEAD" }
            })
            {
                string[] arguments = command.Concat(new[] { "--non-interactive", "--config-dir", config, "--", workingCopy + "@" }).ToArray();
                await RequireSuccessAsync(svn, SvnOperationRunner.PrepareArguments(arguments, true));
                Check(true, setting.Name + ": korrigierte Leseabfrage akzeptiert: " + string.Join(" ", command));
            }
            foreach (string variant in new[] { "inherited", "boolean-only", "clients-only", "corrected" })
            {
                string[] arguments = { "status", "-u", "--xml", "--verbose", "--non-interactive", "--config-dir", config, "--", workingCopy + "@" };
                if (variant == "corrected") arguments = SvnOperationRunner.PrepareArguments(arguments, true);
                else if (variant != "inherited")
                {
                    var values = arguments.ToList();
                    values.InsertRange(values.IndexOf("--"), new[] { "--config-option", variant == "boolean-only"
                        ? "config:working-copy:exclusive-locking=false" : "config:working-copy:exclusive-locking-clients=" });
                    arguments = values.ToArray();
                }
                bool blocked = variant switch
                {
                    "corrected" => false, "boolean-only" => setting.Clients,
                    "clients-only" => setting.Boolean, _ => setting.Boolean || setting.Clients
                };
                await CheckParallelAsync(svn, normal, workingCopy, arguments, blocked, setting.Name + "/" + variant, Check);
            }
            Check(File.ReadAllText(configPath) == configText, setting.Name + ": isolierte Ausgangskonfiguration unverändert.");
        }
        return checks;
    }

    /// <summary>Hält nur die Ausgabe eines echten Statusprozesses an, während ein zweiter SVN-Prozess eine Eigenschaft schreibt.</summary>
    private static async Task CheckParallelAsync(string svn, string normal, string workingCopy, string[] arguments,
        bool blocked, string description, Action<bool, string> check)
    {
        using var reader = Start(svn, arguments);
        Task<string> readerError = reader.StandardError.ReadToEndAsync();
        Process? writer = null;
        try
        {
            // Nach der ersten versionierten Ausgabe ist wc.db geöffnet. Die restliche XML-Ausgabe füllt die Pipe.
            while (true)
            {
                string? line = await reader.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
                if (line is null) throw new IOException("Status endet vor der Sperrprobe: " + await readerError);
                if (line.Contains("<wc-status", StringComparison.Ordinal)) break;
            }
            check(!reader.HasExited, description + ": Hintergrundstatus während der Schreibprobe aktiv.");
            string[] writeArguments = { "propset", "notifier-lock-test", description, "--non-interactive", "--config-dir", normal, "--", workingCopy + "@" };
            writer = Start(svn, writeArguments);
            Task<string> writerOutput = writer.StandardOutput.ReadToEndAsync();
            Task<string> writerError = writer.StandardError.ReadToEndAsync();
            await writer.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            string error = await writerError;
            check(blocked ? writer.ExitCode != 0 && error.Contains("database is locked", StringComparison.OrdinalIgnoreCase) : writer.ExitCode == 0,
                description + (blocked ? ": paralleler SVN-Schreibzugriff meldet database is locked." : ": paralleler SVN-Schreibzugriff erfolgreich.") + (blocked ? "" : error));
            await writerOutput;
            check(!reader.HasExited, description + ": Statusprozess hält das Testfenster weiterhin offen.");
            await reader.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await reader.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            check(reader.ExitCode == 0, description + ": Hintergrundstatus endet mit Exit 0. " + await readerError);
            if (blocked) await RequireSuccessAsync(svn, writeArguments);
            string property = await RequireSuccessAsync(svn, new[] { "propget", "notifier-lock-test", "--config-dir", normal, "--", workingCopy + "@" });
            check(property.Trim() == description, description + ": geschriebene Eigenschaft nachgelesen.");
        }
        finally
        {
            if (writer is not null)
            {
                if (!writer.HasExited) { writer.Kill(entireProcessTree: true); await writer.WaitForExitAsync(); }
                writer.Dispose();
            }
            if (!reader.HasExited) { reader.Kill(entireProcessTree: true); await reader.WaitForExitAsync(); }
        }
    }

    /// <summary>Startet ausschließlich den angegebenen Testclient mit getrennten Argumenten und englischen Diagnosen.</summary>
    private static Process Start(string executable, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["LC_ALL"] = "C.UTF-8";
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new IOException("SVN-Testprozess konnte nicht starten.");
    }

    /// <summary>Beendet hängende Testprozesse vor der Freigabe und meldet jede fehlgeschlagene Testvorbereitung.</summary>
    private static async Task<string> RequireSuccessAsync(string executable, string[] arguments)
    {
        using var process = Start(executable, arguments);
        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            if (process.ExitCode != 0) throw new IOException("SVN-Testvorbereitung fehlgeschlagen: " + await error);
            return await output;
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }
}
