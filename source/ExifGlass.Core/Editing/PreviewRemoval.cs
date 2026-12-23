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
using ExifGlass.Core.Metadata;

namespace ExifGlass.Core.Editing;

[Flags]
public enum PreviewTargets
{
    None = 0,
    Exif = 1 << 0,
    MakerNotes = 1 << 1,
    JpgFromRaw = 1 << 2,
    JpgFromRawSubIfd2 = 1 << 3,
    JpgFromRawIfd2 = 1 << 4,
    CanonRaw = 1 << 5,
    SonyMpf = 1 << 6,
    Iptc = 1 << 7,
    Xmp = 1 << 8,
    QuickTime = 1 << 9,
    Mie = 1 << 10,
    FotoStation = 1 << 11,
    Cr3Preview = 1 << 12,
    Cr3Jpeg = 1 << 13,
    Cr3 = Cr3Preview | Cr3Jpeg,
}


public static class PreviewRemoval
{
    #region Public methods

    /// <summary>
    /// Finds preview payloads across all groups and copies, including filtered rows.
    /// </summary>
    public static PreviewTargets Find(MetadataDocument document)
    {
        var targets = PreviewTargets.None;
        foreach (var tag in document.Tags) targets |= Target(tag);

        if ((targets & PreviewTargets.Cr3) != 0 && document.Find("File", "FileType")?.Value != "CR3")
        {
            targets &= ~PreviewTargets.Cr3;
        }

        if (targets.HasFlag(PreviewTargets.SonyMpf) && !IsSonyPreviewPair(document)) targets &= ~PreviewTargets.SonyMpf;

        // A maker-note pointer can share the same bytes as the MPF preview.
        if (targets.HasFlag(PreviewTargets.MakerNotes) && !targets.HasFlag(PreviewTargets.SonyMpf) && document.Find("MPF0", "NumberOfImages") is not null)
        {
            targets &= ~PreviewTargets.MakerNotes;
        }

        return targets;
    }


    /// <summary>
    /// Identifies the preview and its dedicated metadata. RAW offsets and zero lengths remain on disk.
    /// </summary>
    public static bool Removes(PreviewTargets targets, TagRecord tag) =>
        (targets & Target(tag)) != 0
        || (targets.HasFlag(PreviewTargets.SonyMpf) && tag.Group0 == "MPF")
        || (targets.HasFlag(PreviewTargets.Iptc) && tag.Group0 == "IPTC" && tag.Name is "ObjectPreviewFileFormat" or "ObjectPreviewFileVersion")
        || (targets.HasFlag(PreviewTargets.Xmp) && tag.Group1 == "XMP-xmp" && tag.Name is "PageImageFormat" or "PageImageHeight" or "PageImageWidth" or "PageImagePageNumber");


    /// <summary>
    /// Checks whether any embedded previews must stay with their containing data.
    /// </summary>
    public static bool HasReadOnly(MetadataDocument document, PreviewTargets targets) => document.Tags.Any(tag =>
        (tag.Name is "PreviewImage" or "JpgFromRaw" or "JpgFromRaw2" or "PreviewTIFF" or "PreviewPNG" or "PreviewJXL"
            or "PreviewPDF" or "PreviewWMF" or "TIFFPreview" or "ZoomedPreviewImage" or "IDCPreviewImage")
        && !Removes(targets, tag));


    /// <summary>
    /// A truncated CR3 may have a complete JPEG but only part of the sensor data.
    /// </summary>
    public static bool IsIncompleteCr3(MetadataDocument document) =>
        document.FileSize > 0 && document.Find("File", "FileType")?.Value == "CR3"
        && long.TryParse(document.Find("QuickTime", "MediaDataOffset")?.RawOrValue, out var offset)
        && long.TryParse(document.Find("QuickTime", "MediaDataSize")?.RawOrValue, out var size)
        && size > document.FileSize - offset;


