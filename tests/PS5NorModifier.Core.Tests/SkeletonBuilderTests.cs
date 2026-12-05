using PS5NorModifier.Core.Config;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.Core.Tests;

public class SkeletonBuilderTests
{
    [Fact]
    public void TakesIdentityFromOldDumpAndManualOverrides()
    {
        var skeletonPath = Path.Combine(Path.GetTempPath(), $"skel-{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(skeletonPath, TestNor.Create(ConsoleEditions.OriginalDisc, "SKELETON00000000", "SKELMOBO00000000", "CFI-1100A 01Y"));
        try
        {
            var donor = new NorFile(TestNor.Create(ConsoleEditions.OriginalDigital, "DONOR0000000000AB", "DONORMOBO0000000", "CFI-1116B 01Y"));
            var profile = SkeletonProfile.BuiltIn.Single(p => p.Id == "ps5-11xx") with
            {
                TransplantRegions = [new NorRegion { Name = "test", Offset = 0x100, Length = 0x10 }],
            };

            var result = SkeletonBuilder.Build(new SkeletonBuildRequest
            {
                Profile = profile,
                Layout = NorLayout.Standard,
                SkeletonPath = skeletonPath,
                Donor = donor,
                Manual = new NorEdits { Model = "CFI-1115B 01Y" },
            });

            var info = result.Nor.ReadInfo();
            Assert.Equal(ConsoleEdition.Digital, info.Edition);
            Assert.Equal("DONOR0000000000AB", info.ConsoleSerial);
            Assert.Equal("DONORMOBO0000000", info.MotherboardSerial);
            Assert.Equal("CFI-1115B 01Y", info.Model);
            Assert.Equal(donor.ReadBytes(0x100, 0x10), result.Nor.ReadBytes(0x100, 0x10));
            Assert.Equal([SkeletonBuilder.DiscDriveNote(ConsoleEdition.Digital)], result.Warnings);
        }
        finally { File.Delete(skeletonPath); }
    }

    [Fact]
    public void MissingSkeletonGivesClearError()
    {
        var ex = Assert.Throws<FileNotFoundException>(() => SkeletonBuilder.Build(new SkeletonBuildRequest
        {
            Profile = SkeletonProfile.BuiltIn[0],
            Layout = NorLayout.Standard,
            SkeletonPath = "/nonexistent/PS5_10xx.bin",
        }));
        Assert.Contains("skeletons folder", ex.Message);
    }

    [Fact]
    public void CustomProfilesOverrideBuiltIns()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var layouts = Path.Combine(dir, "layouts.json");
            File.WriteAllText(layouts, """
            [ { "id": "ps5-slim", "name": "Slim (checked)", "verified": true, "editionFlagOffsets": ["0x1000"],
                "fields": [ { "name": "ConsoleSerial", "offset": "0x2000", "length": 17 } ] } ]
            """);
            var repo = new ProfileRepository(layouts, Path.Combine(dir, "none.json"));
            var slim = repo.Layout("ps5-slim");
            Assert.True(slim.Verified);
            Assert.Equal(0x2000, slim.Field(NorLayout.ConsoleSerial)!.Offset);
            Assert.Equal([0x1000L], slim.EditionFlagOffsets);
            Assert.Equal(SkeletonProfile.BuiltIn.Count, repo.Skeletons.Count);
            Assert.Empty(repo.LoadErrors);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ReadmeLayoutExampleParses()
    {
        var readme = File.ReadAllText(Path.Combine(FindRepoRoot(), "README.md"));
        var start = readme.IndexOf("```json", StringComparison.Ordinal) + 7;
        var json = readme[start..readme.IndexOf("```", start, StringComparison.Ordinal)];
        var layouts = System.Text.Json.JsonSerializer.Deserialize<List<NorLayout>>(json, NorLayout.JsonOptions)!;
        Assert.Equal(0x200000, layouts[0].ExpectedSize);
        Assert.Equal(NorLayout.Standard.Fields.OrderBy(f => f.Name), layouts[0].Fields.OrderBy(f => f.Name));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PS5NorModifier.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
