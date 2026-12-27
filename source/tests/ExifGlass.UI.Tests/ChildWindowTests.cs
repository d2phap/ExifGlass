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
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using ExifGlass.Core.Common;
using ExifGlass.Core.ExifTool;
using ExifGlass.Core.Localization;
using ExifGlass.Core.Settings;
using ExifGlass.Core.Update;
using ExifGlass.Services;
using ExifGlass.ViewModels;
using ExifGlass.Windows;
using Avalonia.Headless.XUnit;
using SusanooUI.Controls;
using SusanooUI.Tokens;
using SusanooUI.Windows;
using Xunit;

namespace ExifGlass.UI.Tests;

/// <summary>
/// Settings, About, update checks (D10), store links (D11) and the macOS menu.
/// </summary>
public class ChildWindowTests
{
    #region Fields and constants

    private static readonly DateTimeOffset NOW = new(2026, 10, 25, 9, 30, 0, TimeSpan.Zero);

    #endregion // Fields and constants


    #region Settings

    /// <summary>
    /// Checks release selection and arrow keys in the theme picker.
    /// </summary>
    [AvaloniaFact]
    public void ThemeSegmentsFollowPointerReleaseAndReadingDirection()
    {
        using var shell = TestShell.Open(1400);
        var (window, vm) = OpenSettings(shell);
        var picker = Find<SSegmentedControl>(window);
        var light = (SSegmentedItem)picker.ContainerFromIndex(1)!;
        var at = light.TranslatePoint(new Rect(light.Bounds.Size).Center, window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        Assert.Equal((int)AppTheme.System, vm.ThemeIndex);
        window.MouseUp(at, MouseButton.Left);
        Assert.Equal((int)AppTheme.Light, vm.ThemeIndex);

        picker.FlowDirection = FlowDirection.RightToLeft;
        light.Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        Assert.Equal((int)AppTheme.Dark, vm.ThemeIndex);
        vm.CancelCommand.Execute(null);
    }


    [AvaloniaFact]
    public void SettingsShowsTheSavedSettingsAndOkSavesThem()
    {
        using var shell = TestShell.Open(1400);
        shell.Settings.Update(s =>
        {
            s.CheckForUpdates = false;
            s.ExifToolArguments = "-fast -G -n";
        });

        var (window, vm) = OpenSettings(shell);
        var field = Find<STokenField>(window);
        Assert.False(vm.CheckForUpdates);
        Assert.Equal(["-fast", "-G", "-n"], field.Tokens);

        vm.AlwaysOnTop = true;
        field.Add("-u");
        vm.OkCommand.Execute(null);
        shell.Settle();

        Assert.False(window.IsVisible);
        Assert.True(shell.Settings.Current.AlwaysOnTop);
        Assert.True(shell.ViewModel.IsPinned);
        Assert.Equal("-fast -G -n -u", shell.Settings.Current.ExifToolArguments);
        Assert.Equal(Lang.Current[LangId.Toast_SettingsSaved], shell.Window.Toasts.Title);
        Assert.Equal(AppText.SettingsSavedSub(4, false), shell.Window.Toasts.Subtitle);
    }


    [AvaloniaFact]
    public void TheThemeAppliesAtOnceAndEscRestoresIt()
    {
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        try
        {
            using var shell = TestShell.Open(1400);
            var (window, vm) = OpenSettings(shell);

            vm.ThemeIndex = (int)AppTheme.Dark;
            Assert.Equal(AppTheme.Dark, shell.ViewModel.Theme);
            Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
            Assert.Equal(AppTheme.System, shell.Settings.Current.Theme);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            shell.Settle();

            Assert.False(window.IsVisible);
            Assert.Equal(AppTheme.System, shell.ViewModel.Theme);
            Assert.NotEqual(ThemeVariant.Dark, app.RequestedThemeVariant);
        }
        finally
        {
            app.RequestedThemeVariant = before;
        }
    }


    [AvaloniaFact]
    public void ResetPutsTheDefaultsBack()
    {
        using var shell = TestShell.Open(1400);
        var (window, vm) = OpenSettings(shell);
        var field = Find<STokenField>(window);

        vm.AlwaysOnTop = true;
        vm.CheckForUpdates = false;
        vm.ExifToolPath = @"C:\Tools\exiftool.exe";
        field.Add("-n -a");
        vm.ResetCommand.Execute(null);
        shell.Settle();

        Assert.False(vm.AlwaysOnTop);
        Assert.True(vm.CheckForUpdates);
        Assert.Empty(vm.ExifToolPath);
        Assert.Equal(ArgumentPolicy.Split(ArgumentPolicy.DEFAULT_ARGUMENTS), field.Tokens);
        window.Close();
    }


    [AvaloniaFact]
    public void ARefusedArgumentKeepsOkOffAndSaysWhy()
    {
        using var shell = TestShell.Open(1400);
        var (window, vm) = OpenSettings(shell);
        var field = Find<STokenField>(window);

        field.Add("-o out.txt");
        shell.Settle();

        Assert.False(vm.OkCommand.CanExecute(null));
        Assert.Equal(NoteKind.Danger, vm.ArgumentHintKind);
        Assert.Equal("-o: Writes or changes files", vm.ArgumentHint);
        Assert.All(window.GetVisualDescendants().OfType<STokenChip>().Where(c => c.Text is "-o" or "out.txt"), c => Assert.NotNull(c.Error));

        field.RemoveLast();
        field.RemoveLast();
        Assert.True(vm.OkCommand.CanExecute(null));

        // an app-owned flag says what it does, as every chip
        var g = window.GetVisualDescendants().OfType<STokenChip>().First(c => c.Text == "-G");
        Assert.True(g.IsLocked);
        Assert.Equal("Print the group name for each tag", ToolTip.GetTip(g));
        window.Close();
    }


    [AvaloniaFact]
    public async Task ThePreviewsCopyGivesTheCommandAsTyped()
    {
        var shell = new RecordingShell();
        var vm = new SettingsViewModel(new MainViewModel(new SettingsStore(Path.GetTempPath()), new FakeReader()) { Shell = shell });
        SettingsToast? toast = null;
        vm.ToastRequested += (_, t) => toast = t;

        await vm.CopyCommandLineCommand.ExecuteAsync(null);

        var copied = Assert.Single(shell.Copied);
        Assert.EndsWith("-fast -G -t -m -q -H -charset UTF8 <file>", copied, StringComparison.Ordinal);
        Assert.DoesNotContain(char.ConvertFromUtf32(0x200B), copied, StringComparison.Ordinal);
        Assert.Equal(Lang.Current[LangId.Toast_CommandCopied], toast?.Title);
    }


    [AvaloniaFact]
    public void AValueChipSaysWhichFlagItBelongsTo()
    {
        Assert.Equal("Value for -charset", SettingsViewModel.NoteFor(["-charset", "UTF8"], 1).Description);
        Assert.True(SettingsViewModel.NoteFor(["-G"], 0).IsLocked);
        Assert.Equal("raw values", SettingsViewModel.HintFor("-n"));
    }


    [AvaloniaTheory]
    [InlineData(AppChannel.WindowsZip, true, true, false)]
    [InlineData(AppChannel.WindowsStore, false, true, false)]
    [InlineData(AppChannel.LinuxFlatpak, false, true, false)]
    [InlineData(AppChannel.MacAppStore, false, false, true)]
    public void TheRowsFollowTheChannel(AppChannel channel, bool updates, bool exifToolPath, bool sandboxNote)
    {
        using var shell = TestShell.Open(1400, create: (s, r) => new MainViewModel(s, r) { Channel = new ChannelPolicy(channel) });
        var (window, vm) = OpenSettings(shell);

        // Hidden rows may never create a visual parent for their controls.
        var visible = window.GetVisualDescendants().Where(v => v.IsEffectivelyVisible).ToList();

        Assert.Equal(updates, vm.ShowsUpdates);
        Assert.Equal(updates, visible.OfType<ToggleSwitch>().Any(t => t.Name == "UpdatesSwitch"));
        Assert.Equal(exifToolPath, visible.OfType<TextBox>().Any(t => t.Name == "PathBox"));
        Assert.Equal(sandboxNote, vm.ShowsSandboxNote);
        Assert.Equal(sandboxNote, visible.OfType<SInlineNote>().Any(n => n.Text == Lang.Current[LangId.Settings_SandboxNote]));
        window.Close();
    }


    [AvaloniaFact]
    public void SettingsGroupsScrollWhileTheFooterStaysInView()
    {
        using var shell = TestShell.Open(1400);
        var (window, _) = OpenSettings(shell);
        var view = (Views.SettingsView)window.Content!;
        var scroller = view.FindControl<ScrollViewer>("Scroller")!;
        var ok = view.FindControl<SButton>("OkButton")!;
        var copy = view.FindControl<SButton>("CopyPreviewButton")!;

        var groups = scroller.GetVisualDescendants().OfType<SSettingsGroup>().ToList();
        Assert.Equal([Lang.Current[LangId.Settings_Appearance], Lang.Current[LangId.Settings_General], Lang.Current[LangId.Settings_ExifTool]], groups.Select(g => g.Header));
        Assert.All(groups[2].Items.OfType<SSettingsRow>(), row => Assert.True(row.IsStacked));

        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        shell.Settle();
        var footer = ok.TranslatePoint(default, window)!.Value;
        Assert.InRange(footer.Y, 0, window.ClientSize.Height - ok.Bounds.Height);

        scroller.ScrollToEnd();
        shell.Settle();

        Assert.True(scroller.Offset.Y > 0);
        Assert.InRange(copy.TranslatePoint(default, window)!.Value.Y, 0, footer.Y - copy.Bounds.Height);
        Assert.Equal(footer, ok.TranslatePoint(default, window)!.Value);
        window.Close();
    }


    // Appendix A item 85: the footer has Reset, OK and Cancel only, at every width
    [AvaloniaTheory]
    [InlineData(1400)]
    [InlineData(800)]
    public void TheFooterHasNoAboutLink(double width)
    {
        using var shell = TestShell.Open(width);
        var (window, _) = OpenSettings(shell);

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<SButton>(), b => Equals(b.Content, Lang.Current[LangId._About]));
        window.Close();
    }


