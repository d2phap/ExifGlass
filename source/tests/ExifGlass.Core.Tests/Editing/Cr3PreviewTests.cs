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
using ExifGlass.Core.Tests.Metadata;
using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace ExifGlass.Core.Tests.Editing;

public sealed class Cr3PreviewTests(ExifToolFixture exifTool)
{
    /// <summary>
    /// Canon tags have the same names as some QuickTime tags in other file types.
    /// </summary>
    [Theory]
    [InlineData("CR3", PreviewTargets.Cr3)]
    [InlineData("MOV", PreviewTargets.None)]
    [InlineData("HEIC", PreviewTargets.None)]
    public void DetectsCanonPreviewAndTrackOnlyInCr3(string type, PreviewTargets expected)
    {
        var doc = MetadataDocumentTests.Doc($$"""
            [{
              "File:FileType": {"val": "{{type}}"},
              "QuickTime:PreviewImage": {"id": "uuid", "val": "(Binary data 167064 bytes, use -b option to extract)"},
              "QuickTime:Track1:JpgFromRaw": {"id": "JPEG", "val": "(Binary data 3223922 bytes, use -b option to extract)"},
              "MakerNotes:Canon:ThumbnailImage": {"id": "THMB", "val": "(Binary data 7072 bytes, use -b option to extract)"}
            }]
            """);
        var targets = PreviewRemoval.Find(doc);
        Assert.Equal(expected, targets);
        Assert.Equal(type != "CR3", PreviewRemoval.HasReadOnly(doc, targets));
        Assert.False(PreviewRemoval.Removes(targets, doc.Find("Canon", "ThumbnailImage")!));
    }


    /// <summary>
    /// Checks byte removal, stable sensor offsets, backups and refusal of ambiguous ranges.
    /// </summary>
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(0, true, false)]
    [InlineData(0, false, true)]
    public async Task WritesOnlyValidatedCr3Ranges(int tableError, bool overlap, bool brokenJpeg)
    {
        var service = exifTool.Require();
        var ct = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("eg-cr3-");
        var path = Path.Combine(dir.FullName, "sample.cr3");
        try
        {
            var jpeg = await File.ReadAllBytesAsync(TestEnvironment.Fixture("negative_camera.jpg"), ct);
            var original = Sample(jpeg, tableError, overlap, brokenJpeg);
            await File.WriteAllBytesAsync(path, original, ct);
            using var plan = WritePlan.Build(path, EditSet.Empty.WithRemovePreviews(PreviewTargets.Cr3));
            Assert.False(plan.IsEmpty);
            Assert.Empty(plan.Tokens("exiftool"));
            var result = await service.WriteAsync(plan, ct);
            var saved = await File.ReadAllBytesAsync(path, ct);
            if (tableError != 0 || overlap || brokenJpeg)
            {
                Assert.Equal(SaveOutcome.Failed, result.Outcome);
                Assert.Equal(original, saved);
                Assert.Single(dir.GetFiles());
                return;
            }

            Assert.Equal(SaveOutcome.Updated, result.Outcome);
            Assert.Equal(original, await File.ReadAllBytesAsync(path + "_original", ct));
            Assert.Equal(original.Length, saved.Length);
            Assert.Equal(original[^32..], saved[^32..]);
            Assert.Equal(-1, saved.AsSpan().IndexOf(jpeg));
            Assert.Equal(-1, saved.AsSpan().IndexOf("PRVW"u8));
            Assert.Equal(-1, saved.AsSpan().IndexOf("JPEG"u8));
        }
        finally
        {
            dir.Delete(true);
        }
    }


    /// <summary>
    /// Builds a small Canon box layout with two JPEGs and a separate sensor-data sentinel.
    /// </summary>
    private static byte[] Sample(byte[] jpeg, int tableError, bool overlap, bool brokenJpeg)
    {
        var brand = Box("ftyp", "crx "u8.ToArray());
        var preview = Box("uuid", [.. Convert.FromHexString("EAF42B5E1C984B88B9FBB7DC406E4D16"), .. Number(0), .. Number(1),
            .. Box("PRVW", [.. new byte[12], .. Number(jpeg.Length), .. jpeg])]);
        var raw = Enumerable.Repeat((byte)0xaa, 32).ToArray();
        var previewOffset = brand.Length + 8 + 24 + 32 + 2 * Track(0, jpeg.Length, "JPEG").Length;
        var dataOffset = previewOffset + preview.Length + 8;
        var table = Box("CTBO", [.. Number(1), .. Number(2), .. Number(0), .. Number(previewOffset + tableError), .. Number(0), .. Number(preview.Length)]);
        var canon = Box("uuid", [.. Convert.FromHexString("85C0B687820F11E08111F4CE462B6A48"), .. table]);
        var movie = Box("moov", [.. canon, .. Track(dataOffset, jpeg.Length, "JPEG"), .. Track(dataOffset + jpeg.Length - (overlap ? 1 : 0), raw.Length, "CMP1")]);
        var media = Box("mdat", [.. jpeg, .. raw]);
        if (brokenJpeg) media[8] = 0;
        return [.. brand, .. movie, .. preview, .. media];
    }


    /// <summary>
    /// Makes a single-sample track using a 64-bit chunk offset.
    /// </summary>
    private static byte[] Track(int offset, int size, string marker)
    {
        var craw = Box("CRAW", [.. new byte[82], .. Box(marker, Number(0))]);
        var desc = Box("stsd", [.. Number(0), .. Number(1), .. craw]);
        var sizes = Box("stsz", [.. Number(0), .. Number(0), .. Number(1), .. Number(size)]);
        var chunks = Box("co64", [.. Number(0), .. Number(1), .. Number(0), .. Number(offset)]);
        return Box("trak", Box("mdia", Box("minf", Box("stbl", [.. desc, .. sizes, .. chunks]))));
    }


    /// <summary>
    /// Encodes a box with its four-character type.
    /// </summary>
    private static byte[] Box(string type, byte[] data) => [.. Number(data.Length + 8), .. Encoding.ASCII.GetBytes(type), .. data];


    /// <summary>
    /// Encodes a big-endian box field.
    /// </summary>
    private static byte[] Number(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