    /// <summary>
    /// Builds group-specific deletes without touching thumbnails or other embedded images.
    /// </summary>
    public static IEnumerable<string> Arguments(PreviewTargets targets)
    {
        if (targets.HasFlag(PreviewTargets.Exif)) yield return "-EXIF:PreviewImage=";
        if (targets.HasFlag(PreviewTargets.SonyMpf)) yield return "-MPF:all=";
        if ((targets & (PreviewTargets.MakerNotes | PreviewTargets.SonyMpf)) != 0) yield return "-MakerNotes:PreviewImage=";
        if (targets.HasFlag(PreviewTargets.JpgFromRaw)) yield return "-SubIFD:JpgFromRaw=";
        if (targets.HasFlag(PreviewTargets.JpgFromRawSubIfd2)) yield return "-SubIFD2:JpgFromRaw=";
        if (targets.HasFlag(PreviewTargets.JpgFromRawIfd2)) yield return "-IFD2:JpgFromRaw=";
        if (targets.HasFlag(PreviewTargets.CanonRaw)) yield return "-CanonRaw:JpgFromRaw=";
        if (targets.HasFlag(PreviewTargets.Iptc))
        {
            yield return "-IPTC:ObjectPreviewData=";
            yield return "-IPTC:ObjectPreviewFileFormat=";
            yield return "-IPTC:ObjectPreviewFileVersion=";
        }

        if (targets.HasFlag(PreviewTargets.Xmp)) yield return "-XMP-xmp:PageInfo=";
        if (targets.HasFlag(PreviewTargets.QuickTime)) yield return "-QuickTime:PreviewImage=";
        if (targets.HasFlag(PreviewTargets.Mie)) yield return "-MIE-Preview:PreviewImage=";
        if (targets.HasFlag(PreviewTargets.FotoStation)) yield return "-FotoStation:PreviewImage=";
    }

    #endregion // Public methods


    #region Private methods

    /// <summary>
    /// Matches the payload itself so empty RAW slots cannot enable a second removal.
    /// </summary>
    private static PreviewTargets Target(TagRecord tag) => (tag.Group0, tag.Group1, tag.Name) switch
    {
        ("EXIF", _, "PreviewImage") => PreviewTargets.Exif,
        ("MakerNotes", "PreviewIFD" or "Sony" or "Minolta" or "Olympus" or "Casio" or "Leica", "PreviewImage") => PreviewTargets.MakerNotes,
        ("MakerNotes", _, "PreviewImage") when tag.IdText == "Exif-PreviewImage" => PreviewTargets.MakerNotes,
        // Panasonic IFD0:JpgFromRaw contains the camera metadata and thumbnail.
        ("EXIF", "SubIFD", "JpgFromRaw") => PreviewTargets.JpgFromRaw,
        ("EXIF", "SubIFD2", "JpgFromRaw") => PreviewTargets.JpgFromRawSubIfd2,
        ("EXIF", "IFD2", "JpgFromRaw") => PreviewTargets.JpgFromRawIfd2,
        ("MakerNotes", "CanonRaw", "JpgFromRaw") => PreviewTargets.CanonRaw,
        ("MPF", "MPImage2", "PreviewImage") => PreviewTargets.SonyMpf,
        ("IPTC", _, "ObjectPreviewData") => PreviewTargets.Iptc,
        ("XMP", "XMP-xmp", "PageImage") => PreviewTargets.Xmp,
        ("XMP", "XMP-xmp", "PageInfo") when tag.Value.Contains("\"Image\"", StringComparison.Ordinal) => PreviewTargets.Xmp,
        ("QuickTime", "ItemList" or "UserData", "PreviewImage") => PreviewTargets.QuickTime,
        ("QuickTime", "QuickTime", "PreviewImage") when tag.IdText is "uuid" or "" => PreviewTargets.Cr3Preview,
        ("QuickTime", var track, "JpgFromRaw") when track.StartsWith("Track", StringComparison.Ordinal) && tag.IdText is "JPEG" or "" => PreviewTargets.Cr3Jpeg,
        ("MIE", "MIE-Preview", "PreviewImage") => PreviewTargets.Mie,
        ("FotoStation", _, "PreviewImage") => PreviewTargets.FotoStation,
        _ => PreviewTargets.None,
    };


    /// <summary>
    /// Sony stores the preview in the JPEG trailer and a second reference in MPF.
    /// </summary>
    private static bool IsSonyPreviewPair(MetadataDocument document) =>
        document.Find("File", "FileType")?.Value == "JPEG"
        && document.Find("IFD0", "Make")?.Value == "SONY"
        && document.Find("Sony", "PreviewImageSize") is not null
        && document.Find("MPF0", "NumberOfImages")?.RawOrValue == "2"
        && document.Find("MPImage1", "MPImageStart")?.RawOrValue == "0"
        && !document.Tags.Any(t => t.Group0 == "MPF" && t.Group1 is not ("MPF0" or "MPImage1" or "MPImage2"))
        && int.TryParse(document.Find("MPImage1", "MPImageType")?.RawOrValue, out var primary) && primary == 0x030000
        && int.TryParse(document.Find("MPImage2", "MPImageType")?.RawOrValue, out var type) && type is >= 0x010001 and <= 0x010005;

    #endregion // Private methods
}
