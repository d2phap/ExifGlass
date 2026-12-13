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
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using ExifGlass.UI.Controls;
using ExifGlass.UI.Tokens;
using Xunit;

namespace ExifGlass.UI.Tests;

/// <summary>
/// ExifGlass's own parts of the design system: the group palette and the app icons.
/// </summary>
public class AppControlTests
{
    #region Tests

    [Fact]
    public void GroupColoursKeepThreeToOneAndAreStable()
    {
        foreach (var dark in new[] { false, true })
        {
            var panel = dark ? Color.Parse("#282E31") : Color.Parse("#FFFFFF");
            foreach (var group in GroupPalette.NamedGroups) Assert.True(Contrast(GroupPalette.Get(group, dark), panel) >= 2.995, $"{group} {(dark ? "dark" : "light")}");
            for (var i = 0; i < GroupPalette.RingSize; i++) Assert.True(Contrast(GroupPalette.GetRing(i, dark), panel) >= 2.995, $"ring {i}");
        }

        Assert.Equal(GroupPalette.RingIndex("Kodak"), GroupPalette.RingIndex("KODAK"));
        Assert.Equal(GroupPalette.Get("exif", true), GroupPalette.Get("EXIF", true));
    }


    [AvaloniaFact]
    public void EveryAppIconHasItsGeometry()
    {
        var host = new Border();
        var window = Show(host);
        foreach (var id in AppIcons.All)
        {
            var hasStroke = host.TryFindResource($"Icon.{id}.Stroke", out var stroke) && stroke is Geometry;
            var hasFill = host.TryFindResource($"Icon.{id}.Fill", out var fill) && fill is Geometry;
            Assert.True(hasStroke || hasFill, id.ToString());
        }

        window.Close();
    }

    #endregion // Tests


    #region Private methods

    private static Window Show(Control content, double width = 500, double height = 300)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }


    private static double Contrast(Color a, Color b)
    {
        static double Lin(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        static double Lum(Color c) => 0.2126 * Lin(c.R / 255.0) + 0.7152 * Lin(c.G / 255.0) + 0.0722 * Lin(c.B / 255.0);
        var (la, lb) = (Lum(a), Lum(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    #endregion // Private methods
}
