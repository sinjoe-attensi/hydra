namespace Hydra.Platform.Windows;

// saves the current system cursors, replaces them with a blank, and restores them on demand.
// (SPI_SETCURSORS reloads from HKCU which maps to the wrong user when running under a winlogon token)
internal sealed class WindowsCursorSnapshot : IDisposable
{
    private static readonly uint[] AllCursorIds =
    [
        NativeMethods.OCR_NORMAL, NativeMethods.OCR_IBEAM, NativeMethods.OCR_WAIT, NativeMethods.OCR_CROSS, NativeMethods.OCR_UP,
        NativeMethods.OCR_SIZENWSE, NativeMethods.OCR_SIZENESW, NativeMethods.OCR_SIZEWE, NativeMethods.OCR_SIZENS,
        NativeMethods.OCR_SIZEALL, NativeMethods.OCR_NO, NativeMethods.OCR_HAND, NativeMethods.OCR_APPSTARTING,
    ];

    // snapshots whose blank is in place. The blank is system-wide and outlives the process, so a process leaving
    // without disposing (a restart's Environment.Exit) would leave it behind for the next one, which never hid it
    private static readonly HashSet<WindowsCursorSnapshot> Hidden = [];

    private nint[]? _saved;
    public bool IsHidden { get; private set; }

    // puts back the cursors every hidden snapshot saved — the user's own, which SPI_SETCURSORS cannot reload from
    // a winlogon token. For a process about to exit without disposing.
    internal static void ShowAll()
    {
        WindowsCursorSnapshot[] hidden;
        lock (Hidden) hidden = [.. Hidden];
        foreach (var snapshot in hidden) snapshot.Show();
    }

    public unsafe void Hide()
    {
        if (IsHidden) return;

        var ids = AllCursorIds;
        DestroySaved();
        _saved = new nint[ids.Length];
        for (var i = 0; i < ids.Length; i++)
        {
            var shared = NativeMethods.LoadCursor(nint.Zero, (nint)ids[i]);
            _saved[i] = shared != nint.Zero ? NativeMethods.CopyCursor(shared) : nint.Zero;
        }

        byte andMask = 0xFF;
        byte xorMask = 0x00;
        var blank = NativeMethods.CreateCursor(nint.Zero, 0, 0, 1, 1, &andMask, &xorMask);
        if (blank == nint.Zero) return;
        foreach (var id in ids)
        {
            var copy = NativeMethods.CopyCursor(blank);
            if (copy != nint.Zero && !NativeMethods.SetSystemCursor(copy, id))
                NativeMethods.DestroyCursor(copy);
        }
        NativeMethods.DestroyCursor(blank);
        IsHidden = true;
        lock (Hidden) Hidden.Add(this);
    }

    public void Show()
    {
        if (!IsHidden) return;
        Restore();
        IsHidden = false;
        lock (Hidden) Hidden.Remove(this);
    }

    private void Restore()
    {
        if (_saved == null) return;
        var ids = AllCursorIds;
        for (var i = 0; i < ids.Length; i++)
        {
            if (_saved[i] == nint.Zero) continue;
            // SetSystemCursor takes ownership; pass a fresh copy so we keep our saved handle
            var copy = NativeMethods.CopyCursor(_saved[i]);
            if (copy != nint.Zero && !NativeMethods.SetSystemCursor(copy, ids[i]))
                NativeMethods.DestroyCursor(copy);
        }
    }

    // last-resort crash recovery — reloads defaults from the registry
    internal static void RestoreDefaults() =>
        NativeMethods.SystemParametersInfo(NativeMethods.SPI_SETCURSORS, 0, nint.Zero, 0);

    public void Dispose()
    {
        if (IsHidden) Restore();
        IsHidden = false;
        lock (Hidden) Hidden.Remove(this);
        DestroySaved();
    }

    private void DestroySaved()
    {
        if (_saved == null) return;
        foreach (var h in _saved)
            if (h != nint.Zero) NativeMethods.DestroyCursor(h);
        _saved = null;
    }
}
