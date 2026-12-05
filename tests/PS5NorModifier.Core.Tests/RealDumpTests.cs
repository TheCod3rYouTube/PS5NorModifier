using PS5NorModifier.Core.Config;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.Core.Tests;

/// <summary>Runs against the sample dumps in /testdata (CFI-10xx, 11xx, 12xx, 20xx, 21xx and 70xx).</summary>
public class RealDumpTests
{
    public static IEnumerable<object[]> Dumps() =>
        Directory.GetFiles(Path.Combine(Repo.Root, "testdata"), "*.bin").OrderBy(f => f).Select(f => new object[] { Path.GetFileName(f) });

    private static string PathOf(string name) => Path.Combine(Repo.Root, "testdata", name);

    [Theory]
    [MemberData(nameof(Dumps))]
    public void EveryDumpIsValidAndReadable(string name)
    {
        Assert.True(NorValidator.ValidateFile(PathOf(name)).IsValid);
        var info = NorFile.Load(PathOf(name)).ReadInfo();

        Assert.NotEqual(ConsoleFamily.Unknown, info.Family);
        Assert.Matches("^[A-Z0-9]{11,17}$", info.ConsoleSerial);
        Assert.Matches("^[A-Z0-9]{16}$", info.MotherboardSerial);
        Assert.True(ModelNumber.TryParse(info.Model, out var model), info.Model);
        Assert.Equal(info.Family, model.Family);
        Assert.Matches("^([0-9A-F]{2}:){5}[0-9A-F]{2}$", info.WifiMac);
        Assert.Matches("^([0-9A-F]{2}:){5}[0-9A-F]{2}$", info.LanMac);
        Assert.NotEqual(ConsoleEdition.Unknown, info.Edition);
    }

    [Theory]
    [MemberData(nameof(Dumps))]
    public void WifiBlockHoldsThreeConsecutiveMacs(string name)
    {
        var nor = NorFile.Load(PathOf(name));
        var first = nor.ReadBytes(0x1C73C0, 6);
        Assert.Equal(NorFile.Increment(first, 1), nor.ReadBytes(0x1C73C6, 6));
        Assert.Equal(NorFile.Increment(first, 2), nor.ReadBytes(0x1C73CC, 6));
    }

    [Theory]
    [MemberData(nameof(Dumps))]
    public void RewritingTheSameValuesChangesNothing(string name)
    {
        var original = File.ReadAllBytes(PathOf(name));
        var nor = new NorFile((byte[])original.Clone());
        var info = nor.ReadInfo();
        var log = nor.Apply(new NorEdits
        {
            Edition = info.Edition, Model = info.Model, ConsoleSerial = info.ConsoleSerial,
            MotherboardSerial = info.MotherboardSerial, WifiMac = info.WifiMac, LanMac = info.LanMac,
        });
        Assert.Empty(log);
        Assert.Equal(original, nor.Data.ToArray());
    }

    [Theory]
    [MemberData(nameof(Dumps))]
    public void EditingTouchesOnlyTheIdentityBytes(string name)
    {
        var original = File.ReadAllBytes(PathOf(name));
        var nor = new NorFile((byte[])original.Clone());
        var info = nor.ReadInfo();
        nor.Apply(new NorEdits
        {
            Edition = info.Edition == ConsoleEdition.Disc ? ConsoleEdition.Digital : ConsoleEdition.Disc,
            ConsoleSerial = "AJ163221892",
            MotherboardSerial = "ZZ000000000000A0",
            WifiMac = "02:00:00:00:00:01",
            LanMac = "02:00:00:00:00:10",
        });

        var allowed = new (int Start, int Length)[] { (0x1C7010, 4), (0x1C7200, 0x50), (0x1C73C0, 18), (0x1C4020, 6) };
        for (int i = 0; i < original.Length; i++)
            if (original[i] != nor.Data[i])
                Assert.True(allowed.Any(a => i >= a.Start && i < a.Start + a.Length), $"Unexpected change at 0x{i:X}");

        var after = nor.ReadInfo();
        Assert.Equal(info.Family, after.Family);
        Assert.NotEqual(info.Edition, after.Edition);
        Assert.Equal("AJ163221892", after.ConsoleSerial);
        Assert.Equal(0xFF, nor.ReadBytes(0x1C7220, 1)[0]);
    }

    [Theory]
    [InlineData("PS5 Slim 06.06.2026.bin", ConsoleEdition.Disc)]
    [InlineData("PS5 Slim - 8th April 2025.bin", ConsoleEdition.Digital)]
    public void SlimDiscAndDigitalShareTheFlag(string name, ConsoleEdition edition)
    {
        var nor = NorFile.Load(PathOf(name));
        Assert.Equal(ConsoleEditions.Slim, nor.ReadBytes(0x1C7010, 4));
        Assert.Equal(edition, nor.ReadInfo().Edition);
    }

