using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Fwdtt.App;

// FWDTT Plus 3.0 — Deep Premium + Windows Fluent + Rich Glassmorphism
// Unified design tokens for the entire application.
internal static class QwdttTheme
{
    internal const string Indigo = "indigo";
    internal const string Espresso = "espresso";
    internal const string Forest = "forest";

    internal static void Apply(ElementTheme theme, string palette)
    {
        bool light = theme == ElementTheme.Light;
        var accent = Accent(palette, light);
        var scheme = light
            ? new Scheme(
                Background: "#F5F3FA",
                Sidebar: "#FFFFFF",
                PrimarySurface: "#FFFFFF",
                SecondarySurface: "#EDEBF3",
                ElevatedSurface: "#E5E2ED",
                PrimaryAccent: accent.Primary,
                SecondaryAccent: accent.Secondary,
                DownloadAccent: "#3AB888",
                UploadAccent: "#9B6AE8",
                Success: "#3AB888",
                Warning: "#E8A838",
                Error: "#E05555",
                PrimaryText: "#1A181F",
                SecondaryText: "#75707D",
                Outline: "#C8C3D4",
                OutlineVariant: "#E0DBE8",
                GlassBackground: "#FFFFFFFF",
                GlassStroke: "#0000001A",
                GlassHighlight: "#FFFFFF80")
            : new Scheme(
                Background: "#101015",
                Sidebar: "#17171F",
                PrimarySurface: "#20202A",
                SecondarySurface: "#292935",
                ElevatedSurface: "#302F3C",
                PrimaryAccent: accent.Primary,
                SecondaryAccent: accent.Secondary,
                DownloadAccent: "#42D6A0",
                UploadAccent: "#A77AF5",
                Success: "#42D69B",
                Warning: "#F2B84B",
                Error: "#EF6262",
                PrimaryText: "#F4F2F8",
                SecondaryText: "#A7A2B0",
                Outline: "#3D3C48",
                OutlineVariant: "#2E2D38",
                GlassBackground: "#1A1A24CC",
                GlassStroke: "#FFFFFF1A",
                GlassHighlight: "#FFFFFF14");

        SetBrush("QwdttAppBackgroundBrush", scheme.Background);
        SetBrush("QwdttAppSurfaceBrush", scheme.Sidebar);
        SetBrush("QwdttPrimarySurfaceBrush", scheme.PrimarySurface);
        SetBrush("QwdttSecondarySurfaceBrush", scheme.SecondarySurface);
        SetBrush("QwdttElevatedSurfaceBrush", scheme.ElevatedSurface);
        SetBrush("QwdttPrimaryAccentBrush", scheme.PrimaryAccent);
        SetBrush("QwdttSecondaryAccentBrush", scheme.SecondaryAccent);
        SetBrush("QwdttDownloadAccentBrush", scheme.DownloadAccent);
        SetBrush("QwdttUploadAccentBrush", scheme.UploadAccent);
        SetBrush("QwdttSuccessBrush", scheme.Success);
        SetBrush("QwdttWarningBrush", scheme.Warning);
        SetBrush("QwdttErrorBrush", scheme.Error);
        SetBrush("QwdttTextPrimaryBrush", scheme.PrimaryText);
        SetBrush("QwdttTextSecondaryBrush", scheme.SecondaryText);
        SetBrush("QwdttOutlineBrush", scheme.Outline);
        SetBrush("QwdttOutlineVariantBrush", scheme.OutlineVariant);
        SetBrush("QwdttGlassBackgroundBrush", scheme.GlassBackground);
        SetBrush("QwdttGlassStrokeBrush", scheme.GlassStroke);
        SetBrush("QwdttGlassHighlightBrush", scheme.GlassHighlight);

        SetBrush("QwdttCardBrush", scheme.PrimarySurface);
        SetBrush("QwdttCardStrokeBrush", scheme.OutlineVariant);
        SetBrush("QwdttAppSurfaceVariantBrush", light ? "#E9E6F0" : "#24242E");
        SetBrush("QwdttPrimaryBrush", scheme.PrimaryAccent);
        SetBrush("QwdttOnPrimaryBrush", light ? "#FFFFFF" : "#F4F2F8");
        SetBrush("QwdttPrimaryContainerBrush", light ? accent.Soft : $"#3A2340");
        SetBrush("QwdttOnPrimaryContainerBrush", light ? "#24134A" : "#F4F2F8");
        SetBrush("QwdttSecondaryContainerBrush", light ? accent.Soft : $"#3A2340");
        SetBrush("QwdttOnSecondaryContainerBrush", light ? "#24134A" : "#F4F2F8");
        SetBrush("QwdttSecondaryBrush", scheme.SecondaryAccent);
        SetBrush("QwdttSuccessSoftBrush", light ? "#E0F7EC" : "#173B30");
        SetBrush("QwdttWarningSoftBrush", light ? "#FDF2DA" : "#3B2F17");
        SetBrush("QwdttErrorSoftBrush", light ? "#FBE3E5" : "#3D2024");
        SetBrush("QwdttAccentSoftBrush", light ? accent.Soft : "#2A2340");

        SetBrush("ApplicationPageBackgroundThemeBrush", scheme.Background);
        SetBrush("NavigationViewDefaultPaneBackground", scheme.Sidebar);
        SetBrush("NavigationViewExpandedPaneBackground", scheme.Sidebar);
        SetBrush("NavigationViewContentBackground", scheme.Background);
        SetBrush("CardBackgroundFillColorDefaultBrush", scheme.PrimarySurface);
        SetBrush("CardStrokeColorDefaultBrush", scheme.OutlineVariant);
        SetBrush("LayerFillColorDefaultBrush", scheme.PrimarySurface);
        SetBrush("LayerFillColorAltBrush", scheme.SecondarySurface);
        SetBrush("SolidBackgroundFillColorBaseBrush", scheme.Background);
        SetBrush("SolidBackgroundFillColorSecondaryBrush", scheme.PrimarySurface);
        SetBrush("SolidBackgroundFillColorTertiaryBrush", scheme.SecondarySurface);
        SetBrush("OptionalActionCardBackgroundBrush", light ? accent.Soft : "#2A2340");
        SetBrush("OptionalActionCardBorderBrush", scheme.OutlineVariant);

        SetBrush("AccentFillColorDefaultBrush", scheme.PrimaryAccent);
        SetBrush("AccentFillColorSecondaryBrush", scheme.PrimaryAccent);
        SetBrush("AccentFillColorTertiaryBrush", scheme.PrimaryAccent);
        SetBrush("AccentFillColorDisabledBrush", scheme.SecondarySurface);
        SetBrush("AccentTextFillColorPrimaryBrush", light ? "#FFFFFF" : "#F4F2F8");
        SetBrush("AccentTextFillColorSecondaryBrush", light ? "#FFFFFF" : "#F4F2F8");
        SetBrush("AccentTextFillColorDisabledBrush", scheme.SecondaryText);
        SetBrush("NavigationViewSelectionIndicatorForeground", scheme.PrimaryAccent);
    }

