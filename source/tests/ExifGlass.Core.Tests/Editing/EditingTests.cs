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
using ExifGlass.Core.Ai;
using ExifGlass.Core.Editing;
using ExifGlass.Core.Metadata;
using ExifGlass.Core.Query;
using ExifGlass.Core.Tests.Metadata;
using Xunit;

namespace ExifGlass.Core.Tests.Editing;

public class EditingTests
{
    #region Fields and constants

    private static readonly AiRedactionPlan Redaction = new(["-PNG:Parameters="], ["PNG:Parameters"], ["something stays"]);

    #endregion // Fields and constants


    #region Tests

    [Fact]
    public void StagesEditsDeletesAndBulkActionsImmutably()
    {
        var a = EditSet.Empty;
        var b = a.Set("EXIF:IFD0:Make", "IFD0:Make", "Fujifilm", "FUJIFILM")
            .Delete("EXIF:IFD0:Model", "IFD0:Model", "X-T5")
            .Add(new AddedTag("XMP", "Title", "t"))
            .WithRemoveGps(true)
            .WithStripAll(true)
            .WithRemoveAi(Redaction);

        Assert.True(a.IsEmpty);
        Assert.Equal(6, b.PendingCount);
        Assert.Equal(EditState.Edited, b.StateOf("EXIF:IFD0:Make"));
        Assert.Equal(EditState.Deleted, b.StateOf("EXIF:IFD0:Model"));
        Assert.Equal(EditState.None, b.StateOf("EXIF:IFD0:Other"));
        Assert.True(b.Edits["EXIF:IFD0:Model"].IsDelete);

        // undo a delete, revert an edit, restage the same value, remove an added tag
        var c = b.Revert("EXIF:IFD0:Model").Set("EXIF:IFD0:Make", "IFD0:Make", "FUJIFILM", "FUJIFILM").RemoveAdded("xmp:title")
            .WithRemoveGps(false).WithStripAll(false).WithRemoveAi(null);
        Assert.True(c.IsEmpty);
        Assert.Same(c, c.Revert("nope"));

        // adding the same tag again replaces it
        var d = a.Add(new AddedTag("XMP", "Title", "1")).Add(new AddedTag("xmp", "title", "2"));
        Assert.Equal("2", Assert.Single(d.Added).Value);

        // a raw edit of the same text is still an edit
        Assert.Single(a.Set("k", "G:N", "4", "4", isRaw: true).Edits);
    }


    [Fact]
    public void BuildsWriteArgumentsInOrder()
    {
        var edits = EditSet.Empty
            .WithStripAll(true).WithRemoveGps(true).WithRemoveAi(Redaction)
            .Set("EXIF:IFD0:Make", "IFD0:Make", "Fujifilm", "FUJIFILM")
            .Set("EXIF:ExifIFD:FNumber", "ExifIFD:FNumber", "2.8", "4", isRaw: true)
            .Delete("EXIF:IFD0:Model", "IFD0:Model", "X")
            .Add(new AddedTag("XMP", "Title", "Lanterns"));

        using var plan = WritePlan.Build("C:/photos/DSCF4127.JPG", edits);

        // -gps*= and not -gps:all=, which leaves XMP GPS tags (G8)
        Assert.Equal(["-all=", "-gps*=", "-PNG:Parameters=", "-ExifIFD:FNumber#=2.8", "-IFD0:Make=Fujifilm", "-IFD0:Model=", "-XMP:Title=Lanterns"], plan.Arguments);
        Assert.Equal(["something stays"], plan.Warnings);
        Assert.Equal("DSCF4127.JPG_original", plan.BackupName);
        Assert.False(plan.IsEmpty);
        Assert.True(WritePlan.Build("a.jpg", EditSet.Empty).IsEmpty);
    }


