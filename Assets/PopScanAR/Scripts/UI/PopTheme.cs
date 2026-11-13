using UnityEngine;

namespace PopScanAR.UI
{
    /// <summary>
    /// "Soft pop" design tokens from the PopScanAR mockups. UI code should read colours from here
    /// instead of hard-coding them, so the look can be tuned in one place.
    /// </summary>
    public static class PopTheme
    {
        public static readonly Color Background = Hex("#EEF0FF"); // lavender page
        public static readonly Color Surface = Hex("#FFFFFF");    // cards and sheets
        public static readonly Color Primary = Hex("#3D5AFE");    // electric blue
        public static readonly Color PrimaryLip = Hex("#2A3FC4"); // button bottom edge, links
        public static readonly Color PrimaryTint = Hex("#DDE2FF");
        public static readonly Color Peach = Hex("#FFB199");
        public static readonly Color PeachTint = Hex("#FFE3D9");
        public static readonly Color PeachInk = Hex("#6B2A14");
        public static readonly Color Ink = Hex("#1B1D3A");        // main text
        public static readonly Color Muted = Hex("#5A5F80");      // secondary text
        public static readonly Color Divider = Hex("#D4D7EA");

        public const float RadiusCard = 26f;
        public const float RadiusSheet = 34f;
        public const float ButtonHeight = 58f;
        public const float ButtonLip = 6f;
        public const float ScreenGutter = 22f;

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
