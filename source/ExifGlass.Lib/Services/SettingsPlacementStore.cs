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
using ExifGlass.Core.Settings;
using SusanooUI.Windows;
using SavedPlacement = ExifGlass.Core.Settings.WindowPlacementState;
using WindowPlacementState = SusanooUI.Windows.WindowPlacementState;

namespace ExifGlass.Services;

/// <summary>
/// Window placements kept in the settings file (O15): AppSettings.Windows by key.
/// </summary>
public sealed class SettingsPlacementStore(SettingsStore settings) : IWindowPlacementStore
{
    #region Public methods

    public WindowPlacementState? Get(string key) => settings.Current.Windows.TryGetValue(key, out var p) ? new()
    {
        X = p.X,
        Y = p.Y,
        Width = p.Width,
        Height = p.Height,
        Maximized = p.Maximized,
        ScreenX = p.ScreenX,
        ScreenY = p.ScreenY,
        ScreenWidth = p.ScreenWidth,
        ScreenHeight = p.ScreenHeight,
        Scaling = p.Scaling,
        FrameWidth = p.FrameWidth,
        FrameHeight = p.FrameHeight,
    } : null;


    public void Set(string key, WindowPlacementState p) => settings.Update(s => s.Windows[key] = new SavedPlacement
    {
        X = p.X,
        Y = p.Y,
        Width = p.Width,
        Height = p.Height,
        Maximized = p.Maximized,
        ScreenX = p.ScreenX,
        ScreenY = p.ScreenY,
        ScreenWidth = p.ScreenWidth,
        ScreenHeight = p.ScreenHeight,
        Scaling = p.Scaling,
        FrameWidth = p.FrameWidth,
        FrameHeight = p.FrameHeight,
    });

    #endregion // Public methods
}
