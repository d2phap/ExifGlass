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
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ExifGlass.Core.Ai;
using ExifGlass.Core.Localization;
using ExifGlass.UI.Localization;
using SusanooUI;
using SusanooUI.Controls;
using SusanooUI.Tokens;
using System.Globalization;
using System.Windows.Input;

namespace ExifGlass.UI.Controls;

/// <summary>
/// What the AI surfaces ask the app to do: copy, save, show a source tag.
/// </summary>
public enum AiAction
{
    CopyPrompt,
    CopyNegativePrompt,

    /// <summary>
    /// Copies the request's text: a parameter, a character prompt, a hash, the raw text.
    /// </summary>
    CopyText,

    CopyGenerationParameters,
    CopyJson,
    CopyWorkflowJson,
    SaveWorkflow,

    /// <summary>
    /// Selects the tag the request's key names in the table.
    /// </summary>
    ShowSourceTag,

    ShowSourceTags,
    JumpToAiGroup,
    UseBundledExifTool,
    OpenSettings,
    CopyCharacterJson,
    SaveCharacterJson,
    CopyTagKey,
}


/// <summary>
/// One AI action with what it acts on: the text to copy and its label for the toast, or the key of the source tag.
/// </summary>
public sealed record AiActionRequest(AiAction Action, string? Text = null, string? Label = null, string? Key = null);


/// <summary>
/// The quiet mono link to the tag an AI field came from (AI addendum): source icon, "PNG:Parameters", "+1" when more tags feed it.
/// </summary>
public class SourceLink : SButton
{
    #region Fields and constants

    // SButton's gap between its icon and content
    private const double ICON_GAP = 6;

    public static readonly StyledProperty<string?> SourceKeyProperty =
        AvaloniaProperty.Register<SourceLink, string?>(nameof(SourceKey));

    public static readonly StyledProperty<IReadOnlyList<string>?> OtherSourcesProperty =
        AvaloniaProperty.Register<SourceLink, IReadOnlyList<string>?>(nameof(OtherSources));

    private readonly TextBlock _label = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _more = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly SSquircleBorder _moreChip;

    #endregion // Fields and constants


    #region Constructors

