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
using Avalonia.Headless;
using ExifGlass;
using ExifGlass.UI.Tests;
using SusanooUI.Windows;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace ExifGlass.UI.Tests;

/// <summary>
/// The headless app every UI test runs in: the real App resources and real Skia drawing.
/// </summary>
public static class TestAppBuilder
{
    #region Public methods

    public static AppBuilder BuildAvaloniaApp()
    {
        WindowShell.Current = new HeadlessShell();
        return AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .WithInterFont()
        .WithExifGlassDefaults()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions
        {
            // Real Skia, so captured frames hold actual glyphs and antialiasing.
            UseHeadlessDrawing = false,
        });
    }

    #endregion // Public methods


    // the desktop's own setting would decide UsesContentMotion and differ between machines
    private sealed class HeadlessShell : IWindowShell
    {
        public bool AnimatesOwnedWindows => false;

        public bool TrySetMicaBackdrop(nint windowHandle) => false;

        public bool IsTopmost(nint windowHandle) => false;
    }
}
