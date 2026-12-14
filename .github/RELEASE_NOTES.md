SVN Notifier 3.1.0.9

- Hauptprojekte und ihre eingebundenen Externals können gleichzeitig überwacht werden, auch mit eingeschaltetem Auto-Update für beide Einträge. Gegenseitige Updates zwischen der festgelegten External-Revision und dem neuesten Stand werden verhindert.
- Ein separat eingetragener External-Pfad beachtet die lokal in `svn:externals` festgelegte Revision bei Statusprüfung, Änderungsprotokoll sowie stillen und manuellen Updates. Das gilt auch für Unterordner, Dateien und Datei-Externals.
- Explizite Revisionsnummern, Datumsrevisionen sowie ohne eigene `-r`-Angabe wirksame Peg-Revisionen werden berücksichtigt. Änderungen an den Definitionen werden ohne Neustart neu eingelesen.
- Ungebundene Externals und unabhängige Arbeitskopien folgen weiterhin ihrem eigenen neuesten Stand. Lokale Änderungen bleiben beim Hauptprojekt und beim External sichtbar. Unlesbare External-Vorgaben werden als Fehler gemeldet und verhindern ein Update ohne Revisionsbindung.

Isolierte lokale SVN-Tests prüfen wiederholte abwechselnde Updates von Hauptprojekt und External, beide aktivierten Auto-Update-Einträge im Anwendungskoordinator, alte und neue External-Schreibweisen, zitierte und verschachtelte Pfade, `@` im Pfad, Revisionsbindungen, lokale Änderungen, geänderte Definitionen, unabhängige Arbeitskopien sowie Fehler und Abbruch der Eigenschaftsabfrage. Benutzer-Repositories werden dabei nicht verändert.

Voraussetzungen: Windows 10 Version 1809 oder neuer, normaler Start ohne Administratorrechte sowie separat installiertes `svn.exe` und TortoiseSVN. Beide portablen ZIP-Pakete enthalten die .NET-Laufzeit. Für automatische Programmupdates ist Schreibzugriff auf den Programmordner erforderlich. Die EXE-Dateien sind nicht digital signiert; `SHA256SUMS.txt` enthält die Paketprüfsummen.
