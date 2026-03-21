using System;
using System.Collections.Generic;
using System.Linq;
using static PKHeX.Core.Injection.LiveHeXVersion;

namespace PKHeX.Core.Injection;

/// <summary>
/// A base abstract class for the injection system, encapsulating the entry logic and common utility methods for different games and versions.
/// Derived classes implement specific read/write behaviors.
/// 注入系统的基础抽象类，封装了不同游戏与版本的注入逻辑入口与通用工具方法。
/// 派生类实现具体版本的读写行为。
/// </summary>
public abstract class InjectionBase
{
    /// <summary>
    /// Required Botbase version (in decimal representation).
    /// 要求的 Botbase 版本（十进制表示）。
    /// </summary>
    public static readonly System.Version BotbaseVersion = new(2, 4);

    //public const decimal BotbaseVersion = 2.41m;

    /// <summary>
    /// Data ID for Ovlloader application, used to detect overlay conflicts.
    /// Ovlloader 应用的程序 ID，检测覆盖层冲突。
    /// </summary>
    private const ulong Ovlloader_ID = 0x420000000007e51a;

    /// <summary>
    /// Data ID for Dmnt (cheat tool), used to detect interfering programs.
    /// Dmnt（作弊工具）程序 ID，用于检测干扰程序。
    /// </summary>
    private const ulong Dmnt_ID = 0x010000000000000d;

    /// <summary>
    /// Title ID for Let's Go Pikachu.
    /// Let's Go Pikachu 标题 ID。
    /// </summary>
    private const string LetsGoPikachu_ID = "010003F003A34000";
    /// <summary>
    /// Title ID for Let's Go Eevee.
    /// Let's Go Eevee 标题 ID。
    /// </summary>
    private const string LetsGoEevee_ID = "0100187003A36000";

    /// <summary>
    /// Title ID for Sword.
    /// Sword 标题 ID。
    /// </summary>
    private const string Sword_ID = "0100ABF008968000";
    /// <summary>
    /// Title ID for Shield.
    /// Shield 标题 ID。
    /// </summary>
    private const string Shield_ID = "01008DB008C2C000";

    /// <summary>
    /// Title ID for Shining Pearl.
    /// Shining Pearl 标题 ID。
    /// </summary>
    private const string ShiningPearl_ID = "010018E011D92000";
    /// <summary>
    /// Title ID for Brilliant Diamond.
    /// Brilliant Diamond 标题 ID。
    /// </summary>
    private const string BrilliantDiamond_ID = "0100000011D90000";

    /// <summary>
    /// Title ID for Legends: Arceus.
    /// Legends: Arceus 标题 ID。
    /// </summary>
    private const string LegendsArceus_ID = "01001F5010DFA000";

    /// <summary>
    /// Title ID for Scarlet.
    /// Scarlet 标题 ID。
    /// </summary>
    private const string Scarlet_ID = "0100A3D008C5C000";
    /// <summary>
    /// Title ID for Violet.
    /// Violet 标题 ID。
    /// </summary>
    private const string Violet_ID = "01008F6008C5E000";

    /// <summary>
    /// Title ID for ZA special version.
    /// ZA 特殊版本的标题 ID。
    /// </summary>
    private const string ZA_ID = "0100F43008C44000";
    private const string FR_E_ID = "0100554023408000";
    private const string LG_E_ID = "010034D02340E000";
    private const string FR_S_ID = "0100EB702342C000";
    private const string LG_S_ID = "01002B5023434000";
    private const string FR_F_ID = "01004B3023412000";
    private const string LG_F_ID = "010087C02342E000";
    private const string FR_D_ID = "01007F8023416000";
    private const string LG_D_ID = "0100FD6023430000";
    private const string FR_I_ID = "010092302342A000";
    private const string LG_I_ID = "01005C7023432000";
    private const string FR_J_ID = "01006FA0233F8000";
    private const string LG_J_ID = "0100F1E0233FA000";
    