    [Fact]
    public void WritesIptcAsUtf8AndAwkwardValuesFromFiles()
    {
        var dir = Directory.CreateTempSubdirectory("exifglass-plan-").FullName;
        try
        {
            var edits = EditSet.Empty
                .Add(new AddedTag("IPTC", "Keywords", "từ khóa"))
                .Set("XMP:XMP-dc:Description", "XMP-dc:Description", "two\nlines with $5", "x")
                .Set("XMP:XMP-dc:Title", "XMP-dc:Title", " padded ", "x")
                .Set("XMP:XMP-dc:Rights", "XMP-dc:Rights", "line\nbreak", "x");

            string file;
            using (var plan = WritePlan.Build("a.jpg", edits, dir))
            {
                Assert.Equal("-codedcharacterset=utf8", plan.Arguments[^1]);
                Assert.Contains("-IPTC:Keywords=từ khóa", plan.Arguments);
                Assert.Contains("-XMP-dc:Rights=line\nbreak", plan.Arguments);

                file = plan.Arguments.Single(a => a.StartsWith("-XMP-dc:Description<=", StringComparison.Ordinal))["-XMP-dc:Description<=".Length..];
                Assert.Equal("two\nlines with $5", File.ReadAllText(file));
                Assert.Contains(plan.Arguments, a => a.StartsWith("-XMP-dc:Title<=", StringComparison.Ordinal));
            }

            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(dir, true);
        }

        using var iptcEdit = WritePlan.Build("a.jpg", EditSet.Empty.Set("IPTC:Keywords", "IPTC:Keywords", "x", "y"));
        Assert.Equal("-codedcharacterset=utf8", iptcEdit.Arguments[^1]);
    }


    [Fact]
    public void MakesCommandBarTokens()
    {
        using var plan = WritePlan.Build("C:/My Photos/a.jpg", EditSet.Empty.Set("k", "IFD0:Make", "Fuji film", "x").WithRemoveGps(true));

        var tokens = plan.Tokens("exiftool");

        Assert.Equal(["exiftool", "-gps*=", "\"-IFD0:Make=Fuji film\"", "\"C:/My Photos/a.jpg\""], tokens.Select(t => t.Text));
        Assert.Equal([CommandTokenKind.Executable, CommandTokenKind.Write, CommandTokenKind.Write, CommandTokenKind.Path], tokens.Select(t => t.Kind));
        Assert.Equal("exiftool -gps*= \"-IFD0:Make=Fuji film\" \"C:/My Photos/a.jpg\"", WritePlan.ToCommandLine(tokens));

        // the write Save runs, as the command bar shows it: the app's config, then every value inline, no temp file
        var before = Directory.GetFiles(Path.GetTempPath(), "exifglass-value-*").Length;
        using var preview = WritePlan.Preview("a.jpg", EditSet.Empty.Set("k", "XMP-dc:Description", "two\nlines with $5", "x"));
        Assert.Equal(["-XMP-dc:Description=two\nlines with $5"], preview.Arguments);
        Assert.Equal(before, Directory.GetFiles(Path.GetTempPath(), "exifglass-value-*").Length);
        Assert.Equal("exiftool -config C:/app/exifglass.config \"-XMP-dc:Description=two\nlines with $5\" a.jpg", WritePlan.ToCommandLine(preview.Tokens("exiftool", "C:/app/exifglass.config")));

        var read = WritePlan.ReadTokens("C:/Program Files/exiftool.exe", "C:/app/exifglass.config", ["-fast", "-charset", "UTF8"], null);
        Assert.Equal("\"C:/Program Files/exiftool.exe\" -config C:/app/exifglass.config -fast -charset UTF8 <file>", WritePlan.ToCommandLine(read));
        Assert.Equal(CommandTokenKind.Value, read[5].Kind);
        Assert.Equal("exiftool \"\" a.jpg", WritePlan.ToCommandLine(WritePlan.ReadTokens("exiftool", null, [""], "a.jpg")));
    }


