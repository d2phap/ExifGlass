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
using ExifGlass.Core.Ai.Parsers;
using ExifGlass.Core.Metadata;

namespace ExifGlass.Core.Ai;

/// <summary>
/// ExifTool arguments and the corresponding rows for "Remove AI generation data" (D24).
/// </summary>
public sealed record AiRedactionPlan(IReadOnlyList<string> Arguments, IReadOnlyList<string> TableKeys, IReadOnlyList<string> Warnings)
{
    #region Properties

    public bool IsEmpty => Arguments.Count == 0;

    public bool RemovesJumbf => Arguments.Contains("-JUMBF:all=");

    #endregion // Properties


    #region Public methods

    /// <summary>
    /// Whether the plan deletes the tag with this key, in the table read's form or the AI read's.
    /// </summary>
    public bool Removes(string key)
    {
        var tag = TagKey.Parse(key);
        if (tag.Group0 == "JUMBF") return RemovesJumbf;
        if (tag.Group1 == "XMP-crs" && tag.Name.StartsWith("RetouchArea", StringComparison.Ordinal)
            && TableKeys.Contains(FireflyParser.AREAS)) return true;
        if (tag.Group1 == "XMP-exifEX" && tag.Name.StartsWith("LearningOptOutIn", StringComparison.Ordinal)
            && TableKeys.Contains("XMP:XMP-exifEX:LearningOptOutIn")) return true;

        return TableKeys.Contains(tag.TableKey);
    }

    #endregion // Public methods
}


/// <summary>
/// Removes detected AI metadata while retaining unrelated fields and camera provenance (D24).
/// </summary>
public static class AiRedaction
{
    #region Fields and constants

    // groups ExifTool reads but can't write: their AI tags stay (S5, S9)
    private static readonly HashSet<string> READ_ONLY_GROUPS = new(StringComparer.OrdinalIgnoreCase)
    {
        "Matroska", "Vorbis", "ID3", "ID3v2_4", "ID3v2_3", "OpenEXR", "RIFF", "FLAC",
    };

    #endregion // Fields and constants


    #region Public methods

    /// <summary>
    /// The plan for a file's AI information; TagDb, when given, flags tags ExifTool can't delete.
    /// </summary>
    public static AiRedactionPlan Plan(AiGenerationInfo info, TagDb? tagDb = null)
    {
        var args = new List<string>();
        var keys = new List<string>();
        var warnings = new List<string>();

        foreach (var source in info.Sources)
        {
            if (source.Source == AiSourceKind.C2pa && source.Kind < AiKind.UnknownAi) continue;
            if (source.Source == AiSourceKind.Firefly)
            {
                AddRetouches(source, args, keys, warnings);
                continue;
            }

            foreach (var sourceKey in source.SourceKeys)
            {
                var key = TagKey.Parse(sourceKey);
                if (key.Name is "Author" or "CreationTime") continue;
                if (key.Name == "DigitalSourceType" && DigitalSourceTypes.Kind(source.Iptc?.DigitalSourceType) < AiKind.UnknownAi) continue;
                if (key.Name == "DataMining" && source.Training?.DataMining?.Contains("AI/ML", StringComparison.OrdinalIgnoreCase) != true) continue;

                if (key.Name == "MakerNoteUnknownText")
                {
                    if (source.Source == AiSourceKind.Fooocus && key.Group1 == "IFD0")
                    {
                        args.Add("-IFD0:MakerNoteUnknownText-=fooocus");
                        keys.Add(key.TableKey);
                    }
                    continue;
                }

                // A C2PA manifest can only be removed as a unit.
                if (key.Group0 == "JUMBF")
                {
                    if (!args.Contains("-JUMBF:all=")) args.Add("-JUMBF:all=");
                    keys.Add(key.TableKey);
                    continue;
                }

                if (READ_ONLY_GROUPS.Contains(key.Group1) || READ_ONLY_GROUPS.Contains(key.Group0))
                {
                    warnings.Add($"{key.Group1}:{key.Name} can't be removed: ExifTool doesn't write {key.Group0} metadata");
                    continue;
                }

                if (tagDb is not null && tagDb.TryFind(key.Group0, key.Name, key.Group1, out var def) && !def.IsWritable)
                {
                    warnings.Add($"{key.Group1}:{key.Name} can't be removed: ExifTool treats it as read-only");
                    continue;
                }

                var arg = $"-{key.WriteName}=";
                if (!args.Contains(arg)) args.Add(arg);
                keys.Add(key.TableKey);
            }

            warnings.AddRange(source.Warnings.Where(w => w.Contains("can't remove", StringComparison.OrdinalIgnoreCase)));
        }

        // ExifTool otherwise replaces or inserts the toolkit name when rewriting XMP.
        if (keys.Any(k => k.StartsWith("XMP:", StringComparison.Ordinal)))
        {
            args.Add(info.HasXmpToolkit ? "-XMP-x:XMPToolkit<XMP-x:XMPToolkit" : "-XMP-x:XMPToolkit=");
        }

        return new AiRedactionPlan(args, keys, [.. warnings.Distinct()]);
    }

    #endregion // Public methods


    /// <summary>
    /// Matches individual Firefly entries when other retouches share the same XMP list.
    /// </summary>
    private static void AddRetouches(AiSourceInfo source, List<string> args, List<string> keys, List<string> warnings)
    {
        if (source.SourceKeys.Contains(FireflyParser.AREAS))
        {
            args.Add("-XMP-crs:RetouchAreas=");
            keys.Add(FireflyParser.AREAS);
            return;
        }

        foreach (var field in source.Parameters)
        {
            // ExifTool interprets delimiters in a structure selector.
            if (field.RawKey is not ("fill_method" or "pm_clio_model_version") || field.Value.Length is 0 or > 256
                || !field.Value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '#' or '='))
            {
                warnings.Add("A Firefly retouch couldn't be matched safely");
                continue;
            }

            args.Add($"-XMP-crs:RetouchAreas-={{{field.RawKey}={field.Value}}}");
            if (field.SourceKey is { } key) keys.Add(key);
        }
    }
}
