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
using Avalonia.Layout;
using Avalonia.Media;
using ExifGlass.UI.Controls;
using ExifGlass.UI.Tokens;
using SusanooUI.Controls;
using SusanooUI.Motion;
using SusanooUI.Tokens;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ExifGlass.Gallery;

/// <summary>
/// Builds ExifGlass's own gallery sections, and the design system's that still show its content.
/// </summary>
public static partial class DesignGalleryCatalog
{
    #region Fields and constants

    private const string LOGO = "avares://ExifGlass.UI/Assets/Logo/logo-{0}.png";

    #endregion // Fields and constants


    #region Public methods

    /// <summary>
    /// Builds every section with fresh controls (a control lives in one place, so both themes build their own).
    /// </summary>
    public static IReadOnlyList<GallerySection> Build() =>
    [
        GroupColors(), TypeRamp(), IconSheet(), StoreBadges(), TokenFields(), Badges(), TextControls(),
        Table(), Rail(), Inspector(), Ai(), Editing(),
    ];

    #endregion // Public methods


    #region Foundations

    private static GallerySection GroupColors()
    {
        var states = new List<GalleryState>();
        foreach (var group in GroupPalette.NamedGroups) states.Add(new GalleryState(group, GroupDot(group, null), ""));
        for (var i = 0; i < GroupPalette.RingSize; i++) states.Add(new GalleryState("ring " + i.ToString(CultureInfo.InvariantCulture), GroupDot(null, i), "other groups"));

        // Proto: square segments in a track that clips them to radius 2, so only the bar's ends are rounded
        const double BAR_WIDTH = 300;
        var segments = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        double[] counts = [17, 55, 23, 31, 9, 12, 6];
        string[] groups = ["File", "EXIF", "MakerNotes", "XMP", "ICC_Profile", "Composite", "PNG"];
        var total = counts.Sum();
        var room = BAR_WIDTH - segments.Spacing * (counts.Length - 1);
        for (var i = 0; i < counts.Length; i++) segments.Children.Add(GroupBarSegment(groups[i], room * counts[i] / total));

        var bar = new SSquircleBorder { Width = BAR_WIDTH, Height = 6, CornerRadius = new CornerRadius(2), ClipToBounds = true, Child = segments };
        Bind(bar, SSquircleBorder.BackgroundProperty, TokenKeys.EMPHASIS_A06_BRUSH);
        states.Add(new GalleryState("composition bar", bar, "6 px, 2 px gaps, segments by tag count; radius 2 at the ends only"));

        return new GallerySection("groups", "Group palette (D17)", "plan 5.2: the DS eight plus extended groups and a 12-colour ring; each dot keeps 3:1 against Bg.Panel in its theme (tuned by gen-tokens). Danger red is never a group colour.", states);
    }


    private static GallerySection TypeRamp()
    {
        (TextRole Role, string Sample, string Spec)[] rows =
        [
            (TextRole.Display, "ExifGlass", "22 SemiBold"),
            (TextRole.Readout, "f/2.0  1/250  ISO 160", "22 Medium tnum"),
            (TextRole.Title, "Exposure Time", "16/22 SemiBold"),
            (TextRole.Subtitle, "128 tags", "14/20 Medium"),
            (TextRole.EmptyTitle, "Open an AI image or photo", "17 Medium"),
            (TextRole.Body, "Aperture-priority AE", "13/19"),
            (TextRole.BodyStrong, "Remove GPS data", "13/19 Medium"),
            (TextRole.Control, "Export", "12.5 Medium"),
            (TextRole.Caption, "Float above other apps while you compare files.", "12/16"),
            (TextRole.Meta, "JPEG, 18 MB, 7728×5152", "11.5/16"),
            (TextRole.Overline, "GROUPS", "11 Medium +0.06em"),
            (TextRole.Badge, "Edited", "10.5 Medium"),
            (TextRole.Mono, "-EXIF:FNumber=2.0", "mono 11.5"),
            (TextRole.MonoValue, "FUJIFILM Corporation", "mono 12.5"),
            (TextRole.MonoBadge, "128", "mono 10.5 Medium"),
        ];

        var states = new List<GalleryState>();
        foreach (var (role, sample, spec) in rows)
        {
            var text = DesignGallery.Text(sample, role, TokenKeys.TEXT_PRIMARY_BRUSH);
            states.Add(new GalleryState(KebabCase().Replace(role.ToString(), "-$1").ToLowerInvariant(), text, spec));
        }

        states.Add(new GalleryState("fonts", DesignGallery.Text(AppFonts.Ui + ", " + AppFonts.Mono, TextRole.Caption, TokenKeys.TEXT_SECONDARY_BRUSH), "UI and mono family on this OS (mono: the system's, owner 2026-10-21)"));
        return new GallerySection("type", "Type ramp", "DS 1.1; macOS and Linux draw Inter 1 pt smaller (D4), mono sizes add the point back (S3); grayscale antialiasing on every window.", states);
    }


