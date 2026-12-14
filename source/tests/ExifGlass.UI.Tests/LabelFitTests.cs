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
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ExifGlass.Core.Ai;
using ExifGlass.Core.Localization;
using ExifGlass.UI.Controls;
using ExifGlass.ViewModels;
using ExifGlass.Windows;
using SusanooUI.Controls;
using Xunit;

namespace ExifGlass.UI.Tests;

/// <summary>
/// Every shipped language fits: a button label never trims or spills out of its button, a column header shows its sort arrow, and the table summary ends in an ellipsis rather than a cut.
/// </summary>
public sealed class LabelFitTests
{
    #region Properties

    public static TheoryData<string> Packs
    {
        get
        {
            var data = new TheoryData<string> { "English" };
            foreach (var file in Directory.GetFiles(PackDir, "*" + Lang.FILE_EXTENSION).Select(Path.GetFileName).Order(StringComparer.Ordinal))
            {
                data.Add(file!);
            }

            return data;
        }
    }

    private static string PackDir => Path.Combine(Render.SourceDir, "__assets", "__app", Lang.FOLDER);

    #endregion // Properties


    #region Tests

    [AvaloniaTheory]
    [MemberData(nameof(Packs))]
    public async Task EveryLabelFits(string pack)
    {
        var english = Lang.Current;
        try
        {
            if (pack != "English") Lang.Current = Lang.Load(Path.Combine(PackDir, pack)) ?? throw new InvalidOperationException(pack);

            var failures = new List<string>();
            using (var shell = await OpenWorkflowAsync(MainWindow.FirstSize.Width))
            {
                foreach (var width in new[] { ShellLayout.INSPECTOR_MIN_WIDTH, ShellLayout.DEFAULT_INSPECTOR_WIDTH })
                {
                    shell.ViewModel.ResizeInspector(width);
                    shell.Settle(500);
                    failures.AddRange(Overflows(shell.Window).Select(f => $"inspector {width}: {f}"));
                }

                shell.Window.ShowSettings();
                shell.Settle(300);
                failures.AddRange(shell.Window.OwnedWindows.Where(w => w.IsVisible).SelectMany(Overflows).Select(f => $"settings: {f}"));
                foreach (var window in shell.Window.OwnedWindows.ToList()) window.Close();

                shell.Window.ShowAbout();
                shell.Settle(300);
                failures.AddRange(shell.Window.OwnedWindows.Where(w => w.IsVisible).SelectMany(Overflows).Select(f => $"about: {f}"));
                foreach (var window in shell.Window.OwnedWindows.ToList()) window.Close();
            }

            using (var narrow = await OpenWorkflowAsync(760))
            {
                failures.AddRange(Overflows(narrow.Window).Select(f => $"window 760: {f}"));
            }

            Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        }
        finally
        {
            Lang.Current = english;
        }
    }

    [AvaloniaFact]
    public void AButtonRowStacksOnlyWhenItsLabelsDoNotFit()
    {
        var save = new SButton { Content = "Save workflow…", HorizontalAlignment = HorizontalAlignment.Stretch };
        var copy = new SButton { Content = "Copy JSON" };
        var row = new FitRow { Spacing = 6, Children = { save, copy } };
        var window = Show(row, 400);

        // with room, as a Grid of *,Auto: the first fills, the second keeps its width
        Assert.False(row.IsStacked);
        Assert.Equal(0, save.Bounds.X);
        Assert.Equal(row.Bounds.Width, copy.Bounds.Right, 0.5);
        Assert.Equal(copy.Bounds.X - 6, save.Bounds.Right, 0.5);
        Assert.Equal(save.Bounds.Y, copy.Bounds.Y);

        // without, each takes a full row
        window.Width = 150;
        Dispatcher.UIThread.RunJobs();
        Assert.True(row.IsStacked);
        Assert.Equal(row.Bounds.Width, save.Bounds.Width, 0.5);
        Assert.Equal(row.Bounds.Width, copy.Bounds.Width, 0.5);
        Assert.Equal(save.Bounds.Bottom + 6, copy.Bounds.Y, 0.5);
        window.Close();
    }


