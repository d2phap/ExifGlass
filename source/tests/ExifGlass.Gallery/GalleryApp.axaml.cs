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
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ExifGlass.UI;
using ExifGlass.UI.Localization;
using SusanooUI.Windows;

namespace ExifGlass.Gallery;

/// <summary>
/// Opens the gallery window with the app's styles, strings and icon; <c>--theme dark|light</c> picks the theme.
/// </summary>
public partial class GalleryApp : Application
{
    #region Public methods

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        AppText.RegisterResources();
        LangResources.Attach(Resources);
        WindowChrome.Icon = AppIcon.Create;
    }


    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (AppBootstrap.ReadTheme(desktop.Args) is { } theme) RequestedThemeVariant = theme;
            desktop.MainWindow = new GalleryWindow("ExifGlass Design Gallery", DesignGalleryCatalog.Build);
        }

        base.OnFrameworkInitializationCompleted();
    }

    #endregion // Public methods
}
