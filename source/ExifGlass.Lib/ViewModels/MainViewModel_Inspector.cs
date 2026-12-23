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
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExifGlass.Core.Ai;
using ExifGlass.Core.Editing;
using ExifGlass.Core.Localization;
using ExifGlass.Core.Metadata;
using ExifGlass.Core.Query;
using ExifGlass.Services;
using ExifGlass.UI.Controls;
using SusanooUI.Controls;
using System.Globalization;

namespace ExifGlass.ViewModels;

public sealed partial class MainViewModel
{
    #region Fields and constants

    private EditSet _edits = EditSet.Empty;
    private readonly OrderedDictionary<string, Bitmap?> _tagPreviews = [];
    private CancellationTokenSource? _tagPreviewLoad;

    #endregion // Fields and constants


    #region Properties

    /// <summary>
    /// The tag the selected-tag card shows: the current cell's row, or the last row Ctrl or Shift selected (DS 6.11).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFocusedTag))]
    [NotifyCanExecuteChangedFor(nameof(StartEditCommand), nameof(ToggleDeleteCommand))]
    public partial SelectedTagView? FocusedTag { get; private set; }

    [ObservableProperty]
    public partial bool IsEditing { get; private set; }

    /// <summary>
    /// The edit mode's text, bound both ways to the card's editor.
    /// </summary>
    [ObservableProperty]
    public partial string? EditText { get; set; }

    public bool HasFocusedTag => FocusedTag is not null;

    /// <summary>
    /// The AI card's data: shown only for a file made or edited with AI (DS 7.5; provenance alone and character cards are P7's).
    /// </summary>
    public AiGenerationInfo? AiInfo => Document?.Ai is { IsAi: true } ai ? ai : null;

    public bool HasAi => AiInfo is not null;

    public FrameInfo? Frame => Derived?.Frame;

    public IReadOnlyList<ExposureItem>? Exposure => Derived?.Exposure;

    /// <summary>
    /// Whether the Preview card shows: an empty card hides (owner at G7), but it stays while a preview that should come is decoding, so the cards below don't jump.
    /// </summary>
    public bool ShowPreviewCard => Document is { } doc && (Loader.Preview is not null || (Loader.IsPreviewPending && PreviewService.MayHavePreview(doc)));

    public bool ShowExposureCard => ExposureCard.HasReadout(Exposure);

    public bool ShowDetailsCard => DetailsCard.HasRows(Details);

    /// <summary>
    /// The Details card's rows; an AI-training signal on a file not made with AI is a row of its own (AI addendum question 10).
    /// </summary>
    public IReadOnlyList<DetailItem>? Details
    {
        get
        {
            if (Derived?.Details is not { } details) return null;
            if (Document?.Ai is not { IsAi: false, Training: { } training }) return details;

            var signals = new List<string>(2);
            if (training.DataMining is not null) signals.Add(AppText.PLUS_DATA_MINING);
            if (training.LearningOptOutIn is not null) signals.Add(AppText.EXIF_OPT_OUT);
            var value = training.IsOptOut ? Lang.Current[LangId.Inspector_NotAllowed] : training.DataMining ?? training.LearningOptOutIn ?? string.Empty;
            return [.. details, new DetailItem(DetailsCard.AI_TRAINING, value, string.Join(", ", signals))];
        }
    }

    /// <summary>
    /// The staged changes for the open file; Save writes them (DS 7.3).
    /// </summary>
    public EditSet Edits => _edits;

    #endregion // Properties


    #region Commands

    /// <summary>
    /// The card's Close: the inspector lets go of the tag; the table keeps its cell.
    /// </summary>
    [RelayCommand]
    private void CloseFocus()
    {
        IsEditing = false;
        Selection.Unfocus();
    }


    [RelayCommand]
    private Task CopyFocusValueAsync() => FocusedTag is { } tag ? CopyAndToastAsync(tag.Value, Lang.Current[LangId.Toast_CopiedValue], tag.Name) : Task.CompletedTask;


    // "(same as value)" stands for the value itself, so that is what it copies
    [RelayCommand]
    private Task CopyFocusRawAsync() => FocusedTag is { } tag
        ? CopyAndToastAsync(tag.IsRawSame ? tag.Value : tag.Raw, Lang.Current[LangId.Toast_CopiedRaw], AppText.Clip(tag.IsRawSame ? tag.Value : tag.Raw))
        : Task.CompletedTask;


    [RelayCommand]
    private Task CopyFocusFormatAsync() => FocusedTag is { } tag && tag.Format != TagIdRule.NONE
        ? CopyAndToastAsync(tag.Format, Lang.Current[LangId.Toast_CopiedFormat], tag.Format)
        : Task.CompletedTask;


    [RelayCommand]
    private Task CopyFocusKeyAsync() => FocusedTag is { IsAi: false } tag ? CopyAndToastAsync(tag.ArgumentKey, Lang.Current[LangId.Toast_CopiedKey], tag.ArgumentKey) : Task.CompletedTask;


