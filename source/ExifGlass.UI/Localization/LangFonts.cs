/*
ExifGlass - AI & EXIF metadata viewer
Copyright (C) 2023 - 2027 DUONG DIEU PHAP
Project homepage: https://github.com/d2phap/ExifGlass

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/
using Avalonia;
using Avalonia.Media;
using SusanooUI.Tokens;

namespace ExifGlass.UI.Localization;

/// <summary>
/// Draws a Chinese, Japanese or Korean pack's text in that language's own UI font. The UI font has no CJK glyphs and the system falls back per character, so Chinese text took the Japanese face of the characters the two share and mixed two fonts and weights in one word.
/// </summary>
public static class LangFonts
{
    #region Fields and constants

    private static readonly (string Code, string Windows, string Mac, string Linux)[] FONTS = [
        ("zh-TW", "Microsoft JhengHei UI", "PingFang TC", "Noto Sans CJK TC"),
        ("zh-HK", "Microsoft JhengHei UI", "PingFang HK", "Noto Sans CJK HK"),
        ("zh-Hant", "Microsoft JhengHei UI", "PingFang TC", "Noto Sans CJK TC"),
        ("zh", "Microsoft YaHei UI", "PingFang SC", "Noto Sans CJK SC"),
        ("ja", "Yu Gothic UI", "Hiragino Sans", "Noto Sans CJK JP"),
        ("ko", "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR"),
    ];

    // Hangul, CJK punctuation, kana, Han and full-width forms; other scripts keep the system's fallback
    private static readonly FontFallback CJK = new()
    {
        FontFamily = FontFamily.Default,
        UnicodeRange = UnicodeRange.Parse("U+1100-11FF, U+2E80-A4CF, U+A960-A97F, U+AC00-D7FF, U+F900-FAFF, U+FE30-FE4F, U+FF00-FFEF, U+20000-3134F"),
    };

    #endregion // Fields and constants


    #region Public methods

    /// <summary>
    /// Gives the font manager the CJK fallback. These options replace the ones <see cref="AppFonts.WithAppFonts"/> sets, so they keep its default family.
    /// </summary>
    public static AppBuilder WithLangFonts(this AppBuilder builder) => builder.With(new FontManagerOptions
    {
        DefaultFamilyName = OperatingSystem.IsWindows() ? null : AppFonts.INTER,
        FontFallbacks = [CJK],
    });


    /// <summary>
    /// Points the fallback at the language's own font; any other language leaves CJK text to the system, as before.
    /// </summary>
    public static void Apply(string languageCode)
    {
        foreach (var (code, windows, mac, linux) in FONTS)
        {
            if (!languageCode.StartsWith(code, StringComparison.OrdinalIgnoreCase)) continue;

            CJK.FontFamily = new FontFamily(OperatingSystem.IsWindows() ? windows : OperatingSystem.IsMacOS() ? mac : linux);
            return;
        }

        CJK.FontFamily = FontFamily.Default;
    }

    #endregion // Public methods
}
