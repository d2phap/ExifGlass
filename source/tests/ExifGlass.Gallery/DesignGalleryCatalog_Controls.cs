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
using Avalonia.Layout;
using ExifGlass.Core.ExifTool;
using ExifGlass.Core.Localization;
using ExifGlass.UI;
using ExifGlass.UI.Controls;
using ExifGlass.UI.Localization;
using SusanooUI.Controls;
using SusanooUI.Tokens;

namespace ExifGlass.Gallery;

public static partial class DesignGalleryCatalog
{
    #region Fields and constants

    private const string LONG_PROMPT = "masterpiece, (a lighthouse on a basalt cliff:1.2) at blue hour, volumetric fog, long exposure, 35mm film grain BREAK <lora:film_grain_v2:0.8> dramatic clouds, (sharp focus:1.1), easynegative, cinematic lighting, ultra detailed --ar 3:2 --v 6";

    #endregion // Fields and constants


    #region Controls

    private static GallerySection StoreBadges() => new("c-store", "Store badge", "DS 6.15: inverse fill, no shadow, radius 16, 52 high, the official Store mark 24; hover brightness 1.15, pressed 0.9 and scale 0.97.",
    [
        new("rest", new StoreBadge().Left()),
        new(":pointerover", new StoreBadge().Hover().Left()),
        new(":pressed", new StoreBadge().Pressed().Left()),
        new(":focus-visible", new StoreBadge().FocusVisible().Left()),
        new("GitHub Releases", new StoreBadge { Kind = StoreBadgeKind.GitHubReleases }.Left(), "macOS direct (D11)"),
    ]);


    private static GallerySection TokenFields()
    {
        static TokenNote Note(IReadOnlyList<string> tokens, int i)
        {
            var chip = ArgumentPolicy.Chips(tokens)[i];
            return new TokenNote(chip.Description, chip.Reason, chip.IsLocked);
        }

        var suggestions = ArgumentPolicy.SUGGESTIONS;
        var field = new STokenField
        {
            Width = 460,
            Suggestions = [.. suggestions.Select(x => x.Flag)],
            NoteProvider = Note,
            SuggestionHint = t => suggestions.FirstOrDefault(x => x.Flag == t) is { Flag: not null } s ? Lang.Current[s.Label] : null,
        };
        LangResources.Bind(field, STokenField.PlaceholderProperty, LangId.Settings_AddArgument);
        field.SetTokens(["-fast", "-G", "-t", "-m", "-q", "-H", "-charset", "UTF8"]);

        var invalid = new STokenField { Width = 460, NoteProvider = Note };
        LangResources.Bind(invalid, STokenField.PlaceholderProperty, LangId.Settings_AddArgument);
        invalid.SetTokens(["-G", "-fast", "-o", "out.txt"]);

        var preview = new CommandPreview
        {
            Width = 460,
            Tokens = Core.Editing.WritePlan.ReadTokens(@"C:\Program Files\ExifGlass\exiftool.exe", @"C:\Program Files\ExifGlass\exifglass.config", ["-fast", "-G", "-t", "-m", "-q", "-H", "-charset", "UTF8"], null),
        };

        return new GallerySection("c-token-field", "Argument token field", "DS 6.15, D1: chips 26 high, radius 12, mono 11.5; flags Accent 10% in AccentText, values Accent2 10%; Enter or Space adds, Backspace removes the last; locked chips for app-owned flags; dashed suggestions with a + and their short label (Proto).",
        [
            new("rest", field),
            new("refused", invalid, "a refused argument and its value turn red; the tooltip says why"),
            new("command preview", preview, "Settings' mono well: the command bar's colours, wrapping at path separators"),
        ]);
    }


    private static GallerySection Badges()
    {
        var row = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 6,
            LineSpacing = 6,
            Width = 520,
            Children =
            {
                new SBadge { Text = "128" },
                new SBadge { Text = "12 of 55" },
                new SBadge { Text = "Edited", Kind = BadgeKind.Edited },
                new SBadge { Text = "Delete", Kind = BadgeKind.Delete },
                new SBadge { Text = "New", Kind = BadgeKind.New },
                new SBadge { Text = "SD WebUI v1.10.1", Kind = BadgeKind.Ai },
                new SBadge { Text = "Generated", Kind = BadgeKind.Ai, Icon = Icons.Sparkle },
                new SBadge { Text = "Edited with AI", Kind = BadgeKind.Ai, Icon = AppIcons.AiEdited },
                new SBadge { Text = "Composite", Kind = BadgeKind.Ai, Icon = AppIcons.AiComposite },
                new SBadge { Text = "Unknown AI", Kind = BadgeKind.Neutral, Icon = AppIcons.AiQuestion },
                new SBadge { Text = "Not verified", Kind = BadgeKind.Neutral, Icon = AppIcons.AiShieldQuestion },
                new SBadge { Text = "MIT", Kind = BadgeKind.Licence },
                new SKbd { Text = UiText.Shortcut("K") },
            },
        };

        return new GallerySection("c-badge", "Badges and kbd", "DS 6.7: 18 high counts (mono, Emphasis 6%), 20 high status (Medium 10.5); AI kind chips 22 in Accent2, Unknown AI and Not verified neutral (addendum Q5, Q6); never a pill.",
        [
            new("all", row),
        ]);
    }


    private static GallerySection TextControls()
    {
        var highlight = new SHighlightTextBlock { Text = "FUJIFILM Corporation, Fujinon XF 23mm F1.4", Query = "fuji" };
        Bind(highlight, SHighlightTextBlock.HighlightBrushProperty, TokenKeys.HIGHLIGHT_BRUSH);

        var prompt = new PromptText { Width = 300, Prompt = LONG_PROMPT, Embeddings = ["easynegative"], FontSize = 12.5 };
        var more = new SButton { Content = Lang.Current[LangId._ShowMore], Classes = { "link" } };
        more.Click += (_, _) =>
        {
            prompt.IsExpanded = !prompt.IsExpanded;
            more.Content = prompt.IsExpanded ? Lang.Current[LangId._ShowLess] : Lang.Current[LangId._ShowMore];
        };

        return new GallerySection("c-text", "Highlight and prompt text", "Every search match on a rounded Highlight background (radius 3); prompts tinted: weights AccentText, LoRA tags Accent2 mono on a tint, embeddings dotted, BREAK/AND Accent2, flags mono; 4-line clamp with Show more.",
        [
            new("search highlight", highlight),
            new("prompt", new StackPanel { Spacing = 4, Children = { prompt, more.Left() } }),
        ]);
    }

    #endregion // Controls
}
