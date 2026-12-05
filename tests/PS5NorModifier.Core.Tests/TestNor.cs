using System.Text;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.Core.Tests;

/// <summary>
/// Builds a 2 MiB dump laid out like real PS5 NORs (from NeoProgrammer views of 11xx dumps):
/// the Sony header at 0, FF filler, and the identity block around 0x1C7200.
/// </summary>
internal static class TestNor
{
    public const string ShortSerial = "AJ163221892";
    public const string LongSerial = "G22201W9D16904457";

    public static byte[] Create(byte[]? flag = null, string serial = LongSerial,
        string mobo = "AB002502223057A0", string model = "CFI-1116A 01Y")
    {
        var data = new byte[0x200000];
        Array.Fill(data, (byte)0xFF);
        Encoding.ASCII.GetBytes(NorValidator.SonyHeader).CopyTo(data, 0);

        void Put(long off, params byte[] bytes) => bytes.CopyTo(data, off);
        void Zero(long off, int len) => Array.Clear(data, (int)off, len);

        // Edition block: flag at 0x1C7010, zeros at 0x1C7030 (only the first offset holds a flag on real dumps).
        Zero(0x1C7008, 0x20);
        Put(0x1C7010, flag ?? ConsoleEditions.OriginalDisc);
        Zero(0x1C7028, 0x10);
        Put(0x1C7034, 0x07, 0x07, 0x07, 0x07);

        Put(0x1C7200, Encoding.ASCII.GetBytes(mobo));
        WriteSerial(data, serial);
        // Model at 0x1C7230 (after 10 FF bytes from 0x1C7226), padded with 00.
        Zero(0x1C7230, 0x22);
        Put(0x1C7230, Encoding.ASCII.GetBytes(model));
        Put(0x1C7252, Encoding.ASCII.GetBytes("0000027418978"));

        Put(0x1C73C0, 0xBC, 0x33, 0x29, 0xF2, 0x49, 0x4E, 0xBC, 0x33, 0x29, 0xF2, 0x49, 0x4F, 0xBC, 0x33, 0x29, 0xF2, 0x49, 0x50);
        Put(0x1C4020, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF);
        return data;
    }

    /// <summary>Serial bytes as found in real dumps: 00-padded to 16 bytes, byte 17 FF when unused.</summary>
    public static void WriteSerial(byte[] data, string serial)
    {
        for (int i = 0; i < 17; i++)
            data[0x1C7210 + i] = i < serial.Length ? (byte)serial[i] : i < 16 ? (byte)0x00 : (byte)0xFF;
    }
}
