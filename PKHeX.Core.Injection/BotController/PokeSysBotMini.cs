using System;
using System.Collections.Generic;

namespace PKHeX.Core.Injection;

/// <summary>
/// A miniature bot controller for Pokémon games, interacting via an <see cref="ICommunicator"/> interface.
/// 用于宝可梦游戏的微型机器人控制器，通过 <see cref="ICommunicator"/> 接口进行交互。
/// </summary>
public sealed class PokeSysBotMini(LiveHeXVersion lv, ICommunicator communicator) : InjectionBase
{
    public readonly long BoxStart = RamOffsets.GetB1S1Offset(lv);
    public readonly int SlotSize = RamOffsets.GetSlotSize(lv);
    public readonly int SlotCount = RamOffsets.GetSlotCount(lv);
    public readonly int GapSize = RamOffsets.GetGapSize(lv);
    public readonly LiveHeXVersion Version = lv;
    public readonly ICommunicator com = communicator;
    public readonly InjectionBase Injector = GetInjector(lv);
    public bool Connected => com.Connected;

    /// <summary>
    /// Calculates the memory offset for a specific slot.
    /// 计算特定槽位的内存偏移量。
    /// </summary>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <param name="slot">The slot index. / 槽位索引。</param>
    /// <returns>The calculated memory offset. / 计算出的内存偏移量。</returns>
    public ulong GetSlotOffset(int box, int slot)
    {
        ValidateSlotIndex(slot);
        return checked(GetBoxOffset(box) + (ulong)(SlotSize + GapSize) * (ulong)slot);
    }

    /// <summary>
    /// Calculates the memory offset for a specific box.
    /// 计算特定箱子的内存偏移量。
    /// </summary>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <returns>The calculated memory offset. / 计算出的内存偏移量。</returns>
    public ulong GetBoxOffset(int box)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(box);
        if (BoxStart <= 0) throw new InvalidOperationException("No valid fixed box offset for this version.");
        return checked((ulong)BoxStart + (ulong)(SlotSize + GapSize) * (ulong)SlotCount * (ulong)box);
    }

    private void ValidateSlotIndex(int slot)
    {
        if ((uint)slot >= (uint)SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
    }

    private void ValidateWrite(int box)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(box);
        if (!Connected || Version == LiveHeXVersion.Unknown)
            throw new InvalidOperationException("No validated connected game session.");
    }

    /// <summary>
    /// Reads data from a specific slot.
    /// 从特定槽位读取数据。
    /// </summary>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <param name="slot">The slot index. / 槽位索引。</param>
    /// <returns>The data read from the slot. / 从槽位读取的数据。</returns>
    public Span<byte> ReadSlot(int box, int slot) => Injector.ReadSlot(this, box, slot);

    /// <summary>
    /// Reads data representing an entire box.
    /// 读取代表整个箱子的数据。
    /// </summary>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <param name="len">The length of data to read. / 要读取的数据长度。</param>
    /// <returns>The data read from the box. / 从箱子读取的数据。</returns>
    public Span<byte> ReadBox(int box, int len)
    {
        var allpkm = new List<byte[]>();
        return Injector.ReadBox(this, box, len, allpkm);
    }

    /// <summary>
    /// Sends data to a specific slot.
    /// 将数据发送到特定槽位。
    /// </summary>
    /// <param name="data">The data to send. / 要发送的数据。</param>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <param name="slot">The slot index. / 槽位索引。</param>
    public void SendSlot(ReadOnlySpan<byte> data, int box, int slot)
    {
        ValidateWrite(box);
        ValidateSlotIndex(slot);
        int expected = GameSlotLayout.GetWritePayloadSize(Version);
        if (data.Length != expected)
            throw new System.IO.InvalidDataException($"Slot payload length {data.Length}; expected {expected}.");
        Injector.SendSlot(this, data, box, slot);
    }

    public void SendBox(Span<byte> boxData, int box)
    {
        ValidateWrite(box);
        GameSlotLayout.ValidateBoxPayload(Version, boxData.Length);
        Injector.SendBox(this, boxData, box);
    }

    /// <summary>
    /// Reads data from a specific memory offset with the default slot size.
    /// 使用默认槽位大小从特定内存偏移量读取数据。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <returns>The read data. / 读取的数据。</returns>
    public Span<byte> ReadOffset(ulong offset) => com.ReadBytes(offset, SlotSize);
}
