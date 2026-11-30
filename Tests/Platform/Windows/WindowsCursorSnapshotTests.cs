using System.Runtime.Versioning;
using Hydra.Platform.Windows;

namespace Tests.Platform.Windows;

/// <summary>
/// A restart exits without disposing, so the cursors a slave blanked are put back through ShowAll. These touch
/// the real system cursors: each one blanks them for a moment and always puts them back.
/// </summary>
[TestFixture]
[SupportedOSPlatform("windows")]
public class WindowsCursorSnapshotTests
{
    [SetUp]
    public void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) Assert.Ignore("Windows only");
    }

    [Test]
    public void ShowAll_PutsBackAHiddenSnapshotsCursors()
    {
        using var snapshot = new WindowsCursorSnapshot();
        try
        {
            snapshot.Hide();
            Assume.That(snapshot.IsHidden, Is.True, "no blank cursor could be made");

            WindowsCursorSnapshot.ShowAll();

            Assert.That(snapshot.IsHidden, Is.False);
        }
        finally
        {
            snapshot.Show();
        }
    }

    [Test]
    public void ShowAll_LeavesNothingToRestoreOnceShown()
    {
        using var snapshot = new WindowsCursorSnapshot();
        snapshot.Hide();
        snapshot.Show();

        Assert.DoesNotThrow(WindowsCursorSnapshot.ShowAll);
        Assert.That(snapshot.IsHidden, Is.False);
    }
}
