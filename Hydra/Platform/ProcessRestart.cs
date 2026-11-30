using System.Diagnostics;
using System.Runtime.InteropServices;
using Cathedral.Utils;

namespace Hydra.Platform;

internal static partial class ProcessRestart
{
    private static readonly Toggle Restarting = new(); // one-shot latch — restart already initiated

    // exit code a Windows session child uses to ask the service's SessionWatchdog for a fresh child
    internal const int SessionChildRestartExitCode = 75;

    // a Windows session child is relaunched by the service's SessionWatchdog when it exits, so starting its own
    // replacement as well leaves two processes on the relay under one hostname, kicking each other off
    internal static bool StartsOwnReplacement(bool isWindows, bool isSessionChild) => !(isWindows && isSessionChild);

    internal static void Restart()
    {
        // one restart only — a racing caller (NetworkWatcher + SelfUpdater, or an event burst) must not
        // spawn a second process (Windows) before Environment.Exit runs
        if (!Restarting.TrySet()) return;

        // neither exit below disposes, so a cursor hidden while this machine is a slave would stay blank
        if (OperatingSystem.IsWindows())
            Windows.WindowsCursorSnapshot.ShowAll();

        if (!StartsOwnReplacement(OperatingSystem.IsWindows(), RunMode.IsSessionChild))
            Environment.Exit(SessionChildRestartExitCode);

        var exePath = Environment.ProcessPath!;

        if (OperatingSystem.IsWindows())
        {
            // windows has no exec() — start a new process and exit
            var info = new ProcessStartInfo { FileName = exePath, UseShellExecute = false };
            foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
                info.ArgumentList.Add(arg);
            try
            {
                Process.Start(info);
            }
            catch
            {
                Restarting.TryReset(); // spawn failed — don't latch out a later retry
                throw;
            }
            Environment.Exit(0);
        }
        else
        {
            DropDiagnosticEndpoint(Path.GetTempPath(), Environment.ProcessId);

            // exec() replaces the process image in-place — same PID, same process group, terminal grip preserved
            var args = Environment.GetCommandLineArgs();
            var argv = new string?[args.Length + 1]; // null-terminated
            Array.Copy(args, argv, args.Length);
            _ = Execv(exePath, argv);
            Environment.Exit(1); // Execv only returns on failure
        }
    }

    // Unlinks this process's diagnostic IPC files before exec() replaces the image. The runtime names them
    // from the PID and start time, which exec() keeps, so the new image would fail to bind its own socket
    // and have no endpoint for dotnet-dump, dotnet-counters or dotnet-trace.
    internal static void DropDiagnosticEndpoint(string tempDir, int pid)
    {
        var mine = $"-{pid}-";
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(tempDir))
            {
                var name = Path.GetFileName(entry);
                if (!name.Contains(mine, StringComparison.Ordinal)) continue;
                if (!name.StartsWith("dotnet-diagnostic-", StringComparison.Ordinal)
                    && !name.StartsWith("clr-debug-pipe-", StringComparison.Ordinal)) continue;

                try { File.Delete(entry); }
                catch (IOException) { /* the restart matters more than the tidying */ }
                catch (UnauthorizedAccessException) { /* not ours to delete */ }
            }
        }
        catch (IOException) { /* no temp dir to sweep */ }
        catch (UnauthorizedAccessException) { /* temp dir unreadable */ }
    }

    [LibraryImport("libc", EntryPoint = "execv", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Execv(string pathname, string?[] argv);
}