    [AvaloniaFact]
    public void TheTextAtTheEdgeTrimsOnlyWhenTheRowIsOutOfRoom()
    {
        var count = new TextBlock { Text = "22 balises" };
        var detail = new TextBlock { Text = "dans 4 groupes, 15 champs IA", TextTrimming = TextTrimming.CharacterEllipsis };
        var chip = new TextBlock { Text = "GPS" };
        var stack = new TrimStack { Spacing = 8, Children = { count, detail, chip } };
        var room = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "22 balises" }, new TextBlock { Text = "dans 4 groupes, 15 champs IA" }, new TextBlock { Text = "GPS" } } };
        var window = Show(new StackPanel { Children = { stack, room } }, 600);

        // with room it lays out as a StackPanel
        Assert.Equal(room.Children.Select(c => c.Bounds), stack.Children.Select(c => c.Bounds));

        // without, the text at the edge ends in an ellipsis and what follows it is gone
        window.Width = count.Bounds.Width + 8 + 60;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(60, detail.Bounds.Width, 0.5);
        Assert.Contains(detail.TextLayout.TextLines, l => l.HasCollapsed);
        Assert.Equal(0, chip.Bounds.Width);
        window.Close();
    }

    #endregion // Tests


    #region Private methods

    // the AI card with a workflow too: its button pair and the main action are the longest labels
    private static async Task<TestShell> OpenWorkflowAsync(double width)
    {
        var shell = TestShell.Open(width);
        var info = TestDocuments.Ai();
        var comfy = new AiSourceInfo
        {
            Source = AiSourceKind.ComfyUi,
            Generator = "ComfyUI",
            Kind = AiKind.Generated,
            Prompts = [new AiPrompt("a cat", AiPromptRole.Positive)],
            Workflows = [new AiWorkflowSummary(AiWorkflowFormat.ComfyUiWorkflow, "ComfyUI workflow 0.4", 1, 0, 1, 0, 0, 40, "{\"nodes\": []}", "PNG:Workflow")],
            SourceKeys = ["PNG:Workflow"],
        };
        shell.Reader.Maker = TestDocuments.MakeAi;
        shell.Reader.Ai = new AiGenerationInfo([.. info.Sources, comfy]);
        await shell.ViewModel.OpenFileAsync("cat.png");
        await shell.WaitForAsync(() => shell.ViewModel.HasAi);
        shell.Settle(500);

        return shell;
    }


    // desired sizes are clamped to the room given, so where the text lands is what shows a spill
    private static IEnumerable<string> Overflows(Visual root)
    {
        foreach (var control in root.GetVisualDescendants().OfType<Control>())
        {
            if (!control.IsEffectivelyVisible || control.Bounds.Width <= 0) continue;

            var frame = control switch
            {
                SButton => control,
                DataGridColumnHeader => control.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(p => p.Name == "PART_Content"),
                TrimStack { Name: "SummaryRow" } => control,
                _ => null,
            };
            if (frame is null) continue;

            var spill = Spill(frame);
            if (spill > 0.5) yield return $"{control.GetType().Name} {control.Name} '{Text(control)}' spills {spill:0.#} px";
        }
    }


    private static double Spill(Visual frame) => frame.GetVisualDescendants()
        .Where(v => v is TextBlock or SIcon && v.IsEffectivelyVisible)
        .Select(v => (v.TranslatePoint(new Point(v.Bounds.Width, 0), frame)?.X ?? 0) - frame.Bounds.Width)
        .DefaultIfEmpty(0).Max();


    private static Window Show(Control content, double width)
    {
        var window = new Window { Width = width, Height = 400, SizeToContent = SizeToContent.Height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }


    private static string Text(Visual control) => string.Join(" ", control.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Inlines?.Count > 0 ? t.Inlines.Text : t.Text));

    #endregion // Private methods
}