    [RelayCommand(CanExecute = nameof(CanEditFocus))]
    private void StartEdit()
    {
        if (FocusedTag is not { } tag) return;

        EditText = tag.Value;
        IsAddingTag = false;
        IsEditing = true;
    }


    /// <summary>
    /// Apply (Ctrl+Enter): stages the new value, or drops the edit when the value is the file's again (Proto).
    /// </summary>
    [RelayCommand]
    private void ApplyEdit()
    {
        if (!IsEditing || FocusedTag is not { } view) return;

        var value = EditText ?? string.Empty;
        if (AddedFor(view.Key) is { } added)
        {
            IsEditing = false;
            Stage(_edits.Add(added with { Value = value }));
            Shell?.ShowToast(added.Value == value ? Lang.Current[LangId.Toast_NoChange] : Lang.Current[LangId.Toast_EditStaged], view.Name, added.Value == value ? ToastKind.Info : ToastKind.Success);
            return;
        }

        if (Document?.GetByKey(view.Key) is not { } tag) return;

        IsEditing = false;
        var original = _arguments.ShowRawValues ? tag.RawOrValue : tag.Value;
        var unchanged = value == original;
        Stage(unchanged ? _edits.Revert(tag.Key) : _edits.Set(tag.Key, tag.WriteName, value, original, _arguments.ShowRawValues));

        Shell?.ShowToast(unchanged ? Lang.Current[LangId.Toast_NoChange] : Lang.Current[LangId.Toast_EditStaged], view.Name, unchanged ? ToastKind.Info : ToastKind.Success);
    }


    [RelayCommand]
    private void CancelEdit() => IsEditing = false;


    /// <summary>
    /// Delete, or Undo a staged delete (DS 6.11); a staged new tag is simply dropped (Proto).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditFocus))]
    private void ToggleDelete()
    {
        if (FocusedTag is not { } view) return;

        IsEditing = false;
        if (AddedFor(view.Key) is { } added)
        {
            Selection.Unfocus();
            Stage(_edits.RemoveAdded(added.Key));
            return;
        }

        if (Document?.GetByKey(view.Key) is not { } tag) return;

        Stage(view.IsDeleted ? _edits.Revert(tag.Key) : _edits.Delete(tag.Key, tag.WriteName, _arguments.ShowRawValues ? tag.RawOrValue : tag.Value));
    }


    [RelayCommand]
    private void RevertFocus()
    {
        if (FocusedTag is not { } view) return;

        Stage(_edits.Revert(view.Key));
    }


    /// <summary>
    /// Copy generation parameters: A1111 infotext, as A1111 and Forge read it back (G7 checks the round trip).
    /// </summary>
    [RelayCommand]
    private Task CopyGenerationParametersAsync() => AiInfo is { Primary: { IsGeneration: true } source } info
        ? CopyAndToastAsync(AiExport.ToA1111(source), Lang.Current[LangId.Toast_CopiedParameters], AppText.A1111Text(AiCard.GeneratorLabel(info)))
        : Task.CompletedTask;


    [RelayCommand]
    private Task OpenLinkAsync(string? uri) => uri is null || Shell is null ? Task.CompletedTask : Shell.OpenUriAsync(uri);

    #endregion // Commands


    #region Private methods

    private bool CanEditFocus() => FocusedTag is { IsReadOnly: false };


    // the card follows the selection and the rows it is made from (an edit restyles it); an AI row has a card of its own
    private void UpdateFocus()
    {
        var row = Selection.FocusedKey is { } key ? FindRow(key) : null;
        if (row?.Key != FocusedTag?.Key || !IsInspectorShown) CancelTagPreview();
        UpdateAiFocus(row);
        if (row is null || row.IsAi)
        {
            IsEditing = false;
            FocusedTag = null;
            return;
        }

        if (FocusedTag?.Key != row.Key) IsEditing = false;
        if (row.EditState == EditState.Added)
        {
            if (AddedView(row) is { } added && added != FocusedTag) FocusedTag = added;
            return;
        }

        var tag = row.Tag;
        var view = new SelectedTagView(
            row.Key,
            row.IsAi ? Lang.Current[LangId._AiGeneration] : row.Group,
            row.DisplayId,
            row.Name,
            row.Value,
            tag?.Raw ?? row.Value,
            tag is not null && Document is { } doc ? doc.FormatOf(tag) : TagIdRule.NONE,
            tag?.ArgumentKey ?? string.Empty,
            row.IsAi || tag is null || tag.IsReadOnly || TagWriteRules.IsReadOnly(tag, null),
            row.EditState,
            row.OriginalValue,
            row.IsAi,
            tag?.IsAiSource == true ? AiFieldsFrom(tag) : 0,
            tag?.IsBinary == true);

        if (IsInspectorShown && tag is not null && Document is { } document && PreviewService.CanPreviewTag(tag))
        {
            if (_tagPreviews.TryGetValue(tag.Key, out var image)) view = view with { Preview = image };
            else
            {
                view = view with { IsPreviewPending = true };
                if (_tagPreviewLoad is null)
                {
                    _tagPreviewLoad = new CancellationTokenSource();
                    _ = LoadTagPreviewAsync(document, tag, _tagPreviewLoad.Token);
                }
            }
        }

        if (view != FocusedTag) FocusedTag = view;
    }


