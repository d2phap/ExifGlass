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
using ExifGlass.Core.Query;
using SusanooUI.Controls;

namespace ExifGlass.UI.Controls;

/// <summary>
/// Highlighted text whose matches come from the query engine, cut to a cell's length.
/// </summary>
public class MatchText : SHighlightTextBlock
{
    #region Fields and constants

    private IReadOnlyList<TextRange>? _matches;

    #endregion // Fields and constants


    #region Public methods

    /// <summary>
    /// Sets the text and the query engine's match ranges; the same list again redraws nothing.
    /// </summary>
    public void SetText(string text, IReadOnlyList<TextRange>? matches)
    {
        if (text.Length > ShownText.CELL)
        {
            text = ShownText.Cut(text, ShownText.CELL);
            matches = Matches(matches, ShownText.CELL);
        }

        var redraw = !ReferenceEquals(_matches, matches);
        _matches = matches is { Count: > 0 } ? matches : null;
        if (Text != text) Text = text;
        else if (redraw) InvalidateVisual();
    }


    /// <summary>
    /// The match ranges that fall inside a cut text.
    /// </summary>
    public static IReadOnlyList<TextRange>? Matches(IReadOnlyList<TextRange>? matches, int length)
    {
        if (matches is null || matches.Count == 0 || matches[^1].Start + matches[^1].Length <= length) return matches;

        return [.. matches.Where(m => m.Start + m.Length <= length)];
    }

    #endregion // Public methods


    #region Protected methods

    protected override void RenderTextLayout(DrawingContext context, Point origin) => base.RenderTextLayout(context, CapText.Centred(this, origin));


    /// <summary>
    /// Sets the match ranges alone, for text built from inlines.
    /// </summary>
    protected void SetMatches(IReadOnlyList<TextRange>? matches)
    {
        var redraw = !ReferenceEquals(_matches, matches);
        _matches = matches is { Count: > 0 } ? matches : null;
        if (redraw) InvalidateVisual();
    }


    protected override void RenderHighlights(DrawingContext context, IBrush brush, Point origin)
    {
        if (_matches is null)
        {
            base.RenderHighlights(context, brush, origin);
            return;
        }

        foreach (var match in _matches) DrawMatch(context, brush, origin, match.Start, match.Length);
    }

    #endregion // Protected methods
}
