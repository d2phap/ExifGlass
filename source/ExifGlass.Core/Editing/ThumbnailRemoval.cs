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
public enum ThumbnailTargets
{
    None = 0,
    Exif = 1 << 0,
    Ifd1Defaults = 1 << 1,
    Photoshop = 1 << 2,
    PhotoshopBgr = 1 << 3,
    Xmp = 1 << 4,
    Jfif = 1 << 5,
    QuickTime = 1 << 6,
    QuickTimePng = 1 << 7,
    QuickTimeUnknown = 1 << 8,
    CanonRaw = 1 << 9,
    FotoStation = 1 << 10,
    Mie = 1 << 11,
}


public static class ThumbnailRemoval
{
    #region Public methods

    /// <summary>
    /// Finds independently removable thumbnails across all groups and copies.
    /// </summary>
    public static ThumbnailTargets Find(MetadataDocument document)
    {
        var targets = ThumbnailTargets.None;
        foreach (var tag in document.Tags) targets |= Target(tag);

        // ExifTool drops IFD1 when only its mandatory fields remain.
        if (targets.HasFlag(ThumbnailTargets.Exif) && document.Find("IFD1", "ThumbnailImage") is not null && !document.Tags.Any(t =>
            t.Group1 == "IFD1" && !IsIfd1Default(t) && t.Name is not ("ThumbnailImage" or "ThumbnailLength" or "ThumbnailOffset")))
        {
            targets |= ThumbnailTargets.Ifd1Defaults;
        }

        // ExifTool can't recreate multiple JFIF headers or add one alongside Adobe APP14.
        if (targets.HasFlag(ThumbnailTargets.Jfif) && (document.Tags.Any(t => t.Group0 == "APP14")
            || document.Tags.Count(t => t.Group1 == "JFIF" && t.Name == "JFIFVersion") != 1))
        {
            targets &= ~ThumbnailTargets.Jfif;
        }

        return targets;
    }


    /// <summary>
    /// Includes the offsets and dimensions that disappear with the image.
    /// </summary>
    public static bool Removes(ThumbnailTargets targets, TagRecord tag) =>
        (targets & Target(tag)) != 0
        || (targets.HasFlag(ThumbnailTargets.Exif) && tag.Group0 == "EXIF" && tag.Name is "ThumbnailOffset" or "ThumbnailLength")
        || (targets.HasFlag(ThumbnailTargets.Ifd1Defaults) && IsIfd1Default(tag))
        || (targets.HasFlag(ThumbnailTargets.Xmp) && tag.Group1 == "XMP-xmp" && tag.Name is "ThumbnailWidth" or "ThumbnailHeight" or "ThumbnailFormat")
        || (targets.HasFlag(ThumbnailTargets.Jfif) && tag.Group1 == "JFIF" && tag.Name is "ThumbnailWidth" or "ThumbnailHeight");


    /// <summary>
    /// Checks for thumbnails that would require deleting other metadata.
    /// </summary>
    public static bool HasReadOnly(MetadataDocument document, ThumbnailTargets targets, bool removingJumbf) => document.Tags.Any(tag =>
        (tag.Name is "ThumbnailImage" or "ThumbnailTIFF" or "ThumbnailData" or "SanyoThumbnail" && !Removes(targets, tag))
        || (!removingJumbf && tag.Group0 == "JUMBF" && tag.Name.Contains("Thumbnail", StringComparison.Ordinal) && tag.IsBinary));


    /// <summary>
    /// Selects only thumbnail payloads and their dedicated containers.
    /// </summary>
    public static IEnumerable<string> Arguments(ThumbnailTargets targets, bool stripAll)
    {
        if (targets.HasFlag(ThumbnailTargets.Exif)) yield return "-EXIF:ThumbnailImage=";
        if (targets.HasFlag(ThumbnailTargets.Photoshop)) yield return "-Photoshop:PhotoshopThumbnail=";
        if (targets.HasFlag(ThumbnailTargets.PhotoshopBgr)) yield return "-Photoshop:PhotoshopBGRThumbnail=";
        if (targets.HasFlag(ThumbnailTargets.Xmp)) yield return "-XMP-xmp:Thumbnails=";
        if (targets.HasFlag(ThumbnailTargets.QuickTime)) yield return "-QuickTime:ThumbnailImage=";
        if (targets.HasFlag(ThumbnailTargets.QuickTimePng)) yield return "-UserData:ThumbnailPNG=";
        if (targets.HasFlag(ThumbnailTargets.QuickTimeUnknown)) yield return "-UserData:UnknownThumbnail=";
        if (targets.HasFlag(ThumbnailTargets.CanonRaw)) yield return "-CanonRaw:ThumbnailImage=";
        if (targets.HasFlag(ThumbnailTargets.FotoStation)) yield return "-FotoStation:ThumbnailImage=";
        if (targets.HasFlag(ThumbnailTargets.Mie)) yield return "-MIE-Thumbnail:ThumbnailImage=";

        // The JFIF bitmap is read-only. Rebuild the header with the original resolution.
        if (targets.HasFlag(ThumbnailTargets.Jfif) && !stripAll)
        {
            yield return "-JFIF:all=";
            yield return "-tagsFromFile";
            yield return "@";
            yield return "-JFIF:all";
        }
    }

    #endregion // Public methods


    #region Private methods

    /// <summary>
    /// Matches the image tag itself, excluding previews and permanent maker-note fields.
    /// </summary>
    private static ThumbnailTargets Target(TagRecord tag) => (tag.Group0, tag.Group1, tag.Name) switch
    {
        ("EXIF", _, "ThumbnailImage") => ThumbnailTargets.Exif,
        ("Photoshop", _, "PhotoshopThumbnail") => ThumbnailTargets.Photoshop,
        ("Photoshop", _, "PhotoshopBGRThumbnail") => ThumbnailTargets.PhotoshopBgr,
        ("XMP", "XMP-xmp", "Thumbnails" or "ThumbnailImage") => ThumbnailTargets.Xmp,
        ("JFIF", "JFIF", "ThumbnailTIFF") or ("JFIF", "JFXX", "ThumbnailImage") => ThumbnailTargets.Jfif,
        ("QuickTime", "ItemList" or "UserData", "ThumbnailImage") => ThumbnailTargets.QuickTime,
        ("QuickTime", "UserData", "ThumbnailPNG") => ThumbnailTargets.QuickTimePng,
        ("QuickTime", "UserData", "UnknownThumbnail") => ThumbnailTargets.QuickTimeUnknown,
        ("MakerNotes", "CanonRaw", "ThumbnailImage") => ThumbnailTargets.CanonRaw,
        ("FotoStation", _, "ThumbnailImage") => ThumbnailTargets.FotoStation,
        ("MIE", "MIE-Thumbnail", "ThumbnailImage") => ThumbnailTargets.Mie,
        _ => ThumbnailTargets.None,
    };


    /// <summary>
    /// The mandatory fields of a JPEG thumbnail directory.
    /// </summary>
    private static bool IsIfd1Default(TagRecord tag) => tag.Group1 == "IFD1" && tag.Name is "Compression" or "XResolution" or "YResolution" or "ResolutionUnit";

    #endregion // Private methods
}
