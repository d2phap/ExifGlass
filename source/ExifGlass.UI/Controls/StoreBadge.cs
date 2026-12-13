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
using ExifGlass.Core.Localization;
using ExifGlass.UI.Localization;
using SusanooUI.Controls;

namespace ExifGlass.UI.Controls;

/// <summary>
/// Where the Store badge sends the user (D11).
/// </summary>
public enum StoreBadgeKind
{
    MicrosoftStore,
    GitHubReleases,
}


/// <summary>
/// The About window's sales badge (DS 6.15): inverse fill, no shadow, radius 16, height 52, the official Store mark 24 and two lines.
/// </summary>
public class StoreBadge : Button
{
    #region Fields and constants

    public static readonly StyledProperty<StoreBadgeKind> KindProperty =
        AvaloniaProperty.Register<StoreBadge, StoreBadgeKind>(nameof(Kind));

    public static readonly DirectProperty<StoreBadge, string> CaptionProperty =
        AvaloniaProperty.RegisterDirect<StoreBadge, string>(nameof(Caption), b => b.Caption);

    public static readonly DirectProperty<StoreBadge, string> TargetProperty =
        AvaloniaProperty.RegisterDirect<StoreBadge, string>(nameof(Target), b => b.Target);

    public static readonly DirectProperty<StoreBadge, IconKey> GlyphProperty =
        AvaloniaProperty.RegisterDirect<StoreBadge, IconKey>(nameof(Glyph), b => b.Glyph);

    private string _caption = Lang.Current[LangId.Badge_StoreCaption];
    private string _target = UiText.STORE_TARGET;
    private IconKey _glyph = AppIcons.BrandMicrosoftStore;

    #endregion // Fields and constants


    #region Constructors

    public StoreBadge()
    {
        LangResources.Track(this, UpdateKind);
    }

    #endregion // Constructors


    #region Properties

    public StoreBadgeKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string Caption
    {
        get => _caption;
        private set => SetAndRaise(CaptionProperty, ref _caption, value);
    }

    public string Target
    {
        get => _target;
        private set => SetAndRaise(TargetProperty, ref _target, value);
    }

    public IconKey Glyph
    {
        get => _glyph;
        private set => SetAndRaise(GlyphProperty, ref _glyph, value);
    }

    protected override Type StyleKeyOverride => typeof(StoreBadge);

    #endregion // Properties


    #region Protected methods

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty) UpdateKind();
    }

    #endregion // Protected methods


    #region Private methods

    private void UpdateKind() => (Caption, Target, Glyph) = Kind == StoreBadgeKind.GitHubReleases
        ? (Lang.Current[LangId.Badge_ReleasesCaption], UiText.RELEASES_TARGET, Icons.ArrowDownload)
        : (Lang.Current[LangId.Badge_StoreCaption], UiText.STORE_TARGET, AppIcons.BrandMicrosoftStore);

    #endregion // Private methods
}
