using static PKHeX.Core.Injection.LiveHeXVersion;

namespace PKHeX.Core.Injection;

/// <summary>
/// Provides static utility methods corresponding to memory offsets, slot information, and backend communication adaptation for various game versions.
/// Used to return offsets, sizes, and support information based on save file type or LiveHeX version.
/// 提供与各种游戏版本对应的内存偏移量、槽位信息和后端通讯适配的静态工具方法。
/// 用于根据保存文件类型或 LiveHeX 版本返回对应的偏移、大小与支持信息。
/// </summary>
public static class RamOffsets
{
    /// <summary>
    /// Returns the collection of valid LiveHeX versions corresponding to the save file instance.
    /// Each save file type maps to one or more available <see cref="LiveHeXVersion"/>.
    /// 根据保存文件实例返回该保存文件对应的有效 LiveHeX 版本集合。
    /// 每种保存文件类型映射为一个或多个可用的 <see cref="LiveHeXVersion"/>。
    /// </summary>
    /// <param name="sf">The save file instance to query. / 要查询的保存文件实例。</param>
    /// <returns>The array of LiveHeX versions available for this save file. / 该保存文件可用的 LiveHeX 版本数组。</returns>
    public static LiveHeXVersion[] GetValidVersions(SaveFile sf) => sf switch
    {
        SAV3FRLG => [FRLG_E_v100, FRLG_S_v100, FRLG_F_v100, FRLG_D_v100, FRLG_I_v100, FRLG_J_v100],
        SAV9ZA => [ZA_v101, ZA_v102, ZA_v103, ZA_v200, ZA_v201, ZA_v202],
        SAV9SV =>
        [
            SV_v101, SV_v110, SV_v120, SV_v130, SV_v131, SV_v132,
            SV_v201, SV_v202,
            SV_v300, SV_v301, SV_v400
        ],
        SAV8LA => [LA_v100, LA_v101, LA_v102, LA_v111],
        SAV8BS =>
        [
            BD_v100, SP_v100,
            BD_v110, SP_v110, BD_v111, SP_v111, BDSP_v112, BDSP_v113,
            BDSP_v120,
            BD_v130, SP_v130,
        ],
        SAV8SWSH => [SWSH_v111, SWSH_v121, SWSH_v132],
        SAV7b => [LGPE_v102],
        SAV7USUM => [UM_v120, US_v120],
        SAV7SM => [SM_v120],
        SAV6AO => [ORAS_v140],
        SAV6XY => [XY_v150],
        _ => [SWSH_v132],
    };

    /// <summary>
    /// Determines if the specified save file type is supported by LiveHeX.
    /// 判断指定的保存文件类型是否受 LiveHeX 支持。
    /// </summary>
    /// <param name="sav">The save file instance to check. / 要判断的保存文件实例。</param>
    /// <returns>Returns <c>true</c> if supported, otherwise <c>false</c>. / 如果受支持则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool IsLiveHeXSupported(SaveFile sav) => sav switch
    {
        SAV3FRLG => true,
        SAV9ZA => true,
        SAV9SV => true,
        SAV8LA => true,
        SAV8BS => true,
        SAV8SWSH => true,
        SAV7b => true,
        SAV7USUM => true,
        SAV7SM => true,
        SAV6AO => true,
        SAV6XY => true,
        _ => false,
    };

    /// <summary>
    /// Determines if the save file originates from the Switch platform (non-DSi/NTR, etc.).
    /// 判断保存文件是否来源于 Switch 平台（非 DSi/NTR 等）。
    /// </summary>
    /// <param name="sav">The save file instance to check. / 要判断的保存文件实例。</param>
    /// <returns>Returns <c>true</c> if it corresponds to a Switch title save file, otherwise <c>false</c>. / 如果为 Switch 标题对应的保存文件返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public static bool IsSwitchTitle(SaveFile sav) => sav switch
    {
        SAV7USUM => false,
        SAV7SM => false,
        SAV6AO => false,
        SAV6XY => false,
        _ => true,
    };

    /// <summary>
    /// Returns the appropriate <see cref="ICommunicator"/> instance based on the save file type and specified communication type.
    /// Returns the corresponding Switch communication implementation for Switch platform, otherwise returns NTR client.
    /// 根据保存文件类型和指定的通讯类型返回合适的 <see cref="ICommunicator"/> 实例。
    /// 对 Switch 平台返回对应的 Switch 通讯实现，否则返回 NTR 通讯客户端。
    /// </summary>
    /// <param name="sav">The save file, used to determine platform type (Switch or non-Switch). / 保存文件，用于判断平台类型（Switch 或 非 Switch）。</param>
    /// <param name="ict">The injector communication type (e.g., SocketNetwork or USB). / 注入器的通讯类型（例如 SocketNetwork 或 USB）。</param>
    /// <returns>An <see cref="ICommunicator"/> instance for communicating with the target device. / 用于与目标设备通信的 <see cref="ICommunicator"/> 实例。</returns>
    public static ICommunicator GetCommunicator(SaveFile sav, InjectorCommunicationType ict)
    {
        bool isSwitch = IsSwitchTitle(sav);
        return isSwitch ? GetSwitchInterface(ict) : new NTRClient();
    }