    /// <summary>
    /// Skips rows passed during keyboard navigation and retains only card-sized images.
    /// </summary>
    private async Task LoadTagPreviewAsync(MetadataDocument document, TagRecord tag, CancellationToken token)
    {
        Bitmap? image;
        try
        {
            await Task.Delay(60, token);
            image = await PreviewService.LoadAsync(document, _reader, Loader.PreviewScaling, token, tag);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            image?.Dispose();
            return;
        }

        _tagPreviewLoad?.Dispose();
        _tagPreviewLoad = null;
        if (_tagPreviews.Count >= 16)
        {
            _tagPreviews.GetAt(0).Value?.Dispose();
            _tagPreviews.RemoveAt(0);
        }

        _tagPreviews[tag.Key] = image;
        if (FocusedTag is { } view && view.Key == tag.Key) FocusedTag = view with { Preview = image, IsPreviewPending = false };
    }


    /// <summary>
    /// Stops an obsolete read before another row takes its place.
    /// </summary>
    private void CancelTagPreview()
    {
        _tagPreviewLoad?.Cancel();
        _tagPreviewLoad?.Dispose();
        _tagPreviewLoad = null;
    }


    /// <summary>
    /// Releases the decoded images when the file is replaced or the window closes.
    /// </summary>
    internal void ClearTagPreviews()
    {
        CancelTagPreview();
        if (FocusedTag is { ShowsPreview: true } view) FocusedTag = view with { Preview = null, IsPreviewPending = false };
        foreach (var image in _tagPreviews.Values) image?.Dispose();
        _tagPreviews.Clear();
    }


    /// <summary>
    /// Reuses the same cache when the AI read augments the open file.
    /// </summary>
    partial void OnDocumentChanging(MetadataDocument? value)
    {
        if (value?.IsSameRead(Document) != true) ClearTagPreviews();
    }


    /// <summary>
    /// Refreshes a selected image when the inspector opens or closes.
    /// </summary>
    partial void OnInspectorOpenChanged(bool value)
    {
        if (FocusedTag?.IsBinary == true) UpdateFocus();
    }


    /// <summary>
    /// Refreshes a selected image in the narrow layout.
    /// </summary>
    partial void OnIsInspectorPushedChanged(bool value)
    {
        if (FocusedTag?.IsBinary == true) UpdateFocus();
    }


    /// <summary>
    /// Follows inspector visibility across layout breakpoints.
    /// </summary>
    partial void OnInspectorModeChanged(PanelMode value)
    {
        if (FocusedTag?.IsBinary == true) UpdateFocus();
    }


    // a staged new tag: no ID or raw value yet, its format from ExifTool's tag table
    private SelectedTagView? AddedView(ViewRow row)
    {
        if (AddedFor(row.Key) is not { } added) return null;

        var format = Document?.TagDb is { } tagDb && tagDb.TryFind(added.Group, added.Name, null, out var def) ? def.Format : TagIdRule.NONE;
        return new SelectedTagView(row.Key, added.Group, TagIdRule.NONE, added.Name, added.Value, added.Value, format,
            $"-{added.Group}:{added.Name}", IsReadOnly: false, EditState.Added);
    }


    private AddedTag? AddedFor(string rowKey)
    {
        foreach (var added in _edits.Added)
        {
            if ("New:" + added.Key == rowKey) return added;
        }

        return null;
    }


    // the AI fields read from this tag: "Parsed into 23 AI fields" on its card
    private int AiFieldsFrom(TagRecord tag)
    {
        var count = 0;
        foreach (var row in Rows.RowsInView)
        {
            if (row is { IsAi: true, SourceKey: { } key } && (key == tag.Key || new AiSourceMatcher([key]).Matches(tag))) count++;
        }

        return count;
    }


    private void NotifyInspector()
    {
        OnPropertyChanged(nameof(AiInfo));
        OnPropertyChanged(nameof(HasAi));
        OnPropertyChanged(nameof(Frame));
        OnPropertyChanged(nameof(Exposure));
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(ShowPreviewCard));
        OnPropertyChanged(nameof(ShowExposureCard));
        OnPropertyChanged(nameof(ShowDetailsCard));
        OnPropertyChanged(nameof(FileTitle));
        OnPropertyChanged(nameof(FileMeta));
        OnPropertyChanged(nameof(FileExtension));
    }

    #endregion // Private methods
}
