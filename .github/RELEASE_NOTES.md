SVN Notifier 3.1.0.11

- SVN-Leseabfragen übersteuern konfigurierte exklusive SQLite-Dauersperren pro Prozess mit `exclusive-locking=false` und einer leeren `exclusive-locking-clients`-Liste. Status, Revisionsabfragen, External-Eigenschaften und beide Revisionsvergleiche verwenden die Vorgaben vor dem Optionsabschluss `--`.
- Manuell ausgelöste Leseabfragen und die Lesevorbereitung von Updates erhalten dieselbe Vorgabe. Schreibende Updates, TortoiseSVN-Dialoge und globale SVN-Einstellungen erhalten keine zusätzlichen Änderungen. Notwendige kurze SQLite-Sperren bleiben aktiv; weder WAL noch ein Abschalten von Dateisperren werden verwendet.

Die SVN-Auswertung beider Optionen wurde im Quellcode von 1.8.19 und 1.14.3 geprüft. Isolierte Gegenproben verwenden ein selbst angelegtes lokales Repository und echte parallele Status- und Schreibprozesse. Sie erfassen jeden Konfigurationsschalter, ihre Kombination und die unzureichenden einzelnen Overrides. Regressionstests prüfen zusätzlich die Argumente der Leseabfragen sowie unveränderte Schreib- und Dialogaufrufe.

Die Änderung ist eine Vorsorge gegen konfigurierte exklusive Dauersperren. Eine Verursachung oder Behebung des einmal beobachteten S10-I/O-Fehlers mit fehlgeschlagenem Rollback ist nicht nachgewiesen. Gemischte Windows-/Linux-Zugriffe über 9p/DrvFS bleiben von dessen Dateisystem- und Sperrverhalten abhängig. Externe SVN-Prozesse werden weiterhin nicht über die Notifier-Reservierungsdatei koordiniert.

Voraussetzungen: Windows 10 Version 1809 oder neuer, normaler Start ohne Administratorrechte sowie separat installiertes `svn.exe` und TortoiseSVN. Beide portablen ZIP-Pakete enthalten die .NET-Laufzeit. Für automatische Programmupdates ist Schreibzugriff auf den Programmordner erforderlich. Die EXE-Dateien sind nicht digital signiert; `SHA256SUMS.txt` enthält die Paketprüfsummen.
