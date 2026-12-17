using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Fwdtt.App;

// FWDTT Plus — Premium Dark / Purple design system.
// All palettes resolve to the same violet identity; legacy palette names are
// kept so existing preference values stay readable.
internal static class QwdttTheme
{
    internal const string Indigo = "indigo";
    internal const string Espresso = "espresso";
    internal const string Forest = "forest";

    internal static void Apply(ElementTheme theme, string palette)
    {
        bool light = theme == ElementTheme.Light;
        var scheme = light
            ? new Scheme(
                Background: "#F4F1FA",
                Sidebar: "#FFFFFF",
                PrimarySurface: "#FFFFFF",
                SecondarySurface: "#F0ECF8",
                ElevatedSurface: "#E7E0F5",
                PrimaryAccent: "#7C3AED",
                SecondaryAccent: "#A678FF",
                DownloadAccent: "#1FAE82",
                UploadAccent: "#8B5CF6",
                Success: "#1FAE82",
                Warning: "#C98A20",
                Error: "#DC4759",
                PrimaryText: "#181326",
                SecondaryText: "#706B80",
                Outline: "#C9C2DB",
                OutlineVariant: "#E3DDF0")
            : new Scheme(
                Background: "#090910",
                Sidebar: "#0D0D17",
                PrimarySurface: "#11111B",
                SecondarySurface: "#171724",
                ElevatedSurface: "#1E1E30",
                PrimaryAccent: "#914FFF",
                SecondaryAccent: "#B18AFF",
                DownloadAccent: "#43D6A5",
                UploadAccent: "#B18AFF",
                Success: "#43D6A5",
                Warning: "#F5B955",
                Error: "#FF6474",
                PrimaryText: "#F5F2FF",
                SecondaryText: "#9994AA",
                Outline: "#3B3852",
                OutlineVariant: "#242438");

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

        SetBrush("QwdttCardBrush", scheme.PrimarySurface);
        SetBrush("QwdttCardStrokeBrush", light ? "#E3DDF0" : "#25253A");
        SetBrush("QwdttAppSurfaceVariantBrush", light ? "#EFEBF8" : "#171724");
        SetBrush("QwdttPrimaryBrush", scheme.PrimaryAccent);
        SetBrush("QwdttOnPrimaryBrush", "#FFFFFF");
        SetBrush("QwdttPrimaryContainerBrush", light ? "#F0E7FF" : "#1B1630");
        SetBrush("QwdttOnPrimaryContainerBrush", light ? "#24134A" : "#F5F2FF");
        SetBrush("QwdttSecondaryContainerBrush", light ? "#EDE5FF" : "#241C3D");
        SetBrush("QwdttOnSecondaryContainerBrush", light ? "#24134A" : "#F5F2FF");
        SetBrush("QwdttSecondaryBrush", scheme.SecondaryAccent);
        SetBrush("QwdttSuccessSoftBrush", light ? "#DDF7EC" : "#14362F");
        SetBrush("QwdttWarningSoftBrush", light ? "#FDF2DA" : "#3B2F17");
        SetBrush("QwdttErrorSoftBrush", light ? "#FBE3E5" : "#3D1F2A");
        SetBrush("QwdttAccentSoftBrush", light ? "#EDE5FF" : "#251C42");

        if (light)
        {
            SetGradient("QwdttAccentGradientBrush", ("#7C3AED", 0), ("#7C3AED", 0.5), ("#7C3AED", 1));
            SetGradient("QwdttButtonGradientBrush", ("#7C3AED", 0), ("#7C3AED", 0.5), ("#7C3AED", 1));
            SetBrush("QwdttSidebarCardBrush", "#FFFFFF");
            SetBrush("QwdttSidebarCardStrokeBrush", "#E3DDF0");
            SetBrush("QwdttTopBarBrush", "#F4F1FA");
            SetBrush("QwdttMapLandBrush", "#D9CCF7");
            SetBrush("QwdttMapLandEdgeBrush", "#B8A4E8");
            SetBrush("QwdttWorldGradientBrush", "#EFE6FF");
            SetBrush("QwdttGlassGradientBrush", "#F7F2FF");
            SetBrush("QwdttHeroGradientBrush", "#FFFFFF");
            SetBrush("QwdttSidebarGradientBrush", "#FFFFFF");
        }
        else
        {
            SetGradient("QwdttAccentGradientBrush", ("#AE83FF", 0), ("#8F5AFF", 0.5), ("#7539EE", 1));
            SetGradient("QwdttButtonGradientBrush", ("#9454FB", 0), ("#8949FA", 0.5), ("#7E42FA", 1));
            SetGradient("QwdttSidebarCardBrush", ("#12111E", 0), ("#0E0E18", 0.55), ("#0B0B13", 1));
            SetBrush("QwdttSidebarCardStrokeBrush", "#211F37");
            SetBrush("QwdttTopBarBrush", "#090910");
            SetBrush("QwdttMapLandBrush", "#2E2358");
            SetBrush("QwdttMapLandEdgeBrush", "#4A3A85");
            SetGradient("QwdttWorldGradientBrush", ("#1B1236", 0), ("#120E26", 1));
            SetGradient("QwdttGlassGradientBrush", ("#F00C0A1E", 0), ("#F30A0818", 1));
            SetBrush("QwdttVersionCardBrush", "#0E0D1C");
            SetBrush("QwdttVersionCardStrokeBrush", "#141227");
        }

        if (light)
        {
            SetBrush("QwdttVersionCardBrush", "#F0ECF8");
            SetBrush("QwdttVersionCardStrokeBrush", "#E3DDF0");
            SetBrush("QwdttLegendUploadBrush", "#7C3AED");
        }
        else
        {
            SetBrush("QwdttLegendUploadBrush", "#7A3BFF");
        }

        SetBrush("ApplicationPageBackgroundThemeBrush", scheme.Background);
        SetBrush("NavigationViewDefaultPaneBackground", Microsoft.UI.Colors.Transparent);
        SetBrush("NavigationViewExpandedPaneBackground", Microsoft.UI.Colors.Transparent);
        SetBrush("NavigationViewContentBackground", Microsoft.UI.Colors.Transparent);
        SetBrush("NavigationViewItemBackground", Microsoft.UI.Colors.Transparent);
        SetBrush("NavigationViewItemBackgroundPointerOver", Color(0x16, 0xB1, 0x8A, 0xFF));
        SetBrush("NavigationViewItemBackgroundPressed", Color(0x28, 0x91, 0x4F, 0xFF));
        SetBrush("NavigationViewItemForeground", light ? scheme.SecondaryText : "#C2BED6");
        SetBrush("NavigationViewItemForegroundPointerOver", scheme.PrimaryText);
        SetBrush("NavigationViewItemForegroundPressed", scheme.PrimaryText);
        SetBrush("NavigationViewItemForegroundSelected", "#FFFFFF");
        SetBrush("NavigationViewItemForegroundSelectedPointerOver", "#FFFFFF");
        SetBrush("NavigationViewItemForegroundSelectedPressed", "#FFFFFF");
        SetBrush("NavigationViewItemIconForeground", light ? scheme.PrimaryAccent : "#A56BFA");
        SetBrush("NavigationViewItemIconForegroundPointerOver", light ? scheme.PrimaryAccent : "#C9A8FF");
        SetBrush("NavigationViewItemIconForegroundPressed", light ? scheme.PrimaryAccent : "#C9A8FF");
        SetBrush("NavigationViewItemIconForegroundSelected", "#FFFFFF");
        SetBrush("NavigationViewItemIconForegroundSelectedPointerOver", "#FFFFFF");
        SetBrush("NavigationViewItemIconForegroundSelectedPressed", "#FFFFFF");
        SetBrush("QwdttTopFieldBrush", light ? "#F0ECF8" : "#0F0E1B");
        SetBrush("QwdttTopFieldStrokeBrush", light ? "#E3DDF0" : "#1E1C33");
        SetBrush("QwdttGlassLabelBrush", light ? "#5C5770" : "#C8C3DC");
        SetGradient("QwdttGraphTabPillBrush", light ? ("#EFE7FF", 0d) : ("#151033", 0d), light ? ("#E1D4FF", 1d) : ("#241650", 1d));
        SetGradient("QwdttMapLandGradientBrush",
            ("#DDD2FA", 0), ("#D3C6F7", 0.32), ("#CDBFF5", 0.55), ("#C4B4F1", 0.8), ("#B9A8EC", 1));
        if (!light)
            SetGradient("QwdttMapLandGradientBrush",
                ("#201650", 0), ("#181040", 0.32), ("#150E38", 0.55), ("#0E0A25", 0.8), ("#090714", 1));
        SetBrush("NavigationViewSelectionIndicatorForeground", scheme.SecondaryAccent);
        SetBrush("CardBackgroundFillColorDefaultBrush", scheme.PrimarySurface);
        SetBrush("CardStrokeColorDefaultBrush", scheme.OutlineVariant);
        SetBrush("LayerFillColorDefaultBrush", scheme.PrimarySurface);
        SetBrush("LayerFillColorAltBrush", scheme.SecondarySurface);
        SetBrush("SolidBackgroundFillColorBaseBrush", scheme.Background);
        SetBrush("SolidBackgroundFillColorSecondaryBrush", scheme.PrimarySurface);
        SetBrush("SolidBackgroundFillColorTertiaryBrush", scheme.SecondarySurface);
        SetBrush("OptionalActionCardBackgroundBrush", light ? "#F0E7FF" : "#1B1630");
        SetBrush("OptionalActionCardBorderBrush", scheme.OutlineVariant);

        SetBrush("AccentFillColorDefaultBrush", scheme.PrimaryAccent);
        SetBrush("AccentFillColorSecondaryBrush", scheme.PrimaryAccent);
        SetBrush("AccentFillColorTertiaryBrush", scheme.PrimaryAccent);
        SetBrush("AccentFillColorDisabledBrush", scheme.SecondarySurface);
        SetBrush("AccentTextFillColorPrimaryBrush", "#FFFFFF");
        SetBrush("AccentTextFillColorSecondaryBrush", "#FFFFFF");
        SetBrush("AccentTextFillColorDisabledBrush", scheme.SecondaryText);
    }

