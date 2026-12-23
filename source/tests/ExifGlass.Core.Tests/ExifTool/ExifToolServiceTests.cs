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
using ExifGlass.Core.Editing;
using ExifGlass.Core.ExifTool;
using ExifGlass.Core.Metadata;
using Xunit;

namespace ExifGlass.Core.Tests.ExifTool;

/// <summary>
/// The service against the real ExifTool: table reads, previews, binary data, writes with _original.
/// </summary>
public class ExifToolServiceTests(ExifToolFixture exifTool)
{
    #region Tests

    [Fact]
    public async Task ReadsADocumentWithGroupsIdsAndFlags()
    {
        var service = exifTool.Require();
        var tagDb = TagDb.LoadEmbedded();

        var doc = await service.ReadAsync(TestEnvironment.Fixture("negative_camera.jpg"), ArgumentPolicy.Analyze(ArgumentPolicy.DEFAULT_ARGUMENTS).PassThrough, tagDb, TestContext.Current.CancellationToken);

        Assert.Null(doc.Error);
        Assert.Equal("Canon", doc.Find("EXIF", "Make")!.Value);
        Assert.Equal("0x010F", doc.Find("EXIF", "Make")!.DisplayId);
        Assert.True(doc.Find("EXIF", "Make")!.IsWritable);
        Assert.True(doc.Find("File", "FileName")!.IsReadOnly);
        Assert.Contains(doc.Groups, g => g.Name == "XMP");
        Assert.Equal(service.Version, doc.ExifToolVersion);
        Assert.True(doc.FileSize > 0);
        Assert.Empty(service.MissingAiFeatures);
    }


    [Fact]
    public async Task AiTagsStayIntactAfterTheDaemonReadsTheNextFile()
    {
        var service = exifTool.Require();
        var ct = TestContext.Current.CancellationToken;

        using var first = await service.ReadAiTagsAsync(TestEnvironment.Fixture("c2pa_dalle3.webp"), ct);
        var before = string.Join("|", first.Tags.Select(t => t.Key.TableKey + "=" + t.Value.GetRawText()));

        // the next replies reuse the pipe buffer the first one arrived in
        for (var i = 0; i < 5; i++) (await service.ReadAiTagsAsync(TestEnvironment.Fixture("comfyui_big_workflow.png"), ct)).Dispose();

        Assert.Equal(before, string.Join("|", first.Tags.Select(t => t.Key.TableKey + "=" + t.Value.GetRawText())));
    }


    [Fact]
    public async Task ReportsAMissingFileAsTheDocumentError()
    {
        var service = exifTool.Require();

        var doc = await service.ReadAsync(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".jpg"), [], null, TestContext.Current.CancellationToken);

