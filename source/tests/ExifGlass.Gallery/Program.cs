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

namespace ExifGlass.Gallery;

/// <summary>
/// The design gallery: every ExifGlass control in every state. Run it with <c>dotnet run --project tests/ExifGlass.Gallery</c>.
/// </summary>
public static class Program
{
    #region Entry point

    [STAThread]
    public static int Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    #endregion // Entry point


    #region Avalonia

    // Also used by the XAML previewer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<GalleryApp>()
            .LogToTrace()
            .UsePlatformDetect()
            .UseSkia()
            .UseHarfBuzz();

        // off Windows the app's default family is Inter (WithAppFonts)
        if (!OperatingSystem.IsWindows()) builder = builder.WithInterFont();

        return builder.WithExifGlassDefaults();
    }

    #endregion // Avalonia
}