    // its look is set here, not by a class style, which every SButton would carry (G6 finding 2)
    public SourceLink()
    {
        LangResources.Track(this, UpdateLink);
        Icon = AppIcons.AiSource;
        IconSize = 11;
        Height = 20;
        MinWidth = 0;
        Padding = new Thickness(5, 0, 6, 0);
        CornerRadius = new CornerRadius(9);
        BorderThickness = default;
        FontWeight = FontWeight.Normal;
        HorizontalAlignment = HorizontalAlignment.Left;
        SetForeground(false);

        Typography.SetRole(_label, TextRole.MonoBadge);
        _label.FontWeight = FontWeight.Normal;
        Typography.SetRole(_more, TextRole.Badge);
        _more[!TextBlock.ForegroundProperty] = _more.GetResourceObservable(TokenKeys.TEXT_SECONDARY_BRUSH).ToBinding();
        _moreChip = new SSquircleBorder { Child = _more, Padding = new Thickness(4, 0), Height = 16, CornerRadius = new CornerRadius(7), IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        _moreChip[!SSquircleBorder.BackgroundProperty] = _moreChip.GetResourceObservable(TokenKeys.EMPHASIS_A06_BRUSH).ToBinding();
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _label, _moreChip } };
    }

    #endregion // Constructors


    #region Properties

    /// <summary>
    /// The table key of the source tag: "PNG:Parameters", "XMP:XMP-iptcExt:DigitalSourceType".
    /// </summary>
    public string? SourceKey
    {
        get => GetValue(SourceKeyProperty);
        set => SetValue(SourceKeyProperty, value);
    }

    public IReadOnlyList<string>? OtherSources
    {
        get => GetValue(OtherSourcesProperty);
        set => SetValue(OtherSourcesProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(SButton);

    #endregion // Properties


    #region Public methods

    /// <summary>
    /// The tooltip: "Show source tag (-PNG:Parameters)", then the other tags.
    /// </summary>
    public static string Tip(string key, IReadOnlyList<string>? others)
    {
        var tip = $"{Lang.Current[LangId.Ai_ShowSourceTag]} (-{AiRows.SourceLabel(key)})";
        return others is { Count: > 0 } ? tip + "\n" + Lang.Current[LangId.Ai_Also] + string.Join(", ", others.Select(AiRows.SourceLabel)) : tip;
    }

    #endregion // Public methods


    #region Protected methods

    // the button lays its icon and content out in a stack, which never trims: the label gets the room that is left
    protected override Size MeasureOverride(Size availableSize)
    {
        var room = double.PositiveInfinity;
        if (double.IsFinite(availableSize.Width))
        {
            _moreChip.Measure(Size.Infinity);
            var more = _moreChip.IsVisible ? _moreChip.DesiredSize.Width + 4 : 0;
            room = Math.Max(0, availableSize.Width - Padding.Left - Padding.Right - IconSize - ICON_GAP - more);
        }

        if (_label.MaxWidth != room) _label.MaxWidth = room;
        return base.MeasureOverride(availableSize);
    }


    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsPointerOverProperty || change.Property == SInteractionOverlay.ForcedStateProperty)
        {
            SetForeground(IsPointerOver || SInteractionOverlay.GetForcedState(this) is InteractionState.Hover or InteractionState.Pressed);
        }

        if (change.Property == SourceKeyProperty || change.Property == OtherSourcesProperty) UpdateLink();
    }

    #endregion // Protected methods


    #region Private methods

    private void UpdateLink()
    {
        var key = SourceKey;
        var more = OtherSources?.Count ?? 0;
        _label.Text = key is null ? null : AiRows.SourceLabel(key);
        _moreChip.IsVisible = more > 0;
        _more.Text = more > 0 ? "+" + more.ToString(CultureInfo.InvariantCulture) : null;
        ToolTip.SetTip(this, key is null ? null : Tip(key, OtherSources));
        AutomationProperties.SetName(this, key is null ? null : $"{Lang.Current[LangId.Ai_ShowSourceTag]} {AiRows.SourceLabel(key)}");
        Tag = key is null ? null : new AiActionRequest(AiAction.ShowSourceTag, Key: key);
    }


    // TextTertiary at rest, AccentText on hover (AI addendum); the theme's brush transition fades it
    private void SetForeground(bool hover) =>
        this[!ForegroundProperty] = this.GetResourceObservable(hover ? TokenKeys.ACCENT_TEXT_BRUSH : TokenKeys.TEXT_TERTIARY_BRUSH).ToBinding();

    #endregion // Private methods
}


/// <summary>
/// Runs a card's CopyText command for the copy buttons inside it.
/// </summary>
internal static class CopyRoute
{
    #region Public methods

    public static void To(Control card, Func<ICommand?> command) => card.AddHandler(SCopyHost.CopyRequestedEvent, (_, e) =>
    {
        var request = new AiActionRequest(AiAction.CopyText, e.Text, e.Label);
        if (command() is not { } run || !run.CanExecute(request)) return;

        run.Execute(request);
        e.Handled = true;
    });

    #endregion // Public methods
}


/// <summary>
/// One tile of the AI card's parameter grid: label 10.5 in TextSecondary, the value in mono; a copy button on hover (AI addendum: copy seed next to the seed).
/// </summary>
public sealed class ParameterTile : Panel
{
    #region Fields and constants

    public static readonly StyledProperty<AiParameterView?> ViewProperty =
        AvaloniaProperty.Register<ParameterTile, AiParameterView?>(nameof(View));

    private readonly TextBlock _label = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _value = new() { TextTrimming = TextTrimming.CharacterEllipsis };

    #endregion // Fields and constants


    #region Constructors

    public ParameterTile()
    {
        Typography.SetRole(_label, TextRole.Badge);
        _label.FontWeight = FontWeight.Normal;
        _label[!TextBlock.ForegroundProperty] = _label.GetResourceObservable(TokenKeys.TEXT_SECONDARY_BRUSH).ToBinding();
        Typography.SetRole(_value, TextRole.Mono);

        Children.Add(new StackPanel { Spacing = 1, Margin = new Thickness(10, 7), Children = { _label, _value } });
        this[!BackgroundProperty] = this.GetResourceObservable(TokenKeys.BG_PANEL_BRUSH).ToBinding();
        _ = new HoverCopy(this, SusanooText.CopyValue, () => View is { } v ? (v.Value, v.Label) : null);
    }

