using System.Diagnostics;

namespace Poe2Pricer.Core;

// A build put beside the program for installing, not one from the program's releases: a
// folder "poe2pricer-pending" next to the program's folder holds it, and the script
// "poe2pricer-tools\deploy-when-closed.ps1" there installs it. The script waits until the
// program has ended, copies the staged files over it, compares their hashes and starts the
// program again; the program itself only starts the script and ends. Without both nothing
// is offered.
public static class LocalUpdate
{
    private static string ProgramFolder => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    private static string Beside => Path.GetDirectoryName(ProgramFolder) ?? ProgramFolder;
    private static string Staged => Path.Combine(Beside, "poe2pricer-pending", "poe2pricer.exe");
    private static string Script => Path.Combine(Beside, "poe2pricer-tools", "deploy-when-closed.ps1");

    // A staged build and the script to install it are there.
    public static bool Ready => File.Exists(Staged) && File.Exists(Script);

    // Starts the script that installs the staged build once the program has ended; the caller
    // ends the program then. False: the script could not be started (the program goes on).
    public static bool Start(Action<string>? log = null)
    {
        try
        {
            // The program starts again in the tray; this mark asks the script to bring its
            // window up, also when a waiter started before the click installs the build.
            File.WriteAllText(Path.Combine(Beside, "poe2pricer-pending.show"), "");
            var start = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Beside,
            };
            foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", Script, "-Wait", "-Target", ProgramFolder })
                start.ArgumentList.Add(a);
            using var p = Process.Start(start);
            log?.Invoke($"Local update: installer started ({Script})");
            return p is not null;
        }
        catch (Exception e)
        {
            log?.Invoke("Local update failed to start: " + e.Message);
            return false;
        }
    }
}