    [AvaloniaFact]
    public void TheAccentAppliesAtOnceCancelRestoresItAndOkSavesIt()
    {
        var app = Application.Current!;
        try
        {
            using var shell = TestShell.Open(1400);
            var (window, vm) = OpenSettings(shell);
            var picker = Find<SSwatchPicker>(window);
            Assert.Equal(AccentService.Presets.Count + 1, picker.ItemCount);
            Assert.Equal(0, picker.SelectedIndex);

            picker.SelectedIndex = AccentService.IndexOf("Purple");
            Assert.Equal("Purple", shell.ViewModel.Accent);
            Assert.Equal(Color.Parse("#7C3AED"), AccentColor(app));
            Assert.Equal(AppSettings.ACCENT_SYSTEM, shell.Settings.Current.Accent);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            shell.Settle();
            Assert.Equal(AppSettings.ACCENT_SYSTEM, shell.ViewModel.Accent);
            Assert.Equal(AccentPalette.Fill(AccentService.SystemAccent() ?? AccentPalette.DefaultAccent), AccentColor(app));

            (window, vm) = OpenSettings(shell);
            vm.AccentIndex = AccentService.IndexOf("Green");
            vm.OkCommand.Execute(null);
            shell.Settle();
            Assert.Equal("Green", shell.Settings.Current.Accent);
            Assert.Equal(Color.Parse("#15803D"), AccentColor(app));

            (window, vm) = OpenSettings(shell);
            Assert.Equal(AccentService.IndexOf("Green"), Find<SSwatchPicker>(window).SelectedIndex);
            vm.ResetCommand.Execute(null);
            Assert.Equal(AppSettings.ACCENT_SYSTEM, vm.Accent);
            window.Close();
        }
        finally
        {
            AccentPalette.Apply(app.Resources, null);
        }
    }


