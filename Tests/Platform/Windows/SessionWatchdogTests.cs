using System.Diagnostics;
using System.Runtime.Versioning;
using Hydra.Platform;
using Hydra.Platform.Windows;
using Microsoft.Win32.SafeHandles;

namespace Tests.Platform.Windows;

/// <summary>
/// A session child that exits to restart is told apart from one that crashed by its exit code, read back from
/// the real process handle the watchdog holds.
/// </summary>
[TestFixture]
[SupportedOSPlatform("windows")]
public class SessionWatchdogTests
{
    [SetUp]
    public void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) Assert.Ignore("Windows only");
    }

    [Test]
    public void AChildExitingWithTheRestartCode_IsARestartRequest()
    {
        Assert.That(ExitCodeOf(ProcessRestart.SessionChildRestartExitCode), Is.EqualTo((uint)ProcessRestart.SessionChildRestartExitCode));
        Assert.That(SessionWatchdog.IsRestartRequest((uint)ProcessRestart.SessionChildRestartExitCode), Is.True);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void AChildExitingOtherwise_IsACrash(int code)
    {
        Assert.That(SessionWatchdog.IsRestartRequest(ExitCodeOf(code)), Is.False);
    }

    [Test]
    public void ARunningChild_HasNoExitCode()
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            using var handle = new SafeProcessHandle(process.Handle, ownsHandle: false);
            Assert.That(Win32Session.TryGetExitCode(handle, out _), Is.False);
        }
        finally
        {
            process.Kill();
        }
    }

    private static uint ExitCodeOf(int code)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c exit {code}") { CreateNoWindow = true, UseShellExecute = false })!;
        process.WaitForExit();
        using var handle = new SafeProcessHandle(process.Handle, ownsHandle: false);
        Assert.That(Win32Session.TryGetExitCode(handle, out var exitCode), Is.True);
        return exitCode;
    }
}
