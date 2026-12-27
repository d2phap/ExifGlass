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
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ExifGlass.Core.Ai;
using ExifGlass.Core.Editing;
using ExifGlass.Core.Export;
using ExifGlass.Core.Localization;
using ExifGlass.Core.Metadata;
using ExifGlass.UI.Controls;
using ExifGlass.ViewModels;
using ExifGlass.Views;
using SkiaSharp;
using SusanooUI.Controls;
using SusanooUI.Tokens;
using System.Buffers;
using System.Text;
using Xunit;

namespace ExifGlass.UI.Tests;

/// <summary>
/// P8: the Edit menu, Add tag, the pending bar, Save, the unsaved-changes dialog (D8), Save binary data, the command bar.
/// </summary>
public class EditingTests
{
    #region Tests

    [AvaloniaFact]
    public async Task SaveWritesTheStagedEditsAndReadsTheFileAgainKeepingTheView()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var table = shell.Window.Table.Table;
        var viewport = table.Scroller!.Viewport.Height;
        var key = KeyOf(vm, "Tag 2");
        vm.Selection.SelectCell(key, TableColumns.Value);

        vm.StartEditCommand.Execute(null);
        vm.EditText = "Changed";
        vm.ApplyEditCommand.Execute(null);
        await shell.WaitForAsync(() => vm.HasPending);
        shell.Settle();

        // the bar is a card of its own 8 under the table (owner at G8), which gives up the room it takes
        var bar = shell.Window.Table.PendingBar;
        Assert.True(bar.IsVisible);
        Assert.Equal("1 pending change", bar.Title);
        Assert.Equal("Save writes a.jpg and keeps a backup as a.jpg_original", bar.Subtitle);
        Assert.Null(bar.Note);
        Assert.Equal(58, bar.Bounds.Height, 0.5);
        Assert.Equal(viewport - 58, table.Scroller.Viewport.Height, 0.5);
        var panel = shell.Window.Table.Table.FindAncestorOfType<SSquircleBorder>()!;
        Assert.Equal(panel.Bounds.Bottom, bar.Bounds.Top, 0.5);

        var recorder = new RecordingShell();
        vm.Shell = recorder;
        var reads = shell.Reader.Reads;
        Assert.True(await vm.SaveAsync());

        var (path, edits) = Assert.Single(shell.Reader.Writes);
        Assert.Equal("a.jpg", path);
        Assert.Equal("Changed", edits.Edits[key].Value);
        Assert.Equal(reads + 1, shell.Reader.Reads);
        Assert.Equal(("Saved 1 change", "Backup kept as a.jpg_original"), recorder.Toasts[^1]);

