namespace ResourceLens;

/// <summary>
/// The text form of a global shortcut ("Ctrl+Alt+R"): strict parsing and one canonical spelling. Anything that is not
/// a plain combination of modifiers and one key from the list below is refused, so a damaged settings file or a
/// request from the page can never register something unexpected.
/// </summary>
internal static class HotkeySpec
{
    public const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4, Win = 0x8; // the MOD_* values of RegisterHotKey

    static readonly Dictionary<string, uint> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
    };

    /// <summary>
    /// "Ctrl+Alt+R" → modifiers, virtual-key code and the canonical text. Needs at least one of Ctrl, Alt or Win (Shift
    /// alone would take over ordinary typing) and exactly one key: A–Z, 0–9, F1–F24 or one of the named keys.
    /// </summary>
    public static bool TryParse(string? text, out uint mods, out uint vk, out string canonical)
    {
        mods = 0; vk = 0; canonical = "";
        if (text is not { Length: > 0 and <= 40 } || text.Any(char.IsControl)) return false;
        bool haveKey = false;
        string key = "";
        foreach (string raw in text.Split('+'))
        {
            string tok = raw.Trim();
            if (tok.Length == 0) return false;
            uint m = tok.ToLowerInvariant() switch
            {
                "ctrl" or "control" => Ctrl, "alt" => Alt, "shift" => Shift, "win" or "windows" or "meta" => Win, _ => 0,
            };
            if (m != 0)
            {
                if ((mods & m) != 0) return false;
                mods |= m;
                continue;
            }
            if (haveKey) return false;
            if (tok.Length == 1 && char.IsAsciiLetter(tok[0])) { vk = char.ToUpperInvariant(tok[0]); key = tok.ToUpperInvariant(); }
            else if (tok.Length == 1 && char.IsAsciiDigit(tok[0])) { vk = tok[0]; key = tok; }
            else if (tok.Length is 2 or 3 && (tok[0] is 'f' or 'F') && int.TryParse(tok.AsSpan(1), System.Globalization.NumberStyles.None,
                         System.Globalization.CultureInfo.InvariantCulture, out int f) && f is >= 1 and <= 24) { vk = 0x70u + (uint)f - 1; key = "F" + f; }
            else if (Named.FirstOrDefault(kv => kv.Key.Equals(tok, StringComparison.OrdinalIgnoreCase)) is { Key: not null } kvp && kvp.Value != 0)
            { vk = kvp.Value; key = kvp.Key; }
            else return false;
            haveKey = true;
        }
        if (!haveKey || (mods & (Ctrl | Alt | Win)) == 0) return false;
        canonical = string.Join('+', new[]
        {
            (mods & Ctrl) != 0 ? "Ctrl" : null, (mods & Alt) != 0 ? "Alt" : null, (mods & Shift) != 0 ? "Shift" : null,
            (mods & Win) != 0 ? "Win" : null, key,
        }.Where(x => x is not null));
        return true;
    }
}