    [AvaloniaFact]
    public void SettingsOpensAsTallAsItsContentThenKeepsItsSize()
    {
        var placements = new MemoryPlacementStore();
        using var shell = TestShell.Open(1400, placements);
        var (window, _) = OpenSettings(shell);

        Assert.Equal(SizeToContent.Manual, window.SizeToContent);
        Assert.Equal(SettingsWindow.FirstSize.Width, window.ClientSize.Width);
        var height = window.ClientSize.Height;
        Assert.True(height > SettingsWindow.FirstSize.Height, $"{height}");
        Assert.True(window.Bounds.Height >= ((Control)window.Content!).DesiredSize.Height - 1);

        window.Width = 560;
        window.Height = 500;
        shell.Settle();
        window.Close();
        shell.Settle();
        Assert.Equal(500, placements.Get(AppSettings.WINDOW_SETTINGS)!.Height);

        var (again, _) = OpenSettings(shell);
        Assert.Equal(560, again.ClientSize.Width);
        Assert.Equal(500, again.ClientSize.Height);
        again.Close();
    }


    [AvaloniaFact]
    public void AChildWindowStaysAboveAnOwnerKeptOnTop()
    {
        using var shell = TestShell.Open(1400);
        shell.ViewModel.TogglePinCommand.Execute(null);
        shell.Settle();

        var (settings, _) = OpenSettings(shell);
        Assert.True(settings.Topmost);
        settings.Close();
    }

    #endregion // Settings


    #region About

