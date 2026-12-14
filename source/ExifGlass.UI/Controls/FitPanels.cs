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

namespace ExifGlass.UI.Controls;

/// <summary>
/// A row of buttons laid out as a Grid of *,Auto,…: the first fills what the others leave. When a translation makes them too wide, they stack, each a full row, so a label never trims or spills.
/// </summary>
public class FitRow : Panel
{
    #region Fields and constants

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<FitRow, double>(nameof(Spacing));

    private bool _stacked;

    #endregion // Fields and constants


    #region Properties

    /// <summary>
    /// Gets or sets the gap between the buttons, across a row or down a stack.
    /// </summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>
    /// Gets whether the buttons are stacked.
    /// </summary>
    public bool IsStacked => _stacked;

    #endregion // Properties


    #region Constructors

    static FitRow() => AffectsMeasure<FitRow>(SpacingProperty);

    #endregion // Constructors


    #region Protected methods

    protected override Size MeasureOverride(Size availableSize)
    {
        var shown = Children.Where(c => c.IsVisible).ToList();
        var width = 0d;
        var height = 0d;
        foreach (var child in shown)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }

        width += Gaps(shown.Count);
        _stacked = width > availableSize.Width;
        if (!_stacked) return new Size(width, height);

        height = Gaps(shown.Count);
        foreach (var child in shown)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            height += child.DesiredSize.Height;
        }

        return new Size(availableSize.Width, height);
    }


    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = Children.Where(c => c.IsVisible).ToList();
        if (_stacked)
        {
            var y = 0d;
            foreach (var child in shown)
            {
                child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
                y += child.DesiredSize.Height + Spacing;
            }

            return finalSize;
        }

        var x = 0d;
        var fill = finalSize.Width - shown.Skip(1).Sum(c => c.DesiredSize.Width) - Gaps(shown.Count);
        for (var i = 0; i < shown.Count; i++)
        {
            var w = i == 0 ? Math.Max(0, fill) : shown[i].DesiredSize.Width;
            shown[i].Arrange(new Rect(x, 0, w, finalSize.Height));
            x += w + Spacing;
        }

        return finalSize;
    }

    #endregion // Protected methods


    #region Private methods

    private double Gaps(int count) => count > 1 ? Spacing * (count - 1) : 0;

    #endregion // Private methods
}


/// <summary>
/// A horizontal stack that, out of room, gives the child at its end what is left, so that text trims with its ellipsis, and hides the children past it; with room it lays out as a StackPanel.
/// </summary>
public class TrimStack : Panel
{
    #region Fields and constants

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<TrimStack, double>(nameof(Spacing));

    private readonly List<(double X, double Width)> _slots = [];

    #endregion // Fields and constants


    #region Properties

    /// <summary>
    /// Gets or sets the gap between children.
    /// </summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    #endregion // Properties


    #region Constructors

    static TrimStack() => AffectsMeasure<TrimStack>(SpacingProperty);

    #endregion // Constructors


    #region Protected methods

    protected override Size MeasureOverride(Size availableSize)
    {
        _slots.Clear();
        var x = 0d;
        var height = 0d;
        var first = true;
        var full = false;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;

            // past the edge: nothing, at the end, where the clip hides it
            if (full)
            {
                child.Measure(new Size(0, availableSize.Height));
                _slots.Add((availableSize.Width, 0));
                continue;
            }

            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            var gap = first ? 0 : Spacing;
            var width = child.DesiredSize.Width;
            var room = availableSize.Width - x - gap;

            // the child at the edge is measured again in what is left, so its text trims
            if (width > room)
            {
                width = Math.Max(0, room);
                child.Measure(new Size(width, availableSize.Height));
                full = true;
            }

            _slots.Add((x + gap, width));
            x += gap + width;
            first = false;
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(x, height);
    }


    protected override Size ArrangeOverride(Size finalSize)
    {
        var i = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible || i >= _slots.Count) continue;

            var (x, width) = _slots[i++];
            child.Arrange(new Rect(x, 0, width, finalSize.Height));
        }

        return finalSize;
    }

    #endregion // Protected methods
}
