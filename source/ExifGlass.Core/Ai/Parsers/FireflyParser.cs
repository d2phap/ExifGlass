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
using System.Text.Json;

namespace ExifGlass.Core.Ai.Parsers;

/// <summary>
/// Identifies Firefly edits in Lightroom and Camera Raw retouch lists.
/// </summary>
public sealed class FireflyParser : IAiParser
{
    internal const string AREAS = "XMP:XMP-crs:RetouchAreas";
    private const string METHOD = "XMP:XMP-crs:RetouchAreaFill_method";
    private const string MODEL = "XMP:XMP-crs:RetouchAreaPm_clio_model_version";


    /// <summary>
    /// Keeps the identifying fields for selective deletion when ordinary retouches share the list.
    /// </summary>
    public void Parse(AiParseContext context)
    {
        var fields = new List<AiField>();
        var mixed = false;
        foreach (var tag in context.Tags.InGroup("XMP-crs").Where(t => t.Name == "RetouchAreas"))
        {
            if (tag.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var area in tag.Value.EnumerateArray()) mixed |= !ReadArea(area, fields);
            }
            else
            {
                mixed |= !ReadArea(tag.Value, fields);
            }
        }

        if (fields.Count == 0) return;

        context.Sources.Add(new AiSourceInfo
        {
            Source = AiSourceKind.Firefly,
            Generator = "Adobe Firefly",
            Kind = AiKind.EditedWithAi,
            Parameters = fields,
            SourceKeys = mixed ? [.. fields.Select(f => f.SourceKey!).Distinct()] : [AREAS],
        });
    }


    /// <summary>
    /// Reads the Firefly fill method or a Clio erase model from one retouch.
    /// </summary>
    private static bool ReadArea(JsonElement area, List<AiField> fields)
    {
        var method = LenientJson.Str(area, "Fill_method") ?? LenientJson.Str(area, "fill_method");
        var model = LenientJson.Str(area, "Pm_clio_model_version") ?? LenientJson.Str(area, "pm_clio_model_version");
        var firefly = string.Equals(method, "firefly", StringComparison.OrdinalIgnoreCase);
        var clio = model?.StartsWith("clio-erase", StringComparison.OrdinalIgnoreCase) == true;
        if (firefly && !fields.Any(f => f.SourceKey == METHOD && f.Value == method))
        {
            fields.Add(new AiField("fillMethod", "Fill method", method!, "fill_method", METHOD));
        }

        if (clio && !fields.Any(f => f.SourceKey == MODEL && f.Value == model))
        {
            fields.Add(new AiField("modelVersion", "Model version", model!, "pm_clio_model_version", MODEL));
        }

        return firefly || clio;
    }
}
