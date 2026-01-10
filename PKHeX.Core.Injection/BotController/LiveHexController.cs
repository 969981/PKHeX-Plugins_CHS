using System;

namespace PKHeX.Core.Injection;

/// <summary>
/// Controls the LiveHeX functionality, bridging the save file, editor, and the bot.
/// 控制 LiveHeX 功能，连接存档文件、编辑器和机器人。
/// </summary>
public sealed class LiveHeXController
{
    private readonly ISaveFileProvider SAV;

    /// <summary>
    /// The PKM editor interface.
    /// PKM 编辑器接口。
    /// </summary>
    public readonly IPKMView Editor;

    /// <summary>
    /// The bot instance used for communication.
    /// 用于通信的机器人实例。
    /// </summary>
    public PokeSysBotMini Bot;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveHeXController"/> class.
    /// 初始化 <see cref="LiveHeXController"/> 类的新实例。
    /// </summary>
    /// <param name="boxes">The save file provider containing box data. / 包含箱子数据的存档文件提供程序。</param>
    /// <param name="editor">The PKM editor interface. / PKM 编辑器接口。</param>
    /// <param name="ict">The injector communication type. / 注入器通信类型。</param>
    public LiveHeXController(ISaveFileProvider boxes, IPKMView editor, InjectorCommunicationType ict)
    {
        SAV = boxes;
        Editor = editor;
        var ValidVers = RamOffsets.GetValidVersions(boxes.SAV);
        var com = RamOffsets.GetCommunicator(SAV.SAV, ict);
        Bot = new PokeSysBotMini(ValidVers[0], com);
    }

    /// <summary>
    /// Updates the box view when the active box changes.
    /// 当活动箱子更改时更新箱子视图。
    /// </summary>
    /// <param name="box">The new box index. / 新的箱子索引。</param>
    public void ChangeBox(int box)
    {
        if (!Bot.Connected)
            return;

        var sav = SAV.SAV;
        if ((uint)box >= sav.BoxCount)
            return;

        ReadBox(box);
    }

    /// <summary>
    /// Reads the entire box from the game and updates the save file.
    /// 从游戏中读取整个箱子并更新存档文件。
    /// </summary>
    /// <param name="box">The box index to read. / 要读取的箱子索引。</param>
    public void ReadBox(int box)
    {
        var sav = SAV.SAV;
        var len = sav.BoxSlotCount * (RamOffsets.GetSlotSize(Bot.Version) + RamOffsets.GetGapSize(Bot.Version));
        var data = Bot.ReadBox(box, len);
        if (data.Length == 0)
            return;
        sav.SetBoxBinary(data, box);
        SAV.ReloadSlots();
    }

    /// <summary>
    /// Writes the current box data to the game.
    /// 将当前箱子数据写入游戏。
    /// </summary>
    /// <param name="box">The box index to write. / 要写入的箱子索引。</param>
    public void WriteBox(int box)
    {
        var boxData = SAV.SAV.GetBoxBinary(box);
        Bot.SendBox(boxData, box);
    }

    /// <summary>
    /// Writes the currently viewed PKM to a specific slot in the game.
    /// 将当前查看的 PKM 写入游戏中的特定槽位。
    /// </summary>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <param name="slot">The slot index. / 槽位索引。</param>
    public void WriteActiveSlot(int box, int slot)
    {
        var pkm = Editor.PreparePKM();
        pkm.ResetPartyStats();
        SAV.SAV.AdaptToSaveFile(pkm);
        var data = RamOffsets.WriteBoxData(Bot.Version) ? pkm.EncryptedBoxData : pkm.EncryptedPartyData;
        Bot.SendSlot(data, box, slot);
    }

    /// <summary>
    /// Reads a specific slot from the game and populates the editor.
    /// 从游戏中读取特定槽位并填充编辑器。
    /// </summary>
    /// <param name="box">The box index. / 箱子索引。</param>
    /// <param name="slot">The slot index. / 槽位索引。</param>
    public void ReadActiveSlot(int box, int slot)
    {
        var data = Bot.ReadSlot(box, slot);
        var pkm = SAV.SAV.GetDecryptedPKM(data.ToArray());
        Editor.PopulateFields(pkm);
    }

    /// <summary>
    /// Reads PKM data from a specific memory offset and populates the editor.
    /// 从特定内存偏移量读取 PKM 数据并填充编辑器。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="method">The read method (Heap, Main, or Absolute). / 读取方法（堆、主内存或绝对地址）。</param>
    /// <returns>True if the data was successfully read and validated; otherwise, false. / 如果成功读取并验证数据，则为 true；否则为 false。</returns>
    public bool ReadOffset(ulong offset, RWMethod method = RWMethod.Heap)
    {
        var data = ReadData(offset, method);
        var pkm = SAV.SAV.GetDecryptedPKM(data.ToArray());

        // Since data might not actually exist at the user-specified offset, double check that the pkm data is valid.
        if (!pkm.ChecksumValid)
            return false;

        Editor.PopulateFields(pkm);
        return true;
    }

    private Span<byte> ReadData(ulong offset, RWMethod method)
    {
        return Bot.com is not ICommunicatorNX nx ? Bot.ReadOffset(offset) : method switch
        {
            RWMethod.Heap => Bot.ReadOffset(offset),
            RWMethod.Main => nx.ReadBytesMain(offset, Bot.SlotSize),
            RWMethod.Absolute => nx.ReadBytesAbsolute(offset, Bot.SlotSize),
            _ => Bot.ReadOffset(offset),
        };
    }

    /// <summary>
    /// Reads raw data from RAM.
    /// 从 RAM 读取原始数据。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="size">The size of data to read. / 要读取的数据大小。</param>
    /// <returns>The read data. / 读取的数据。</returns>
    public Span<byte> ReadRAM(ulong offset, int size) => Bot.com.ReadBytes(offset, size);

    /// <summary>
    /// Writes raw data to RAM.
    /// 将原始数据写入 RAM。
    /// </summary>
    /// <param name="offset">The memory offset. / 内存偏移量。</param>
    /// <param name="data">The data to write. / 要写入的数据。</param>
    public void WriteRAM(ulong offset, byte[] data) => Bot.com.WriteBytes(data, offset);
}
