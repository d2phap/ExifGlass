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
using System.Buffers.Binary;
using System.Text;

namespace ExifGlass.Core.Editing;

/// <summary>
/// Clears Canon's PRVW box and JPEG track without shifting the sensor data or renumbering tracks.
/// </summary>
internal sealed class Cr3PreviewWriter(FileStream file)
{
    private readonly record struct Box(string Type, long Start, long Data, long End);
    private static readonly byte[] CANON_UUID = Convert.FromHexString("85C0B687820F11E08111F4CE462B6A48");
    private static readonly byte[] PREVIEW_UUID = Convert.FromHexString("EAF42B5E1C984B88B9FBB7DC406E4D16");


    /// <summary>
    /// Operates only on the disposable working copy of a CR3 still image.
    /// </summary>
    internal static void Clear(string path, PreviewTargets targets)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var writer = new Cr3PreviewWriter(stream);
        var root = new Box("", 0, 0, stream.Length);
        var brand = writer.Child(root, "ftyp");
        Require(brand.Start == 0 && brand.End - brand.Data >= 4 && writer.Read(brand.Data, 4).AsSpan().SequenceEqual("crx "u8));
        var movie = writer.Child(root, "moov");
        var media = writer.Child(root, "mdat");
        Require(movie.End <= media.Start);
        if (targets.HasFlag(PreviewTargets.Cr3Preview)) writer.ClearPreview(root, movie);
        if (targets.HasFlag(PreviewTargets.Cr3Jpeg)) writer.ClearJpeg(movie, media);
    }


    /// <summary>
    /// Checks the Canon offset table against the dedicated preview UUID before retiring both references.
    /// </summary>
    private void ClearPreview(Box root, Box movie)
    {
        var canon = Child(movie, "uuid", CANON_UUID);
        var table = Child(canon with { Data = canon.Data + 16 }, "CTBO");
        Require(table.End - table.Data >= 4 && U32(table.Data) * 20L == table.End - table.Data - 4);
        var preview = Child(root, "uuid", PREVIEW_UUID);
        var image = Child(preview with { Data = preview.Data + 24 }, "PRVW");
        Require(image.Start == preview.Data + 24 && image.End == preview.End && image.End - image.Data >= 16);
        var length = U32(image.Data + 12);
        Require(image.End - image.Data - 16 - length is >= 0 and <= 7);
        CheckJpeg(image.Data + 16, length);

        var found = false;
        for (var entry = table.Data + 4; entry < table.End; entry += 20)
        {
            if (U32(entry) != 2) continue;
            Require(!found && I64(entry + 4) == preview.Start && I64(entry + 12) == preview.End - preview.Start);
            Zero(entry + 4, 16);
            found = true;
        }

        Require(found);
        Free(preview);
    }


    /// <summary>
    /// Accepts a single JPEG sample at the start of mdat with all other tracks beyond it.
    /// </summary>
    private void ClearJpeg(Box movie, Box media)
    {
        var nextTrack = media.End;
        Box marker = default;
        long sizeField = 0;
        long length = 0;
        foreach (var track in Children(movie).Where(box => box.Type == "trak"))
        {
            var table = Child(Child(Child(track, "mdia"), "minf"), "stbl");
            var offsets = Single(Children(table).Where(box => box.Type is "co64" or "stco"));
            var wide = offsets.Type == "co64";
            Require(offsets.End - offsets.Data == (wide ? 16 : 12) && U32(offsets.Data + 4) == 1);
            var start = wide ? I64(offsets.Data + 8) : U32(offsets.Data + 8);
            Require(start >= media.Data);
            if (start != media.Data)
            {
                nextTrack = Math.Min(nextTrack, start);
                continue;
            }

            Require(sizeField == 0);
            var description = Child(table, "stsd");
            Require(description.End - description.Data >= 8 && U32(description.Data + 4) == 1);
            var craw = Child(description with { Data = description.Data + 8 }, "CRAW");
            // Canon's visual sample entry has an 82-byte header before its nested boxes.
            marker = Child(craw with { Data = craw.Data + 82 }, "JPEG");
            Require(marker.End - marker.Data == 4);
            var sizes = Child(table, "stsz");
            Require(sizes.End - sizes.Data == 16 && U32(sizes.Data + 4) == 0 && U32(sizes.Data + 8) == 1);
            sizeField = sizes.Data + 12;
            length = U32(sizeField);
        }

        Require(sizeField != 0 && nextTrack < media.End && length <= nextTrack - media.Data);
        CheckJpeg(media.Data, length);
        // Keeping the JPEG marker would expose a zero-byte JpgFromRaw.
        Free(marker);
        Zero(sizeField, 4);
        Zero(media.Data, length);
    }


    /// <summary>
    /// Requires an entire JPEG at the declared offset and size.
    /// </summary>
    private void CheckJpeg(long start, long length)
    {
        Require(length >= 5 && Read(start, 3).AsSpan().SequenceEqual<byte>([0xff, 0xd8, 0xff])
            && Read(start + length - 2, 2).AsSpan().SequenceEqual<byte>([0xff, 0xd9]));
    }


    /// <summary>
    /// Finds one direct child, optionally identified by a UUID.
    /// </summary>
    private Box Child(Box parent, string type, byte[]? uuid = null) =>
        Single(Children(parent).Where(b => b.Type == type &&
            (uuid is null || (b.End - b.Data >= uuid.Length && Read(b.Data, uuid.Length).AsSpan().SequenceEqual(uuid)))));


    /// <summary>
    /// Rejects missing or ambiguous box references.
    /// </summary>
    private static Box Single(IEnumerable<Box> boxes)
    {
        using var iter = boxes.GetEnumerator();
        Require(iter.MoveNext());
        var box = iter.Current;
        Require(!iter.MoveNext());
        return box;
    }


    /// <summary>
    /// Walks ISO box boundaries without searching the image data for signatures.
    /// </summary>
    private IEnumerable<Box> Children(Box parent)
    {
        for (var pos = parent.Data; pos < parent.End;)
        {
            Require(parent.End - pos >= 8);
            var type = Encoding.ASCII.GetString(Read(pos + 4, 4));
            long size = U32(pos);
            var header = size == 1 ? 16 : 8;
            Require(parent.End - pos >= header);
            if (size == 1) size = I64(pos + 8);
            if (size == 0) size = parent.End - pos;
            // A truncated mdat can still contain a complete first JPEG sample.
            if (parent.Type == "" && type == "mdat") size = Math.Min(size, parent.End - pos);
            Require(size >= header && size <= parent.End - pos);
            yield return new Box(type, pos, pos + header, pos + size);
            pos += size;
        }
    }


    /// <summary>
    /// Converts an image-only box into blank padding.
    /// </summary>
    private void Free(Box box)
    {
        file.Position = box.Start + 4;
        file.Write("free"u8);
        Zero(box.Data, box.End - box.Data);
    }


    /// <summary>
    /// Overwrites the entire payload in bounded chunks.
    /// </summary>
    private void Zero(long start, long length)
    {
        Span<byte> zeros = stackalloc byte[4096];
        zeros.Clear();
        file.Position = start;
        while (length > 0)
        {
            var count = (int)Math.Min(zeros.Length, length);
            file.Write(zeros[..count]);
            length -= count;
        }
    }


    /// <summary>
    /// Reads a small box field at an absolute offset.
    /// </summary>
    private byte[] Read(long start, int length)
    {
        var bytes = new byte[length];
        file.Position = start;
        file.ReadExactly(bytes);
        return bytes;
    }


    /// <summary>
    /// Reads a big-endian box field.
    /// </summary>
    private uint U32(long start) => BinaryPrimitives.ReadUInt32BigEndian(Read(start, 4));


    /// <summary>
    /// Reads a big-endian extended length or offset.
    /// </summary>
    private long I64(long start) => BinaryPrimitives.ReadInt64BigEndian(Read(start, 8));


    /// <summary>
    /// Aborts the working copy when a layout check fails.
    /// </summary>
    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException();
    }
}
