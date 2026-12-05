using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.Core.Tests;

public class ValidationTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private string Write(string name, byte[] data)
    {
        var p = Path.Combine(_dir, name);
        File.WriteAllBytes(p, data);
        return p;
    }

    [Fact]
    public void AcceptsARealLookingDump() =>
        Assert.True(NorValidator.ValidateFile(Write("ok.BIN", TestNor.Create())).IsValid);

    [Fact]
    public void RejectsWrongExtension()
    {
        var r = NorValidator.ValidateFile(Write("dump.img", TestNor.Create()));
        Assert.False(r.IsValid);
        Assert.Contains(r.Errors, e => e.Contains(".bin"));
    }

    [Fact]
    public void RejectsMissingSonyHeader()
    {
        var data = TestNor.Create();
        data[0] = (byte)'X';
        var r = NorValidator.ValidateFile(Write("bad.bin", data));
        Assert.False(r.IsValid);
        Assert.Contains(r.Errors, e => e.Contains("SONY COMPUTER ENTERTAINMENT INC"));
    }

    [Fact]
    public void RejectsBlankFile()
    {
        var r = NorValidator.ValidateFile(Write("blank.bin", Enumerable.Repeat((byte)0xFF, 0x200000).ToArray()));
        Assert.False(r.IsValid);
        Assert.Contains("blank", r.Summary);
    }

    [Fact]
    public void WarnsButAcceptsSlightlyWrongSize()
    {
        var data = TestNor.Create();
        Array.Resize(ref data, data.Length + 512);
        var r = NorValidator.ValidateFile(Write("odd.bin", data));
        Assert.True(r.IsValid);
        Assert.NotEmpty(r.Warnings);
    }

    [Theory]
    [InlineData("CFI-1015A 01Y", "15", ConsoleEdition.Disc, " 01Y")]
    [InlineData("CFI-2016 B01Y", "16", ConsoleEdition.Digital, "01Y")]
    [InlineData("CFI-7021 B01Y", "21", ConsoleEdition.Digital, "01Y")]
    public void ParsesModelNumbers(string text, string region, ConsoleEdition edition, string suffix)
    {
        Assert.True(ModelNumber.TryParse(text, out var m));
        Assert.Equal(region, m.RegionCode);
        Assert.Equal(edition, m.Edition);
        Assert.Equal(suffix, m.Suffix);
        Assert.Equal(text, m.ToString());
    }

    [Fact]
    public void ChangesRegionAndEditionKeepingSuffix()
    {
        ModelNumber.TryParse("CFI-1015A 01Y", out var m);
        Assert.Equal("CFI-1003B 01Y", (m with { RegionCode = "03" }).WithEdition(ConsoleEdition.Digital).ToString());
        ModelNumber.TryParse("CFI-2016 A01Y", out var slim);
        Assert.Equal("CFI-2003 B01Y", (slim with { RegionCode = "03" }).WithEdition(ConsoleEdition.Digital).ToString());
    }
}