    /// <summary>
    /// Mapping of supported Title IDs to LiveHeXVersion enum arrays.
    /// The key is the Switch Title ID, and the value is the collection of game versions corresponding to that title (sorted by priority).
    /// 支持的标题 ID 到 LiveHeXVersion 枚举数组的映射。
    /// 键为 Switch 标题 ID，值为该标题可对应的游戏版本集合（按优先级排序）。
    /// </summary>
    private static readonly Dictionary<string, LiveHeXVersion[]> SupportedTitleVersions = new()
    {
        { LetsGoPikachu_ID, [LGPE_v102] },
        { LetsGoEevee_ID, [LGPE_v102] },
        { Sword_ID,  [SWSH_v111, SWSH_v121, SWSH_v132] },
        { Shield_ID, [SWSH_v111, SWSH_v121, SWSH_v132] },
        { ShiningPearl_ID,     [SP_v100, SP_v110, BDSP_v112, BDSP_v113, BDSP_v120, SP_v130] },
        { BrilliantDiamond_ID, [BD_v100, BD_v110, BDSP_v112, BDSP_v113, BDSP_v120, BD_v130] },
        { LegendsArceus_ID, [LA_v100, LA_v101, LA_v102, LA_v111] },
        { Scarlet_ID, [SV_v101, SV_v110, SV_v120, SV_v130, SV_v131, SV_v132, SV_v201, SV_v202, SV_v300, SV_v301, SV_v400] },
        { Violet_ID,  [SV_v101, SV_v110, SV_v120, SV_v130, SV_v131, SV_v132, SV_v201, SV_v202, SV_v300, SV_v301, SV_v400] },
        { ZA_ID, [ZA_v101, ZA_v102, ZA_v103, ZA_v200, ZA_v201, ZA_v202] },
        { FR_E_ID, [FRLG_E_v100] },
        { LG_E_ID, [FRLG_E_v100] },
        { FR_S_ID, [FRLG_S_v100] },
        { LG_S_ID, [FRLG_S_v100] },
        { FR_F_ID, [FRLG_F_v100] },
        { LG_F_ID, [FRLG_F_v100] },
        { FR_D_ID, [FRLG_D_v100] },
        { LG_D_ID, [FRLG_D_v100] },
        { FR_I_ID, [FRLG_I_v100] },
        { LG_I_ID, [FRLG_I_v100] },
        { FR_J_ID, [FRLG_J_v100] },
        { LG_J_ID, [FRLG_J_v100] },
    };

    /// <summary>
    /// Mapping of special block names recognizable by the injection system to their descriptions (derivations can override or extend this).
    /// Used to mark data blocks requiring special behavior or handling.
    /// 可被注入系统识别的特殊块名称到描述的映射（可被派生类覆盖或扩充）。
    /// 用于标示不同行为或需要特殊处理的数据块。
    /// </summary>
    public virtual Dictionary<string, string> SpecialBlocks { get; } = [];

    /// <summary>
    /// Returns the corresponding injector implementation based on the given <see cref="LiveHeXVersion"/>.
    /// 根据给定的 <see cref="LiveHeXVersion"/> 返回对应的注入器实现。
    /// </summary>
    /// <param name="version">Target game/version. / 目标游戏/版本。</param>
    /// <returns>Corresponding <see cref="InjectionBase"/> derived instance. / 对应的 <see cref="InjectionBase"/> 派生实例。</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the version is unknown and does not belong to the supported set. / 当版本未知且不属于基础实现集合时抛出。</exception>
    protected static InjectionBase GetInjector(LiveHeXVersion version)
    {
        if (LPLGPE.SupportedVersions.Contains(version))
            return new LPLGPE();

        if (LPBDSP.SupportedVersions.Contains(version))
            return new LPBDSP();

        if (LPPointer.SupportedVersions.Contains(version))
            return new LPPointer();
        if (LPFRLG.SupportedVersions.Contains(version))
            return new LPFRLG();
        if (!LPBasic.SupportedVersions.Contains(version))
            throw new ArgumentOutOfRangeException(nameof(version), version, $"Unknown {nameof(LiveHeXVersion)}.");

        return new LPBasic();
    }

