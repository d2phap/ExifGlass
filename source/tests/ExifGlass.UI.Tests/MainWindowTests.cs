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
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ExifGlass.Core.Common;
using ExifGlass.Core.Localization;
using ExifGlass.Core.Settings;
using ExifGlass.Services;
using ExifGlass.ViewModels;
using ExifGlass.Views;
using ExifGlass.Windows;
using SusanooUI.Controls;
using SusanooUI.Windows;
using Xunit;

namespace ExifGlass.UI.Tests;

public class MainWindowTests
{
    #region Tests

    /// <summary>
    /// Keeps shortcuts and competing requests out of an open confirmation.
    /// </summary>
    [AvaloniaFact]
    public async Task ADialogKeepsKeyboardFocusUntilDismissed()
    {
        using var shell = TestShell.Open(1400);
        var window = shell.Window;
        var request = new DialogRequest("Save changes?", null, "Save", "Discard") { FocusCancel = true };
        var answer = window.AskAsync(request);
        shell.Settle();
        Assert.Equal("PART_Cancel", Assert.IsType<SButton>(window.FocusManager!.GetFocusedElement()).Name);
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(DialogAnswer.Cancel, await window.AskAsync(request));
        Assert.False(answer.IsCompleted);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal(DialogAnswer.Cancel, await answer);
        Assert.True(window.IsVisible);
    }


    [AvaloniaFact]
    public void OpensWithALowMinimumSizeAndRenders()
    {
        AppInfo.BuildInfo = new TestBuildInfo();
        var window = new MainWindow();
        window.Show();

        Assert.Equal("ExifGlass", window.Title);
        Assert.Equal(320, window.MinWidth);
        Assert.Equal(240, window.MinHeight);
        Assert.NotNull(window.CaptureRenderedFrame());

        window.Close();
    }


    [AvaloniaTheory]
    [InlineData(new[] { "--theme", "dark" }, "Dark")]
    [InlineData(new[] { "--THEME", "Light" }, "Light")]
    [InlineData(new[] { "--theme" }, null)]
    [InlineData(new[] { "photo.jpg" }, null)]
    public void ReadsTheThemeOverride(string[] args, string? expected)
    {
        Assert.Equal(expected, AppBootstrap.ReadTheme(args)?.Key?.ToString());
    }


    [AvaloniaTheory]
    [InlineData(new string[0], true)]
    [InlineData(new[] { "photo.jpg" }, true)]
    [InlineData(new[] { "exifglass:C%3A%2Fa.jpg" }, true)]
    [InlineData(new[] { "--pipe", "ig_abc" }, false)]
    [InlineData(new[] { "--ig-tool-pipe-code=123", "photo.jpg" }, false)]
    [InlineData(new[] { "--theme", "dark" }, false)]
    [InlineData(new[] { "-p:Theme=dark", "photo.jpg" }, false)]
    [InlineData(new[] { "--render", "software" }, false)]
    [InlineData(new[] { "--perf", "photo.jpg" }, false)]
    [InlineData(new[] { "--selftest" }, false)]
    public void OnlyAPlainLaunchJoinsSingleInstance(string[] args, bool joins)
    {
        Assert.Equal(joins, AppBootstrap.JoinsSingleInstance(CommandLine.Parse(args), args));
    }


    [AvaloniaTheory]
    [InlineData(1400, true, true, true, true)]
    [InlineData(1100, true, true, true, true)]
    [InlineData(900, true, false, true, true)]
    [InlineData(760, true, false, false, true)]
    [InlineData(640, false, false, false, true)]
    [InlineData(480, false, false, false, false)]
    public async Task EachBandDocksAndShowsWhatDs21Says(double width, bool railDocked, bool inspectorDocked, bool secondaryButtons, bool openLabel)
    {
        using var shell = await TestShell.OpenWithFileAsync(width);
        var w = shell.Window;

        Assert.Equal(railDocked, w.RailSlot.Openness > 0);
        Assert.Equal(inspectorDocked, w.InspectorSlot.Openness > 0);
        Assert.True(w.Toolbar.PinToggle.IsVisible);
        Assert.Equal(secondaryButtons, w.Toolbar.ThemeButton.IsVisible);
        Assert.Equal(secondaryButtons, w.Toolbar.AboutButton.IsVisible);
        Assert.True(w.Toolbar.SettingsButton.IsVisible);
        Assert.Equal(openLabel, w.Toolbar.OpenButton.Content is not null);
        Assert.Equal(!openLabel, w.Toolbar.Search.Classes.Contains("no-hint"));
    }


