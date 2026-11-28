using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PKHeX.Core.Injection;
using Xunit;

namespace AutoModTests;

public static class LiveHexProtocolSafetyTests
{
    // No device connection: capture every write and explicitly supply read responses.
    private sealed class FakeCommunicator : ICommunicatorNX
    {
        public bool Connected { get; set; } = true;
        public int Port { get; set; }
        public string IP { get; set; } = "";
        public InjectorCommunicationType Protocol { get; set; }
        public ulong HeapBase = 0x10000000;
        public Func<ulong, int, byte[]> HeapRead = (_, n) => new byte[n];
        public Func<ulong, int, byte[]> MainRead = (_, n) => new byte[n];
        public Func<ulong, int, byte[]> AbsoluteRead = (_, n) => new byte[n];
        public readonly List<(string Kind, ulong Address, byte[] Data)> Writes = new();
        public void Connect() => Connected = true;
        public void Disconnect() => Connected = false;
        public Span<byte> ReadBytes(ulong offset, int length) => HeapRead(offset, length);
        public byte[] ReadBytesMain(ulong offset, int length) => MainRead(offset, length);
        public byte[] ReadBytesAbsolute(ulong offset, int length) => AbsoluteRead(offset, length);
        public byte[] ReadBytesAbsoluteMulti(Dictionary<ulong, int> offsets) =>
            offsets.SelectMany(x => AbsoluteRead(x.Key, x.Value)).ToArray();
        public void WriteBytes(ReadOnlySpan<byte> data, ulong offset) => Writes.Add(("heap", offset, data.ToArray()));
        public void WriteBytesMain(ReadOnlySpan<byte> data, ulong offset) => Writes.Add(("main", offset, data.ToArray()));
        public void WriteBytesAbsolute(ReadOnlySpan<byte> data, ulong offset) => Writes.Add(("absolute", offset, data.ToArray()));
        public ulong GetHeapBase() => HeapBase;
        public string GetBotbaseVersion() => "test";
        public string GetTitleID() => "test";
        public string GetGameInfo(string info) => "test";
        public bool IsProgramRunning(ulong pid) => true;
    }

    private static byte[] Ptr(ulong value)
    {
        byte[] data = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(data, value);
        return data;
    }

