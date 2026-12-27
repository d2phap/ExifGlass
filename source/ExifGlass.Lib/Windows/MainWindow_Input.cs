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
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ExifGlass.Services;
using SusanooUI.Motion;
using SusanooUI.Tokens;

namespace ExifGlass.Windows;

public partial class MainWindow
{
    #region Fields and constants

    // a drag that leaves one control enters the next in the same pass; only a leave nothing follows ends it
    private static readonly TimeSpan DragLeaveGrace = TimeSpan.FromMilliseconds(60);

    private bool _dragOver;
    private bool _emptyFaded;
    private int _dragGeneration;

    #endregion // Fields and constants


    #region Properties

    /// <summary>
    /// Gets whether a file is being dragged over the window.
    /// </summary>
    public bool IsDragOver => _dragOver;

    #endregion // Properties


    #region Public methods

    /// <summary>
    /// The macOS menu's Copy, which takes Cmd+C before any control: the focused text's selection, else the table's (DS 7.6).
    /// </summary>
    public void CopyFromMenu()
    {
        switch (FocusManager?.GetFocusedElement())
        {
            case TextBox box:
                box.Copy();
                break;

            case SelectableTextBlock text:
                text.Copy();
                break;

            default:
                ViewModel.CopySelection();
                break;
        }
    }


    /// <summary>
    /// The macOS menu's Select All: the focused text, else every row in view.
    /// </summary>
    public void SelectAllFromMenu()
    {
        switch (FocusManager?.GetFocusedElement())
        {
            case TextBox box:
                box.SelectAll();
                break;

            case SelectableTextBlock text:
                text.SelectAll();
                break;

            default:
                ViewModel.SelectAllRows();
                break;
        }
    }

    #endregion // Public methods


    #region Private methods

    private void InitializeInput()
    {
        // shortcuts tunnel, so a focused text box can't swallow them; Esc bubbles, so menus, dialogs and the search box use it first
        AddHandler(KeyDownEvent, Window_PreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Bubble);

        AddHandler(DragDrop.DragEnterEvent, Window_DragOver);
        AddHandler(DragDrop.DragOverEvent, Window_DragOver);
        AddHandler(DragDrop.DragLeaveEvent, Window_DragLeave);
        AddHandler(DragDrop.DropEvent, Window_Drop);
    }


    private void SetDragOver(bool over)
    {
        if (_dragOver == over) return;

        _dragOver = over;
        if (over) Scrim.Show();
        else Scrim.Hide();

        // the scrim's message sits where the empty content is, so the content fades out with it rather than show through
        if (over == _emptyFaded || (over && !ViewModel.ShowEmptyCard)) return;

        _emptyFaded = over;
        CompositionMotion.Fade(Table.EmptyCard, over ? 1 : 0, over ? 0 : 1, MotionTokens.Scrim, MotionTokens.ScrimEasing);
    }


    private static (List<string> Files, int Folders) ReadDropped(DragEventArgs e)
    {
        var files = new List<string>();
        var folders = 0;
        foreach (var item in e.DataTransfer.TryGetFiles() ?? [])
        {
            if (item is IStorageFolder) folders++;
            else if (item.TryGetLocalPath() is { } path) files.Add(path);
        }

        return (files, folders);
    }

    #endregion // Private methods


    #region Event handlers

    private void Window_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (Dialogs.IsOpen) return;

        if (Shortcuts.Is(e, Key.K)) ViewModel.FocusSearchCommand.Execute(null);
        else if (Shortcuts.Is(e, Key.O)) ViewModel.OpenCommand.Execute(null);
        else if (Shortcuts.Is(e, Key.OemComma)) ViewModel.OpenSettingsCommand.Execute(null);
        else if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None) ViewModel.OpenAboutCommand.Execute(null);
        else return;

        e.Handled = true;
    }


    // DS 7.6 Esc chain after the focused control's own use: close a pushed panel, clear the search, then the selection; then Esc closes the window (Appendix A item 82), and staged edits ask first (D8)
    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Dialogs.IsOpen) return;

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            if (!ViewModel.Escape()) Close();
            e.Handled = true;
            return;
        }

        // a text box has its own Ctrl+A and Ctrl+C and marks them handled; elsewhere they act on the table (DS 7.6)
        if (e.Source is TextBox) return;
        if (Shortcuts.Is(e, Key.A))
        {
            ViewModel.SelectAllRows();
            e.Handled = true;
        }
        else if (Shortcuts.Is(e, Key.C)) e.Handled = ViewModel.CopySelection();
    }


    private void Window_DragOver(object? sender, DragEventArgs e)
    {
        if (Dialogs.IsOpen || !e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        _dragGeneration++;
        SetDragOver(true);
    }


    private void Window_DragLeave(object? sender, DragEventArgs e)
    {
        var generation = ++_dragGeneration;
        DispatcherTimer.RunOnce(() =>
        {
            if (generation == _dragGeneration) SetDragOver(false);
        }, DragLeaveGrace);
    }


    private void Window_Drop(object? sender, DragEventArgs e)
    {
        _dragGeneration++;
        SetDragOver(false);
        if (Dialogs.IsOpen) return;

        var (files, folders) = ReadDropped(e);
        ViewModel.OpenDropped(files, folders);
        e.Handled = true;
    }

    #endregion // Event handlers
}
