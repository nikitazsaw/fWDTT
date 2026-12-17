using Microsoft.Win32;

namespace Fwdtt.App;

internal sealed record UiPreferences(
    int Theme,
    string Palette,
    bool CompactMenu,
    bool Animations,
    string Effects,
    int StatsSeconds,
    int LogRetentionDays)
{
    internal const string Warm = "warm";
    internal const string Balanced = "balanced";
    internal const string Vivid = "vivid";

    // Premium Dark / Purple is the default identity of the app.
    internal static UiPreferences Default { get; } = new(2, QwdttTheme.Indigo, false, true, Balanced, 2, 30);

    internal static UiPreferences Load()
    {
        var value = Default;
        try
        {
            using var appearance = Registry.CurrentUser.OpenSubKey(@"Software\Fwdtt\Appearance");
            if (appearance?.GetValue("Theme") is int theme && theme is >= 0 and <= 2)
                value = value with { Theme = theme };
            // The old Espresso/Forest palettes are visual aliases of the same
            // Premium Purple identity. Normalise stored values on load.
            if (appearance?.GetValue("Palette") is string palette && palette is QwdttTheme.Indigo or QwdttTheme.Espresso or QwdttTheme.Forest)
                value = value with { Palette = QwdttTheme.Indigo };
        }
        catch { /* Defaults follow Windows when the preference is unavailable. */ }
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Fwdtt\Ui");
            if (key == null) return value;
            if (key.GetValue("CompactMenu") is int compact) value = value with { CompactMenu = compact != 0 };
            if (key.GetValue("Animations") is int animations) value = value with { Animations = animations != 0 };
            if (key.GetValue("Effects") is string effects && effects is Warm or Balanced or Vivid) value = value with { Effects = effects };
            if (key.GetValue("StatsSeconds") is int seconds && seconds is 1 or 2 or 5) value = value with { StatsSeconds = seconds };
            if (key.GetValue("LogRetentionDays") is int days && days is 7 or 30 or 90) value = value with { LogRetentionDays = days };
        }
        catch { /* Keep defaults. */ }
        return value;
    }

    internal void Save()
    {
        try
        {
            using (var appearance = Registry.CurrentUser.CreateSubKey(@"Software\Fwdtt\Appearance"))
            {
                appearance.SetValue("Theme", Theme);
                appearance.SetValue("Palette", Palette);
            }
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Fwdtt\Ui");
            key.SetValue("CompactMenu", CompactMenu ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("Animations", Animations ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("Effects", Effects, RegistryValueKind.String);
            key.SetValue("StatsSeconds", StatsSeconds, RegistryValueKind.DWord);
            key.SetValue("LogRetentionDays", LogRetentionDays, RegistryValueKind.DWord);
        }
        catch { /* The page reports that the preference could not be saved. */ }
    }
}
