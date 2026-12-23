// Dieser Treiber nutzt dieselben Produktklassen und Tests ohne die Windows-Desktop-Laufzeit.
if (args.Length != 2) throw new ArgumentException("Erwartet: <neues Testverzeichnis> <Verzeichnis mit svn und svnadmin>.");
int checks = 0;
SharedLockingTests.CheckArguments((success, description) =>
{
    if (!success) throw new InvalidOperationException(description);
    checks++;
    Console.WriteLine(description);
});
checks += await SharedLockingTests.RunRealAsync(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]));
Console.WriteLine($"Sperrprüfungen: {checks} erfolgreich.");