    [Fact]
    public void ReadsExifToolsWriteSummary()
    {
        var path = Path.Combine(Path.GetTempPath(), "exifglass-save-" + Guid.NewGuid().ToString("N") + ".jpg");
        File.WriteAllText(path + "_original", "x");
        try
        {
            var ok = SaveResult.Parse("    1 image files updated\nWarning: [minor] Fixed something - " + path + "\n", "Warning: IPTCDigest is not current\n", 0, path);
            Assert.Equal(SaveOutcome.Updated, ok.Outcome);
            Assert.Equal(path + "_original", ok.BackupPath);
            Assert.Equal(["IPTCDigest is not current", "[minor] Fixed something"], ok.Warnings.Order(StringComparer.Ordinal));

            var same = SaveResult.Parse("    0 image files updated\n    1 image files unchanged\n", string.Empty, 0, path);
            Assert.Equal(SaveOutcome.Unchanged, same.Outcome);
            Assert.Null(same.BackupPath);

            var failed = SaveResult.Parse("    0 image files updated\n    1 files weren't updated due to errors\n", "Error: File not found - " + path.Replace('\\', '/') + "\n", 1, path);
            Assert.Equal(SaveOutcome.Failed, failed.Outcome);
            Assert.Equal(["File not found"], failed.Errors);

            Assert.Equal(["ExifTool stopped with status 2"], SaveResult.Parse(string.Empty, string.Empty, 2, path).Errors);
            Assert.Equal(["ExifTool didn't update the file"], SaveResult.Parse(string.Empty, string.Empty, null, path).Errors);
        }
        finally
        {
            File.Delete(path + "_original");
        }
    }

    /// <summary>
    /// Checks that the write targets only the preview's group.
    /// </summary>
    [Theory]
    [InlineData("EXIF:IFD0:PreviewImage", "-EXIF:PreviewImage=")]
    [InlineData("EXIF:SubIFD:Copy1:JpgFromRaw", "-SubIFD:JpgFromRaw=")]
    [InlineData("EXIF:SubIFD2:JpgFromRaw", "-SubIFD2:JpgFromRaw=")]
    [InlineData("EXIF:IFD2:JpgFromRaw", "-IFD2:JpgFromRaw=")]
    [InlineData("MakerNotes:CanonRaw:JpgFromRaw", "-CanonRaw:JpgFromRaw=")]
    [InlineData("MakerNotes:PreviewIFD:PreviewImage", "-MakerNotes:PreviewImage=")]
    [InlineData("QuickTime:ItemList:PreviewImage", "-QuickTime:PreviewImage=")]
    [InlineData("MIE:MIE-Preview:PreviewImage", "-MIE-Preview:PreviewImage=")]
    [InlineData("FotoStation:PreviewImage", "-FotoStation:PreviewImage=")]
    public void RemovesOnlyTheSelectedPreview(string key, string argument)
    {
        var doc = MetadataDocumentTests.Doc($$"""
            [{
              "{{key}}": {"val": "(Binary data 2100 bytes, use -b option to extract)"},
              "EXIF:IFD0:JpgFromRaw": {"id": "0x002e", "val": "(Binary data 6789 bytes, use -b option to extract)"},
              "EXIF:IFD1:ThumbnailImage": {"val": "(Binary data 120 bytes, use -b option to extract)"},
              "EXIF:SubIFD:OtherImage": {"val": "(Binary data 3456 bytes, use -b option to extract)"},
              "EXIF:IFD0:PreviewImageLength": {"val": 0}
            }]
            """);
        var edits = EditSet.Empty.WithRemovePreviews(PreviewRemoval.Find(doc));
        using var plan = WritePlan.Preview(doc.SourcePath, edits);
        Assert.Equal(argument, Assert.Single(plan.Arguments));
        Assert.Equal(key, Assert.Single(doc.Tags, t => EditTargets.IsBulkDeleted(edits, t)).Key);
        Assert.True(PreviewRemoval.HasReadOnly(doc, edits.Previews));
    }