    /// <summary>
    /// Reads the entire box data from the backend (as a byte sequence).
    /// Derived classes should implement specific read logic based on the game version.
    /// 从后端读取整个盒子的数据（以字节序列形式）。
    /// 派生类应根据游戏版本实现具体读取逻辑。
    /// </summary>
    /// <param name="psb">Target backend instance. / 目标后端实例。</param>
    /// <param name="box">Box index. / 盒子索引。</param>
    /// <param name="len">Expected byte length. / 期望的字节长度。</param>
    /// <param name="allpkm">List of all available PKM data (can be used to construct results). / 可用的所有 PKM 数据列表（可用于构建结果）。</param>
    /// <returns>Returns a mutable byte span representing the read box data. / 返回一个可变的字节切片表示读取到的盒子数据。</returns>
    public virtual Span<byte> ReadBox(PokeSysBotMini psb, int box, int len, List<byte[]> allpkm) => [];

    /// <summary>
    /// Reads single save slot data corresponding to the specified slot (box, slot) from the backend.
    /// 从后端读取指定槽位（box, slot）对应的单个存档槽数据。
    /// </summary>
    /// <param name="psb">Target backend instance. / 目标后端实例。</param>
    /// <param name="box">Box index. / 盒子索引。</param>
    /// <param name="slot">Slot index. / 槽位索引。</param>
    /// <returns>Returns the byte span of the slot. / 返回该槽的字节切片。</returns>
    public virtual Span<byte> ReadSlot(PokeSysBotMini psb, int box, int slot) => [];

    /// <summary>
    /// Sends the specified box byte data to the backend (overwrite or write).
    /// 将指定盒子的字节数据发送到后端（覆盖或写入）。
    /// </summary>
    /// <param name="psb">Target backend instance. / 目标后端实例.</param>
    /// <param name="boxData">ReadOnly byte span to send, representing the entire box data. / 要发送的只读字节切片，表示整个盒子数据。</param>
    /// <param name="box">Target box index. / 目标盒子索引。</param>
    public virtual void SendBox(PokeSysBotMini psb, ReadOnlySpan<byte> boxData, int box) { }

    /// <summary>
    /// Sends single slot data to the backend (write to specified box and slot).
    /// 将单个槽位的数据发送到后端（写入指定盒子和槽位）。
    /// </summary>
    /// <param name="psb">Target backend instance. / 目标后端实例。</param>
    /// <param name="data">ReadOnly byte span to write. / 要写入的只读字节切片。</param>
    /// <param name="box">Target box index. / 目标盒子索引。</param>
    /// <param name="slot">Target slot index. / 目标槽位索引。</param>
    public virtual void SendSlot(PokeSysBotMini psb, ReadOnlySpan<byte> data, int box, int slot) { }

    /// <summary>
    /// Writes relevant data blocks to the backend based on SAV file content (used to generate and write block data from save).
    /// 根据 SAV 文件内容将相关数据块写入后端（用于从存档生成并写入块数据）。
    /// </summary>
    /// <param name="psb">Target backend instance. / 目标后端实例。</param>
    /// <param name="block">Block name/identifier. / 块名称/标识符。</param>
    /// <param name="sav">Source <see cref="SaveFile"/> instance. / 源 <see cref="SaveFile"/> 实例。</param>
    public virtual void WriteBlocksFromSAV(PokeSysBotMini psb, string block, SaveFile sav) { }
    public virtual void WriteBlockFromString(PokeSysBotMini psb, string block, ReadOnlySpan<byte> data, object sb) { }

    /// <summary>
    /// Reads data from the backend for the specified custom block and returns a list of byte arrays (if available).
    /// 从后端读取指定自定义块的数据并返回字节数组列表（如果可用）。
    /// </summary>
    /// <param name="psb">Target backend instance. / 目标后端实例。</param>
    /// <param name="sav">Current save file context. / 当前的保存文件上下文。</param>
    /// <param name="block">Block name/identifier. / 块名称/标识符。</param>
    /// <param name="read">Output parameter, the list of read byte arrays (returned as null if none). / 输出参数，读取到的字节数组列表（若无返回 null）。</param>
    /// <returns>Returns true when read successfully and <paramref name="read"/> is populated, otherwise false. / 当读取成功并填充 <paramref name="read"/> 时返回 true，否则返回 false。</returns>
    public virtual bool ReadBlockFromString(PokeSysBotMini psb, SaveFile sav, string block, out List<byte[]>? read)
    {
        read = null;
        return false;
    }