    /// <summary>
    /// Returns the memory offset (base address) for B1S1 (Box 1 Slot 1) in the specified LiveHeX version.
    /// Returns 0 if version is unrecognized.
    /// 返回指定 LiveHeX 版本中 B1S1（盒子1 槽1）对应的内存偏移地址（基地址）。
    /// 若未识别版本则返回 0。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Corresponding memory offset (32-bit integer), returns 0 for unknown versions. / 对应的内存偏移（32位整数），未知版本返回 0。</returns>
    public static int GetB1S1Offset(LiveHeXVersion lv) => lv switch
    {
        LGPE_v102 => 0x533675B0,
        SWSH_v111 => 0x4293D8B0,
        SWSH_v121 => 0x4506D890,
        SWSH_v132 => 0x45075880,
        UM_v120 => 0x33015AB0,
        US_v120 => 0x33015AB0,
        SM_v120 => 0x330D9838,
        ORAS_v140 => 0x8C9E134,
        XY_v150 => 0x8C861C8,
        _ => 0x0,
    };

    /// <summary>
    /// Returns the byte size of each save slot for the specified version.
    /// 返回指定版本每个存档槽的字节大小（slot size）。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Number of bytes occupied by a single slot in that version. / 该版本单槽占用的字节数。</returns>
    public static int GetSlotSize(LiveHeXVersion lv) => lv switch
    {
        >= FRLG_E_v100 => 80,
        >= ZA_v101 and <= ZA_v202 => 408,
        LA_v111 => 360,
        LA_v102 => 360,
        LA_v101 => 360,
        LA_v100 => 360,
        LGPE_v102 => 260,
        UM_v120 => 232,
        US_v120 => 232,
        SM_v120 => 232,
        ORAS_v140 => 232,
        XY_v150 => 232,
        _ => 344,
    };

    /// <summary>
    /// Returns the gap size that may exist in the box data structure for the specified version (if applicable).
    /// 返回指定版本在盒子数据结构中可能存在的间隙（gap）大小（如果适用）。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Gap size in bytes, default is 0. / 间隙字节数，默认 0。</returns>
    public static int GetGapSize(LiveHeXVersion lv) => lv switch
    {
        LGPE_v102 => 380,
        _ => 0,
    };

    /// <summary>
    /// Returns the number of slots per box for the specified version.
    /// 返回指定版本的每盒槽位数量（slot count）。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Number of slots per box. / 每盒的槽位数量。</returns>
    public static int GetSlotCount(LiveHeXVersion lv) => lv switch
    {
        LGPE_v102 => 25,
        _ => 30,
    };

    /// <summary>
    /// Returns the Trainer block size (in bytes) for the specified version.
    /// 返回指定版本的训练家块（Trainer block）大小（以字节为单位）。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Byte size of the Trainer block. / 训练家块的字节大小。</returns>
    public static int GetTrainerBlockSize(LiveHeXVersion lv) => lv switch
    {
        BD_v130 => 0x50,
        SP_v130 => 0x50,
        BDSP_v120 => 0x50,
        BDSP_v113 => 0x50,
        BDSP_v112 => 0x50,
        BD_v111 => 0x50,
        BD_v110 => 0x50,
        BD_v100 => 0x50,
        SP_v111 => 0x50,
        SP_v110 => 0x50,
        SP_v100 => 0x50,
        LGPE_v102 => 0x168,
        SWSH_v111 => 0x110,
        SWSH_v121 => 0x110,
        SWSH_v132 => 0x110,
        UM_v120 => 0xC0,
        US_v120 => 0xC0,
        SM_v120 => 0xC0,
        ORAS_v140 => 0x170,
        XY_v150 => 0x170,
        _ => 0x110,
    };

    /// <summary>
    /// Returns the memory offset (base address) of the Trainer block for the specified version.
    /// 返回指定版本训练家块在内存中的偏移地址（基地址）。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Memory offset of the Trainer block (unsigned integer), returns 0 for unknown version. / 训练家块的内存偏移（无符号整数），未知版本返回 0。</returns>
    public static uint GetTrainerBlockOffset(LiveHeXVersion lv) => lv switch
    {
        LGPE_v102 => 0x53582030,
        SWSH_v111 => 0x42935E48,
        SWSH_v121 => 0x45061108,
        SWSH_v132 => 0x45068F18,
        UM_v120 => 0x33012818,
        US_v120 => 0x33012818,
        SM_v120 => 0x330D67D0,
        ORAS_v140 => 0x8C81340,
        XY_v150 => 0x8C79C3C,
        _ => 0x0,
    };

