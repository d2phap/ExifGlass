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
using Avalonia.Controls;
using Avalonia.Media;
using System.Collections.Concurrent;

namespace ExifGlass.UI.Controls;

/// <summary>
/// A one-line label drawn with its capitals centred in its box, as the table cells draw theirs.
/// </summary>
public class CapText : TextBlock
{
    #region Fields and constants

    // a font without an 'H' takes 0.7 em, near Segoe UI, SF Pro, Inter and the system mono fonts
    private const double CAP_HEIGHT = 0.7;

    private static readonly ConcurrentDictionary<GlyphTypeface, double> _caps = new();

    #endregion // Fields and constants


    #region Properties

    protected override Type StyleKeyOverride => typeof(TextBlock);

    #endregion // Properties


    #region Public methods

    /// <summary>
    /// Where a text block draws so its capitals sit centred in the line box, the baseline on a device pixel: Segoe UI keeps more room above its capitals than under its baseline, so a line box centres them low.
    /// </summary>
    public static Point Centred(TextBlock text, Point origin)
    {
        if (text.TextLayout.TextLines is not [var line, ..]) return origin;

        var baseline = origin.Y + (line.Height + CapHeight(text)) / 2;
        return origin.WithY(Snap(text, baseline) - line.Baseline);
    }


    /// <summary>
    /// The height of a capital in the text block's font.
    /// </summary>
    public static double CapHeight(TextBlock text) => CapHeight(new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize);


    /// <summary>
    /// The height of a capital in a font at a size, from its 'H'.
    /// </summary>
    public static double CapHeight(Typeface typeface, double size)
    {
        var face = typeface.GlyphTypeface;
        var em = _caps.GetOrAdd(face, static face =>
            face.CharacterToGlyphMap.TryGetGlyph('H', out var glyph) && face.TryGetGlyphMetrics(glyph, out var metrics) && metrics.YBearing > 0
                ? (double)metrics.YBearing / face.Metrics.DesignEmHeight
                : CAP_HEIGHT);

        return em * size;
    }


    /// <summary>
    /// A y in the control rounded to a device pixel.
    /// </summary>
    public static double Snap(Visual visual, double y)
    {
        var scale = TopLevel.GetTopLevel(visual)?.RenderScaling ?? 1;
        return Math.Round(y * scale) / scale;
    }

    #endregion // Public methods


    #region Protected methods

    protected override void RenderTextLayout(DrawingContext context, Point origin) => base.RenderTextLayout(context, Centred(this, origin));

    #endregion // Protected methods
}