    /// <summary>
    /// Saved default dimensions shrink while custom dimensions survive reopening.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(520, 612)]
    [InlineData(560, 612)]
    [InlineData(560, 575.5)]
    [InlineData(560, 576)]
    public void AboutShrinksSavedDefaultsAndRemembersResizing(double width, double height)
    {
        var placements = new MemoryPlacementStore();
        placements.Set(AppSettings.WINDOW_ABOUT, new() { Width = width, Height = height });
        using var shell = TestShell.Open(1400, placements);
        shell.Window.ShowAbout();
        shell.Settle();
        var window = Assert.Single(shell.Window.OwnedWindows.OfType<AboutWindow>());
        Assert.Equal(AboutWindow.FirstSize, window.ClientSize);
        window.Width = 540;
        window.Height = 600;
        shell.Settle();
        window.Close();
        shell.Settle();

        shell.Window.ShowAbout();
        shell.Settle();
        var again = Assert.Single(shell.Window.OwnedWindows.OfType<AboutWindow>());
        Assert.Equal(new Size(540, 600), again.ClientSize);
        again.Close();
    }


    /// <summary>
    /// Copy uses the same standard button as the website link.
    /// </summary>
    [AvaloniaFact]
    public void AboutCopyMatchesTheWebsiteButton()
    {
        using var shell = TestShell.Open(1400);
        shell.Window.ShowAbout();
        shell.Settle();
        var window = Assert.Single(shell.Window.OwnedWindows.OfType<AboutWindow>());
        var view = (Views.AboutView)window.Content!;
        var copy = Assert.IsType<SButton>(view.FindControl<SButton>("CopyInfoButton"));
        var visit = view.FindControl<SButton>("VisitButton")!;
        Assert.Equal(visit.Bounds.Size, copy.Bounds.Size);
        Assert.Equal(visit.BorderThickness, copy.BorderThickness);
        Assert.Equal(visit.IconSize, copy.IconSize);
        Assert.True(copy.Focusable);
        Assert.Same(window.ViewModel.CopyInfoCommand, copy.Command);
        window.Close();
    }


