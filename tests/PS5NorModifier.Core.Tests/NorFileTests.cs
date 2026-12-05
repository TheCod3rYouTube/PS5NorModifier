using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.Core.Tests;

public class NorFileTests
{
    [Fact]
    public void ReadsAllValues()
    {
        var info = new NorFile(TestNor.Create()).ReadInfo();
        Assert.Equal(ConsoleFamily.Original, info.Family);
        Assert.Equal(ConsoleEdition.Disc, info.Edition);
        Assert.Equal(TestNor.LongSerial, info.ConsoleSerial);
        Assert.Equal("AB002502223057A0", info.MotherboardSerial);
        Assert.Equal("CFI-1116A 01Y", info.Model);
        Assert.Equal("Europe / Middle East / Africa", info.Region);
        Assert.Equal("BC:33:29:F2:49:4E", info.WifiMac);
        Assert.Equal("AA:BB:CC:DD:EE:FF", info.LanMac);
        Assert.Empty(info.Warnings);
    }

    [Fact]
    public void OriginalEditionChangesOnlyTheFlag()
    {
        var nor = new NorFile(TestNor.Create());
        var log = nor.Apply(new NorEdits { Edition = ConsoleEdition.Digital });
        Assert.Single(log);
        Assert.Equal(ConsoleEditions.OriginalDigital, nor.ReadBytes(0x1C7010, 4));
        Assert.Equal(new byte[4], nor.ReadBytes(0x1C7030, 4));
        Assert.Equal("CFI-1116A 01Y", nor.ReadInfo().Model); // letter is the caller's choice on original consoles
        Assert.Equal(ConsoleEdition.Digital, nor.ReadInfo().Edition);
    }

    [Theory]
    [InlineData(0x22, "CFI-2016 A01Y", ConsoleFamily.Slim)]
    [InlineData(0xA2, "CFI-7021 A01Y", ConsoleFamily.Pro)]
    public void SlimAndProEditionChangesOnlyTheModelLetter(byte first, string model, ConsoleFamily family)
    {
        byte[] flag = [first, 0x01, 0x01, 0x01];
        var nor = new NorFile(TestNor.Create(flag, model: model));
        Assert.Equal(family, nor.ReadInfo().Family);
        Assert.Equal(ConsoleEdition.Disc, nor.ReadInfo().Edition);

        nor.Apply(new NorEdits { Edition = ConsoleEdition.Digital });

        Assert.Equal(flag, nor.ReadBytes(0x1C7010, 4)); // flag untouched
        Assert.Equal(model.Replace(" A", " B"), nor.ReadInfo().Model);
        Assert.Equal(ConsoleEdition.Digital, nor.ReadInfo().Edition);
    }

    [Fact]
    public void RefusesToChangeEditionWithAnUnknownFlag()
    {
        var data = TestNor.Create();
        Array.Clear(data, 0x1C7010, 4);
        Assert.Throws<InvalidOperationException>(() => new NorFile(data).Apply(new NorEdits { Edition = ConsoleEdition.Digital }));
    }

    [Fact]
    public void ShortSerialOverLongMatchesARealShortSerialDump()
    {
        var nor = new NorFile(TestNor.Create(serial: TestNor.LongSerial));
        nor.Apply(new NorEdits { ConsoleSerial = TestNor.ShortSerial });

        var expected = TestNor.Create(serial: TestNor.ShortSerial);
        Assert.Equal(expected.AsSpan(0x1C7200, 0x60).ToArray(), nor.ReadBytes(0x1C7200, 0x60));
        Assert.Equal(TestNor.ShortSerial, nor.ReadInfo().ConsoleSerial);
        Assert.Equal(0xFF, nor.ReadBytes(0x1C7220, 1)[0]);
    }

    [Fact]
    public void LongSerialOverShortMatchesARealLongSerialDump()
    {
        var nor = new NorFile(TestNor.Create(serial: TestNor.ShortSerial));
        nor.Apply(new NorEdits { ConsoleSerial = TestNor.LongSerial });
        var expected = TestNor.Create(serial: TestNor.LongSerial);
        Assert.Equal(expected.AsSpan(0x1C7200, 0x60).ToArray(), nor.ReadBytes(0x1C7200, 0x60));
    }

    [Fact]
    public void ModelIsWrittenAt0x1C7230AndLeavesTheFillerAlone()
    {
        var nor = new NorFile(TestNor.Create());
        nor.Apply(new NorEdits { Model = "CFI-1015B 01Y" });
        Assert.Equal("CFI-1015B 01Y", nor.ReadInfo().Model);
        Assert.All(nor.ReadBytes(0x1C7221, 15), b => Assert.Equal(0xFF, b));
        Assert.All(nor.ReadBytes(0x1C7230 + 13, 32 - 13), b => Assert.Equal(0x00, b));
        Assert.Equal("0000027418978"u8.ToArray(), nor.ReadBytes(0x1C7252, 13));
    }

    [Fact]
    public void WifiMacWritesThreeConsecutiveAddresses()
    {
        var nor = new NorFile(TestNor.Create());
        var log = nor.Apply(new NorEdits { WifiMac = "00:11:22:33:44:FF" });
        Assert.Equal(Hex.FromHex("0011223344FF" + "001122334500" + "001122334501"), nor.ReadBytes(0x1C73C0, 18));
        Assert.Contains("00:11:22:33:45:01", log[0]);
    }

    [Fact]
    public void WritesFields()
    {
        var nor = new NorFile(TestNor.Create());
        nor.Apply(new NorEdits { MotherboardSerial = "AB001B01234546A0", LanMac = "0a0b0c0d0e0f" });
        var info = nor.ReadInfo();
        Assert.Equal("AB001B01234546A0", info.MotherboardSerial);
        Assert.Equal("0A:0B:0C:0D:0E:0F", info.LanMac);
    }

    [Fact]
    public void UnchangedValuesProduceNoLog() =>
        Assert.Empty(new NorFile(TestNor.Create()).Apply(new NorEdits { ConsoleSerial = TestNor.LongSerial, WifiMac = "BC:33:29:F2:49:4E" }));

    [Fact]
    public void RejectsValuesThatDoNotFit()
    {
        var nor = new NorFile(TestNor.Create());
        Assert.Throws<ArgumentException>(() => nor.Apply(new NorEdits { ConsoleSerial = new string('X', 18) }));
        Assert.Throws<ArgumentException>(() => nor.Apply(new NorEdits { WifiMac = "11:22:33" }));
    }

    [Fact]
    public void WarnsAboutUnexpectedFiles()
    {
        var info = new NorFile(new byte[1024]).ReadInfo();
        Assert.Equal(ConsoleFamily.Unknown, info.Family);
        Assert.NotEmpty(info.Warnings);
    }

    [Fact]
    public void SaveRoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nor-{Guid.NewGuid():N}.bin");
        try
        {
            var nor = new NorFile(TestNor.Create());
            nor.Apply(new NorEdits { Model = "CFI-1102A" });
            nor.Save(path);
            Assert.Equal("CFI-1102A", NorFile.Load(path).ReadInfo().Model);
        }
        finally { File.Delete(path); }
    }
}