    /// <summary>
    /// A Sony preview needs both references cleared, but a shared MPF index must survive.
    /// </summary>
    [Theory]
    [InlineData(2, 65538, true)]
    [InlineData(3, 65538, false)]
    [InlineData(2, 0, false)]
    public void OnlyRemovesADedicatedSonyPreviewIndex(int count, int type, bool removable)
    {
        var doc = MetadataDocumentTests.Doc($$"""
            [{
              "File:FileType": {"val": "JPEG"},
              "EXIF:IFD0:Make": {"val": "SONY"},
              "MakerNotes:Sony:PreviewImageSize": {"val": "1616x1080"},
              "MPF:MPF0:NumberOfImages": {"val": {{count}}},
              "MPF:MPImage1:Copy1:MPImageStart": {"val": 0},
              "MPF:MPImage1:Copy1:MPImageType": {"val": "Baseline MP Primary Image", "num": 196608},
              "MPF:MPImage2:MPImageType": {"val": "Large Thumbnail", "num": {{type}}},
              "MPF:MPImage2:PreviewImage": {"val": "(Binary data 4500 bytes, use -b option to extract)"}
            }]
            """);
        var edits = EditSet.Empty.WithRemovePreviews(PreviewRemoval.Find(doc));
        using var plan = WritePlan.Preview(doc.SourcePath, edits);
        Assert.Equal(removable, edits.RemovePreviews);
        Assert.Equal(!removable, PreviewRemoval.HasReadOnly(doc, edits.Previews));
        if (removable) Assert.Equal(["-MPF:all=", "-MakerNotes:PreviewImage="], plan.Arguments);
        else Assert.Empty(plan.Arguments);
    }


    /// <summary>
    /// Checks the target of an isolated thumbnail, including hidden duplicate rows.
    /// </summary>
    [Theory]
    [InlineData("EXIF:IFD1:ThumbnailImage", "-EXIF:ThumbnailImage=")]
    [InlineData("Photoshop:PhotoshopThumbnail", "-Photoshop:PhotoshopThumbnail=")]
    [InlineData("Photoshop:Copy1:PhotoshopBGRThumbnail", "-Photoshop:PhotoshopBGRThumbnail=")]
    [InlineData("XMP:XMP-xmp:Copy1:ThumbnailImage", "-XMP-xmp:Thumbnails=")]
    [InlineData("QuickTime:ItemList:ThumbnailImage", "-QuickTime:ThumbnailImage=")]
    [InlineData("QuickTime:UserData:ThumbnailPNG", "-UserData:ThumbnailPNG=")]
    [InlineData("QuickTime:UserData:UnknownThumbnail", "-UserData:UnknownThumbnail=")]
    [InlineData("MIE:MIE-Thumbnail:ThumbnailImage", "-MIE-Thumbnail:ThumbnailImage=")]
    [InlineData("FotoStation:ThumbnailImage", "-FotoStation:ThumbnailImage=")]
    [InlineData("MakerNotes:CanonRaw:ThumbnailImage", "-CanonRaw:ThumbnailImage=")]
    public void RemovesOnlyTheMatchingThumbnail(string key, string argument)
    {
        var doc = MetadataDocumentTests.Doc($$"""
            [{
              "{{key}}": {"val": "(Binary data 333 bytes, use -b option to extract)"},
              "EXIF:IFD1:Artist": {"val": "Photographer"},
              "EXIF:IFD1:Compression": {"val": "JPEG"},
              "MakerNotes:Olympus:ThumbnailImage": {"val": "(Binary data 123 bytes, use -b option to extract)"},
              "EXIF:IFD0:PreviewImage": {"val": "(Binary data 4567 bytes, use -b option to extract)"}
            }]
            """);
        var edits = EditSet.Empty.WithRemoveThumbnails(ThumbnailRemoval.Find(doc));
        using var plan = WritePlan.Preview(doc.SourcePath, edits);
        Assert.Equal(argument, Assert.Single(plan.Arguments));
        Assert.Equal(key, Assert.Single(doc.Tags, t => EditTargets.IsBulkDeleted(edits, t)).Key);
        Assert.True(ThumbnailRemoval.HasReadOnly(doc, edits.Thumbnails, false));
    }