    /// <summary>
    /// Indicates whether certain versions require updating the save by writing the entire box data (WriteBoxData).
    /// 指示某些版本是否需要通过写入整个盒子数据来更新存档（WriteBoxData）。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>Returns <c>true</c> if writing the entire box data is required, otherwise <c>false</c>. / 需要写整盒数据时返回 <c>true</c>，否则 <c>false</c>。</returns>
    public static bool WriteBoxData(LiveHeXVersion lv) => lv switch
    {
        LA_v111 => true,
        LA_v102 => true,
        LA_v101 => true,
        LA_v100 => true,
        UM_v120 => true,
        US_v120 => true,
        SM_v120 => true,
        ORAS_v140 => true,
        XY_v150 => true,
        FRLG_D_v100 => true,
        FRLG_E_v100 => true,
        FRLG_F_v100 => true,
        FRLG_I_v100 => true,
        FRLG_J_v100 => true,
        FRLG_S_v100 => true,
        _ => false,
    };

    // relative to: PlayerWork.SaveData_TypeInfo
    /// <summary>
    /// Returns the offset expression and offset amount (as string and int) for box data in the memory structure used by the memory parser.
    /// The expression is typically a relative address chain.
    /// 返回指定版本盒子数据在内存结构中的偏移表达式与偏移量（以字符串与整型表示）。
    /// 表达式通常为相对地址链，供内存解析器使用。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>
    /// A tuple where Item1 is the offset expression string and Item2 is the integer byte offset relative to that expression.
    /// Returns empty string and 0 for unknown versions.
    /// 一个元组，Item1 为偏移表达式字符串，Item2 为相对于该表达式的整数字节偏移。
    /// 未知版本返回空字符串与 0。
    /// </returns>
    /*
     * 这段方法返回一个 `(string, int)` 的元组：第一个 `string` 是用于解析内存地址的指针链表达式（例如 `[[main+...]+B8]+10]...`），第二个 `int`（你看到的 `40`）是对解析后地址的额外字节偏移（以十进制表示）。也就是说，使用时先解析/读取指针链得到一个基地址，再加上这个整数偏移得到最终的盒子起始地址。40 的十六进制是 `0x28`。
    示例（伪代码说明用法）：

    ```csharp
    // C#
    var (expr, extra) = RamOffsets.BoxOffsets(lv);    // expr: 指针链表达式，extra: 额外偏移（例如 40）
    long baseAddr = EvaluatePointerChain(expr);      // 假设有函数按表达式解析并读出地址
    long boxStart = baseAddr + extra;                // 最终的盒子起始地址（extra 就是你看到的 40）
    ```

    其中 `EvaluatePointerChain` 表示按表达式逐层读取内存指针的过程；实际实现依赖于项目的内存读取/解析函数。
     */
    public static (string, int) BoxOffsets(LiveHeXVersion lv) => lv switch
    {
        BD_v130 => ("[[[[main+4C64DC0]+B8]+10]+A0]+20", 40),
        SP_v130 => ("[[[[main+4E7BE98]+B8]+10]+A0]+20", 40),
        BDSP_v120 => ("[[[[main+4E36C58]+B8]+10]+A0]+20", 40),
        BDSP_v113 => ("[[[[main+4E59E60]+B8]+10]+A0]+20", 40),
        BDSP_v112 => ("[[[[main+4E34DD0]+B8]+10]+A0]+20", 40),
        BD_v111 => ("[[[[main+4C1DCF8]+B8]+10]+A0]+20", 40),
        BD_v110 => ("[[[main+4E27C50]+B8]+170]+20", 40),
        BD_v100 => ("[[[main+4C0ABD8]+520]+C0]+5E0", 40),
        SP_v111 => ("[[[[main+4E34DD0]+B8]+10]+A0]+20", 40),
        SP_v110 => ("[[[main+4E27C50]+B8]+170]+20", 40), // untested
        SP_v100 => ("[[[main+4C0ABD8]+520]+C0]+5E0", 40), // untested
        _ => (string.Empty, 0),
    };

    /// <summary>
    /// Returns the complete offsets object (if exists) corresponding to the specified LiveHeX version, e.g., offset collection for complex versions.
    /// 返回与指定 LiveHeX 版本对应的完整偏移对象（如果存在），例如复杂版本的偏移集合。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标的 LiveHeX 版本。</param>
    /// <returns>The corresponding offsets object or null (if no special offsets defined). / 对应的偏移对象或 null（若无特殊偏移定义）。</returns>
    public static object? GetOffsets(LiveHeXVersion lv) => lv switch
    {
        SWSH_v132 => Offsets8.Rigel2,
        _ => null,
    };

    /// <summary>
    /// Returns the corresponding Switch platform communication implementation based on the injector communication type.
    /// 根据注入器通讯类型返回对应的 Switch 平台通讯实现。
    /// </summary>
    /// <param name="ict">Injector communication type. / 注入器通讯类型。</param>
    /// <returns>Corresponding <see cref="ICommunicator"/> instance (SysBotMini or UsbBotMini). / 对应的 <see cref="ICommunicator"/> 实例（SysBotMini 或 UsbBotMini）。</returns>
    private static ICommunicator GetSwitchInterface(InjectorCommunicationType ict) => ict switch
    {
        // No conditional expression possible
        InjectorCommunicationType.SocketNetwork => new SysBotMini(),
        InjectorCommunicationType.USB => new UsbBotMini(),
        _ => new SysBotMini(),
    };
}