    [Fact]
    public void EveryBuiltInProfileHasABundledSkeleton()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var p in SkeletonProfile.BuiltIn)
            {
                var path = Path.Combine(dir, p.SkeletonFile);
                Assert.True(SkeletonLibrary.EnsureExtracted(path), p.SkeletonFile);
                Assert.True(NorValidator.ValidateFile(path).IsValid);
                var info = NorFile.Load(path).ReadInfo();
                Assert.True(ModelNumber.TryParse(info.Model, out var m));
                Assert.Matches(p.Models.Replace("xx", @"\d\d"), $"CFI-{m.Series}{m.RegionCode}");
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void BuildsASlimFromItsSkeletonWithAnotherConsolesValues()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var profile = SkeletonProfile.BuiltIn.Single(p => p.Id == "ps5-slim-20xx");
            var skeleton = Path.Combine(dir, profile.SkeletonFile);
            SkeletonLibrary.EnsureExtracted(skeleton);
            var donor = NorFile.Load(PathOf("PS5 Slim - 8th April 2025.bin"));

            var result = SkeletonBuilder.Build(new SkeletonBuildRequest
            {
                Profile = profile, Layout = NorLayout.Standard, SkeletonPath = skeleton, Donor = donor,
            });

            var built = result.Nor.ReadInfo();
            var expected = donor.ReadInfo();
            Assert.Equal(expected.ConsoleSerial, built.ConsoleSerial);
            Assert.Equal(expected.MotherboardSerial, built.MotherboardSerial);
            Assert.Equal(expected.Model, built.Model);
            Assert.Equal(expected.WifiMac, built.WifiMac);
            Assert.Equal(expected.LanMac, built.LanMac);
            Assert.Equal(ConsoleEdition.Digital, built.Edition);
            Assert.Equal(ConsoleEditions.Slim, result.Nor.ReadBytes(0x1C7010, 4));
            Assert.Empty(result.Warnings);
        }
        finally { Directory.Delete(dir, true); }
    }

    private static SkeletonBuildResult BuildFrom(string profileId, string donorName, NorEdits? manual = null)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var profile = SkeletonProfile.BuiltIn.Single(p => p.Id == profileId);
            var skeleton = Path.Combine(dir, profile.SkeletonFile);
            SkeletonLibrary.EnsureExtracted(skeleton);
            return SkeletonBuilder.Build(new SkeletonBuildRequest
            {
                Profile = profile, Layout = NorLayout.Standard, SkeletonPath = skeleton,
                Donor = NorFile.Load(PathOf(donorName)), Manual = manual ?? new(),
            });
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("ps5-10xx", "PS5 Slim 06.06.2026.bin")]
    [InlineData("ps5-12xx", "PS5 Pro.bin")]
    [InlineData("ps5-slim-20xx", "EDM-010 Disc Edition - F10B01XW412984826.bin")]
    [InlineData("ps5-slim-21xx", "PS5 Pro.bin")]
    [InlineData("ps5-pro", "PS5 Slim 06.06.2026.bin")]
    [InlineData("ps5-pro", "Digital Edition.bin")]
    public void RefusesAnOldDumpFromAnotherFamily(string profileId, string donor)
    {
        var ex = Assert.Throws<InvalidDataException>(() => BuildFrom(profileId, donor));
        Assert.Contains("needs a", ex.Message);
    }

    [Fact]
    public void OriginalBoardsShareNors()
    {
        // A 10xx dump's values on a 12xx skeleton is fine: original NORs work across 10xx, 11xx and 12xx.
        const string donor = "EDM-010 Disc Edition - F10B01XW412984826.bin";
        var result = BuildFrom("ps5-12xx", donor);
        Assert.Equal(NorFile.Load(PathOf(donor)).ReadInfo().ConsoleSerial, result.Nor.ReadInfo().ConsoleSerial);
        Assert.Contains(result.Warnings, w => w.Contains("SU-101312"));
    }

    [Fact]
    public void SlimBoardsShareNors()
    {
        var result = BuildFrom("ps5-slim-20xx", "EDM-050 - CFI-2116 Slim 05.12.26 Working (SN E559016DK1085032).bin");
        Assert.Equal(ConsoleFamily.Slim, result.Nor.ReadInfo().Family);
    }

    [Fact]
    public void RefusesASkeletonFromAnotherFamily()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var skeleton = Path.Combine(dir, "wrong.bin");
            File.Copy(PathOf("PS5 Pro.bin"), skeleton);
            var profile = SkeletonProfile.BuiltIn.Single(p => p.Id == "ps5-11xx");
            var ex = Assert.Throws<InvalidDataException>(() => SkeletonBuilder.Build(new SkeletonBuildRequest
            {
                Profile = profile, Layout = NorLayout.Standard, SkeletonPath = skeleton,
            }));
            Assert.Contains("PS5 Pro", ex.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("Digital Edition.bin", "CFI-2016 B01Y")]
    [InlineData("PS5 Slim 06.06.2026.bin", "CFI-1016A 01Y")]
    [InlineData("PS5 Slim 06.06.2026.bin", "CFI-7021 B01Y")]
    [InlineData("PS5 Pro.bin", "CFI-1216A 01Y")]
    public void RefusesAModelFromAnotherFamily(string name, string model)
    {
        var nor = NorFile.Load(PathOf(name));
        var before = nor.Data.ToArray();
        Assert.Throws<InvalidOperationException>(() => nor.Apply(new NorEdits { Model = model }));
        Assert.Equal(before, nor.Data.ToArray());
    }

    [Fact]
    public void AcceptsAnotherOriginalModelOnAnOriginalNor()
    {
        var nor = NorFile.Load(PathOf("EDM-010 Disc Edition - F10B01XW412984826.bin"));
        nor.Apply(new NorEdits { Model = "CFI-1216A 01Y" });
        Assert.Equal("CFI-1216A 01Y", nor.ReadInfo().Model);
    }

    [Theory]
    [InlineData("PS5 Pro.bin")]
    [InlineData("PS5 Pro VSM-010 CXD90069GG.bin")]
    public void ProIgnoresTheRegion(string name) =>
        Assert.Equal("Not used on Pro", NorFile.Load(PathOf(name)).ReadInfo().Region);

    [Fact]
    public void SerialsAreOptionalOffOriginalDiscConsoles()
    {
        var empty = new NorEdits { ConsoleSerial = null };
        var slim = BuildFrom("ps5-slim-20xx", "PS5 Slim 06.06.2026.bin", empty);
        Assert.DoesNotContain(slim.Warnings, w => w.Contains("serial"));
        var digital = BuildFrom("ps5-11xx", "PS5 CFI-1116A 9.20 Digital Edition.bin");
        Assert.Contains(digital.Warnings, w => w.Contains("disc drive won't work"));
        Assert.DoesNotContain(digital.Warnings, w => w.Contains("SU-101312"));
    }

    private static byte[] WithoutConsoleSerial(string name)
    {
        var data = File.ReadAllBytes(PathOf(name));
        Array.Fill(data, (byte)0x00, 0x1C7210, 16);
        data[0x1C7220] = 0xFF;
        return data;
    }

    [Theory]
    [InlineData("ConsoleSerial")]
    [InlineData("MotherboardSerial")]
    public void RefusesToBlankASerial(string field)
    {
        var nor = NorFile.Load(PathOf("PS5 Pro.bin"));
        var before = nor.Data.ToArray();
        var edits = field == "ConsoleSerial" ? new NorEdits { ConsoleSerial = "  " } : new NorEdits { MotherboardSerial = "" };
        var ex = Assert.Throws<ArgumentException>(() => nor.Apply(edits));
        Assert.Contains("won't power on", ex.Message);
        Assert.Equal(before, nor.Data.ToArray());
    }

    [Fact]
    public void WarnsWhenADumpHasNoSerial()
    {
        var info = new NorFile(WithoutConsoleSerial("PS5 Slim 06.06.2026.bin")).ReadInfo();
        Assert.Equal("", info.ConsoleSerial);
        Assert.Contains(info.Warnings, w => w.Contains("no console serial") && w.Contains("won't power on"));
    }

    [Fact]
    public void WontBuildANorWithoutASerial()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var skeleton = Path.Combine(dir, "blank-serial.bin");
            File.WriteAllBytes(skeleton, WithoutConsoleSerial("PS5 Slim 06.06.2026.bin"));
            var profile = SkeletonProfile.BuiltIn.Single(p => p.Id == "ps5-slim-20xx");
            var request = new SkeletonBuildRequest { Profile = profile, Layout = NorLayout.Standard, SkeletonPath = skeleton };

            var ex = Assert.Throws<InvalidDataException>(() => SkeletonBuilder.Build(request));
            Assert.Contains("no console serial", ex.Message);

            // Any serial will do on a Slim, so typing one in fixes it.
            var ok = SkeletonBuilder.Build(request with { Manual = new NorEdits { ConsoleSerial = "E559016DK1085032" } });
            Assert.Equal("E559016DK1085032", ok.Nor.ReadInfo().ConsoleSerial);
        }
        finally { Directory.Delete(dir, true); }
    }
}

internal static class Repo
{
    public static string Root { get; } = Find();

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PS5NorModifier.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