        // the read after the save keeps the cell; what was staged is in the file now
        Assert.True(vm.Edits.IsEmpty);
        Assert.Equal(key, vm.Selection.CurrentKey);
        Assert.False(vm.IsSaving);
        shell.Settle(200);
        Assert.False(bar.IsVisible);
        Assert.Equal(viewport, table.Scroller.Viewport.Height, 0.5);
    }


    [AvaloniaFact]
    public async Task SavingShowsTheSpinnerAndAFailedSaveKeepsEveryEdit()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var recorder = new RecordingShell();
        vm.Shell = recorder;
        Delete(vm, "Tag 2");
        await shell.WaitForAsync(() => vm.HasPending);

        // while ExifTool writes, Save turns and a second Save is the same one
        shell.Reader.WriteHold = new TaskCompletionSource<SaveResult>();
        var save = vm.SaveAsync();
        Assert.True(vm.IsSaving);
        Assert.Same(save, vm.SaveAsync());
        shell.Settle();
        Assert.True(shell.Window.Table.PendingBar.IsSaving);

        shell.Reader.WriteHold.SetResult(new SaveResult(SaveOutcome.Failed, ["File is read-only"], [], null));
        Assert.False(await save);
        Assert.Equal(("Couldn't save a.jpg", "File is read-only"), recorder.Toasts[^1]);
        Assert.Equal(1, vm.PendingCount);
        Assert.False(vm.IsSaving);
        Assert.Single(shell.Reader.Writes);
    }


    [AvaloniaFact]
    public async Task AnotherFileAsksFirstAndCancelKeepsTheFileAndItsEdits()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var recorder = new RecordingShell();
        vm.Shell = recorder;
        Delete(vm, "Tag 2");
        await shell.WaitForAsync(() => vm.HasPending);

        await vm.OpenFileAsync("b.jpg");
        var asked = Assert.Single(recorder.Asked);
        Assert.Equal("Save changes to a.jpg?", asked.Title);
        Assert.Equal("1 pending change not written yet. Discard drops them.", asked.Body);
        Assert.Equal(("Save", "Discard"), (asked.PrimaryText, asked.SecondaryText));
        Assert.Equal("a.jpg", vm.Document!.FileName);
        Assert.Equal(1, vm.PendingCount);

        // Save writes the file and opens the next one without reading this one again
        recorder.Answer = DialogAnswer.Primary;
        var reads = shell.Reader.Reads;
        await vm.OpenFileAsync("b.jpg");
        await shell.WaitForAsync(() => vm.Document?.FileName == "b.jpg");
        Assert.Single(shell.Reader.Writes);
        Assert.Equal(reads + 1, shell.Reader.Reads);
        Assert.True(vm.Edits.IsEmpty);

        // nothing staged, nothing asked
        await vm.OpenFileAsync("c.jpg");
        Assert.Equal(2, recorder.Asked.Count);
    }


    [AvaloniaFact]
    public async Task SaveAsksWhenAnotherAppChangedTheFile()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        var path = Path.Combine(shell.Folder, "a.jpg");
        await File.WriteAllTextAsync(path, "first", TestContext.Current.CancellationToken);
        await vm.OpenFileAsync(path);
        await shell.WaitForAsync(() => vm.HasDocument);
        var recorder = new RecordingShell();
        vm.Shell = recorder;

        // the file as it was read: no question
        Delete(vm, "Tag 2");
        await shell.WaitForAsync(() => vm.HasPending);
        Assert.True(await vm.SaveAsync());
        Assert.Empty(recorder.Asked);
        Assert.Single(shell.Reader.Writes);
        shell.Settle(300);

        Delete(vm, "Tag 3");
        await shell.WaitForAsync(() => vm.HasPending);
        await File.AppendAllTextAsync(path, " and more", TestContext.Current.CancellationToken);

        // Cancel keeps the edit and writes nothing
        Assert.False(await vm.SaveAsync());
        var asked = Assert.Single(recorder.Asked);
        Assert.Equal("a.jpg changed on disk", asked.Title);
        Assert.Equal("Another app changed the file after ExifGlass read it. Save writes 1 change into the file as it is now; Reload reads it again and drops them.", asked.Body);
        Assert.Equal(("Save", "Reload"), (asked.PrimaryText, asked.SecondaryText));
        Assert.True(asked.FocusCancel);
        Assert.Single(shell.Reader.Writes);
        Assert.True(vm.HasPending);

        // Save writes into the file as it is now
        recorder.Answer = DialogAnswer.Primary;
        Assert.True(await vm.SaveAsync());
        Assert.Equal(2, shell.Reader.Writes.Count);
        Assert.False(vm.HasPending);
        shell.Settle(300);

        // Reload drops the edit and reads the file again
        Delete(vm, "Tag 4");
        await shell.WaitForAsync(() => vm.HasPending);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        recorder.Answer = DialogAnswer.Secondary;
        var reads = shell.Reader.Reads;
        Assert.False(await vm.SaveAsync());
        Assert.Equal(2, shell.Reader.Writes.Count);
        Assert.False(vm.HasPending);
        Assert.Equal(reads + 1, shell.Reader.Reads);
        Assert.Equal(3, recorder.Asked.Count);
    }


    [AvaloniaFact]
    public async Task EscClosingTheWindowAsksAboutStagedEditsFirst()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var recorder = new RecordingShell();
        vm.Shell = recorder;
        Delete(vm, "Tag 2");
        await shell.WaitForAsync(() => vm.HasPending);

        for (var i = 0; i < 6 && recorder.Asked.Count == 0; i++)
        {
            shell.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            shell.Settle();
        }

        Assert.Equal("Save changes to a.jpg?", Assert.Single(recorder.Asked).Title);
        Assert.True(shell.Window.IsVisible);
        Assert.True(vm.HasPending);

        recorder.Answer = DialogAnswer.Secondary;
        shell.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        shell.Settle();
        Assert.False(shell.Window.IsVisible);
    }


    [AvaloniaFact]
    public async Task AFailedSaveInTheDialogKeepsTheWindowOnTheFile()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        vm.Shell = new RecordingShell { Answer = DialogAnswer.Primary };
        shell.Reader.WriteResult = new SaveResult(SaveOutcome.Failed, ["Disk full"], [], null);
        Delete(vm, "Tag 2");
        await shell.WaitForAsync(() => vm.HasPending);

        Assert.False(await vm.ConfirmLeaveAsync());
        await vm.OpenFileAsync("b.jpg");
        Assert.Equal("a.jpg", vm.Document!.FileName);
        Assert.Equal(1, vm.PendingCount);

        // each answer is a save of its own, a failed one ending before it returned included
        Assert.Equal(2, shell.Reader.Writes.Count);
        shell.Reader.WriteResult = new SaveResult(SaveOutcome.Updated, [], [], "backup");
        Assert.True(await vm.SaveAsync());
        Assert.Equal(3, shell.Reader.Writes.Count);
    }


    [AvaloniaFact]
    public async Task TheEditMenuStagesEachBulkActionOnceAndTheRowsShowWhatGoes()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = WithGps;
        await vm.OpenFileAsync("gps.jpg");
        await shell.WaitForAsync(() => vm.HasDocument);

        Assert.True(vm.RemoveGpsCommand.CanExecute(null));
        Assert.Equal("2 location tags (-gps*=)", vm.GpsDescription);
        Assert.False(vm.RemoveAiCommand.CanExecute(null));
        Assert.Equal("No AI generation data in this file", vm.AiRemovalDescription);

        vm.RemoveGpsCommand.Execute(null);
        await shell.WaitForAsync(() => vm.Rows.RowsInView.Any(r => r.EditState == EditState.Removed));
        Assert.Equal(EditState.Removed, Row(vm, "GPS Latitude").EditState);
        Assert.Equal(EditState.Removed, Row(vm, "GPS Longitude").EditState);
        Assert.Equal(EditState.Removed, Row(vm, "GPS Position").EditState);
        Assert.Equal(EditState.None, Row(vm, "Make").EditState);
        Assert.False(vm.RemoveGpsCommand.CanExecute(null));
        Assert.Equal("Already staged", vm.GpsDescription);
        Assert.Equal(1, vm.PendingCount);

        // a removed row's card has no Undo of its own
        vm.Selection.SelectCell(Row(vm, "GPS Latitude").Key, TableColumns.Value);
        Assert.True(vm.FocusedTag!.IsRemoved);

        vm.StripAllCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Make").EditState == EditState.Removed);
        Assert.False(vm.StripAllCommand.CanExecute(null));
        Assert.Equal(2, vm.PendingCount);
        Assert.Equal(EditState.None, Row(vm, "File Type").EditState);

        vm.DiscardCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Make").EditState == EditState.None);
        Assert.True(vm.RemoveGpsCommand.CanExecute(null));
        Assert.Equal(0, vm.PendingCount);
    }


    /// <summary>
    /// Checks the Edit menu, pending rows and warnings with both removable and protected thumbnails.
    /// </summary>
    [AvaloniaFact]
    public async Task RemoveThumbnailsStagesOneChangeAndKeepsPreviews()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        const string previews = """
            , "EXIF:IFD0:PreviewImage": {"desc": "Preview Image", "val": "(Binary data 5000 bytes, use -b option to extract)"}
            , "EXIF:SubIFD:JpgFromRaw": {"desc": "Jpg From Raw", "val": "(Binary data 6000 bytes, use -b option to extract)"}
            , "MakerNotes:Canon:ThumbnailImageValidArea": {"desc": "Thumbnail Image Valid Area", "val": "0 159 7 112"}
            , "JUMBF:Jpeg2000:C2PAThumbnailClaimJpegData": {"desc": "Credential Thumbnail", "val": "(Binary data 612 bytes, use -b option to extract)"}
            """;
        shell.Reader.Maker = p => Doc(p, previews);
        await vm.OpenFileAsync("preview.jpg");
        await shell.WaitForAsync(() => vm.HasDocument);
        Assert.False(vm.RemoveThumbnailsCommand.CanExecute(null));
        Assert.Equal("No removable thumbnails in this file", vm.ThumbnailRemovalDescription);

        shell.Reader.Maker = p => Doc(p, previews + """
            , "EXIF:IFD1:ThumbnailImage": {"desc": "Thumbnail Image", "val": "(Binary data 123 bytes, use -b option to extract)"}
            , "EXIF:IFD1:ThumbnailOffset": {"desc": "Thumbnail Offset", "val": 512}
            , "EXIF:IFD1:ThumbnailLength": {"desc": "Thumbnail Length", "val": 123}
            , "Photoshop:PhotoshopThumbnail": {"desc": "Photoshop Thumbnail", "val": "(Binary data 123 bytes, use -b option to extract)"}
            """);
        await vm.OpenFileAsync("thumbnail.jpg");
        await shell.WaitForAsync(() => vm.Document?.FileName == "thumbnail.jpg");
        Assert.True(vm.RemoveThumbnailsCommand.CanExecute(null));
        vm.RemoveThumbnailsCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Thumbnail Image").EditState == EditState.Removed);
        Assert.Equal(1, vm.PendingCount);
        Assert.False(vm.RemoveThumbnailsCommand.CanExecute(null));
        Assert.Equal("Already staged", vm.ThumbnailRemovalDescription);
        Assert.Equal("Read-only thumbnails will stay in the file", vm.PendingNote);
        Assert.Equal(EditState.Removed, Row(vm, "Photoshop Thumbnail").EditState);
        Assert.Equal(EditState.Removed, Row(vm, "Thumbnail Offset").EditState);
        Assert.Equal(EditState.Removed, Row(vm, "Thumbnail Length").EditState);
        Assert.Equal(EditState.None, Row(vm, "Preview Image").EditState);
        Assert.Equal(EditState.None, Row(vm, "Jpg From Raw").EditState);
        Assert.Equal(EditState.None, Row(vm, "Thumbnail Image Valid Area").EditState);
        Assert.Equal(EditState.None, Row(vm, "Credential Thumbnail").EditState);

        vm.DiscardCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Thumbnail Image").EditState == EditState.None);
        Assert.True(vm.RemoveThumbnailsCommand.CanExecute(null));
        Assert.Null(vm.PendingNote);
        vm.StripAllCommand.Execute(null);
        Assert.False(vm.RemoveThumbnailsCommand.CanExecute(null));
    }


    /// <summary>
    /// Checks preview removal alone and alongside the separate thumbnail action.
    /// </summary>
    [AvaloniaFact]
    public async Task RemovePreviewsPreservesThumbnailsUntilRequested()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = p => Doc(p, """
            , "EXIF:IFD0:PreviewImageLength": {"desc": "Preview Image Length", "val": 0}
            , "EXIF:IFD1:ThumbnailImage": {"desc": "Thumbnail Image", "val": "(Binary data 123 bytes, use -b option to extract)"}
            """);
        await vm.OpenFileAsync("cleared.arw");
        await shell.WaitForAsync(() => vm.HasDocument);
        Assert.False(vm.RemovePreviewsCommand.CanExecute(null));
        Assert.Equal("No embedded previews in this file", vm.PreviewRemovalDescription);

        shell.Reader.Maker = p => Doc(p, """
            , "MakerNotes:PreviewIFD:PreviewImage": {"desc": "Preview Image", "val": "(Binary data 5000 bytes, use -b option to extract)"}
            , "EXIF:SubIFD:JpgFromRaw": {"desc": "Jpg From Raw", "val": "(Binary data 6000 bytes, use -b option to extract)"}
            , "EXIF:IFD1:ThumbnailImage": {"desc": "Thumbnail Image", "val": "(Binary data 123 bytes, use -b option to extract)"}
            , "Photoshop:PhotoshopThumbnail": {"desc": "Photoshop Thumbnail", "val": "(Binary data 234 bytes, use -b option to extract)"}
            """);
        await vm.OpenFileAsync("previews.nef");
        await shell.WaitForAsync(() => vm.Document?.FileName == "previews.nef");
        Assert.True(vm.RemovePreviewsCommand.CanExecute(null));
        vm.RemovePreviewsCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Jpg From Raw").EditState == EditState.Removed);
        Assert.Equal(EditState.Removed, Row(vm, "Preview Image").EditState);
        Assert.Equal(EditState.None, Row(vm, "Thumbnail Image").EditState);
        Assert.Equal(EditState.None, Row(vm, "Photoshop Thumbnail").EditState);
        Assert.Null(vm.PendingNote);
        Assert.Equal(1, vm.PendingCount);
        Assert.False(vm.RemovePreviewsCommand.CanExecute(null));
        Assert.Equal("Already staged", vm.PreviewRemovalDescription);
        Assert.True(vm.RemoveThumbnailsCommand.CanExecute(null));
        vm.RemoveThumbnailsCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Thumbnail Image").EditState == EditState.Removed);
        Assert.Equal(EditState.Removed, Row(vm, "Preview Image").EditState);
        Assert.Equal(2, vm.PendingCount);

        vm.DiscardCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Preview Image").EditState == EditState.None);
        Assert.True(vm.RemovePreviewsCommand.CanExecute(null));
        vm.StripAllCommand.Execute(null);
        Assert.False(vm.RemovePreviewsCommand.CanExecute(null));
    }


    /// <summary>
    /// Verifies both Canon rows, the warning for an incomplete RAW file and the separate thumbnail.
    /// </summary>
    [AvaloniaFact]
    public async Task Cr3PreviewRemovalWarnsWhenTheRawTrackIsIncomplete()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        var path = Path.Combine(shell.Folder, "camera.cr3");
        await File.WriteAllBytesAsync(path, [1, 2, 3], TestContext.Current.CancellationToken);
        shell.Reader.Maker = p =>
        {
            var json = """
                [{
                    "File:FileType": {"desc": "File Type", "val": "CR3"},
                    "QuickTime:MediaDataSize": {"desc": "Media Data Size", "val": 100},
                    "QuickTime:MediaDataOffset": {"desc": "Media Data Offset", "val": 2},
                    "QuickTime:PreviewImage": {"id": "uuid", "desc": "Preview Image", "val": "(Binary data 200 bytes, use -b option to extract)"},
                    "QuickTime:Track1:JpgFromRaw": {"id": "JPEG", "desc": "Jpg From Raw", "val": "(Binary data 300 bytes, use -b option to extract)"},
                    "MakerNotes:Canon:ThumbnailImage": {"id": "THMB", "desc": "Thumbnail Image", "val": "(Binary data 100 bytes, use -b option to extract)"}
                }]
                """;
            return MetadataDocument.Create(p, TableReader.Read(new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(json)), new StringPool()));
        };
        await vm.OpenFileAsync(path);
        await shell.WaitForAsync(() => vm.HasDocument);
        Assert.True(vm.RemovePreviewsCommand.CanExecute(null));
        vm.RemovePreviewsCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Preview Image").EditState == EditState.Removed);
        Assert.Equal(EditState.Removed, Row(vm, "Jpg From Raw").EditState);
        Assert.Equal(EditState.None, Row(vm, "Thumbnail Image").EditState);
        Assert.Equal("Incomplete RAW data. The preview may be the only full-size image.", vm.PendingNote);
        Assert.True(vm.HasCr3PreviewEdit);
        vm.DiscardCommand.Execute(null);
        Assert.False(vm.HasCr3PreviewEdit);
        Assert.Null(vm.PendingNote);
    }


    /// <summary>
    /// Protects the Panasonic JPEG that contains the camera metadata.
    /// </summary>
    [AvaloniaFact]
    public async Task ProtectedPreviewsExplainWhyTheyStay()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        const string protectedJpeg = """
            , "EXIF:IFD0:JpgFromRaw": {"id": "0x002e", "desc": "Jpg From Raw", "val": "(Binary data 7999 bytes, use -b option to extract)"}
            """;
        shell.Reader.Maker = p => Doc(p, protectedJpeg);
        await vm.OpenFileAsync("camera.rw2");
        await shell.WaitForAsync(() => vm.HasDocument);
        Assert.False(vm.RemovePreviewsCommand.CanExecute(null));
        Assert.Equal("Some previews can’t be removed separately", vm.PreviewRemovalDescription);

        shell.Reader.Maker = p => Doc(p, protectedJpeg + """
            , "IPTC:ObjectPreviewData": {"desc": "Object Preview Data", "val": "(Binary data 456 bytes, use -b option to extract)"}
            """);
        await vm.OpenFileAsync("mixed.rw2");
        await shell.WaitForAsync(() => vm.Document?.FileName == "mixed.rw2");
        Assert.True(vm.RemovePreviewsCommand.CanExecute(null));
        vm.RemovePreviewsCommand.Execute(null);
        await shell.WaitForAsync(() => Row(vm, "Object Preview Data").EditState == EditState.Removed);
        Assert.Equal(EditState.None, Row(vm, "Jpg From Raw").EditState);
        Assert.Equal("Some previews can’t be removed separately", vm.PendingNote);
    }


    [AvaloniaFact]
    public async Task AGpsOnlyInTheContentCredentialsCantBeRemovedAndTheBarSaysSo()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = p => Doc(p, """
            , "File:FileType": {"id": "FileType", "desc": "File Type", "val": "JPEG"}
            , "EXIF:GPS:GPSLatitude": {"id": "0x0002", "desc": "GPS Latitude", "val": "43 deg 9' 7.54\""}
            , "JUMBF:JSON:EXIF_GPSLatitude": {"id": "EXIF_GPSLatitude", "desc": "EXIF GPS Latitude", "val": 43.1520939}
            """);
        await vm.OpenFileAsync("c2pa.jpg");
        await shell.WaitForAsync(() => vm.HasDocument);

        vm.RemoveGpsCommand.Execute(null);
        await shell.WaitForAsync(() => vm.HasPending);
        Assert.Equal("The location in the Content Credentials stays: Strip all metadata removes it with the manifest", vm.PendingNote);
        Assert.Equal(EditState.None, Row(vm, "EXIF GPS Latitude").EditState);
        shell.Settle();
        Assert.Equal(vm.PendingNote, shell.Window.Table.PendingBar.Note);

        // a file with the location only there has nothing ExifTool can remove
        shell.Reader.Maker = p => Doc(p, """, "JUMBF:JSON:EXIF_GPSLatitude": {"id": "EXIF_GPSLatitude", "desc": "EXIF GPS Latitude", "val": 43.15}""");
        vm.Shell = new RecordingShell { Answer = DialogAnswer.Secondary };
        await vm.OpenFileAsync("only.jpg");
        await shell.WaitForAsync(() => vm.Document?.FileName == "only.jpg");
        Assert.False(vm.RemoveGpsCommand.CanExecute(null));
        Assert.Equal("Only in the Content Credentials, which ExifTool can't edit", vm.GpsDescription);
    }


    /// <summary>
    /// Checks the IPTC tag and the derived row in the staged preview.
    /// </summary>
    [AvaloniaFact]
    public async Task RemoveAiGenerationDataIncludesAiProvenance()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = TestDocuments.MakeAi;
        shell.Reader.Ai = TestDocuments.Ai();
        await vm.OpenFileAsync("ai.png");
        await shell.WaitForAsync(() => vm.HasAi);

        Assert.True(vm.RemoveAiCommand.CanExecute(null));
        Assert.Equal("AI tags and Content Credentials that record AI use", vm.AiRemovalDescription);
        vm.RemoveAiCommand.Execute(null);
        await shell.WaitForAsync(() => vm.Rows.RowsInView.Any(r => r.EditState == EditState.Removed));

        Assert.Equal(["-PNG:Parameters=", "-XMP-iptcExt:DigitalSourceType=", "-XMP-x:XMPToolkit="], vm.Edits.AiRedaction!.Arguments);
        Assert.Equal(EditState.Removed, vm.Rows.RowsInView.Single(r => r.Key == "PNG:Parameters").EditState);
        Assert.Equal(EditState.Removed, vm.Rows.RowsInView.Single(r => r.TagName == "DigitalSourceType" && !r.IsAi).EditState);
        Assert.Contains(vm.Rows.RowsInView, r => r is { IsAi: true, EditState: EditState.Removed });
        Assert.Contains(vm.Rows.RowsInView, r => r is { IsAi: true, EditState: EditState.Removed, Ai.Kind: Core.Ai.AiFieldKind.Provenance });
        Assert.Equal("Already staged", vm.AiRemovalDescription);
    }


    /// <summary>
    /// Stages Lightroom AI credentials and Firefly retouches while keeping ordinary Lightroom tags.
    /// </summary>
    [AvaloniaFact]
    public async Task RemovesLightroomAiEditsWithoutAPrompt()
    {
        using var shell = TestShell.Open(1400, create: (settings, reader) =>
        {
            settings.Update(s => s.ExifToolArguments = "-a");
            return new MainViewModel(settings, reader);
        });
        var vm = shell.ViewModel;
        shell.Reader.Maker = p => Doc(p, """
            , "JUMBF:CBOR:ActionsAction": {"val": "c2pa.drawing"}
            , "JUMBF:Copy1:JUMDLabel": {"val": "c2pa.signature"}
            , "XMP:XMP-crs:RetouchAreaFill_method": {"val": "firefly"}
            , "XMP:XMP-crs:RetouchAreaMaskDabs": {"val": "d 0.5 0.3"}
            , "XMP:XMP-crs:Contrast2012": {"val": 10}
            , "EXIF:IFD0:Software": {"val": "Adobe Lightroom 10.0.1"}
            """);
        using var tags = AiTagSet.Parse("""
            [{
              "JUMBF:Doc1-1:JUMDLabel": "urn:c2pa:test:adobe",
              "JUMBF:Doc1-1-1-2:JUMDLabel": "c2pa.actions.v2",
              "JUMBF:CBOR:Doc1-1-1-2:Actions": [{"action": "c2pa.drawing", "softwareAgent": {"name": "Adobe Remove Object"},
                "digitalSourceType": "http://cv.iptc.org/newscodes/digitalsourcetype/compositeWithTrainedAlgorithmicMedia"}],
              "JUMBF:Doc1-1-2:JUMDLabel": "c2pa.claim.v2",
              "JUMBF:CBOR:Doc1-1-2:Claim_generator_info": {"name": "Lightroom", "version": "10.0.1"},
              "XMP:XMP-crs:Main:RetouchAreas": [{"Fill_method": "firefly", "Pm_clio_model_version": "clio-erase-2.0"}]
            }]
            """);
        shell.Reader.Ai = AiEngine.Parse(tags, cancellationToken: TestContext.Current.CancellationToken);
        await vm.OpenFileAsync("lightroom.jpg");
        await shell.WaitForAsync(() => vm.HasAi);
        Assert.True(vm.RemoveAiCommand.CanExecute(null));
        vm.RemoveAiCommand.Execute(null);
        await shell.WaitForAsync(() => vm.Rows.RowsInView.Any(r => r.EditState == EditState.Removed));
        Assert.Equal(["-JUMBF:all=", "-XMP-crs:RetouchAreas=", "-XMP-x:XMPToolkit="], vm.Edits.AiRedaction!.Arguments);
        Assert.False(vm.RemoveAiCommand.CanExecute(null));
        foreach (var key in new[] { "JUMBF:CBOR:ActionsAction", "JUMBF:Copy1:JUMDLabel", "XMP:XMP-crs:RetouchAreaFill_method", "XMP:XMP-crs:RetouchAreaMaskDabs" })
        {
            Assert.Equal(EditState.Removed, vm.Rows.RowsInView.Single(r => r.Key == key).EditState);
        }
        Assert.Equal(EditState.None, vm.Rows.RowsInView.Single(r => r.Key == "EXIF:IFD0:Software").EditState);
        Assert.Equal(EditState.None, vm.Rows.RowsInView.Single(r => r.Key == "XMP:XMP-crs:Contrast2012").EditState);
    }


    [AvaloniaFact]
    public async Task AddTagStagesANewRowWhichCanBeEditedAndDropped()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var recorder = new RecordingShell();
        vm.Shell = recorder;

        vm.OpenAddTagCommand.Execute(null);
        shell.Settle();
        var card = Inspector(shell).AddTagCard;
        Assert.True(vm.IsAddingTag);
        Assert.True(card.IsEffectivelyVisible);
        Assert.Equal(["EXIF", "XMP", "IPTC"], vm.AddGroups);
        Assert.Equal("EXIF", vm.AddGroup);
        Assert.Equal("Artist", vm.AddSuggestions[0]);
        Assert.False(vm.AddTagCommand.CanExecute(null));

        vm.AddGroup = "XMP";
        Assert.Equal("Title", vm.AddSuggestions[0]);
        vm.AddName = "Title";
        vm.AddValue = "Lanterns";
        Assert.True(vm.AddTagCommand.CanExecute(null));
        vm.AddTagCommand.Execute(null);

        await shell.WaitForAsync(() => vm.FocusedTag?.Key == "New:XMP:Title");
        Assert.False(vm.IsAddingTag);
        Assert.Equal(("Tag staged", "XMP:Title"), recorder.Toasts[^1]);
        Assert.Equal(EditState.Added, vm.FocusedTag!.State);
        Assert.Equal("-XMP:Title", vm.FocusedTag.ArgumentKey);
        Assert.False(vm.FocusedTag.IsReadOnly);

        vm.StartEditCommand.Execute(null);
        vm.EditText = "Lantern";
        vm.ApplyEditCommand.Execute(null);
        await shell.WaitForAsync(() => vm.FocusedTag?.Value == "Lantern");
        Assert.Equal("Lantern", Assert.Single(vm.Edits.Added).Value);

        vm.ToggleDeleteCommand.Execute(null);
        await shell.WaitForAsync(() => vm.Rows.RowsInView.All(r => r.Key != "New:XMP:Title"));
        Assert.True(vm.Edits.IsEmpty);

        // Esc closes the card before the window's chain goes on
        vm.OpenAddTagCommand.Execute(null);
        Assert.True(vm.Escape());
        Assert.False(vm.IsAddingTag);
    }


    /// <summary>
    /// Verifies that the suggestions track typing and Tab accepts the highlighted tag.
    /// </summary>
    [AvaloniaFact]
    public async Task AddTagCompletesFromTheWritableNames()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        vm.OpenAddTagCommand.Execute(null);
        shell.Settle();
        var card = Inspector(shell).AddTagCard;
        var name = Part<AutoCompleteBox>(card, "PART_Name");
        shell.Window.KeyTextInput("Art");
        shell.Settle();
        Assert.Equal("Art", vm.AddName);
        Assert.True(name.IsDropDownOpen);
        Assert.Equal("Artist", vm.AddSuggestions[0]);
        shell.Window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        shell.Window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        shell.Settle();
        Assert.Equal("Artist", vm.AddName);
        Assert.True(Part<TextBox>(card, "PART_Value").IsFocused);
        Assert.False(name.IsDropDownOpen);
    }


    [AvaloniaFact]
    public async Task AddTagTakesOnlyNamesExifToolCanWriteAndSpellsThemItsWay()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        var tagDb = TagDb.LoadEmbedded();
        shell.Reader.Maker = p => Doc(p, """, "File:FileType": {"id": "FileType", "desc": "File Type", "val": "HEIC"}""", tagDb);
        await vm.OpenFileAsync("a.heic");
        await shell.WaitForAsync(() => vm.HasDocument);

        // HEIC takes no IPTC (S5)
        vm.OpenAddTagCommand.Execute(null);
        Assert.Equal(["EXIF", "XMP"], vm.AddGroups);

        vm.AddName = "NotATag";
        Assert.Equal("ExifTool has no EXIF tag it can write named NotATag", vm.AddHint);
        Assert.False(vm.AddTagCommand.CanExecute(null));

        vm.AddName = "art";
        Assert.Contains("Artist", vm.AddSuggestions);
        Assert.Equal("ExifTool has no EXIF tag it can write named art", vm.AddHint);

        vm.AddName = "artist";
        Assert.Null(vm.AddHint);
        vm.AddTagCommand.Execute(null);
        Assert.Equal("Artist", Assert.Single(vm.Edits.Added).Name);
    }


    [AvaloniaFact]
    public async Task AddTagPushesTheInspectorInBelowItsDockingWidth()
    {
        using var shell = await TestShell.OpenWithFileAsync(700);
        var vm = shell.ViewModel;
        Assert.False(vm.IsInspectorShown);

        vm.OpenAddTagCommand.Execute(null);
        Assert.True(vm.IsInspectorPushed);
        Assert.False(vm.IsRailPushed);
    }


    /// <summary>
    /// The inspector and the saved file use the selected tag at different resolutions.
    /// </summary>
    [AvaloniaFact]
    public async Task SelectedImageUsesTheExactTagAndReusesItsBitmapUntilReload()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = ImageTags;
        shell.Reader.Binary = ImageBytes(1800, 1200);
        await vm.OpenFileAsync("sample.cr3");
        await shell.WaitForAsync(() => vm.HasDocument);
        vm.Selection.SelectCell(KeyOf(vm, "Preview Image"), TableColumns.Value);
        await shell.WaitForAsync(() => vm.FocusedTag?.Preview is not null);
        var card = Inspector(shell).TagCard;
        var preview = Part<Image>(card, "PART_Preview");
        var first = Assert.IsType<Avalonia.Media.Imaging.Bitmap>(preview.Source);
        Assert.True(first.PixelSize.Width <= Math.Ceiling(278 * vm.Loader.PreviewScaling));
        Assert.True(preview.IsEffectivelyVisible);
        Assert.False(Part<Panel>(card, "PART_Well").IsEffectivelyVisible);
        Assert.False(Part<TextBlock>(card, "PART_Raw").IsEffectivelyVisible);
        Assert.True(Part<SButton>(card, "PART_SaveBinary").IsEffectivelyVisible);
        Assert.Equal("846 KB", card.View?.PreviewSize);

        shell.Reader.Binary = ImageBytes(64, 48);
        vm.Selection.SelectCell(KeyOf(vm, "Thumbnail Image"), TableColumns.Value);
        await shell.WaitForAsync(() => vm.FocusedTag?.Preview is not null);
        Assert.NotSame(first, preview.Source);
        Assert.Equal(64, preview.Source!.Size.Width);
        vm.Selection.SelectCell(KeyOf(vm, "Preview Image"), TableColumns.Value);
        Assert.Same(first, vm.FocusedTag?.Preview);
        Assert.Equal(["QuickTime:PreviewImage", "Canon:ThumbnailImage"], shell.Reader.BinaryReads);

        var recorder = new RecordingShell();
        vm.Shell = recorder;
        shell.Reader.Binary = ImageBytes(1800, 1200);
        await vm.SaveBinaryCommand.ExecuteAsync(null);
        Assert.Equal(shell.Reader.Binary, recorder.Saved.ToArray());

        var old = vm.Document;
        await vm.OpenFileAsync("sample.cr3");
        await shell.WaitForAsync(() => !ReferenceEquals(old, vm.Document));
        vm.Selection.SelectCell(KeyOf(vm, "Preview Image"), TableColumns.Value);
        await shell.WaitForAsync(() => vm.FocusedTag?.Preview is not null);
        Assert.NotSame(first, vm.FocusedTag!.Preview);
        Assert.Equal(4, shell.Reader.BinaryReads.Count);
    }


    /// <summary>
    /// Hidden inspectors skip extraction and closing the window releases its selected bitmap.
    /// </summary>
    [AvaloniaFact]
    public async Task SelectedImageFollowsInspectorAndWindowLifetime()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = ImageTags;
        shell.Reader.Binary = ImageBytes(80, 50);
        await vm.OpenFileAsync("sample.cr3");
        await shell.WaitForAsync(() => vm.HasDocument);
        vm.ToggleInspectorCommand.Execute(null);
        vm.Selection.SelectCell(KeyOf(vm, "Thumbnail Image"), TableColumns.Value);
        shell.Settle();
        Assert.Empty(shell.Reader.BinaryReads);
        vm.ToggleInspectorCommand.Execute(null);
        await shell.WaitForAsync(() => vm.FocusedTag?.Preview is not null);
        var image = vm.FocusedTag!.Preview;
        vm.ToggleInspectorCommand.Execute(null);
        vm.ToggleInspectorCommand.Execute(null);
        Assert.Same(image, vm.FocusedTag.Preview);
        Assert.Single(shell.Reader.BinaryReads);
        shell.Window.Close();
        Assert.Null(vm.FocusedTag?.Preview);
    }


    /// <summary>
    /// Late binary reads cannot replace a newer selection or a non-image value.
    /// </summary>
    [AvaloniaFact]
    public async Task SelectedImageIgnoresLateRepliesAndKeepsBinaryFallback()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = ImageTags;
        await vm.OpenFileAsync("sample.cr3");
        await shell.WaitForAsync(() => vm.HasDocument);
        var hold = shell.Reader.BinaryHold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.Selection.SelectCell(KeyOf(vm, "Jpg From Raw"), TableColumns.Value);
        await shell.WaitForAsync(() => shell.Reader.BinaryReads.Count == 1);
        Assert.True(vm.FocusedTag!.IsPreviewPending);
        shell.Reader.BinaryHold = null;
        shell.Reader.Binary = ImageBytes(72, 48);
        vm.Selection.SelectCell(KeyOf(vm, "Photoshop Thumbnail"), TableColumns.Value);
        await shell.WaitForAsync(() => vm.FocusedTag?.Preview is not null);
        var current = vm.FocusedTag!.Preview;
        hold.SetResult(ImageBytes(500, 400));
        shell.Settle();
        Assert.Same(current, vm.FocusedTag.Preview);
        Assert.Equal(["Track1:JpgFromRaw", "Photoshop:PhotoshopThumbnail"], shell.Reader.BinaryReads);

        vm.Selection.SelectCell(KeyOf(vm, "Dust Removal Data"), TableColumns.Value);
        shell.Settle();
        Assert.False(vm.FocusedTag!.ShowsPreview);
        Assert.Equal(2, shell.Reader.BinaryReads.Count);

        shell.Reader.Binary = [1, 2, 3];
        vm.Selection.SelectCell(KeyOf(vm, "Preview Image"), TableColumns.Value);
        await shell.WaitForAsync(() => vm.FocusedTag?.IsPreviewPending == false);
        var card = Inspector(shell).TagCard;
        Assert.False(vm.FocusedTag!.ShowsPreview);
        Assert.True(Part<SelectableTextBlock>(card, "PART_Value").IsEffectivelyVisible);
        Assert.True(Part<SButton>(card, "PART_SaveBinary").IsEffectivelyVisible);
    }


    [AvaloniaFact]
    public async Task SaveBinaryDataWritesTheTagsBytesNamedByWhatTheyAre()
    {
        using var shell = TestShell.Open(1400);
        var vm = shell.ViewModel;
        shell.Reader.Maker = TestDocuments.MakeRaw;
        shell.Reader.Binary = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        await vm.OpenFileAsync("x.arw");
        await shell.WaitForAsync(() => vm.HasDocument);

        vm.Selection.SelectCell(Row(vm, "Thumbnail Image").Key, TableColumns.Value);
        shell.Settle();
        Assert.True(vm.FocusedTag!.IsBinary);
        Assert.True(vm.FocusedTag.IsReadOnly);
        var card = Inspector(shell).TagCard;
        Assert.True(Part<SButton>(card, "PART_SaveBinary").IsVisible);
        Assert.False(Part<SButton>(card, "PART_Edit").IsVisible);

        var recorder = new RecordingShell();
        vm.Shell = recorder;
        await vm.SaveBinaryCommand.ExecuteAsync(null);
        Assert.Equal(shell.Reader.Binary, recorder.Saved.ToArray());
        Assert.Equal(("Saved binary data", "x_ThumbnailImage.jpg (0.0 kB)"), recorder.Toasts[^1]);

        shell.Reader.Binary = null;
        await vm.SaveBinaryCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't read the binary data", recorder.Toasts[^1].Title);
    }


    [AvaloniaFact]
    public async Task AValueWellShowsTheRingWhileItsTextHasFocus()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        vm.Selection.SelectCell(KeyOf(vm, "Tag 2"), TableColumns.Value);
        shell.Settle();

        var card = Inspector(shell).TagCard;
        var ring = Part<SSquircleBorder>(card, "PART_WellRing");
        var value = Part<SelectableTextBlock>(card, "PART_Value");
        Assert.Null(value.FocusAdorner);
        Assert.Equal(0, ring.Opacity);

        value.Focus(NavigationMethod.Tab);
        shell.Settle(250);
        Assert.Equal(1, ring.Opacity);

        Part<SButton>(card, "PART_Close").Focus(NavigationMethod.Tab);
        shell.Settle(250);
        Assert.Equal(0, ring.Opacity);
    }


    [AvaloniaFact]
    public async Task TheCommandBarShowsTheWriteSaveRunsAndRemembersExpanded()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var panel = shell.Window.CommandBarView.Bar;
        Assert.False(panel.IsWrite);

        Delete(vm, "Tag 2");
        await shell.WaitForAsync(() => vm.IsCommandWrite);
        Assert.True(panel.IsWrite);

        panel.IsExpanded = true;
        Assert.True(vm.IsCommandExpanded);
        Assert.True(shell.Settings.Current.CommandBarExpanded);
    }


    [AvaloniaFact]
    public void TheCommandBarExpandsWrapsAndCollapsesToOneLine()
    {
        MotionTokens.IsFrozen = true;
        try
        {
            var path = "C:/Users/someone/Pictures/" + string.Concat(Enumerable.Repeat("long folder name/", 12)) + "DSCF4127.JPG";
            var panel = new CommandPanel
            {
                Tokens = [new("exiftool", CommandTokenKind.Executable), new("-fast", CommandTokenKind.Flag), new("-charset", CommandTokenKind.Flag), new("UTF8", CommandTokenKind.Value), new(path, CommandTokenKind.Path)],
            };
            panel.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            var window = Show(panel, 480);
            var host = Part<Panel>(panel, "PART_TextHost");
            var text = Part<SelectableTextBlock>(panel, "PART_Text");
            var copy = Part<SButton>(panel, "PART_Copy");
            var buttons = Part<Panel>(panel, "PART_Buttons");

            // DS 6.12: one line of 20 with an ellipsis, Copy beside Expand
            Assert.Equal(20, host.Height);
            Assert.Equal(TextWrapping.NoWrap, text.TextWrapping);
            Assert.Equal(66, buttons.Width);
            Assert.Equal(new Vector(-34, 0), Translation(copy));
            Assert.Equal(40, panel.Bounds.Height, 0.5);
            Assert.Equal(WritePlan.ToCommandLine(panel.Tokens), panel.CommandLine);

            // wrapped, as tall as the text up to 140, Copy stacked above Expand
            // the buttons glide with XAML transitions, which run even with motion frozen
            panel.IsExpanded = true;
            Wait(450);
            Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
            Assert.InRange(host.Height, 40, 140);
            Assert.Equal(32, buttons.Width);
            Assert.Equal(new Vector(0, -34), Translation(copy));
            Assert.Equal(Lang.Current[LangId.CommandBar_Collapse], panel.ToggleTip);

            panel.IsExpanded = false;
            Wait(450);
            Assert.Equal(20, host.Height);
            Assert.Equal(TextWrapping.NoWrap, text.TextWrapping);

            // the Write chip while edits are staged; a value's line break stays on the one line
            panel.IsWrite = true;
            panel.Tokens = [new("exiftool", CommandTokenKind.Executable), new("\"-XMP:Title=a\nb\"", CommandTokenKind.Write), new("a.jpg", CommandTokenKind.Path)];
            Dispatcher.UIThread.RunJobs();
            Assert.True(Part<SBadge>(panel, "PART_Write").IsVisible);
            Assert.Equal("exiftool \"-XMP:Title=a↵b\" a.jpg", string.Concat(text.Inlines!.OfType<Run>().Select(r => r.Text)));
            window.Close();
        }
        finally
        {
            MotionTokens.IsFrozen = false;
        }
    }


    // the buttons narrow while the text grows, so the text's width changes on every frame of the expand; the height must still glide
    [AvaloniaFact]
    public void TheCommandBarGlidesOpenAsItGlidesClosed()
    {
        var path = "C:/Users/someone/Pictures/" + string.Concat(Enumerable.Repeat("long folder name/", 16)) + "DSCF4127.JPG";
        var panel = new CommandPanel
        {
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Tokens = [new("exiftool", CommandTokenKind.Executable), new("-fast", CommandTokenKind.Flag), new(path, CommandTokenKind.Path)],
        };
        var window = Show(panel, 480);
        var host = Part<Panel>(panel, "PART_TextHost");

        panel.IsExpanded = true;
        var opening = Heights(host, 500);
        var open = opening[^1];
        Assert.InRange(open, 60, 140);
        Assert.True(opening.Count(h => h > 22 && h < open - 2) >= 5, "opening: " + string.Join(", ", opening));
        Assert.True(opening.Zip(opening.Skip(1)).All(p => p.Second >= p.First - 0.5), "opening: " + string.Join(", ", opening));

        panel.IsExpanded = false;
        var closing = Heights(host, 500);
        Assert.Equal(20, closing[^1], 0.5);
        Assert.True(closing.Count(h => h > 22 && h < open - 2) >= 5, "closing: " + string.Join(", ", closing));
        Assert.True(closing.Zip(closing.Skip(1)).All(p => p.Second <= p.First + 0.5), "closing: " + string.Join(", ", closing));
        window.Close();
    }


    // the selected card opens its room as a sidebar opens its column (owner at G8): the cards below glide down, the card slides down from above
    [AvaloniaFact]
    public void ACardSlotPushesTheCardsBelowAsItOpensAndCloses()
    {
        var card = new Border { Height = 100 };
        var slot = new SCardSlot { Padding = new Thickness(0, 0, 0, 8), Child = card };
        var below = new Border { Height = 50 };
        var stack = new StackPanel { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Children = { slot, below } };
        var window = Show(stack, 300);
        Assert.Equal(0, below.Bounds.Y);
        Assert.False(card.IsVisible);

        slot.IsOpen = true;
        var (opening, cardTops) = Track(below, card, 600);
        Assert.Equal(108, opening[^1], 0.5);
        Assert.True(opening.Count(y => y > 2 && y < 106) >= 5, "opening: " + string.Join(", ", opening));
        Assert.True(opening.Zip(opening.Skip(1)).All(p => p.Second >= p.First - 0.5), "opening: " + string.Join(", ", opening));

        // the card keeps its height at the room's bottom: it comes down from above, ending at the top
        Assert.True(cardTops[0] < -50, "card tops: " + string.Join(", ", cardTops));
        Assert.Equal(0, cardTops[^1], 0.5);

        slot.IsOpen = false;
        var (closing, _) = Track(below, card, 120);
        Assert.True(card.IsVisible);
        Assert.True(closing[^1] is > 2 and < 106, "closing: " + string.Join(", ", closing));
        var (rest, _) = Track(below, card, 500);
        Assert.Equal(0, rest[^1], 0.5);
        Assert.True(closing.Concat(rest).Zip(closing.Concat(rest).Skip(1)).All(p => p.Second <= p.First + 0.5));
        Assert.False(card.IsVisible);
        window.Close();
    }


    [AvaloniaFact]
    public async Task TheSelectedCardKeepsItsTagUntilItsRoomHasClosed()
    {
        using var shell = await TestShell.OpenWithFileAsync(1400);
        var vm = shell.ViewModel;
        var inspector = Inspector(shell);
        vm.Selection.SelectCell(KeyOf(vm, "Tag 2"), TableColumns.Value);
        shell.Settle();
        Assert.True(inspector.TagSlot.IsOpen);
        Assert.Equal("Tag 2", inspector.TagCard.View?.Name);

        // another tag changes the open card in place
        vm.Selection.SelectCell(KeyOf(vm, "Tag 3"), TableColumns.Value);
        shell.Settle();
        Assert.Equal("Tag 3", inspector.TagCard.View?.Name);
        Assert.Equal(1, inspector.TagSlot.Openness);

        vm.CloseFocusCommand.Execute(null);
        shell.Settle();
        Assert.False(inspector.TagSlot.IsOpen);
        Assert.Null(inspector.TagCard.View);
        Assert.False(inspector.TagCard.IsVisible);
    }


    [AvaloniaFact]
    public void TheCommandTypesItselfInWhileAFileIsRead()
    {
        var panel = new CommandPanel { Tokens = [new("exiftool", CommandTokenKind.Executable), new("-fast", CommandTokenKind.Flag), new("C:/photos/DSCF4127.JPG", CommandTokenKind.Path)] };
        var window = Show(panel, 480);
        var text = Part<SelectableTextBlock>(panel, "PART_Text");
        string Shown() => string.Concat(text.Inlines!.OfType<Run>().Select(r => r.Text));

        panel.IsTyping = true;
        Assert.Equal(string.Empty, Shown());
        Wait(40);
        var partial = Shown();
        Assert.InRange(partial.Length, 1, panel.CommandLine!.Length - 1);
        Assert.StartsWith(partial, panel.CommandLine);

        // the read ending shows it whole
        panel.IsTyping = false;
        Assert.Equal(panel.CommandLine, Shown());
        window.Close();
    }


    [AvaloniaFact]
    public void ThePendingBarSlidesInAndShowsItsNoteAndSpinner()
    {
        MotionTokens.IsFrozen = true;
        try
        {
            var bar = new PendingBar { Title = "3 pending changes", Subtitle = "Save writes a.jpg and keeps a backup as a.jpg_original", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            var window = Show(bar, 520);
            Assert.False(bar.IsVisible);

            bar.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(bar.IsVisible);
            Assert.False(Part<DockPanel>(bar, "PART_Note").IsVisible);
            Assert.InRange(bar.Bounds.Height, 50, 50.5);

            // its Padding is the gap above the card, part of the room it opens
            bar.Padding = new Thickness(0, 8, 0, 0);
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(bar.Bounds.Height, 58, 58.5);
            Assert.Equal(8, Part<SSquircleBorder>(bar, "PART_Card").Bounds.Top, 0.5);

            bar.Note = "The location in the Content Credentials stays";
            bar.IsSaving = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(Part<DockPanel>(bar, "PART_Note").IsVisible);
            Assert.True(Part<TextBlock>(bar, "PART_SavingText").IsVisible);
            Assert.True(bar.GetVisualDescendants().OfType<SSpinningIcon>().Single().IsSpinning);

            bar.IsOpen = false;
            Wait(20);
            Assert.False(bar.IsVisible);
            window.Close();
        }
        finally
        {
            MotionTokens.IsFrozen = false;
        }
    }


    [AvaloniaFact]
    public void TheAddTagCardOffersNamesAndTakesTheHighlightedOne()
    {
        var card = new AddTagCard { Groups = ["EXIF", "XMP", "IPTC"], Group = "EXIF", Suggestions = ["Artist", "ArtworkTitle"] };
        var window = Show(card, 320);
        var name = Part<AutoCompleteBox>(card, "PART_Name");
        var editor = Part<TextBox>(name, "PART_TextBox");

        card.FocusName();
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsFocused);
        Assert.True(name.IsDropDownOpen);

        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("ArtworkTitle", card.TagName);
        Assert.False(name.IsDropDownOpen);
        Assert.True(Part<TextBox>(card, "PART_Value").IsFocused);
        editor.Focus();

        // Esc closes the list first, then cancels the card
        var cancelled = false;
        card.CancelCommand = new Relay(() => cancelled = true);
        editor.Text = "Art";
        Dispatcher.UIThread.RunJobs();
        Assert.True(name.IsDropDownOpen);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(name.IsDropDownOpen);
        Assert.False(cancelled);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.True(cancelled);
        window.Close();
    }

    // the whole pipeline on the bundled ExifTool: the menu and the card stage, the command bar shows the write, Save writes a Unicode path and reads it back
    [AvaloniaFact]
    public async Task TheRealExifToolWritesWhatWasStagedAndTheTableReadsItBack()
    {
        var exe = Path.Combine(Render.SourceDir, "__assets", "exiftool", OperatingSystem.IsWindows() ? Path.Combine("win", "exiftool.exe") : Path.Combine("unix", "exiftool"));
        Assert.SkipUnless(File.Exists(exe), "no bundled ExifTool");

        var folder = Directory.CreateTempSubdirectory("eg-save-").FullName;
        var file = Path.Combine(folder, "ảnh lưu.jpg");
        File.Copy(Path.Combine(Render.SourceDir, "tests", "fixtures", "ai", "negative_camera.jpg"), file);
        var settings = new Core.Settings.SettingsStore(folder);
        settings.Update(s => s.ExifToolPath = exe);
        var metadata = new Services.MetadataService(() => settings.Current);
        try
        {
            metadata.Start();
            var recorder = new RecordingShell();
            var vm = new MainViewModel(settings, metadata, metadata) { Shell = recorder };
            await vm.OpenFileAsync(file);
            await Until(() => vm.HasDocument && !vm.IsLoading);

            var make = vm.Rows.RowsInView.Single(r => r.TagName == "Make" && r.Group == "EXIF");
            vm.Selection.SelectCell(make.Key, TableColumns.Value);
            vm.StartEditCommand.Execute(null);
            vm.EditText = "Fujifilm";
            vm.ApplyEditCommand.Execute(null);
            vm.OpenAddTagCommand.Execute(null);
            vm.AddGroup = "XMP";
            vm.AddName = "title";
            vm.AddValue = "Đèn lồng";
            vm.AddTagCommand.Execute(null);
            await Until(() => vm.PendingCount == 2);

            // the command bar shows the write Save runs, the name spelled as ExifTool spells it
            var command = WritePlan.ToCommandLine(vm.CommandTokens);
            Assert.True(vm.IsCommandWrite);
            Assert.Contains("-XMP:Title=Đèn lồng", command, StringComparison.Ordinal);
            Assert.Contains("-IFD0:Make=Fujifilm", command, StringComparison.Ordinal);

            Assert.True(await vm.SaveAsync());
            await Until(() => vm.Document?.Find("XMP", "Title") is not null);
            Assert.Equal("Fujifilm", vm.Document!.Find("EXIF", "Make")!.Value);
            Assert.Equal("Đèn lồng", vm.Document.Find("XMP", "Title")!.Value);
            Assert.True(File.Exists(file + "_original"));
            Assert.Equal(("Saved 2 changes", "Backup kept as ảnh lưu.jpg_original"), recorder.Toasts[^1]);
            Assert.True(vm.Edits.IsEmpty);
            Assert.Equal(make.Key, vm.Selection.CurrentKey);
        }
        finally
        {
            await metadata.DisposeAsync();
            await settings.FlushAsync();
            Directory.Delete(folder, recursive: true);
        }
    }


    // D7: the Mac App Store build's ExifTool touches only container copies; the save lands on the user's file and the backup stays in the container
    [AvaloniaFact]
    public async Task TheMacAppStoreBuildSavesThroughAContainerCopy()
    {
        var exe = Path.Combine(Render.SourceDir, "__assets", "exiftool", OperatingSystem.IsWindows() ? Path.Combine("win", "exiftool.exe") : Path.Combine("unix", "exiftool"));
        Assert.SkipUnless(File.Exists(exe), "no bundled ExifTool");

        var root = Directory.CreateTempSubdirectory("eg-mas-").FullName;
        var userFolder = Directory.CreateDirectory(Path.Combine(root, "Pictures")).FullName;
        var file = Path.Combine(userFolder, "camera.jpg");
        File.Copy(Path.Combine(Render.SourceDir, "tests", "fixtures", "ai", "negative_camera.jpg"), file);
        var settings = new Core.Settings.SettingsStore(Path.Combine(root, "container"));
        settings.Update(s => s.ExifToolPath = exe);
        var staging = new SandboxStaging(Path.Combine(root, "container", "stage"), Path.Combine(root, "container", SandboxStaging.BACKUP_FOLDER));
        var metadata = new Services.MetadataService(() => settings.Current) { Staging = staging };
        try
        {
            metadata.Start();
            var recorder = new RecordingShell();
            var vm = new MainViewModel(settings, metadata, metadata) { Shell = recorder, Channel = new Core.Update.ChannelPolicy(Core.Update.AppChannel.MacAppStore) };
            await vm.OpenFileAsync(file);
            await Until(() => vm.HasDocument && !vm.IsLoading);
            Assert.Equal(userFolder, vm.Document!.Find("File", "Directory")!.Value);

            var make = vm.Rows.RowsInView.Single(r => r.TagName == "Make" && r.Group == "EXIF");
            vm.Selection.SelectCell(make.Key, TableColumns.Value);
            vm.StartEditCommand.Execute(null);
            vm.EditText = "Fujifilm";
            vm.ApplyEditCommand.Execute(null);
            await Until(() => vm.PendingCount == 1);
            Assert.Equal("Save writes camera.jpg and keeps a backup in ExifGlass's container", vm.PendingSubtitle);

            Assert.True(await vm.SaveAsync());
            await Until(() => vm.Document?.Find("EXIF", "Make")?.Value == "Fujifilm");
            Assert.Equal(("Saved 1 change", "Backup kept in ExifGlass's container"), recorder.Toasts[^1]);
            Assert.Empty(Directory.GetFiles(userFolder, "*_original"));
            Assert.Single(Directory.GetFiles(staging.BackupDirectory, "camera.jpg_original", SearchOption.AllDirectories));
            Assert.Equal(file, vm.Document!.SourcePath);
        }
        finally
        {
            await metadata.DisposeAsync();
            await settings.FlushAsync();
            Directory.Delete(root, recursive: true);
        }
    }

    #endregion // Tests


    #region Private methods

    // no window here: the dispatcher runs the posted work while the reads finish on the thread pool
    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 600 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Assert.True(condition());
    }


    /// <summary>
    /// Provides embedded images and an unrelated binary tag.
    /// </summary>
    private static MetadataDocument ImageTags(string path) => Doc(path, """
        , "File:FileType": {"desc": "File Type", "val": "CR3"}
        , "QuickTime:PreviewImage": {"desc": "Preview Image", "val": "(Binary data 866576 bytes, use -b option to extract)"}
        , "QuickTime:Track1:JpgFromRaw": {"desc": "Jpg From Raw", "val": "(Binary data 8268678 bytes, use -b option to extract)"}
        , "MakerNotes:Canon:ThumbnailImage": {"desc": "Thumbnail Image", "val": "(Binary data 20112 bytes, use -b option to extract)"}
        , "MakerNotes:Canon:DustRemovalData": {"desc": "Dust Removal Data", "val": "(Binary data 1024 bytes, use -b option to extract)"}
        , "Photoshop:PhotoshopThumbnail": {"desc": "Photoshop Thumbnail", "val": "(Binary data 14894 bytes, use -b option to extract)"}
        """);


    /// <summary>
    /// Encodes a JPEG with the dimensions requested by a preview test.
    /// </summary>
    private static byte[] ImageBytes(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Blue);
        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        return data.ToArray();
    }


    private static string KeyOf(MainViewModel vm, string name) => Row(vm, name).Key;


    private static Core.Query.ViewRow Row(MainViewModel vm, string name) => vm.Rows.RowsInView.Single(r => r.Name == name);


    private static void Delete(MainViewModel vm, string name)
    {
        vm.Selection.SelectCell(KeyOf(vm, name), TableColumns.Value);
        vm.ToggleDeleteCommand.Execute(null);
    }


    private static InspectorPanel Inspector(TestShell shell) => (InspectorPanel)shell.Window.InspectorContent.Children[0];


    // a file with a location in EXIF, in XMP and the Composite position made from them
    private static MetadataDocument WithGps(string path) => Doc(path, """
        , "File:FileType": {"id": "FileType", "desc": "File Type", "val": "JPEG"}
        , "EXIF:IFD0:Make": {"id": "0x010f", "desc": "Make", "val": "FUJIFILM"}
        , "EXIF:GPS:GPSLatitude": {"id": "0x0002", "desc": "GPS Latitude", "val": "22 deg 16' 33.24\""}
        , "XMP:XMP-exif:GPSLongitude": {"id": "GPSLongitude", "desc": "GPS Longitude", "val": "114 deg 8' 43.80\" E"}
        , "Composite:GPSPosition": {"id": "GPSPosition", "desc": "GPS Position", "val": "22 deg 16' 33.24\" N, 114 deg 8' 43.80\" E"}
        """);


    private static MetadataDocument Doc(string path, string tags, TagDb? tagDb = null)
    {
        var json = $"[{{\"SourceFile\": \"{path}\", \"ExifTool:ExifTool:ExifToolVersion\": {{\"id\": \"ExifToolVersion\", \"desc\": \"ExifTool Version Number\", \"val\": 13.59}}{tags}}}]";
        var read = TableReader.Read(new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(json)), new StringPool());
        return MetadataDocument.Create(path, read, tagDb);
    }


    private static Window Show(Control content, double width)
    {
        var window = new Window { Width = width, Height = 400, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }


    private static T Part<T>(Control control, string name) where T : Control
    {
        Dispatcher.UIThread.RunJobs();
        return control.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    }


    // where a control below a slot sits, and the slot's card's top, at every render tick for a while
    private static (List<double> Below, List<double> CardTops) Track(Control below, Control card, int milliseconds)
    {
        var ys = new List<double>();
        var tops = new List<double>();
        var frame = new DispatcherFrame();
        var ticker = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Background, (_, _) =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            ys.Add(below.Bounds.Y);
            tops.Add(card.Bounds.Y);
        });
        ticker.Start();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
        ticker.Stop();
        return (ys, tops);
    }


    // the text host's height at every render tick for a while, motion running
    private static List<double> Heights(Control host, int milliseconds)
    {
        var heights = new List<double>();
        var frame = new DispatcherFrame();
        var ticker = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Background, (_, _) =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            heights.Add(host.Height);
        });
        ticker.Start();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
        ticker.Stop();
        return heights;
    }


    private static Vector Translation(Visual visual) => visual.RenderTransform?.Value is { } m ? new Vector(m.M31, m.M32) : default;


    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.PushFrame(frame);
    }

    #endregion // Private methods


    #region Nested types

    private sealed class Relay(Action action) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => action();
    }

    #endregion // Nested types
}