    [AvaloniaFact]
    public async Task WithNoFileThePanelsStayClosedAndTheSurfaceIsPlain()
    {
        using var shell = TestShell.Open(1400);
        var w = shell.Window;

        Assert.False(w.Toolbar.RailToggle.IsEffectivelyEnabled);
        Assert.False(w.Toolbar.InspectorToggle.IsEffectivelyEnabled);
        Assert.False(w.Toolbar.RailToggle.IsChecked);
        Assert.Equal((0, 0), (w.RailSlot.Openness, w.InspectorSlot.Openness));
        Assert.False(w.Table.SummaryBar.IsVisible);
        Assert.True(w.Table.EmptyCard.IsVisible);

        // the settings' open panels come in with the first file
        await shell.ViewModel.OpenFileAsync("a.jpg");
        await shell.WaitForAsync(() => shell.ViewModel.HasDocument);
        shell.Settle();
        Assert.True(w.Toolbar.RailToggle.IsEffectivelyEnabled);
        Assert.True(w.Toolbar.InspectorToggle.IsChecked);
        Assert.Equal((1, 1), (w.RailSlot.Openness, w.InspectorSlot.Openness));
        Assert.True(w.Table.SummaryBar.IsVisible);
    }


    [AvaloniaFact]
    public void AtTheMinimumSizeTheEmptyContentScalesToFit()
    {
        using var shell = TestShell.Open(320);
        var w = shell.Window;
        w.Height = 240;
        shell.Settle();

        var card = w.Table.EmptyCard;
        var topLeft = card.TranslatePoint(default, w.Table)!.Value;
        var bottomRight = card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height), w.Table)!.Value;
        Assert.True(topLeft.X >= 0 && topLeft.Y >= 0, $"{topLeft}");
        Assert.True(bottomRight.X <= w.Table.Bounds.Width && bottomRight.Y <= w.Table.Bounds.Height, $"{bottomRight} in {w.Table.Bounds.Size}");
    }


    [AvaloniaFact]
    public async Task TheLayoutGridMatchesDs2()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var w = shell.Window;

        Assert.Equal(48, w.Toolbar.Bounds.Height);
        Assert.Equal(208, w.RailSlot.Bounds.Width);
        Assert.Equal(312, w.InspectorSlot.Bounds.Width);
        Assert.Equal(200, w.RailDockFrame.Bounds.Width);
        Assert.Equal(304, w.InspectorDockFrame.Bounds.Width);

        // padding 8 at the sides and bottom, gap 8 between the rail, table and inspector
        var table = w.Table.TranslatePoint(default, w)!.Value;
        Assert.Equal(8 + 208, table.X);
        Assert.Equal(1400 - 8 - 312, table.X + w.Table.Bounds.Width);
        Assert.Equal(40, w.CommandBarView.Bounds.Height);
        Assert.Equal(TestShell.HEIGHT - 8, w.CommandBarView.TranslatePoint(default, w)!.Value.Y + 40);
    }


    [AvaloniaFact]
    public async Task TheDockedToggleClosesTheColumnAndRemembersIt()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);

        shell.Window.Toolbar.RailToggle.Command!.Execute(null);
        shell.Settle();

        Assert.Equal(0, shell.Window.RailSlot.Bounds.Width);
        Assert.False(shell.ViewModel.IsRailShown);
        Assert.False(shell.Settings.Current.RailOpen);
        Assert.False(shell.Window.RailContent.IsEffectivelyVisible);
    }


    [AvaloniaFact]
    public async Task APushedPanelMovesTheTableAsideWithoutResizingIt()
    {
        using var shell = await TestShell.OpenWithFileAsync(640);
        var vm = shell.ViewModel;
        var w = shell.Window;
        var tableWidth = w.Table.Bounds.Width;

        vm.ToggleRailCommand.Execute(null);
        shell.Settle();
        Assert.True(w.Pushes.IsLeftOpen);
        Assert.Same(w.RailPushFrame, w.RailContent.Parent);
        Assert.Equal(208, w.Pushes.Offset);
        Assert.Equal(tableWidth, w.Table.Bounds.Width);
        Assert.Equal(8 + 208, w.Table.TranslatePoint(default, w)!.Value.X);
        Assert.Equal(8, w.RailPushFrame.TranslatePoint(default, w)!.Value.X);

        // the table's far side is clipped at the window's edge, which never scrolls
        Assert.Equal(new Rect(w.Pushes.Bounds.Size).Inflate(8), Assert.IsType<RectangleGeometry>(w.Pushes.Clip).Rect);

        vm.ToggleInspectorCommand.Execute(null);
        shell.Settle();
        Assert.False(w.Pushes.IsLeftOpen);
        Assert.True(w.Pushes.IsRightOpen);
        Assert.Equal(-312, w.Pushes.Offset);
        Assert.Equal(8 - 312, w.Table.TranslatePoint(default, w)!.Value.X);
        Assert.Equal(640 - 8 - 304, w.InspectorPushFrame.TranslatePoint(default, w)!.Value.X);
        Assert.True(vm.IsInspectorShown);

        shell.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        shell.Settle();
        Assert.False(w.Pushes.IsRightOpen);
        Assert.Equal(0, w.Pushes.Offset);
        Assert.Equal(8, w.Table.TranslatePoint(default, w)!.Value.X);
        Assert.False(vm.IsInspectorShown);
    }


    [AvaloniaFact]
    public void DoubleClickingTheToolbarMaximizesAndRestores()
    {
        using var shell = TestShell.Open(1400);
        var empty = new Point(120, 24);

        shell.Window.MouseDown(empty, MouseButton.Left);
        shell.Window.MouseUp(empty, MouseButton.Left);
        shell.Window.MouseDown(empty, MouseButton.Left);
        shell.Window.MouseUp(empty, MouseButton.Left);
        shell.Settle();

        Assert.Equal(WindowState.Maximized, shell.Window.WindowState);
    }


    [AvaloniaFact]
    public async Task WideningDocksAPushedRail()
    {
        using var shell = await TestShell.OpenWithFileAsync(640);
        shell.ViewModel.ToggleRailCommand.Execute(null);
        shell.Settle();

        shell.Window.Width = 1000;
        shell.Settle();

        Assert.False(shell.ViewModel.IsRailPushed);
        Assert.Equal(0, shell.Window.Pushes.Offset);
        Assert.Same(shell.Window.RailDockFrame, shell.Window.RailContent.Parent);
        Assert.Equal(208, shell.Window.RailSlot.Bounds.Width);
    }


    [AvaloniaFact]
    public async Task OpeningAFileFillsTitleSearchAndSummary()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        Assert.Equal("Search", shell.Window.Toolbar.Search.PlaceholderText);
        Assert.False(shell.Window.Toolbar.Search.IsEffectivelyEnabled);
        Assert.True(shell.Window.Table.EmptyCard.IsVisible);

        shell.Reader.Hold("C:/photos/DSCF4127.JPG");
        var open = vm.OpenFileAsync("C:/photos/DSCF4127.JPG");
        shell.Settle();
        Assert.True(shell.Window.Table.LoadLine.IsVisible);
        Assert.Equal(Lang.Current[LangId.Table_SummaryReading], vm.Summary);
        Assert.False(shell.Window.Table.EmptyCard.IsVisible);

        shell.Reader.Release("C:/photos/DSCF4127.JPG", tags: 128);
        await open;
        await shell.WaitForAsync(() => vm.HasDocument);

        Assert.Equal("DSCF4127.JPG – ExifGlass", shell.Window.Title);
        Assert.Equal("Search", shell.Window.Toolbar.Search.PlaceholderText);
        Assert.Equal("128 tags", vm.Summary);
        Assert.Equal("in 7 groups", vm.SummaryDetail);
        Assert.False(shell.Window.Table.LoadLine.IsVisible);
        Assert.True(shell.Window.Toolbar.Search.IsEffectivelyEnabled);
    }


    [AvaloniaTheory]
    [InlineData(1400)]
    [InlineData(1000)]
    [InlineData(760)]
    public void TheSearchBoxIsCentredOnTheWindow(double width)
    {
        using var shell = TestShell.Open(width);
        var search = shell.Window.Toolbar.Search;
        var left = search.TranslatePoint(default, shell.Window)!.Value.X;

        Assert.Equal(width / 2, left + search.Bounds.Width / 2, 0.5);
        Assert.InRange(search.Bounds.Width, 120, 520);
        Assert.True(left + search.Bounds.Width + 4 <= shell.Window.Toolbar.OpenButton.TranslatePoint(default, shell.Window)!.Value.X);
    }


    [AvaloniaFact]
    public void ButtonsWithAShortcutNameItInTheirTooltip()
    {
        using var shell = TestShell.Open(1400);
        var w = shell.Window;
        var primary = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";

        Assert.Equal($"Open file ({primary}O)", ToolTip.GetTip(w.Toolbar.OpenButton));
        Assert.Equal($"Open file ({primary}O)", ToolTip.GetTip(w.Table.EmptyCard.OpenButton));
        Assert.Equal($"Settings ({primary},)", ToolTip.GetTip(w.Toolbar.SettingsButton));
        Assert.Equal("About (F1)", ToolTip.GetTip(w.Toolbar.AboutButton));
        Assert.DoesNotContain("—", shell.ViewModel.ThemeTooltip, StringComparison.Ordinal);
    }


    [AvaloniaFact]
    public void F1OpensTheAboutWindowTitledAbout()
    {
        using var shell = TestShell.Open(1400);

        shell.Window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        shell.Settle();

        var about = Assert.Single(shell.Window.OwnedWindows.OfType<AboutWindow>());
        Assert.Equal("About", about.Title);
        about.Close();
    }


    [AvaloniaTheory]
    [InlineData(580)]
    [InlineData(480)]
    [InlineData(320)]
    public void InTheIconOnlyBandTheSearchBoxFillsItsGap(double width)
    {
        using var shell = TestShell.Open(width);
        var w = shell.Window;
        var search = w.Toolbar.Search;
        var left = search.TranslatePoint(default, w)!.Value.X;

        Assert.Null(w.Toolbar.OpenButton.Content);
        Assert.Equal(w.Toolbar.RailToggle.TranslatePoint(new Point(w.Toolbar.RailToggle.Bounds.Width, 0), w)!.Value.X + 4, left, 0.5);
        Assert.Equal(w.Toolbar.OpenButton.TranslatePoint(default, w)!.Value.X - 4, left + search.Bounds.Width, 0.5);
    }


    [AvaloniaFact]
    public async Task CtrlKFocusesTheSearchAndEscClearsIt()
    {
        using var shell = TestShell.Open(1400);
        await shell.ViewModel.OpenFileAsync("a.jpg");
        await shell.WaitForAsync(() => shell.ViewModel.HasDocument);

        shell.Window.KeyPress(Key.K, Modifier, PhysicalKey.K, null);
        shell.Settle();
        Assert.True(shell.Window.Toolbar.Search.IsFocused);

        shell.Window.KeyTextInput("tag 1");
        await shell.WaitForAsync(() => shell.ViewModel.Rows.IsFiltering);
        Assert.Equal("tag 1", shell.ViewModel.SearchText);
        Assert.StartsWith("11 of 24", shell.ViewModel.Summary, StringComparison.Ordinal);

        // the search box's own Esc clears it; the next ones leave it and clear the selection; with nothing left, Esc closes the window
        shell.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        shell.Settle();
        Assert.Equal(string.Empty, shell.ViewModel.SearchText);
        Assert.True(shell.Window.IsVisible);

        for (var i = 0; i < 6 && shell.Window.IsVisible; i++)
        {
            shell.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            shell.Settle();
        }

        Assert.False(shell.Window.IsVisible);
        Assert.False(shell.ViewModel.Selection.HasCell);
    }


    [AvaloniaFact]
    public void TheWindowEscClearsASearchTypedElsewhere()
    {
        using var shell = TestShell.Open(1400);
        shell.ViewModel.SearchText = "iso";

        Assert.True(shell.ViewModel.Escape());
        Assert.Equal(string.Empty, shell.ViewModel.SearchText);
        Assert.False(shell.ViewModel.Escape());
    }


    [AvaloniaFact]
    public async Task ADraggedFileShowsTheScrimWithOrWithoutAFile()
    {
        using var shell = TestShell.Open(1400);
        var path = Path.Combine(shell.Folder, "drop.jpg");
        await File.WriteAllBytesAsync(path, [0xFF, 0xD8, 0xFF, 0xD9], TestContext.Current.CancellationToken);
        var file = await shell.Window.StorageProvider.TryGetFileFromPathAsync(path);
        Assert.NotNull(file);

        var data = new DataTransfer();
        var item = new DataTransferItem();
        item.SetFile(file);
        data.Add(item);
        var centre = new Point(700, 430);

        shell.Window.DragDrop(centre, RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);
        shell.Settle();
        Assert.True(shell.Window.Scrim.IsVisible);

        shell.Window.DragDrop(centre, RawDragEventType.Drop, data, DragDropEffects.Copy, RawInputModifiers.None);
        await shell.WaitForAsync(() => shell.ViewModel.HasDocument);
        shell.Settle(400);
        Assert.False(shell.Window.Scrim.IsVisible);
        Assert.Equal("drop.jpg", shell.ViewModel.Document?.FileName);

        shell.Window.DragDrop(centre, RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);
        shell.Settle();
        Assert.True(shell.Window.Scrim.IsVisible);

        shell.Window.DragDrop(centre, RawDragEventType.DragLeave, data, DragDropEffects.Copy, RawInputModifiers.None);
        shell.Settle(400);
        Assert.False(shell.Window.Scrim.IsVisible);
    }


    [AvaloniaFact]
    public void ManyDroppedFilesOpenTheFirstAndSaySo()
    {
        using var shell = TestShell.Open(1400);

        shell.ViewModel.OpenDropped(["a.jpg", "b.jpg", "c.jpg"], folderCount: 0);
        shell.Settle();

        Assert.Equal("Opened 1 of 3 files", shell.Window.Toasts.Title);
        Assert.Equal("a.jpg", shell.Window.Toasts.Subtitle);
    }


    [AvaloniaFact]
    public void AFailedReadShowsADangerToast()
    {
        using var shell = TestShell.Open(1400);
        shell.Reader.Failure = new Core.ExifTool.ExifToolException("File not found");

        _ = shell.ViewModel.OpenFileAsync("missing.jpg");
        shell.Settle();

        Assert.Equal(Lang.Current[LangId.Toast_ReadFailed], shell.Window.Toasts.Title);
        Assert.Equal(ToastKind.Danger, shell.Window.Toasts.Kind);
        Assert.Equal(LoadPhase.Empty, shell.ViewModel.Phase);
    }


    [AvaloniaFact]
    public void PinKeepsTheWindowOnTopAndSaysSo()
    {
        using var shell = TestShell.Open(1400);

        shell.ViewModel.TogglePinCommand.Execute(null);
        shell.Settle();

        Assert.True(shell.Window.Topmost);
        Assert.True(shell.Settings.Current.AlwaysOnTop);
        Assert.Equal(Lang.Current[LangId.Toast_Pinned], shell.Window.Toasts.Title);
        Assert.Equal(Lang.Current[LangId.Toolbar_Unpin], shell.ViewModel.PinTooltip);
    }


    [AvaloniaFact]
    public void TheThemeButtonCyclesAndAppliesAtOnce()
    {
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        using var shell = TestShell.Open(1400);
        try
        {
            shell.ViewModel.CycleThemeCommand.Execute(null);
            Assert.Equal(ThemeVariant.Light, app.RequestedThemeVariant);
            Assert.Equal(Icons.WeatherSunny, shell.ViewModel.ThemeIcon);
            Assert.Equal("Theme: Light (click for Dark)", shell.ViewModel.ThemeTooltip);

            shell.ViewModel.CycleThemeCommand.Execute(null);
            Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
            Assert.Equal(AppTheme.Dark, shell.Settings.Current.Theme);
        }
        finally
        {
            app.RequestedThemeVariant = before;
        }
    }


    [AvaloniaFact]
    public void ThePlacementIsSavedUnderMainWhenTheWindowCloses()
    {
        var store = new MemoryPlacementStore();
        using (var shell = TestShell.Open(1000, store))
        {
            shell.Window.Width = 1100;
            shell.Settle();
        }

        Assert.Equal(1100, store.Get(AppSettings.WINDOW_MAIN)?.Width);
    }


    [AvaloniaFact]
    public async Task DraggingAGapResizesItsPanelAndRemembersIt()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var w = shell.Window;

        // the rail's gap: a drag right widens it and the table gives way; the width is kept
        Drag(shell, w.RailSplitter, 60);
        Assert.Equal(260, w.RailDockFrame.Bounds.Width);
        Assert.Equal(8 + 268, w.Table.TranslatePoint(default, w)!.Value.X);
        Assert.Equal(260, shell.Settings.Current.RailWidth);
        Assert.Equal(0, shell.Settings.Current.InspectorWidth);

        Drag(shell, w.RailSplitter, 500);
        Assert.Equal(ShellLayout.RAIL_MAX_WIDTH, w.RailDockFrame.Bounds.Width);

        // the inspector's gap: a drag left widens it
        Drag(shell, w.InspectorSplitter, -100);
        Assert.Equal(404, w.InspectorDockFrame.Bounds.Width);
        Assert.Equal(1400 - 8 - 412, w.Table.TranslatePoint(default, w)!.Value.X + w.Table.Bounds.Width);
        Assert.Equal(404, shell.Settings.Current.InspectorWidth);

        // a double-click puts the default back, its narrowest, kept as "default" so a new one would reach it
        var gap = Centre(w.RailSplitter, w);
        w.MouseDown(gap, MouseButton.Left);
        w.MouseUp(gap, MouseButton.Left);
        w.MouseDown(gap, MouseButton.Left);
        w.MouseUp(gap, MouseButton.Left);
        shell.Settle();
        Assert.Equal(ShellLayout.RAIL_MIN_WIDTH, w.RailDockFrame.Bounds.Width);
        Assert.Equal(0, shell.Settings.Current.RailWidth);
    }


    [AvaloniaFact]
    public async Task APanelNeverSqueezesTheTableUnderItsMinimum()
    {
        using var shell = await TestShell.OpenWithFileAsync(1000);
        var w = shell.Window;

        // both docked leave the table 464; the inspector takes 44 of it and stops at 420
        Drag(shell, w.InspectorSplitter, -200);
        Assert.Equal(348, w.InspectorDockFrame.Bounds.Width);
        Assert.Equal(ShellLayout.MIN_TABLE_WIDTH, w.Table.Bounds.Width);
        Assert.True(shell.ViewModel.IsInspectorDocked);

        Drag(shell, w.InspectorSplitter, 500);
        Assert.Equal(ShellLayout.INSPECTOR_MIN_WIDTH, w.InspectorDockFrame.Bounds.Width);
    }


    [AvaloniaFact]
    public void ASavedWidthComesBackWithinItsLimits()
    {
        var folder = Directory.CreateTempSubdirectory("eg-panels-").FullName;
        try
        {
            var store = new SettingsStore(folder);
            store.Update(s => (s.RailWidth, s.InspectorWidth) = (999, 330));

            var vm = new MainViewModel(store, new FakeReader());
            Assert.Equal((ShellLayout.RAIL_MAX_WIDTH, 330), (vm.RailWidth, vm.InspectorWidth));
            Assert.Equal((ShellLayout.RAIL_MAX_WIDTH + 8, 338), (vm.Layout.RailColumn, vm.Layout.InspectorColumn));

            // 0, a file that never had a drag, is the default: the rail at its narrowest
            store.Update(s => (s.RailWidth, s.InspectorWidth) = (0, 0));
            vm = new MainViewModel(store, new FakeReader());
            Assert.Equal((ShellLayout.RAIL_MIN_WIDTH, ShellLayout.DEFAULT_INSPECTOR_WIDTH), (vm.RailWidth, vm.InspectorWidth));
            store.FlushAsync().GetAwaiter().GetResult();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }


    [AvaloniaFact]
    public void TheSummaryDropsTheGroupCountBelow520()
    {
        using var shell = TestShell.Open(560);

        // 560 window: rail and inspector are pushed panels, so the table takes 544
        Assert.True(shell.ViewModel.GroupCountFits);

        shell.Window.Width = 500;
        shell.Settle();
        Assert.False(shell.ViewModel.GroupCountFits);
    }

    #endregion // Tests


    #region Private methods

    private static RawInputModifiers Modifier => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;


    private static Point Centre(Control control, Visual root) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), root)!.Value;


    private static void Drag(TestShell shell, Control splitter, double dx)
    {
        var from = Centre(splitter, shell.Window);
        var to = from + new Point(dx, 0);
        shell.Window.MouseMove(from);
        shell.Window.MouseDown(from, MouseButton.Left);
        shell.Window.MouseMove(to);
        shell.Window.MouseUp(to, MouseButton.Left);
        shell.Settle();
    }

    #endregion // Private methods


    #region Nested types

    internal sealed class TestBuildInfo : IAppBuildInfo
    {
        public string Version => "3.0.0.0";
        public string FullVersion => "3.0.0.0-test";
        public string ReleaseType => "test";
        public string Channel => "Direct";
        public string PlatformId => "test";
        public string Architecture => "x64";
        public string BuildDate => "2026.10.20";
        public string Copyright => "© 2023 - 2027 Duong Dieu Phap";
    }

    #endregion // Nested types
}
