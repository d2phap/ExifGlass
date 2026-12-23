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
using Xunit;

namespace ExifGlass.Core.Tests.Ai;

/// <summary>
/// D24 round trips through the bundled ExifTool.
/// </summary>
public class AiRedactionWriteTests(ExifToolFixture exifTool)
{
    #region Properties

    // every fixture ExifTool can write; audio, WebM, EXR and the comf chunk are covered by the warning test
    public static TheoryData<string> Writable =>
    [
        "a1111.png", "a1111.jpg", "a1111.webp", "a1111.gif", "a1111_utf8.png", "a1111_ztxt.png", "a1111_text_after_idat.png", "a1111_mojibake.png",
        "forge.png", "sdnext.png", "civitai.jpg", "civitai.png", "civitai_extension.png", "krita.png", "krita_cloud.png",
        "comfyui.png", "comfyui_flux_subgraph.png", "comfyui_anim.webp", "comfyui.avif", "comfyui.mp4",
        "invokeai.png", "invokeai_graph_only.png", "invokeai_legacy.png", "novelai.png",
        "fooocus.png", "fooocus_a1111.png", "fooocus.jpg", "fooocus.webp", "fooocus_mre.png", "fooocus_mre.jpg", "ruinedfooocus.png",
        "swarmui.png", "swarmui.jpg", "easydiffusion.png", "easydiffusion.jpg", "drawthings.png", "midjourney.png", "tensorart.png",
        "iptc_ai_fields.jpg", "meta_ai_like.jpg", "google_photos_ai_edit.jpg", "ai_training_signals.jpg",
        "aigc.png", "aigc_xmp.jpg", "aigc.mp4", "charactercard.png",
        "c2pa_gemini.png", "c2pa_firefly.jpg", "c2pa_photoshop_genfill.jpg", "c2pa_chatgpt.png", "c2pa_sora.mp4",
        "c2pa_synthetic.avif", "c2pa_dalle3.webp", "c2pa_microsoft.png", "c2pa_openai_api.png",
    ];

    #endregion // Properties


    #region Tests

    /// <summary>
    /// Checks the saved file independently of the staged preview.
    /// </summary>
    [Theory]
    [MemberData(nameof(Writable))]
    public async Task RemovesDetectedAiMetadata(string fixture)
    {
        var service = exifTool.Require();
        var ct = TestContext.Current.CancellationToken;
        var path = TestEnvironment.CopyToTemp(TestEnvironment.Fixture(fixture));
        try
        {
            var before = (await service.ReadAiAsync(path, ct))!;
            var redaction = AiRedaction.Plan(before, TagDb.LoadEmbedded());

            Assert.False(redaction.IsEmpty);

            using var plan = WritePlan.Build(path, EditSet.Empty.WithRemoveAi(redaction));
            var result = await service.WriteAsync(plan, ct);
            Assert.True(result.Outcome == SaveOutcome.Updated, string.Join("; ", result.Errors));

            Assert.Null(await service.ReadAiAsync(path, ct));
            var saved = await service.ReadAsync(path, [], cancellationToken: ct);
            Assert.DoesNotContain(saved.Tags, t => redaction.Removes(t.Key));
            Assert.True(File.Exists(path + "_original"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }


    /// <summary>
    /// Verifies selective removal from a Camera Raw list with and without embedded credentials.
    /// </summary>
    [Theory]
    [InlineData("c2pa_photoshop_genfill.jpg", true)]
    [InlineData("negative_camera.jpg", false)]
    [InlineData("c2pa_capture.jpg", false)]
    public async Task RemovesOnlyFireflyRetouchesAndAiCredentials(string fixture, bool removeCredentials)
    {
        var service = exifTool.Require();
        var ct = TestContext.Current.CancellationToken;
        var path = TestEnvironment.CopyToTemp(TestEnvironment.Fixture(fixture));
        try
        {
            var edits = EditSet.Empty
                .Add(new AddedTag("XMP-crs", "RetouchAreas", "[{fill_method=firefly,Seed=2},{SpotType=heal,Seed=7,Opacity=0.6},{pm_clio_model_version=clio-erase-2.0,Seed=3}]"))
                .Add(new AddedTag("XMP-crs", "Exposure2012", "0.45"))
                .Add(new AddedTag("XMP-x", "XMPToolkit", "Adobe XMP Core 7.0"))
                .Add(new AddedTag("IFD0", "Software", "Adobe Lightroom 10.0.1"))
                .Add(new AddedTag("XMP-dc", "Description", "A family photo"));
            using var setup = WritePlan.Build(path, edits);
            Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(setup, ct)).Outcome);
            var ai = await service.ReadAiAsync(path, ct);
            Assert.Contains(ai!.Sources, s => s.Source == AiSourceKind.Firefly);
            var redaction = AiRedaction.Plan(ai, TagDb.LoadEmbedded());
            Assert.Equal(removeCredentials, redaction.Removes("JUMBF:CBOR:Copy1:ActionsAction"));
            Assert.DoesNotContain("-XMP-crs:RetouchAreas=", redaction.Arguments);
            Assert.False(redaction.Removes("XMP:XMP-crs:RetouchAreaSeed"));

            using var plan = WritePlan.Build(path, EditSet.Empty.WithRemoveAi(redaction));
            Assert.Equal(SaveOutcome.Updated, (await service.WriteAsync(plan, ct)).Outcome);
            var saved = await service.ReadAsync(path, [], cancellationToken: ct);
            Assert.DoesNotContain(saved.Tags, t => t.Name is "RetouchAreaFill_method" or "RetouchAreaPm_clio_model_version");
            Assert.Equal("7", saved.GetByKey("XMP:XMP-crs:RetouchAreaSeed")!.Value);
            Assert.Equal("heal", saved.GetByKey("XMP:XMP-crs:RetouchAreaSpotType")!.Value);
            Assert.NotNull(saved.GetByKey("XMP:XMP-crs:Exposure2012"));
            Assert.Equal("Adobe XMP Core 7.0", saved.GetByKey("XMP:XMP-x:XMPToolkit")!.Value);
            Assert.Equal("Adobe Lightroom 10.0.1", saved.GetByKey("EXIF:IFD0:Software")!.Value);
            Assert.Equal("A family photo", saved.GetByKey("XMP:XMP-dc:Description")!.Value);
            Assert.Equal(fixture == "c2pa_capture.jpg", saved.Tags.Any(t => t.Group0 == "JUMBF"));
            Assert.False((await service.ReadAiAsync(path, ct))?.IsAi ?? false);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    #endregion // Tests
}