        Assert.Empty(doc.Tags);
        Assert.Equal("File not found", doc.Error);
    }


    [Fact]
    public async Task ShowsDuplicatesAsCopiesWithFamily4()
    {
        var service = exifTool.Require();

        // the Midjourney fixture has a PNG Description and an XMP one: different groups, both kept
        var doc = await service.ReadAsync(TestEnvironment.Fixture("midjourney.png"), [], null, TestContext.Current.CancellationToken);

        Assert.NotNull(doc.Find("PNG", "Description"));
        Assert.All(doc.Tags, t => Assert.Equal(t.Key, t.Key.Trim()));
        Assert.Equal(doc.Tags.Count, doc.Tags.Select(t => t.Key).Distinct().Count());
    }


    [Fact]
    public async Task ReadsEmbeddedPreviewsAndBinaryData()
    {
        var service = exifTool.Require();

        // the synthetic C2PA JPEG embeds its own thumbnail; plain fixtures have none
        Assert.Null(await service.ReadPreviewAsync(TestEnvironment.Fixture("a1111.png"), TestContext.Current.CancellationToken));

        var icc = await service.ReadBinaryAsync(TestEnvironment.Fixture("c2pa_synthetic.jpg"), "JUMBF:C2PAThumbnailClaimJpegData", TestContext.Current.CancellationToken);
        Assert.NotNull(icc);
        Assert.Equal(0xFF, icc[0]);
        Assert.Equal(0xD8, icc[1]);
    }


    [Fact]
    public async Task WritesStagedEditsKeepsTheOriginalAndReloads()
    {
        var service = exifTool.Require();
        var path = TestEnvironment.CopyToTemp(TestEnvironment.Fixture("negative_camera.jpg"), "ảnh edit.jpg");
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var doc = await service.ReadAsync(path, [], TagDb.LoadEmbedded(), ct);
            var make = doc.Find("EXIF", "Make")!;
            var comment = doc.Find("EXIF", "UserComment")!;

            var edits = EditSet.Empty
                .Set(make.Key, make.WriteName, "Fujifilm", make.Value)
                .Delete(comment.Key, comment.WriteName, comment.Value)
                .Add(new AddedTag("XMP", "Title", "line one\nline $two @ home"))
                .Add(new AddedTag("IPTC", "Keywords", "từ khóa 写真"));

            using var plan = WritePlan.Build(path, edits);
            var result = await service.WriteAsync(plan, ct);

            Assert.Equal(SaveOutcome.Updated, result.Outcome);
            Assert.Empty(result.Errors);
            Assert.Equal(path + "_original", result.BackupPath);

            var after = await service.ReadAsync(path, [], null, ct);
            Assert.Equal("Fujifilm", after.Find("EXIF", "Make")!.Value);
            Assert.Null(after.Find("EXIF", "UserComment"));
            Assert.Equal("line one\nline $two @ home", after.Find("XMP", "Title")!.Value);
            Assert.Equal("từ khóa 写真", after.Find("IPTC", "Keywords")!.Value);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }


    [Fact]
    public async Task RemovesEveryGpsTagThenStripsAll()
    {
        var service = exifTool.Require();
        var path = TestEnvironment.CopyToTemp(TestEnvironment.Fixture("negative_camera.jpg"));
        var ct = TestContext.Current.CancellationToken;
        try
        {
            // a location in EXIF and in XMP, as phones and photo apps write it
            var located = EditSet.Empty
                .Add(new AddedTag("EXIF", "GPSLatitude", "22.2759"))
                .Add(new AddedTag("EXIF", "GPSLatitudeRef", "N"))
                .Add(new AddedTag("XMP", "GPSLatitude", "22.2759"))
                .Add(new AddedTag("XMP", "GPSLongitude", "114.1455"));
            using (var plan = WritePlan.Build(path, located)) Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);

            var before = await service.ReadAsync(path, [], TagDb.LoadEmbedded(), ct);
            Assert.Contains(before.Tags, t => t.Group0 == "XMP" && t.Name == "GPSLatitude");
            Assert.True(EditTargets.GpsCount(before) >= 3);

            using (var plan = WritePlan.Build(path, EditSet.Empty.WithRemoveGps(true))) Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);

            var after = await service.ReadAsync(path, [], null, ct);
            Assert.DoesNotContain(after.Tags, t => t.Name.StartsWith("GPS", StringComparison.Ordinal));
            Assert.Equal(before.Find("EXIF", "Make")!.Value, after.Find("EXIF", "Make")!.Value);

            using (var plan = WritePlan.Build(path, EditSet.Empty.WithStripAll(true))) Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);

            var stripped = await service.ReadAsync(path, [], null, ct);
            Assert.DoesNotContain(stripped.Tags, t => t.Group0 is "EXIF" or "XMP" or "IPTC" or "MakerNotes");
            Assert.True(File.Exists(path + "_original"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }


    /// <summary>
    /// Checks both Photoshop resources, the EXIF thumbnail and a duplicate in XMP on one JPEG.
    /// </summary>
    [Fact]
    public async Task RemovesEmbeddedThumbnailsWithoutChangingTheImageOrOtherTags()
    {
        var service = exifTool.Require();
        var fixture = TestEnvironment.Fixture("negative_camera.jpg");
        var path = TestEnvironment.CopyToTemp(fixture);
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var setup = EditSet.Empty
                .Set("exif", "IFD1:ThumbnailImage<", fixture, "")
                .Set("rgb", "Photoshop:PhotoshopThumbnail<", fixture, "")
                .Set("bgr", "Photoshop:PhotoshopBGRThumbnail<", fixture, "")
                .Set("xmp", "XMP-xmp:ThumbnailImage<", fixture, "")
                .Add(new AddedTag("XMP-xmp", "ThumbnailWidth", "12"))
                .Add(new AddedTag("XMP-xmp", "Rating", "4"))
                .Add(new AddedTag("Photoshop", "CopyrightFlag", "True"));
            using (var plan = WritePlan.Build(path, setup)) Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);
            File.Delete(path + "_original");

            var before = await service.ReadAsync(path, ["-a", "-all", "-ImageDataHash"], TagDb.LoadEmbedded(), ct);
            var targets = ThumbnailRemoval.Find(before);
            Assert.Equal(ThumbnailTargets.Exif | ThumbnailTargets.Ifd1Defaults | ThumbnailTargets.Photoshop | ThumbnailTargets.PhotoshopBgr | ThumbnailTargets.Xmp, targets);
            var structured = await service.ReadAsync(path, ["-struct"], null, ct);
            Assert.Equal(targets, ThumbnailRemoval.Find(structured));
            var edits = EditSet.Empty.WithRemoveThumbnails(targets);
            Assert.Equal(1, edits.PendingCount);
            Assert.All(before.Tags.Where(t => t.Name.Contains("Thumbnail", StringComparison.Ordinal)), t => Assert.True(EditTargets.IsBulkDeleted(edits, t), t.Key));
            Assert.True(EditTargets.IsBulkDeleted(edits, structured.Find("XMP", "Thumbnails")!));

            var original = await File.ReadAllBytesAsync(path, ct);
            using var remove = WritePlan.Build(path, edits);
            Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(remove, ct)).Outcome);
            var after = await service.ReadAsync(path, ["-a", "-all", "-ImageDataHash"], null, ct);
            Assert.DoesNotContain(after.Tags, t => t.Name.Contains("Thumbnail", StringComparison.Ordinal));
            Assert.Equal(ThumbnailTargets.None, ThumbnailRemoval.Find(after));
            Assert.Equal(before.Find("File", "ImageDataHash")!.Value, after.Find("File", "ImageDataHash")!.Value);
            Assert.Equal("Canon", after.Find("EXIF", "Make")!.Value);
            Assert.Equal("4", after.Find("XMP", "Rating")!.Value);
            Assert.Equal("True", after.Find("Photoshop", "CopyrightFlag")!.Value);
            Assert.Equal(original, await File.ReadAllBytesAsync(path + "_original", ct));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }


    /// <summary>
    /// Verifies that clearing a JFIF bitmap preserves the density and independent edits.
    /// </summary>
    [Fact]
    public async Task RemovesJfifThumbnailAndKeepsResolution()
    {
        var service = exifTool.Require();
        var path = TestEnvironment.CopyToTemp(TestEnvironment.Fixture("negative_camera.jpg"));
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var jpeg = await File.ReadAllBytesAsync(path, ct);
            Assert.True(jpeg.AsSpan(6, 5).SequenceEqual("JFIF\0"u8));
            // A 1x1 RGB bitmap follows the density fields in the first APP0 segment.
            byte[] withBitmap = [.. jpeg[..5], 19, .. jpeg[6..13], 1, 1, 44, 1, 44, 1, 1, 12, 34, 56, .. jpeg[20..]];
            await File.WriteAllBytesAsync(path, withBitmap, ct);
            var before = await service.ReadAsync(path, [], null, ct);
            var targets = ThumbnailRemoval.Find(before);
            Assert.Equal(ThumbnailTargets.Jfif, targets);
            var edits = EditSet.Empty.WithRemoveThumbnails(targets).Add(new AddedTag("EXIF", "Artist", "Test"));
            using var plan = WritePlan.Build(path, edits);
            Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);
            var after = await service.ReadAsync(path, [], null, ct);
            Assert.Equal(ThumbnailTargets.None, ThumbnailRemoval.Find(after));
            Assert.Null(after.Find("JFIF", "ThumbnailTIFF"));
            Assert.Equal("300", after.Find("JFIF", "XResolution")!.Value);
            Assert.Equal("300", after.Find("JFIF", "YResolution")!.Value);
            Assert.Equal("inches", after.Find("JFIF", "ResolutionUnit")!.Value);
            Assert.Equal("Test", after.Find("EXIF", "Artist")!.Value);
            using var strip = WritePlan.Preview(path, edits.WithStripAll(true));
            Assert.DoesNotContain("-tagsFromFile", strip.Arguments);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }


    /// <summary>
    /// Checks page and object previews alongside a separate JPEG thumbnail.
    /// </summary>
    [Fact]
    public async Task RemovesXmpAndIptcPreviewsAndKeepsTheThumbnail()
    {
        var service = exifTool.Require();
        var fixture = TestEnvironment.Fixture("negative_camera.jpg");
        var path = TestEnvironment.CopyToTemp(fixture);
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var setup = EditSet.Empty
                .Set("thumb", "IFD1:ThumbnailImage<", fixture, "")
                .Set("iptc", "IPTC:ObjectPreviewData<", fixture, "")
                .Set("xmp", "XMP-xmp:PageImage<", fixture, "")
                .Add(new AddedTag("IPTC", "ObjectPreviewFileVersion", "1"))
                .Add(new AddedTag("IPTC", "Headline", "Keep"))
                .Add(new AddedTag("XMP-xmp", "PageImageWidth", "10"))
                .Add(new AddedTag("XMP-xmp", "Rating", "3"));
            using (var plan = WritePlan.Build(path, setup)) Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);

            var before = await service.ReadAsync(path, [], null, ct);
            var targets = PreviewRemoval.Find(before);
            Assert.Equal(PreviewTargets.Iptc | PreviewTargets.Xmp, targets);
            Assert.Equal(targets, PreviewRemoval.Find(await service.ReadAsync(path, ["-struct"], null, ct)));
            var edits = EditSet.Empty.WithRemovePreviews(targets);
            Assert.True(EditTargets.IsBulkDeleted(edits, before.Find("XMP", "PageImageWidth")!));
            Assert.True(EditTargets.IsBulkDeleted(edits, before.Find("IPTC", "ObjectPreviewFileVersion")!));
            using var remove = WritePlan.Build(path, edits);
            Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(remove, ct)).Outcome);

            var after = await service.ReadAsync(path, ["-a"], null, ct);
            Assert.Equal(PreviewTargets.None, PreviewRemoval.Find(after));
            Assert.DoesNotContain(after.Tags, t => t.Name.StartsWith("ObjectPreview", StringComparison.Ordinal) || t.Name.StartsWith("PageImage", StringComparison.Ordinal));
            Assert.Equal("Keep", after.Find("IPTC", "Headline")!.Value);
            Assert.Equal("3", after.Find("XMP", "Rating")!.Value);
            Assert.Equal(await File.ReadAllBytesAsync(fixture, ct), await service.ReadBinaryAsync(path, "ThumbnailImage", ct));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }


    [Fact]
    public async Task ReportsANoOpWriteAsUnchanged()
    {
        var service = exifTool.Require();
        var path = TestEnvironment.CopyToTemp(TestEnvironment.Fixture("negative_text.png"));
        try
        {
            using var plan = WritePlan.Build(path, EditSet.Empty.WithRemoveGps(true));
            var result = await service.WriteAsync(plan, TestContext.Current.CancellationToken);

            Assert.Equal(SaveOutcome.Unchanged, result.Outcome);
            Assert.Null(result.BackupPath);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    #endregion // Tests
}