    /// <summary>
    /// Checks if the given save file is compatible with the specified Switch Title ID.
    /// Determines the corresponding game based on the save file type.
    /// 检查给定保存文件是否与指定的 Switch 标题 ID 兼容。
    /// 根据保存文件的类型判断对应游戏。
    /// </summary>
    /// <param name="sav">Save file instance to check. / 待检查的保存文件实例。</param>
    /// <param name="titleID">Switch Title ID. / Switch 标题 ID。</param>
    /// <returns>Returns true if compatible, otherwise false. / 若兼容返回 true，否则返回 false。</returns>
    public static bool SaveCompatibleWithTitle(SaveFile sav, string titleID) => sav switch
    {
        SAV3FRLG when titleID is FR_D_ID or FR_E_ID or FR_F_ID or FR_I_ID or FR_J_ID or FR_S_ID or LG_D_ID or LG_E_ID or LG_F_ID or LG_I_ID or LG_J_ID or LG_S_ID => true,
        SAV9ZA when titleID is ZA_ID => true,
        SAV9SV when titleID is Scarlet_ID or Violet_ID => true,
        SAV8LA when titleID is LegendsArceus_ID => true,
        SAV8BS when titleID is BrilliantDiamond_ID or ShiningPearl_ID => true,
        SAV8SWSH when titleID is Sword_ID or Shield_ID => true,
        SAV7b when titleID is LetsGoPikachu_ID or LetsGoEevee_ID => true,
        _ => false,
    };

    /// <summary>
    /// Parses and returns the <see cref="LiveHeXVersion"/> based on the Switch Title ID and in-game version string.
    /// Returns <see cref="LiveHeXVersion.Unknown"/> if not matched.
    /// 根据 Switch 标题 ID 与游戏内版本字符串解析并返回对应的 <see cref="LiveHeXVersion"/>。
    /// 若无法匹配则返回 <see cref="LiveHeXVersion.Unknown"/>。
    /// </summary>
    /// <param name="titleID">Switch Title ID. / Switch 标题 ID。</param>
    /// <param name="gameVersion">In-game version string (e.g., "1.10"). / 游戏内版本字符串（例如 "1.10"）。</param>
    /// <returns>The matched <see cref="LiveHeXVersion"/>, or <see cref="LiveHeXVersion.Unknown"/>. / 匹配到的 <see cref="LiveHeXVersion"/>，或 <see cref="LiveHeXVersion.Unknown"/>。</returns>
    public static LiveHeXVersion GetVersionFromTitle(string titleID, string gameVersion)
    {
        if (!SupportedTitleVersions.TryGetValue(titleID, out var versions))
            return Unknown;

        versions = [.. versions.Reverse()];
        var sanitized = gameVersion.Replace(".", "");
        foreach (var version in versions)
        {
            var name = Enum.GetName(version);
            if (name is null)
                continue;

            name = name.Split('v')[1];
            if (name == sanitized)
                return version;
        }
        return Unknown;
    }

    /// <summary>
    /// Checks for programs on the target Switch that might interfere with memory injection (e.g., overlays or cheat tools).
    /// 检查目标 Switch 上可能会干扰内存注入的程序（如覆盖层或作弊工具）。
    /// </summary>
    /// <param name="psb">Target backend instance, should contain a communicator implementation. / 目标后端实例，应包含通讯器实现。</param>
    /// <param name="msg">Output parameter, contains detected interference info and suggestions. / 输出参数，包含检测到的干扰信息及建议。</param>
    /// <returns>Returns true if interfering programs are detected, otherwise false. / 若检测到干扰程序返回 true，否则返回 false。</returns>
    public static bool CheckRAMShift(PokeSysBotMini psb, out string msg)
    {
        msg = "";
        if (psb.com is not ICommunicatorNX nx)
            return false;

        if (nx.IsProgramRunning(Ovlloader_ID))
            msg += "Tesla overlay";

        if (nx.IsProgramRunning(Dmnt_ID))
            msg += msg != "" ? " and dmnt (cheats?)" : "Dmnt (cheats?)";

        bool detected = msg != "";
        msg += detected ? " detected.\n\nPlease remove or close the interfering applications and reboot your Switch." : "";
        return detected;
    }
}
