using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>What became of a requested shortcut.</summary>
internal enum HotkeyState
{
    /// <summary>No shortcut is set.</summary>
    None,
    /// <summary>Registered, and pressing it works.</summary>
    Ok,
    /// <summary>The text is not a valid combination (see <see cref="HotkeySpec"/>).</summary>
    Invalid,
    /// <summary>The same combination as the overlay's Ctrl+Shift+O while that one is on.</summary>
    SameAsOverlay,
    /// <summary>Another program (or Windows) already owns the combination: RegisterHotKey refused it.</summary>
    Conflict,
}

/// <summary>
/// Global hotkeys, delivered through one message-only window: Ctrl+Shift+O (show / hide the overlay; a fixed
/// combination, as before) and the user's own "show the window" shortcut (none by default, set in Settings). They
/// work while a game has focus. A refused registration is reported, never ignored.
/// </summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const int OverlayId = 0x524C; // "RL"
    const int ShowId = 0x524D;
    const int TrialId = 0x524E; // used only to ask "would this combination be accepted?"
    const uint MOD_NOREPEAT = 0x4000;
    const uint MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, VK_O = 0x4F;
    const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    readonly Action _onOverlay;
    readonly Action? _onShow;
    bool _overlayRegistered;
    string _showRegistered = ""; // canonical text of the combination that is registered now

    public HotkeyWindow(Action onOverlayPress, Action? onShowPress = null)
    {
        _onOverlay = onOverlayPress;
        _onShow = onShowPress;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // message-only window
    }

    /// <summary>The overlay's Ctrl+Shift+O.</summary>
    public void SetEnabled(bool on)
    {
        if (on && !_overlayRegistered) _overlayRegistered = RegisterHotKey(Handle, OverlayId, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_O);
        else if (!on && _overlayRegistered) { UnregisterHotKey(Handle, OverlayId); _overlayRegistered = false; }
    }

    /// <summary>The combination now registered for "show the window" (empty when none).</summary>
    public string ShowCombo => _showRegistered;

    /// <summary>Last result of <see cref="SetShow"/>.</summary>
    public HotkeyState ShowState { get; private set; } = HotkeyState.None;

    /// <summary>Registers (or, for an empty text, clears) the "show the window" shortcut. Call on the UI thread.</summary>
    public HotkeyState SetShow(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) { Release(); return ShowState = HotkeyState.None; }
        if (!HotkeySpec.TryParse(spec, out uint mods, out uint vk, out string canonical)) { Release(); return ShowState = HotkeyState.Invalid; }
        if (_showRegistered == canonical) return ShowState = HotkeyState.Ok; // already ours
        Release();
        if (IsOverlayCombo(mods, vk) && _overlayRegistered) return ShowState = HotkeyState.SameAsOverlay;
        if (!RegisterHotKey(Handle, ShowId, mods | MOD_NOREPEAT, vk)) return ShowState = HotkeyState.Conflict;
        _showRegistered = canonical;
        return ShowState = HotkeyState.Ok;
    }

    /// <summary>Would this combination be accepted right now? Registers it for an instant and lets it go again. UI thread.</summary>
    public HotkeyState Check(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return HotkeyState.None;
        if (!HotkeySpec.TryParse(spec, out uint mods, out uint vk, out string canonical)) return HotkeyState.Invalid;
        if (canonical == _showRegistered) return HotkeyState.Ok;
        if (IsOverlayCombo(mods, vk) && _overlayRegistered) return HotkeyState.SameAsOverlay;
        if (!RegisterHotKey(Handle, TrialId, mods | MOD_NOREPEAT, vk)) return HotkeyState.Conflict;
        UnregisterHotKey(Handle, TrialId);
        return HotkeyState.Ok;
    }

    static bool IsOverlayCombo(uint mods, uint vk) => vk == VK_O && mods == (HotkeySpec.Ctrl | HotkeySpec.Shift);

    void Release()
    {
        if (_showRegistered.Length > 0) UnregisterHotKey(Handle, ShowId);
        _showRegistered = "";
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == OverlayId) _onOverlay();
            else if (id == ShowId && _showRegistered.Length > 0) _onShow?.Invoke();
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        SetEnabled(false);
        Release();
        DestroyHandle();
    }
}
