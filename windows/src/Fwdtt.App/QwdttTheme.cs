using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Fwdtt.App;

internal static class QwdttTheme
{
    internal const string Indigo = "indigo";
    internal const string Espresso = "espresso";
    internal const string Forest = "forest";

    internal static void Apply(ElementTheme theme, string palette)
    {
        var scheme = palette switch
        {
            Espresso => theme == ElementTheme.Light
                ? new Scheme("#F2F0EC", "#FAF8F4", "#EFEBE9", "#6D4C41", "#FFFFFF", "#D7CCC8", "#3E2723", "#8D6E63", "#EFEBE9", "#4E342E", "#BCAAA4", "#D7CCC8")
                : new Scheme("#1A1614", "#211D1B", "#2C2624", "#D7CCC8", "#3E2723", "#5D4037", "#EFEBE9", "#BCAAA4", "#4E342E", "#EFEBE9", "#8D6E63", "#4E342E"),
            Forest => theme == ElementTheme.Light
                ? new Scheme("#FCF8FF", "#F7F2FA", "#E6E0E9", "#5F5D68", "#FFFFFF", "#E5E0F0", "#1C1A23", "#5F5D68", "#E5E0F0", "#1C1A23", "#79747E", "#CAC4D0")
                : new Scheme("#141318", "#1D1B20", "#48454E", "#C8C4D3", "#312F38", "#474550", "#E5E0F0", "#C8C4D3", "#474550", "#E5E0F0", "#938F99", "#48454E"),
            _ => theme == ElementTheme.Light
                ? new Scheme("#FBF8FF", "#F6F3FA", "#E4E1EC", "#5B588D", "#FFFFFF", "#E2DFFF", "#1A1744", "#5B588D", "#E2DFFF", "#1A1744", "#787680", "#C8C5D0")
                : new Scheme("#131316", "#1B1B1F", "#47464F", "#C4C0FF", "#2D2A5B", "#434073", "#E2DFFF", "#C4C0FF", "#434073", "#E2DFFF", "#918F9A", "#47464F")
        };
        SetBrush("QwdttAppBackgroundBrush", scheme.Background);
        SetBrush("QwdttAppSurfaceBrush", scheme.Surface);
        SetBrush("QwdttAppSurfaceVariantBrush", scheme.SurfaceVariant);
        SetBrush("QwdttPrimaryBrush", scheme.Primary);
        SetBrush("QwdttOnPrimaryBrush", scheme.OnPrimary);
        SetBrush("QwdttPrimaryContainerBrush", scheme.PrimaryContainer);
        SetBrush("QwdttOnPrimaryContainerBrush", scheme.OnPrimaryContainer);
        SetBrush("QwdttSecondaryContainerBrush", scheme.SecondaryContainer);
        SetBrush("QwdttOnSecondaryContainerBrush", scheme.OnSecondaryContainer);
        SetBrush("QwdttOutlineBrush", scheme.Outline);
        SetBrush("QwdttOutlineVariantBrush", scheme.OutlineVariant);
        SetBrush("QwdttCardBrush", scheme.Surface);
        SetBrush("QwdttCardStrokeBrush", scheme.OutlineVariant);
        SetBrush("ApplicationPageBackgroundThemeBrush", scheme.Background);
        SetBrush("NavigationViewDefaultPaneBackground", scheme.Surface);
        SetBrush("NavigationViewExpandedPaneBackground", scheme.Surface);
        SetBrush("CardBackgroundFillColorDefaultBrush", scheme.SurfaceVariant);
        SetBrush("CardStrokeColorDefaultBrush", scheme.OutlineVariant);
        SetBrush("OptionalActionCardBackgroundBrush", scheme.PrimaryContainer);
        SetBrush("OptionalActionCardBorderBrush", scheme.OutlineVariant);
        SetBrush("QwdttSuccessBrush", "#4CAF50");
        SetBrush("QwdttWarningBrush", "#FFA726");
        SetBrush("QwdttErrorBrush", theme == ElementTheme.Light ? "#BA1A1A" : "#FFB4AB");
    }

    private static void SetBrush(string key, string hex)
    {
        var color = Parse(hex);
        if (Application.Current.Resources[key] is SolidColorBrush existing)
            existing.Color = color;
        else
            Application.Current.Resources[key] = new SolidColorBrush(color);
    }

    private static Windows.UI.Color Parse(string hex)
    {
        hex = hex.TrimStart('#');
        return Windows.UI.Color.FromArgb(255,
            Convert.ToByte(hex.Substring(0, 2), 16),
            Convert.ToByte(hex.Substring(2, 2), 16),
            Convert.ToByte(hex.Substring(4, 2), 16));
    }

    private sealed record Scheme(
        string Background,
        string Surface,
        string SurfaceVariant,
        string Primary,
        string OnPrimary,
        string PrimaryContainer,
        string OnPrimaryContainer,
        string Secondary,
        string SecondaryContainer,
        string OnSecondaryContainer,
        string Outline,
        string OutlineVariant);
}