    private static (string Primary, string Secondary, string Soft) Accent(string palette, bool light) => palette switch
    {
        Espresso => light ? ("#B026C4", "#7C3AED", "#FBE7FE") : ("#E85BEF", "#9565F5", "#3A2340"),
        Forest => light ? ("#0F9D6E", "#0284C7", "#DDF7EC") : ("#42D69B", "#38BDF8", "#173B33"),
        _ => light ? ("#7C3AED", "#C026D3", "#EDE5FF") : ("#9565F5", "#E85BEF", "#2A2340")
    };

    private static void SetBrush(string key, string hex)
    {
        var color = Parse(hex);
        if (Application.Current.Resources[key] is SolidColorBrush existing)
            existing.Color = color;
        else
            Application.Current.Resources[key] = new SolidColorBrush(color);
    }

    internal static Windows.UI.Color Parse(string hex)
    {
        hex = hex.TrimStart('#');
        return Windows.UI.Color.FromArgb(255,
            Convert.ToByte(hex.Substring(0, 2), 16),
            Convert.ToByte(hex.Substring(2, 2), 16),
            Convert.ToByte(hex.Substring(4, 2), 16));
    }

    private sealed record Scheme(
        string Background,
        string Sidebar,
        string PrimarySurface,
        string SecondarySurface,
        string ElevatedSurface,
        string PrimaryAccent,
        string SecondaryAccent,
        string DownloadAccent,
        string UploadAccent,
        string Success,
        string Warning,
        string Error,
        string PrimaryText,
        string SecondaryText,
        string Outline,
        string OutlineVariant,
        string GlassBackground,
        string GlassStroke,
        string GlassHighlight);
}