    /// <summary>
    /// Expanding notices reveals the first rows without moving the header or resizing About.
    /// </summary>
    [AvaloniaFact]
    public void AboutKeepsTheHeaderInPlaceWhenNoticesExpand()
    {
        using var shell = TestShell.Open(1400);
        shell.Window.ShowAbout();
        shell.Settle(300);

        var window = Assert.Single(shell.Window.OwnedWindows.OfType<AboutWindow>());
        var vm = window.ViewModel;
        var view = (Views.AboutView)window.Content!;
        var version = view.FindControl<SSettingsRow>("VersionRow")!;
        Assert.Equal($"Version {AboutViewModel.AppVersion}", version.Header);
        Assert.Contains(AboutViewModel.OsName, version.Description, StringComparison.Ordinal);
        Assert.Contains(AboutViewModel.BuildDate, version.Description, StringComparison.Ordinal);
        Assert.Equal(AboutWindow.FirstSize.Width, window.ClientSize.Width);
        var logo = view.FindControl<Image>("Logo")!;
        Assert.NotNull(logo.Source);
        Assert.Equal(new Size(64, 64), logo.Bounds.Size);
        var size = window.ClientSize;
        var origin = logo.TranslatePoint(default, window);

        var all = vm.Notices.Count;
        Assert.Equal(16, AboutViewModel.AllNotices.Count);
        Assert.Equal("ExifTool", vm.Notices[2].Name);
        var expander = view.FindControl<Expander>("NoticesExpander")!;
        Assert.False(expander.IsExpanded);
        var at = expander.TranslatePoint(new Point(50, 16), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        shell.Settle(450);

        Assert.True(expander.IsExpanded);
        var list = view.FindControl<ItemsControl>("NoticeList")!;
        Assert.Equal(all, list.GetVisualDescendants().OfType<Button>().Count());
        var scroller = view.FindControl<ScrollViewer>("Scroller")!;
        Assert.True(scroller.Offset.Y > 0);
        Assert.InRange(expander.TranslatePoint(default, scroller)!.Value.Y, 0, 9);
        Assert.Equal(size, window.ClientSize);
        Assert.Equal(origin, logo.TranslatePoint(default, window));
        window.Close();
    }


    /// <summary>
    /// Back and Escape return to the expanded list and its focused row.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANoticeOpensInAboutAndReturnsToItsRow(bool useEscape)
    {
        using var shell = TestShell.Open(1400);
        shell.Window.ShowAbout();
        shell.Settle();
        var window = shell.Window.OwnedWindows.OfType<AboutWindow>().Single(w => w.IsVisible);
        var view = (Views.AboutView)window.Content!;

        var expander = view.FindControl<Expander>("NoticesExpander")!;
        expander.IsExpanded = true;
        shell.Settle(450);
        var row = view.FindControl<ItemsControl>("NoticeList")!.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "ExifTool");
        var scroller = view.FindControl<ScrollViewer>("Scroller")!;
        var offset = scroller.Offset;
        var centre = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(centre);
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        shell.Settle();

        Assert.Equal("ExifTool", window.ViewModel.OpenNotice?.Name);
        Assert.False(view.FindControl<DockPanel>("MainPage")!.IsVisible);
        Assert.True(view.FindControl<DockPanel>("NoticePage")!.IsVisible);
        Assert.Contains(window.ViewModel.NoticeParagraphs, p => p.Contains("Phil Harvey", StringComparison.Ordinal));

        var back = view.FindControl<SButton>("NoticeBack")!;
        Assert.Contains("ghost", back.Classes);
        Assert.Same(back, window.FocusManager!.GetFocusedElement());
        if (useEscape) window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        else
        {
            var at = back.TranslatePoint(new Rect(back.Bounds.Size).Center, window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }
        shell.Settle();
        Assert.True(window.IsVisible);
        Assert.True(expander.IsExpanded);
        Assert.Same(row, window.FocusManager.GetFocusedElement());
        Assert.Equal(offset, scroller.Offset);
        Assert.Null(window.ViewModel.OpenNotice);
        Assert.True(view.FindControl<DockPanel>("MainPage")!.IsVisible);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        shell.Settle();
        Assert.False(window.IsVisible);
    }


    [AvaloniaFact]
    public void EveryNoticeHasItsText()
    {
        var vm = new AboutViewModel(new MainViewModel(new SettingsStore(Path.GetTempPath()), new FakeReader()));
        foreach (var notice in AboutViewModel.AllNotices)
        {
            vm.ShowNoticeCommand.Execute(notice);
            Assert.True(vm.NoticeParagraphs.Count > 0, notice.Name);
            Assert.Contains(vm.NoticeParagraphs, p => p.Contains("Copyright", StringComparison.OrdinalIgnoreCase) || p.Contains('©'));
        }
    }


    // App Review reads About: the store build lists what it ships, its own Perl among them, and names no other platform
    [AvaloniaFact]
    public void TheMacAppStoreBuildListsTheNoticesOfWhatItShips()
    {
        AboutViewModel About(AppChannel channel) => new(new MainViewModel(new SettingsStore(Path.GetTempPath()), new FakeReader()) { Channel = new ChannelPolicy(channel) });

        var store = About(AppChannel.MacAppStore).Notices.Select(n => n.Name).ToList();
        var direct = About(AppChannel.MacDirect).Notices.Select(n => n.Name).ToList();
        Assert.Contains("Perl", store);
        Assert.DoesNotContain("ImageGlass.SDK", store);
        Assert.DoesNotContain("Perl", direct);
        Assert.Contains("ImageGlass.SDK", direct);
        Assert.All(AboutViewModel.AllNotices, n => Assert.DoesNotMatch("Windows|Linux|macOS", n.Name));
        if (OperatingSystem.IsMacOS()) Assert.DoesNotContain(store, name => name is "ANGLE" or "ImageGlass.Tools" or "Strawberry Perl" or "Tmds.DBus.Protocol");
    }


    [AvaloniaFact]
    public async Task CheckNowLeavesTheRowWhereItIs()
    {
        var folder = Directory.CreateTempSubdirectory("eg-about-").FullName;
        try
        {
            var held = new TaskCompletionSource<string>();
            UpdateService? updates = null;
            using var shell = TestShell.Open(1400, create: (s, r) =>
            {
                updates = new UpdateService(s, new ChannelPolicy(AppChannel.WindowsZip), "3.0.0", _ => held.Task, () => NOW);
                return new MainViewModel(s, r) { Channel = updates.Channel, Updates = updates };
            });
            shell.Window.ShowAbout();
            shell.Settle();
            var window = shell.Window.OwnedWindows.OfType<AboutWindow>().Single(w => w.IsVisible);
            var view = (Views.AboutView)window.Content!;
            var updatesRow = view.FindControl<SSettingsRow>("UpdatesRow")!;
            var caption = updatesRow.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Description");
            var website = view.FindControl<SSettingsRow>("WebsiteRow")!;
            Rect Place(Control c) => new(c.TranslatePoint(default, window)!.Value, c.Bounds.Size);
            var before = (Place(caption), Place(website));

            var check = updates!.CheckNowAsync();
            shell.Settle();
            Assert.Equal(before, (Place(caption), Place(website)));

            held.SetResult("""{ "Version": "3.1.0", "PublishedDate": "2026-11-02T10:00:00" }""");
            await check;
            shell.Settle();
            Assert.Equal(before, (Place(caption), Place(website)));
            Assert.Equal(caption.LineHeight, caption.Bounds.Height, 1);
            Assert.True(view.FindControl<SButton>("DownloadButton")!.IsHitTestVisible);
            Assert.False(view.FindControl<SButton>("CheckButton")!.IsHitTestVisible);
            window.Close();
            await shell.Settings.FlushAsync();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }


    [AvaloniaTheory]
    [InlineData(AppChannel.WindowsZip, AppText.MS_STORE_TITLE, AppText.MS_STORE_URL)]
    [InlineData(AppChannel.WindowsSideload, AppText.MS_STORE_TITLE, AppText.MS_STORE_URL)]
    [InlineData(AppChannel.MacDirect, AppText.MAC_STORE_TITLE, AppText.MAC_STORE_URL)]
    [InlineData(AppChannel.LinuxAppImage, null, null)]
    [InlineData(AppChannel.WindowsStore, null, null)]
    [InlineData(AppChannel.MacAppStore, null, null)]
    [InlineData(AppChannel.LinuxFlatpak, null, null)]
    [InlineData(AppChannel.Development, null, null)]
    public void TheStoreRowShowsOnlyInTheDirectBuildsOfWindowsAndMacOS(AppChannel channel, string? title, string? url)
    {
        var shell = new RecordingShell();
        var vm = new AboutViewModel(new MainViewModel(new SettingsStore(Path.GetTempPath()), new FakeReader()) { Channel = new ChannelPolicy(channel), Shell = shell });

        Assert.Equal(url is not null, vm.ShowsStore);
        if (url is null) return;

        Assert.Equal(title, vm.StoreTitle);
        vm.OpenStoreCommand.Execute(null);
        Assert.Equal(url, Assert.Single(shell.Opened));
    }


    [AvaloniaFact]
    public async Task TheUpdatesRowWalksThroughACheck()
    {
        var folder = Directory.CreateTempSubdirectory("eg-about-").FullName;
        try
        {
            var settings = new SettingsStore(folder);
            var feed = """{ "Version": "9.0.0", "PublishedDate": "2026-11-02T10:00:00", "DownloadUrl": "https://github.com/d2phap/ExifGlass/releases/tag/9.0.0" }""";
            Exception? failure = null;
            var updates = new UpdateService(settings, new ChannelPolicy(AppChannel.WindowsZip), "3.0.0", _ => failure is null ? Task.FromResult(feed) : Task.FromException<string>(failure), () => NOW);
            var shell = new RecordingShell();
            var vm = new AboutViewModel(new MainViewModel(settings, new FakeReader()) { Channel = updates.Channel, Updates = updates, Shell = shell });

            Assert.True(vm.ShowsUpdates);
            Assert.Equal(Lang.Current[LangId.About_NotChecked], vm.UpdateText);

            await vm.CheckCommand.ExecuteAsync(null);
            Assert.True(vm.IsUpdateAvailable);
            Assert.False(vm.CanCheck);
            Assert.Equal(AppText.UpdateReady("9.0.0", "2 Nov 2026"), vm.UpdateText);
            await vm.DownloadCommand.ExecuteAsync(null);
            Assert.Equal("https://github.com/d2phap/ExifGlass/releases/tag/9.0.0", Assert.Single(shell.Opened));

            feed = """{ "Version": "2.0.0.0" }""";
            await updates.CheckNowAsync();
            Assert.Equal(AppText.UpToDate(NOW.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)), vm.UpdateText);

            failure = new HttpRequestException("offline");
            await vm.CheckCommand.ExecuteAsync(null);
            Assert.True(vm.IsUpdateError);
            Assert.True(vm.CanCheck);
            Assert.Equal(Lang.Current[LangId.About_UpdateError], vm.UpdateText);
            vm.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }


    [AvaloniaFact]
    public async Task CopyVersionInfoGivesTheBuildForABugReport()
    {
        var shell = new RecordingShell();
        var vm = new AboutViewModel(new MainViewModel(new SettingsStore(Path.GetTempPath()), new FakeReader()) { Shell = shell });
        string? toast = null;
        vm.ToastRequested += (_, message) => toast = message;

        await vm.CopyInfoCommand.ExecuteAsync(null);

        var copied = Assert.Single(shell.Copied);
        Assert.StartsWith($"ExifGlass {AboutViewModel.AppVersion} ({AboutViewModel.BuildDate})", copied, StringComparison.Ordinal);
        Assert.Contains($".NET {Environment.Version}", copied, StringComparison.Ordinal);
        Assert.Equal(Lang.Current[LangId.Toast_VersionCopied], toast);
    }

    #endregion // About


    #region Update check

    [AvaloniaFact]
    public async Task TheStartupCheckWaitsFiveDaysAndStaysQuiet()
    {
        var folder = Directory.CreateTempSubdirectory("eg-update-").FullName;
        try
        {
            var settings = new SettingsStore(folder);
            var calls = 0;
            var fail = false;
            var updates = new UpdateService(settings, new ChannelPolicy(AppChannel.WindowsZip), "3.0.0",
                _ => { calls++; return fail ? Task.FromException<string>(new HttpRequestException("offline")) : Task.FromResult("""{ "Version": "3.0.0" }"""); }, () => NOW);

            settings.Update(s => s.LastUpdateCheck = UpdateChecker.Stamp(NOW.AddDays(-1)));
            Assert.Equal(UpdateStatus.Skipped, (await updates.CheckOnStartupAsync()).Status);
            Assert.Equal(0, calls);

            settings.Update(s => s.LastUpdateCheck = UpdateChecker.Stamp(NOW.AddDays(-6)));
            fail = true;
            Assert.Equal(UpdateStatus.Failed, (await updates.CheckOnStartupAsync()).Status);
            Assert.Equal(UpdateState.Idle, updates.State);
            Assert.Equal(UpdateChecker.Stamp(NOW.AddDays(-6)), settings.Current.LastUpdateCheck);

            fail = false;
            Assert.Equal(UpdateStatus.UpToDate, (await updates.CheckOnStartupAsync()).Status);
            Assert.Equal(UpdateChecker.Stamp(NOW), settings.Current.LastUpdateCheck);
            Assert.Equal(NOW, updates.CheckedAt);

            settings.Update(s => s.CheckForUpdates = false);
            settings.Update(s => s.LastUpdateCheck = string.Empty);
            Assert.Equal(UpdateStatus.Skipped, (await updates.CheckOnStartupAsync()).Status);
            Assert.Equal(2, calls);
            await settings.FlushAsync();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }


    [AvaloniaFact]
    public async Task AStoreBuildNeverChecksAndOneCheckRunsAtATime()
    {
        var calls = 0;
        var store = new UpdateService(new SettingsStore(Path.GetTempPath()), new ChannelPolicy(AppChannel.WindowsStore), "3.0.0", _ => { calls++; return Task.FromResult("{}"); });
        Assert.False(store.IsAvailable);
        Assert.Equal(UpdateStatus.Skipped, (await store.CheckNowAsync()).Status);
        Assert.Equal(0, calls);

        var folder = Directory.CreateTempSubdirectory("eg-update-").FullName;
        try
        {
            var settings = new SettingsStore(folder);
            var held = new TaskCompletionSource<string>();
            var direct = new UpdateService(settings, new ChannelPolicy(AppChannel.WindowsZip), "3.0.0", _ => { calls++; return held.Task; });
            var first = direct.CheckNowAsync();
            var second = direct.CheckNowAsync();
            Assert.Same(first, second);
            Assert.Equal(UpdateState.Checking, direct.State);

            held.SetResult("""{ "Version": "3.0.1" }""");
            Assert.Equal(UpdateStatus.Available, (await first).Status);
            Assert.Equal(1, calls);
            await settings.FlushAsync();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    #endregion // Update check


    #region macOS menu

    [AvaloniaFact]
    public void TheMacMenuBarHasTheAppMenuAndTheWindowMenus()
    {
        using var shell = TestShell.Open(1400);

        var app = MacMenuBar.BuildAppMenu(() => shell.ViewModel).Items;
        Assert.Equal(Lang.Current[LangId._About], ((NativeMenuItem)app[0]).Header);
        Assert.IsType<NativeMenuItemSeparator>(app[1]);
        var settings = (NativeMenuItem)app[2];
        Assert.Equal(Lang.Current[LangId.MacMenu_Settings], settings.Header);
        Assert.Equal(new KeyGesture(Key.OemComma, KeyModifiers.Meta), settings.Gesture);

        var menus = MacMenuBar.BuildWindowMenu(shell.Window).Items.Cast<NativeMenuItem>().ToList();
        Assert.Equal([Lang.Current[LangId.MacMenu_File], Lang.Current[LangId.MacMenu_Edit], Lang.Current[LangId.MacMenu_View], Lang.Current[LangId.MacMenu_Window]], menus.Select(m => m.Header));

        var file = menus[0].Menu!.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(Lang.Current[LangId.MacMenu_CloseWindow], file[^1].Header);
        Assert.Equal(new KeyGesture(Key.W, KeyModifiers.Meta), file[^1].Gesture);

        var edit = menus[1].Menu!.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(new KeyGesture(Key.C, KeyModifiers.Meta), edit[0].Gesture);
        Assert.Equal(new KeyGesture(Key.K, KeyModifiers.Meta), edit[^1].Gesture);

        var commandBar = menus[2].Menu!.Items.OfType<NativeMenuItem>().Last();
        Assert.False(commandBar.IsChecked);
        shell.ViewModel.IsCommandExpanded = true;
        Assert.True(commandBar.IsChecked);
    }

    #endregion // macOS menu


    #region Snapshots

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task TheChildWindowsMatchTheirSnapshots(string theme)
    {
        var variant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var failures = new List<string>();
        UpdateService? updates = null;
        // the version line as the baselines have it, whichever test ran first
        AppInfo.BuildInfo = new MainWindowTests.TestBuildInfo();

        // each OS's own direct channel, so the Microsoft Store row shows only in the Windows baselines
        var channel = OperatingSystem.IsWindows() ? AppChannel.WindowsZip : OperatingSystem.IsMacOS() ? AppChannel.MacDirect : AppChannel.LinuxAppImage;
        using var shell = TestShell.Open(1400, theme: variant, create: (s, r) =>
        {
            updates = new UpdateService(s, new ChannelPolicy(channel), "3.0.0",
                _ => Task.FromResult("""{ "Version": "3.1.0", "PublishedDate": "2026-11-02T10:00:00" }"""), () => NOW);
            return new MainViewModel(s, r) { Channel = updates.Channel, Updates = updates };
        });

        var (settings, _) = OpenSettings(shell);
        // Owned windows follow the app theme. Let the brushes finish transitioning before capture.
        settings.RequestedThemeVariant = variant;
        shell.Settle(250);
        Check(settings, "window-settings", theme, failures);
        settings.Close();

        shell.Window.ShowAbout();
        var about = shell.Window.OwnedWindows.OfType<AboutWindow>().Single(w => w.IsVisible);
        about.RequestedThemeVariant = variant;
        shell.Settle(250);
        Check(about, "window-about", theme, failures);

        await updates!.CheckNowAsync();
        var view = (Views.AboutView)about.Content!;
        view.FindControl<Expander>("NoticesExpander")!.IsExpanded = true;
        shell.Settle(450);

        // Keep the download action and a hovered notice in the same snapshot.
        view.FindControl<SSettingsRow>("UpdatesRow")!.BringIntoView();
        shell.Settle();
        var hovered = view.FindControl<ItemsControl>("NoticeList")!.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "ExifTool");
        hovered.BringIntoView();
        shell.Settle(200);
        about.MouseMove(hovered.TranslatePoint(new Point(hovered.Bounds.Width / 2, hovered.Bounds.Height / 2), about)!.Value);
        shell.Settle(250);
        Assert.True(hovered.IsPointerOver);
        Check(about, "window-about-update", theme, failures);

        about.ViewModel.ShowNoticeCommand.Execute(about.ViewModel.Notices.First(n => n.Name == "ExifTool"));
        shell.Settle(200);
        Check(about, "window-about-notice", theme, failures);
        about.Close();
        await shell.Settings.FlushAsync();

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    #endregion // Snapshots


    #region Private methods

    private static (SettingsWindow Window, SettingsViewModel ViewModel) OpenSettings(TestShell shell)
    {
        shell.Window.ShowSettings();
        shell.Settle(200);

        var window = shell.Window.OwnedWindows.OfType<SettingsWindow>().Single(w => w.IsVisible);
        return (window, window.ViewModel);
    }


    private static T Find<T>(Window window) where T : Control => window.GetVisualDescendants().OfType<T>().First();


    private static Color AccentColor(Application app) => app.TryGetResource(TokenKeys.ACCENT_COLOR, app.ActualThemeVariant, out var value) && value is Color color ? color : default;


    private static void Check(Window window, string id, string theme, List<string> failures)
    {
        var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame rendered");
        Render.Save(frame, $"shell/{id}-{theme}");
        if (Render.CompareToBaseline(frame, id, theme) is { } failure) failures.Add(failure);
    }

    #endregion // Private methods
}
