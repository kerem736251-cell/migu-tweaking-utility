using System;
using System.Drawing;
using Microsoft.Win32;

namespace MiguShell;

/// <summary>Colours for the Start menu, derived from the user's choice and the Windows light/dark + accent setting.</summary>
internal sealed class Theme
{
    public bool Dark { get; private init; }
    public Color Left { get; private init; }
    public Color Right { get; private init; }
    public Color Text { get; private init; }
    public Color SubText { get; private init; }
    public Color Hover { get; private init; }
    public Color Selected { get; private init; }
    public Color Separator { get; private init; }
    public Color Accent { get; private init; }
    public Color SearchBack { get; private init; }
    public Color Border { get; private init; }

    public static Theme Current(Settings s)
    {
        bool dark = s.Theme switch
        {
            MenuTheme.Dark => true,
            MenuTheme.Light => false,
            _ => SystemIsDark(),
        };
        var accent = SystemAccent();
        if (dark)
        {
            var right = s.UseAccentColor ? Blend(Color.FromArgb(40, 40, 40), accent, 0.35) : Color.FromArgb(43, 43, 43);
            return new Theme
            {
                Dark = true, Left = Color.FromArgb(32, 32, 32), Right = right, Text = Color.FromArgb(245, 245, 245),
                SubText = Color.FromArgb(170, 170, 170), Hover = Color.FromArgb(55, 55, 55), Selected = Blend(Color.FromArgb(55, 55, 55), accent, 0.45),
                Separator = Color.FromArgb(60, 60, 60), Accent = accent, SearchBack = Color.FromArgb(45, 45, 45), Border = Color.FromArgb(70, 70, 70),
            };
        }
        var rightL = s.UseAccentColor ? Blend(Color.FromArgb(232, 236, 242), accent, 0.18) : Color.FromArgb(232, 236, 242);
        return new Theme
        {
            Dark = false, Left = Color.FromArgb(252, 252, 252), Right = rightL, Text = Color.FromArgb(25, 25, 25),
            SubText = Color.FromArgb(95, 95, 95), Hover = Color.FromArgb(229, 236, 245), Selected = Blend(Color.FromArgb(229, 236, 245), accent, 0.30),
            Separator = Color.FromArgb(220, 220, 220), Accent = accent, SearchBack = Color.White, Border = Color.FromArgb(200, 200, 200),
        };
    }

    public static bool SystemIsDark()
    {
        var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1);
        return v is int i && i == 0;
    }

    public static Color SystemAccent()
    {
        // AccentColor is stored as AABBGGRR
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr)
            return Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
        return Color.FromArgb(0, 120, 212);
    }

    public static Color Blend(Color a, Color b, double t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}