    private static GallerySection IconSheet()
    {
        // drawn icons by name, then brand marks
        IconKey[] icons = [.. Icons.All.Concat(AppIcons.All).OrderBy(k => k.Name.StartsWith("Brand", StringComparison.Ordinal)).ThenBy(k => k.Name, StringComparer.Ordinal)];
        var all = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4, Width = 640 };
        foreach (var id in icons)
        {
            var icon = new SIcon { Icon = id, Width = 18, Height = 18 };
            var tile = new Border { Width = 34, Height = 34, Child = icon };
            ToolTip.SetTip(tile, id.ToString());
            all.Children.Add(tile);
        }

        var sizes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        foreach (var size in (ReadOnlySpan<double>)[12, 13, 14, 16, 18])
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var id in (ReadOnlySpan<IconKey>)[Icons.Search, Icons.Settings, Icons.Sparkle, Icons.Copy, AppIcons.AiWorkflow])
            {
                row.Children.Add(new SIcon { Icon = id, Width = size, Height = size });
            }

            sizes.Children.Add(row);
        }

        var filled = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        foreach (var id in (ReadOnlySpan<IconKey>)[Icons.Pin, Icons.PinFilled, Icons.PanelRight, Icons.PanelRightFilled, Icons.CheckmarkCircleFilled, Icons.ErrorCircleFilled, Icons.InfoFilled, AppIcons.BrandMicrosoftStore])
        {
            filled.Children.Add(new SIcon { Icon = id, Width = 20, Height = 20 });
        }

        return new GallerySection("icons", "Icons (O16)", "Drawn for ExifGlass: 20-unit box, 1.5 stroke, round caps; Filled variants for on states; the Store mark is the official one. Hover a tile for its id.",
        [
            new("all " + icons.Length.ToString(CultureInfo.InvariantCulture), all, "18 px"),
            new("12, 13, 14, 16, 18", sizes, "chip 14, button 16, toolbar 18, small 12-13"),
            new("regular / filled", filled, "on states and statuses"),
            new("logo 48, 60, 104", new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 16,
                Children =
                {
                    new SScaledImage { Source = LOGO, Width = 48, Height = 48, VerticalAlignment = VerticalAlignment.Bottom },
                    new SScaledImage { Source = LOGO, Width = 60, Height = 60, VerticalAlignment = VerticalAlignment.Bottom },
                    new SScaledImage { Source = LOGO, Width = 104, Height = 104, VerticalAlignment = VerticalAlignment.Bottom },
                },
            }, "ScaledImage picks the 1x, 2x or 3x render (gen-app-icons)"),
        ]);
    }

    #endregion // Foundations


    #region Helpers

    private static void Bind(AvaloniaObject target, AvaloniaProperty property, string key)
    {
        if (target is StyledElement element) target[!property] = element.GetResourceObservable(key).ToBinding();
    }


    private static Control GroupDot(string? group, int? ring) => new UI.Controls.GroupDot { Group = group, RingIndex = ring };


    private static Control GroupBarSegment(string group, double width) => new UI.Controls.GroupDot { Group = group, Width = Math.Max(2, width), Height = 6, Radius = 0 };


    // the ramp's names as DS 1.1 writes them: BodyStrong is body-strong
    [GeneratedRegex("(?<!^)([A-Z])")]
    private static partial Regex KebabCase();

    #endregion // Helpers
}