    [Theory]
    [InlineData(LiveHeXVersion.XY_v150)]
    [InlineData(LiveHeXVersion.SWSH_v132)]
    [InlineData(LiveHeXVersion.LGPE_v102)]
    [InlineData(LiveHeXVersion.BD_v130)]
    [InlineData(LiveHeXVersion.SV_v400)]
    [InlineData(LiveHeXVersion.LA_v111)]
    [InlineData(LiveHeXVersion.ZA_v202)]
    [InlineData(LiveHeXVersion.FRLG_E_v100)]
    public static void InvalidWritesNeverReachTransport(LiveHeXVersion version)
    {
        var com = new FakeCommunicator();
        var bot = new PokeSysBotMini(version, com);
        byte[] data = new byte[GameSlotLayout.GetWritePayloadSize(version)];
        Assert.Throws<ArgumentOutOfRangeException>(() => bot.SendSlot(data, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => bot.SendSlot(data, 0, bot.SlotCount));
        Assert.Throws<InvalidDataException>(() => bot.SendSlot(new byte[data.Length - 1], 0, 0));
        Assert.Throws<InvalidDataException>(() => bot.SendBox(new byte[bot.SlotSize * bot.SlotCount - 1], 0));
        com.Connected = false;
        Assert.Throws<InvalidOperationException>(() => bot.SendSlot(data, 0, 0));
        Assert.Empty(com.Writes);
    }

    [Theory]
    [InlineData(LiveHeXVersion.XY_v150)]
    [InlineData(LiveHeXVersion.SWSH_v132)]
    public static void FixedLayoutWritesCorrectBoxAndSlot(LiveHeXVersion version)
    {
        var com = new FakeCommunicator();
        var bot = new PokeSysBotMini(version, com);
        byte[] data = Enumerable.Repeat((byte)0x5A, bot.SlotSize).ToArray();
        bot.SendSlot(data, 2, 3);
        var write = Assert.Single(com.Writes);
        Assert.Equal((ulong)bot.BoxStart + (ulong)(2 * bot.SlotCount + 3) * (ulong)bot.SlotSize, write.Address);
        Assert.Equal(data, write.Data);
    }

    [Fact]
    public static void LGPEPreservesGapAndSplitsSlot()
    {
        var com = new FakeCommunicator();
        var bot = new PokeSysBotMini(LiveHeXVersion.LGPE_v102, com);
        byte[] data = Enumerable.Range(0, bot.SlotSize).Select(i => (byte)i).ToArray();
        bot.SendSlot(data, 1, 2);
        ulong address = (ulong)bot.BoxStart + (ulong)(bot.SlotCount + 2) * (ulong)(bot.SlotSize + bot.GapSize);
        int stored = bot.SlotSize - 0x1C;
        Assert.Equal(2, com.Writes.Count);
        Assert.Equal(address, com.Writes[0].Address);
        Assert.Equal(data[..stored], com.Writes[0].Data);
        Assert.Equal(address + (ulong)stored + 0x70, com.Writes[1].Address);
        Assert.Equal(data[stored..], com.Writes[1].Data);
    }

    [Theory]
    [InlineData(LiveHeXVersion.SV_v400)]
    [InlineData(LiveHeXVersion.LA_v111)]
    [InlineData(LiveHeXVersion.ZA_v202)]
    public static void NullPointerCannotWrite(LiveHeXVersion version)
    {
        var com = new FakeCommunicator();
        var bot = new PokeSysBotMini(version, com);
        Assert.Throws<InvalidDataException>(() => bot.SendSlot(new byte[GameSlotLayout.GetWritePayloadSize(version)], 0, 0));
        Assert.Empty(com.Writes);
    }

    [Fact]
    public static void PointerChainDoesNotSkipRepeatedOffset()
    {
        var com = new FakeCommunicator();
        com.MainRead = (_, _) => Ptr(0x10001000);
        ulong seen = 0;
        com.AbsoluteRead = (address, _) => { seen = address; return Ptr(0x10002000); };
        Assert.Equal(0x2000UL, com.GetPointerAddress("[[main+10]+10]"));
        Assert.Equal(0x10001010UL, seen);
    }

    [Fact]
    public static void PointerBelowHeapCannotWrap()
    {
        var com = new FakeCommunicator();
        com.MainRead = (_, _) => Ptr(0x1000);
        com.AbsoluteRead = (_, _) => Ptr(0x2000);
        Assert.Equal(0UL, com.GetPointerAddress("[[main+10]+20]"));
    }

    [Fact]
    public static void ZAValidSyntheticPointerWritesOnlyDeclaredPayload()
    {
        var com = new FakeCommunicator();
        com.MainRead = (_, _) => Ptr(0x10001000);
        com.AbsoluteRead = (_, _) => Ptr(0x10002000);
        var bot = new PokeSysBotMini(LiveHeXVersion.ZA_v202, com);
        byte[] data = new byte[345];
        data[344] = 1;
        bot.SendSlot(data, 1, 2);
        var write = Assert.Single(com.Writes);
        Assert.Equal(0x2000UL + 32UL * 408, write.Address);
        Assert.Equal(345, write.Data.Length);
        Assert.Equal(data, write.Data);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public static void BDSPRejectsNullOrDuplicateSlotPointersBeforeAnyWrite(bool duplicate)
    {
        var com = new FakeCommunicator();
        com.MainRead = (_, _) => Ptr(0x10001000);
        com.HeapRead = (_, length) =>
        {
            byte[] data = new byte[length];
            BinaryPrimitives.WriteUInt64LittleEndian(data, 0x20000000);
            return data;
        };
        com.AbsoluteRead = (address, length) =>
        {
            if (length == 8) return Ptr(0x10002000);
            var data = new byte[length];
            for (int i = 0; i < length / 8; i++)
                BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(i * 8), duplicate ? 0x30000000UL : i == 1 ? 0UL : 0x30000000UL + (ulong)i * 0x1000);
            return data;
        };
        var bot = new PokeSysBotMini(LiveHeXVersion.BD_v130, com);
        Assert.Throws<InvalidDataException>(() => bot.SendBox(new byte[bot.SlotCount * bot.SlotSize], 0));
        Assert.Empty(com.Writes);
    }

    [Fact]
    public static void FRLGSecondBoxSlotUsesBoxIndex()
    {
        var com = new FakeCommunicator();
        com.HeapRead = (_, length) =>
        {
            var data = new byte[length];
            BinaryPrimitives.WriteUInt32LittleEndian(data, 0x2020000 + 0x1000);
            return data;
        };
        var bot = new PokeSysBotMini(LiveHeXVersion.FRLG_E_v100, com);
        bot.SendSlot(new byte[bot.SlotSize], 1, 2);
        Assert.Equal(0x1209000UL + 4 + 32UL * 80, Assert.Single(com.Writes).Address);
    }

    [Fact]
    public static void FRLGRejectsPointerUnderflow()
    {
        var com = new FakeCommunicator();
        var bot = new PokeSysBotMini(LiveHeXVersion.FRLG_E_v100, com);
        Assert.Throws<InvalidDataException>(() => bot.SendSlot(new byte[bot.SlotSize], 0, 0));
        Assert.Empty(com.Writes);
    }
}