    [Fact]
    public void BulkActionsMarkWhatTheyRemove()
    {
        var doc = MetadataDocumentTests.Doc(MetadataDocumentTests.CAMERA_JSON);
        var gps = doc.Find("EXIF", "GPSAltitude")!;
        var composite = doc.Find("Composite", "GPSPosition")!;
        var make = doc.Find("EXIF", "Make")!;

        // Composite GPS is derived: no write touches it, it goes with the reload
        Assert.True(EditTargets.IsRemovableGps(gps));
        Assert.False(EditTargets.IsRemovableGps(composite));
        Assert.Equal(1, EditTargets.GpsCount(doc));
        Assert.False(EditTargets.HasManifestGps(doc));

        var gpsOnly = EditSet.Empty.WithRemoveGps(true);
        Assert.True(EditTargets.IsBulkDeleted(gpsOnly, gps));
        Assert.True(EditTargets.IsBulkDeleted(gpsOnly, composite));
        Assert.False(EditTargets.IsBulkDeleted(gpsOnly, make));

        // Strip all keeps what is about the file itself; an explicit edit still wins in the table
        var strip = EditSet.Empty.WithStripAll(true).Set(make.Key, make.WriteName, "Fujifilm", make.Value);
        Assert.True(EditTargets.IsBulkDeleted(strip, make));
        Assert.False(EditTargets.IsBulkDeleted(strip, doc.Find("File", "FileType")!));
        Assert.False(EditTargets.IsBulkDeleted(strip, composite));

        var rows = QueryEngine.Run(doc, ViewQuery.Default with { Edits = strip }, TestContext.Current.CancellationToken).RowsInView;
        Assert.Equal(EditState.Edited, rows.Single(r => r.Key == make.Key).EditState);
        Assert.Equal(EditState.Removed, rows.Single(r => r.Key == gps.Key).EditState);
        Assert.Equal(EditState.None, rows.Single(r => r.Key == composite.Key).EditState);

        var manifest = MetadataDocumentTests.Doc("""[{"JUMBF:JSON:EXIF_GPSLatitude": {"desc": "EXIF GPS Latitude", "val": 43.15}, "File:FileType": {"val": "JPEG"}}]""");
        Assert.True(EditTargets.HasManifestGps(manifest));
        Assert.Equal(0, EditTargets.GpsCount(manifest));
    }


    [Fact]
    public void SuggestsWritableTagNamesFromTheTagTable()
    {
        var tagDb = TagDb.LoadEmbedded()!;

        var artist = tagDb.Suggest("EXIF", "art", 8);
        Assert.Equal("Artist", artist[0]);
        Assert.All(artist, n => Assert.Contains("art", n, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(artist.Count, artist.Distinct().Count());

        // starts-with first, then names that hold it
        var title = tagDb.Suggest("XMP", "title", 20);
        Assert.Equal("Title", title[0]);
        Assert.Contains(title, n => !n.StartsWith("title", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(tagDb.Suggest("NoSuchGroup", "a", 8));

        Assert.True(tagDb.TryFindWritable("EXIF", "artist", out var exact));
        Assert.Equal("Artist", exact);
        Assert.True(tagDb.TryFindWritable("IPTC", "keywords", out exact));
        Assert.Equal("Keywords", exact);
        Assert.False(tagDb.TryFindWritable("EXIF", "NotATag", out _));

        Assert.Equal(["EXIF", "XMP"], TagWriteRules.AddableGroupsFor("HEIC"));
        Assert.Equal(["EXIF", "XMP", "IPTC"], TagWriteRules.AddableGroupsFor("JPEG"));
        Assert.Equal("Artist", TagWriteRules.CommonNames("EXIF")[0]);
    }


    [Fact]
    public void NamesBinaryDataByWhatItIs()
    {
        Assert.Equal("jpg", BinaryData.Extension([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Equal("png", BinaryData.Extension([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Equal("tif", BinaryData.Extension("II*\0rest"u8));
        Assert.Equal("xml", BinaryData.Extension("  <?xml version='1.0'?>"u8));
        Assert.Equal("json", BinaryData.Extension([0xEF, 0xBB, 0xBF, (byte)'{']));
        Assert.Equal("bin", BinaryData.Extension([1, 2, 3]));

        var icc = new byte[64];
        "acsp"u8.CopyTo(icc.AsSpan(36));
        Assert.Equal("icc", BinaryData.Extension(icc));
        Assert.Equal("DSCF4127_ThumbnailImage.jpg", BinaryData.SuggestedName("C:/x/DSCF4127.JPG", "ThumbnailImage", [0xFF, 0xD8, 0xFF]));
    }

    #endregion // Tests
}