    private static Windows.UI.Color Color(byte a, byte r, byte g, byte b) => Windows.UI.Color.FromArgb(a, r, g, b);

    private static void SetBrush(string key, string hex)
    {
        var color = Parse(hex);
        if (Application.Current.Resources[key] is SolidColorBrush existing)
            existing.Color = color;
        else
            Application.Current.Resources[key] = new SolidColorBrush(color);
    }

    private static void SetBrush(string key, Windows.UI.Color color)
    {
        if (Application.Current.Resources[key] is SolidColorBrush existing)
            existing.Color = color;
        else
            Application.Current.Resources[key] = new SolidColorBrush(color);
    }

    private static void SetGradient(string key, params (string Hex, double Offset)[] stops)
    {
        if (Application.Current.Resources[key] is LinearGradientBrush existing)
        {
            if (existing.GradientStops.Count == stops.Length)
            {
                for (int i = 0; i < stops.Length; i++)
                {
                    existing.GradientStops[i].Color = Parse(stops[i].Hex);
                    existing.GradientStops[i].Offset = stops[i].Offset;
                }
                return;
            }
        }
        var brush = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1) };
        foreach (var (hex, offset) in stops) brush.GradientStops.Add(new GradientStop { Color = Parse(hex), Offset = offset });
        Application.Current.Resources[key] = brush;
    }

    internal static Windows.UI.Color Parse(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length == 8)
            return Windows.UI.Color.FromArgb(
                Convert.ToByte(hex.Substring(0, 2), 16),
                Convert.ToByte(hex.Substring(2, 2), 16),
                Convert.ToByte(hex.Substring(4, 2), 16),
                Convert.ToByte(hex.Substring(6, 2), 16));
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
        string OutlineVariant);
}
