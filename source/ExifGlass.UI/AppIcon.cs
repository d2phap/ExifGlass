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
using Avalonia.Platform;

namespace ExifGlass.UI;

/// <summary>
/// The caption and taskbar icon: the exe's own .ico on Windows, the 256 px logo on Linux; macOS shows the bundle's.
/// </summary>
public static class AppIcon
{
    #region Public methods

    public static WindowIcon Create()
    {
        var path = OperatingSystem.IsLinux() ? "Assets/Logo/logo-256.png" : "Assets/ExifGlass.ico";
        using var stream = AssetLoader.Open(new Uri($"avares://ExifGlass.UI/{path}"));
        return new WindowIcon(stream);
    }

    #endregion // Public methods
}
