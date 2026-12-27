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
using Avalonia.Input;
using ExifGlass.Core.Localization;
using ExifGlass.Core.Settings;
using ExifGlass.UI.Localization;
using ExifGlass.ViewModels;
using ExifGlass.Views;
using SusanooUI.Windows;

namespace ExifGlass.Windows;

/// <summary>
/// The Settings window (DS 6.15): 560 wide at least, owned by the main window, placement saved; OK saves, Cancel, Esc or the close button restores the theme.
/// </summary>
public sealed class SettingsWindow : SOwnedWindow
{
    #region Fields and constants

    public static readonly Size FirstSize = new(600, 640);

    #endregion // Fields and constants


    #region Constructors

    public SettingsWindow(IWindowPlacementStore placements, Window owner, SettingsViewModel viewModel)
    {
        LangResources.Bind(this, TitleProperty, LangId._Settings);
        MinHeight = 320;

        // UsePlacement takes its width as the minimum. Allow older placements and give new windows room for the card padding.
        UsePlacement(AppSettings.WINDOW_SETTINGS, FirstSize.WithWidth(560), placements, owner, fitHeight: true);
        if (placements.Get(AppSettings.WINDOW_SETTINGS) is null) Width = FirstSize.Width;

        ViewModel = viewModel;
        Content = new SettingsView { DataContext = viewModel };
        viewModel.CloseRequested += (_, _) => Close();
        Closed += (_, _) => viewModel.Close();
    }

    #endregion // Constructors


    #region Properties

    public SettingsViewModel ViewModel { get; }

    #endregion // Properties
}


/// <summary>
/// The owned About window with saved placement.
/// </summary>
public sealed class AboutWindow : SOwnedWindow
{
    #region Fields and constants

    public static readonly Size FirstSize = new(480, 524);

    #endregion // Fields and constants


    #region Constructors

    public AboutWindow(IWindowPlacementStore placements, Window owner, AboutViewModel viewModel)
    {
        LangResources.Bind(this, TitleProperty, LangId._About);
        MinHeight = 320;
        UsePlacement(AppSettings.WINDOW_ABOUT, FirstSize, placements, owner, fitHeight: true);

        // Only shrink saved defaults. Keep custom sizes and maximized placements.
        if (placements.Get(AppSettings.WINDOW_ABOUT) is { Maximized: false } saved
            && (saved.Width, saved.Height) is (520 or 560, 612) or (560, 575.5 or 576))
        {
            Width = FirstSize.Width;
            Height = Math.Min(Height, FirstSize.Height);
        }

        ViewModel = viewModel;
        Content = new AboutView { DataContext = viewModel };
        LangResources.Track(this, viewModel.RefreshText);
        Closed += (_, _) => viewModel.Close();
    }

    #endregion // Constructors


    #region Properties

    public AboutViewModel ViewModel { get; }

    #endregion // Properties


    #region Protected methods

    // Esc on a notice goes back to the page before it closes the window
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && ViewModel.IsNoticeOpen)
        {
            ViewModel.CloseNoticeCommand.Execute(null);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    #endregion // Protected methods
}
