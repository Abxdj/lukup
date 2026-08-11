using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Lukup.Core;

// This project enables UseWindowsForms (for System.Drawing and the future tray
// icon), which puts System.Drawing and System.Windows.Forms in scope via
// implicit usings. Many type names then exist in two namespaces at once, so
// every WPF type that has a GDI/WinForms twin is aliased explicitly here.

namespace Lukup.App;

/// <summary>
/// Swaps the palette between light and dark, following Windows unless the user
/// has pinned a mode.
///
/// Theme is resolved each time a popup is created rather than once at startup,
/// so switching Windows themes takes effect on the next lookup without needing
/// a WM_SETTINGCHANGE listener or an app restart. The cost is one cheap registry
/// read per invocation, which is not worth optimising away.
///
/// XAML consuming these keys MUST use DynamicResource, not StaticResource —
/// StaticResource resolves once at load and would never see a swap.
/// </summary>
public static class ThemeManager
{
    private const string PersonalizeKey =
        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsDark { get; private set; }

    public static void Apply(ThemeMode mode)
    {
        IsDark = mode switch
        {
            ThemeMode.Light => false,
            ThemeMode.Dark => true,
            _ => IsSystemDark()
        };

        var r = Application.Current.Resources;

        if (IsDark)
        {
            Set(r, "PaperBrush", "#FF1F2024");
            Set(r, "InkBrush", "#FFE9E7E2");
            Set(r, "MutedInkBrush", "#FF9B9A93");
            Set(r, "HairlineBrush", "#FF35373C");
            Set(r, "DangerBrush", "#FFF09595");
            Set(r, "FieldHintBrush", "#FF74736D");
            Set(r, "FieldBrush", "#FF2A2C31");        // input surface, lifted off the card
            Set(r, "FieldBorderBrush", "#FF3E4148");
            Set(r, "HoverBrush", "#FF34373D");
            Set(r, "SelectionBrush", "#FF2F4652");
        }
        else
        {
            Set(r, "PaperBrush", "#FFFAF9F5");
            Set(r, "InkBrush", "#FF24231F");
            Set(r, "MutedInkBrush", "#FF6B6A63");
            Set(r, "HairlineBrush", "#FFE4E2DA");
            Set(r, "DangerBrush", "#FFA32D2D");
            Set(r, "FieldHintBrush", "#FF9C9A92");
            Set(r, "FieldBrush", "#FFFFFFFF");
            Set(r, "FieldBorderBrush", "#FFD9D6CC");
            Set(r, "HoverBrush", "#FFF0EEE7");
            Set(r, "SelectionBrush", "#FFDCEEF7");
        }

        // The accent is intentionally NOT themed. It has to stay legible as a
        // stroke drawn over arbitrary desktop content — someone's black terminal
        // or white document — so it can't follow the app's own background.
    }

    private static void Set(ResourceDictionary r, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex)!;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        r[key] = brush;
    }

    /// <summary>
    /// AppsUseLightTheme: 0 = dark, 1 = light. Absent on older builds, in which
    /// case light is the safe assumption.
    /// </summary>
    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i == 0;
        }
        catch
        {
            // Registry unreadable — fall through to light.
        }
        return false;
    }
}