    #endregion // Constructors


    #region Properties

    public AiParameterView? View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    #endregion // Properties


    #region Protected methods

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property != ViewProperty) return;

        _label.Text = View?.Label;
        _value.Text = View?.Value;
        ToolTip.SetTip(_value, View?.Value);
    }

    #endregion // Protected methods
}


/// <summary>
/// One model of the AI card (AI addendum mrow): tile 30, name Medium, kind and hash, the weight chip, a copy button on hover for the hash; a line above every row but the first.
/// </summary>
public sealed class ModelRow : Panel
{
    #region Fields and constants

    public static readonly StyledProperty<AiModelView?> ViewProperty =
        AvaloniaProperty.Register<ModelRow, AiModelView?>(nameof(View));

    private readonly SSquircleBorder _tile;
    private readonly SIcon _icon = new() { Width = 16, Height = 16 };
    private readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _meta = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _weight = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly SSquircleBorder _weightChip;
    private readonly Border _line = new() { Height = 1, VerticalAlignment = VerticalAlignment.Top };

    #endregion // Fields and constants


    #region Constructors

    public ModelRow()
    {
        MinHeight = 44;
        _tile = new SSquircleBorder { Width = 30, Height = 30, CornerRadius = new CornerRadius(12), Child = _icon, VerticalAlignment = VerticalAlignment.Center };
        Typography.SetRole(_name, TextRole.Caption);
        _name.FontWeight = FontWeight.Medium;
        Typography.SetRole(_meta, TextRole.Badge);
        _meta.FontWeight = FontWeight.Normal;
        _meta[!TextBlock.ForegroundProperty] = _meta.GetResourceObservable(TokenKeys.TEXT_SECONDARY_BRUSH).ToBinding();
        Typography.SetRole(_weight, TextRole.Mono);
        _weight[!TextBlock.ForegroundProperty] = _weight.GetResourceObservable(TokenKeys.ACCENT2_TEXT_BRUSH).ToBinding();
        _weightChip = new SSquircleBorder { Height = 20, Padding = new Thickness(6, 0), CornerRadius = new CornerRadius(9), Child = _weight, VerticalAlignment = VerticalAlignment.Center };
        _weightChip[!SSquircleBorder.BackgroundProperty] = _weightChip.GetResourceObservable(TokenKeys.ACCENT2_A08_BRUSH).ToBinding();

        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { _name, _meta } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("30,*,Auto"), ColumnSpacing = 10, Margin = new Thickness(8, 6, 32, 6) };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(_weightChip, 2);
        grid.Children.AddRange([_tile, text, _weightChip]);
        _line[!Border.BackgroundProperty] = _line.GetResourceObservable(TokenKeys.EMPHASIS_A07_BRUSH).ToBinding();
        Children.AddRange([_line, grid]);

        Background = Brushes.Transparent;
        _ = new HoverCopy(this, LangId.Ai_CopyHash, () => View is { Hash: { } hash } v ? (hash, UiText.CopiedHash(v.Name)) : null, centred: true);
    }

    #endregion // Constructors


    #region Properties

    public AiModelView? View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    #endregion // Properties


    #region Protected methods

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property != ViewProperty || View is not { } view) return;

        _name.Text = view.Name;
        ToolTip.SetTip(_name, view.Name);
        _meta.Text = view.Meta;
        _icon.Icon = view.Icon;
        _weight.Text = view.Weight;
        _weightChip.IsVisible = view.Weight is not null;
        _line.IsVisible = !view.IsFirst;

        // LoRAs and embeddings in Accent2, the others neutral (AI addendum)
        _tile[!SSquircleBorder.BackgroundProperty] = _tile.GetResourceObservable(view.IsAccent ? TokenKeys.ACCENT2_A10_BRUSH : TokenKeys.EMPHASIS_A06_BRUSH).ToBinding();
        _icon[!SIcon.ForegroundProperty] = _icon.GetResourceObservable(view.IsAccent ? TokenKeys.ACCENT2_TEXT_BRUSH : TokenKeys.TEXT_SECONDARY_BRUSH).ToBinding();
    }

    #endregion // Protected methods
}
