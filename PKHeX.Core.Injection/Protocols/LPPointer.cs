using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using static PKHeX.Core.Injection.LiveHeXVersion;

namespace PKHeX.Core.Injection;

/// <summary>
/// Injection protocol implementation using Pointer-based access for in-game SCBlocks.
/// Provides SCBlock mappings for different LiveHeX versions and pointer-based read/write implementation (reading boxes, slots, and specific save blocks).
/// 使用指针（Pointer）方式访问游戏内 SCBlock 的注入协议实现。
/// 提供不同 LiveHeX 版本对应的 SCBlock 映射与基于指针的读写操作实现（读取盒子、槽位、以及特定的保存块）。
/// </summary>
public sealed class LPPointer : InjectionBase
{
    /// <summary>
    /// Supported LiveHeX versions list for this protocol (Read-only span).
    /// 本协议支持的 LiveHeX 版本列表（只读切片）。
    /// </summary>
    public static ReadOnlySpan<LiveHeXVersion> SupportedVersions =>
    [
        ZA_v101,
        ZA_v102,
        ZA_v103,
        ZA_v200,
        ZA_v201,
        ZA_v202,
        SV_v101,
        SV_v110,
        SV_v120,
        SV_v130,
        SV_v131,
        SV_v132,
        SV_v201,
        SV_v202,
        SV_v300,
        SV_v301,
        SV_v400,
        LA_v100,
        LA_v101,
        LA_v102,
        LA_v111,
    ];

    /// <summary>
    /// Helper: Creates a basic BlockData instance with given parameters.
    /// 辅助：根据给定参数创建一个基本的 BlockData 实例。
    /// </summary>
    /// <param name="key">Key value of the SCBlock. / SCBlock 的 key 值。</param>
    /// <param name="pointer">Pointer expression pointing to memory location. / 指向内存位置的指针表达式。</param>
    /// <param name="name">Internal name. / 内部名称。</param>
    /// <param name="display">Display name. / 显示名称。</param>
    /// <returns>Returns initialized BlockData instance. / 返回初始化后的 BlockData 实例。</returns>
    private static BlockData Get(uint key, string pointer, string name, string display) => new()
    {
        Name = name,
        Display = display,
        SCBKey = key,
        Pointer = pointer,
    };

    /// <summary>
    /// Helper: Creates a BlockData instance containing type information.
    /// 辅助：根据给定参数创建包含类型信息的 BlockData 实例。
    /// </summary>
    /// <param name="key">Key value of the SCBlock. / SCBlock 的 key 值。</param>
    /// <param name="pointer">Pointer expression pointing to memory location. / 指向内存位置的指针表达式。</param>
    /// <param name="name">Internal name. / 内部名称。</param>
    /// <param name="display">Display name. / 显示名称。</param>
    /// <param name="type">Type code of the SCBlock (SCTypeCode). / SCBlock 的类型代码（SCTypeCode）。</param>
    /// <returns>Returns initialized BlockData instance. / 返回初始化后的 BlockData 实例。</returns>
    private static BlockData Get(uint key, string pointer, string name, string display, SCTypeCode type) => new()
    {
        Name = name,
        Display = display,
        SCBKey = key,
        Pointer = pointer,
        Type = type,
    };

    private static BlockData Get(uint key, string pointer, string name, string display, SCTypeCode type, RWMethod method) => new()
    {
        Name = name,
        Display = display,
        SCBKey = key,
        Pointer = pointer,
        Type = type,
        Method = method,
    };

    /// <summary>LA (Legends: Arceus) trainer data block size (bytes). / LA（Legends: Arceus）训练师数据块大小（字节）。</summary>
    private const int LA_MYSTATUS_BLOCK_SIZE = 0x80;

    /// <summary>SV (Scarlet/Violet) trainer data block size (bytes). / SV（Scarlet/Violet）训练师数据块大小（字节）。</summary>
    private const int SV_MYSTATUS_BLOCK_SIZE = 0x68;

    /// <summary>ZA (Legends: ZA) trainer data block size (bytes). / ZA（Legends: ZA）训练师数据块大小（字节）。</summary>
    private const int ZA_MYSTATUS_BLOCK_SIZE = 0x78;
    public static readonly BlockData[] Blocks_ZA_v201 =
    [
        Get(0xE3E89BD1, "[[main+610A710]+A0]+40", "MyStatus", "Trainer Data"), 
        Get(0x21C9BD44, "[[main+610A710]+D0]+40", "KItem", "Items"),
        Get(0x4F35D0DD, "[[main+610A710]+38]+40", "KMoney", "Money", SCTypeCode.UInt32),
        Get(0x2D87BE5C, "[[[main+610A710]+68]+40]", "Zukan", "Pokedex"),
        Get(0x1D7EE369, "[main+610F5A0]", "KTicketPointsZARoyaleInfinite", "ZA Royale Ticket Points", SCTypeCode.UInt32, RWMethod.Main), //Thank you Anubis
        Get(0x0235471C, "[[main+610A710]+160]+50", "KHyperspaceSurveyPoints", "Hyperspace Survey Points", SCTypeCode.UInt32),//Thank you Anubis
        Get(0xBE007476, "[[[main+610A710]+150]+40]", "KDonuts", "Donuts"),//Thank you Anubis
        Get(0x9E14BFFB, "[[[main+610A498]+328]+130]+1C0", "KHyperspaceZones", "Hyperspace Special Scan Seed", SCTypeCode.UInt64),
        Get(0x9E14BFFB, "[[[main+610A498]+328]+130]+1B8", "KHyperspaceZones", "Hyperspace Special Scan Pity", SCTypeCode.Byte)
    ];
    public static readonly BlockData[] Blocks_ZA_v200 =
    [
        Get(0xE3E89BD1, "[[main+6105710]+A0]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[main+6105710]+D0]+40", "KItem", "Items"),
        Get(0x4F35D0DD, "[[main+6105710]+38]+40", "KMoney", "Money", SCTypeCode.UInt32),
        Get(0x2D87BE5C, "[[[main+6105710]+68]+40]", "Zukan", "Pokedex"),
        Get(0x1D7EE369, "[main+610A5A0]", "KTicketPointsZARoyaleInfinite", "ZA Royale Ticket Points", SCTypeCode.UInt32, RWMethod.Main), //Thank you Anubis
        Get(0x0235471C, "[[main+6105710]+160]+50", "KHyperspaceSurveyPoints", "Hyperspace Survey Points", SCTypeCode.UInt32),//Thank you Anubis
        Get(0xBE007476, "[[[main+6105710]+150]+40]", "KDonuts", "Donuts")//Thank you Anubis
    ];
    public static readonly BlockData[] Blocks_ZA_v103 =
    [
        Get(0xE3E89BD1, "[[main+5F0E250]+A0]+40", "MyStatus", "Trainer Data"), //Thanks Anubis
        Get(0x21C9BD44, "[[main+5F0E250]+D0]+40", "KItem", "Items"),
        Get(0xF3A8569D, "[[[main+5F0E250]+120]+168]", "KStoredShinyEntity", "Shiny Stash"), //Thanks Berichan
        Get(0x4F35D0DD, "[[main+5F0E250]+38]+40", "KMoney", "Money", SCTypeCode.UInt32),
        Get(0x2D87BE5C, "[[[main+5F0E250]+68]+40]", "Zukan", "Pokedex") //Thanks Anubis
    ];

    public static readonly BlockData[] Blocks_ZA_v102 =
    [
        Get(0xE3E89BD1, "[[main+5F0C250]+A0]+40", "MyStatus", "Trainer Data"), //Thanks Anubis
        Get(0x21C9BD44, "[[main+5F0C250]+D0]+40", "KItem", "Items"),
        Get(0xF3A8569D, "[[[main+5F0C250]+120]+168]", "KStoredShinyEntity", "Shiny Stash"), //Thanks Berichan
        Get(0x4F35D0DD, "[[main+5F0C250]+38]+40", "KMoney", "Money", SCTypeCode.UInt32),
        Get(0x2D87BE5C, "[[[main+5F0C250]+68]+40]", "Zukan", "Pokedex") //Thanks Anubis
    ];

    /// <summary>
    /// SCBlock list for ZA_v101 version (each BlockData contains key and pointer info).
    /// ZA_v101 版本对应的 SCBlock 列表（每个 BlockData 包含 key 与指针信息）。
    /// </summary>
    public static readonly BlockData[] Blocks_ZA_v101 =
    [
        Get(0xE3E89BD1, "[[main+5F0B250]+A0]+40", "MyStatus", "Trainer Data"), //Thanks Anubis
        Get(0x21C9BD44, "[[main+5F0B250]+D0]+40", "KItem", "Items"),
        Get(0xF3A8569D, "[[[main+5F0B250]+120]+168]", "KStoredShinyEntity", "Shiny Stash"), //Thanks Berichan
        Get(0x4F35D0DD, "[[main+5F0B250]+38]+40", "KMoney", "Money", SCTypeCode.UInt32),
        Get(0x2D87BE5C, "[[[main+5F0B250]+68]+40]", "Zukan", "Pokedex") //Thanks Anubis
    ];

    /// <summary>SCBlock list for SV_v300 version. / SV_v300 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v300 =
    [
        Get(0xE3E89BD1, "[[[main+47350d8]+1C0]+0]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[[main+47350d8]+1C0]+C8]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[[main+47350d8]+1C0]+88]+40", "KTeraRaidPaldea", "Raid"),
        Get(0x100B93DA, "[[[main+47350d8]+1C0]+88]+CD8", "KTeraRaidDLC", "RaidKitakami"),
        Get(0x100B93DA, "[[[main+47350d8]+1C0]+88]+CD8", "KTeraRaidDLC", "RaidBlueberry"),

    ];

    /// <summary>SCBlock list for SV_v202 version. / SV_v202 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v202 =
    [
        Get(0xE3E89BD1, "[[[main+4623A30]+198]]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[[main+4623A30]+198]+C8]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[[main+4623A30]+198]+88]+40", "KTeraRaidPaldea", "Raid"),
        Get(0x100B93DA, "[[[main+4623A30]+198]+88]+CD8", "KTeraRaidKitakami", "RaidKitakami"),
    ];

    /// <summary>SCBlock list for SV_v201 version. / SV_v201 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v201 =
    [
        Get(0xE3E89BD1, "[[[main+4622A30]+198]]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[[main+4622A30]+198]+C8]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[[main+4622A30]+198]+88]+40", "KTeraRaidPaldea", "Raid"),
        Get(0x100B93DA, "[[[main+4622A30]+198]+88]+CD8", "KTeraRaidKitakami", "RaidKitakami"),
    ];

    /// <summary>SCBlock list for SV_v132 version. / SV_v132 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v132 =
    [
        Get(0xE3E89BD1, "[[main+44C1C18]+100]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[main+44C1C18]+1B0]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[main+44C1C18]+180]+40", "KTeraRaidPaldea", "Raid"),
    ];

    /// <summary>SCBlock list for SV_v130 version. / SV_v130 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v130 =
    [
        Get(0xE3E89BD1, "[[main+44BFBA8]+100]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[main+44BFBA8]+1B0]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[main+44BFBA8]+180]+40", "KTeraRaidPaldea", "Raid"),
    ];

    /// <summary>SCBlock list for SV_v120 version. / SV_v120 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v120 =
    [
        Get(0xE3E89BD1, "[[main+44A98C8]+100]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[main+44A98C8]+1B0]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[main+44A98C8]+180]+40", "KTeraRaidPaldea", "Raid"),
    ];

    /// <summary>SCBlock list for SV_v101 version. / SV_v101 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v101 =
    [
        Get( 0xE3E89BD1, "[[main+42DA8E8]+148]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[main+42DA8E8]+1B0]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[main+42DA8E8]+180]+40", "KTeraRaidPaldea", "Raid"),
    ];

    /// <summary>SCBlock list for SV_v110 version. / SV_v110 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_SV_v110 =
    [
        Get(0xE3E89BD1, "[[main+4384B18]+148]+40", "MyStatus", "Trainer Data"),
        Get(0x21C9BD44, "[[main+4384B18]+1B0]+40", "KItem", "Items"),
        Get(0xCAAC8800, "[[main+4384B18]+180]+40", "KTeraRaidPaldea", "Raid"),
    ];

    /// <summary>SCBlock list for LA_v100 version. / LA_v100 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_LA_v100 =
    [
        Get(0xF25C070E, "[[main+4275470]+218]+68", "MyStatus", "Trainer Data"),
        Get(0x3279D927, "[[main+4275470]+210]+6C", "KMoney", "Money Data", SCTypeCode.UInt32),
        Get(0x9FE2790A, "[[main+4275470]+230]+68", "KItemRegular", "Items"),
        Get(0x59A4D0C3, "[[main+4275470]+230]+AF4", "KItemKey", "Items"),
        Get(0x8E434F0D, "[[main+4275470]+1E8]+68", "KItemStored", "Items"),
        Get(0xF5D9F4A5, "[[main+4275470]+230]+C84", "KItemRecipe", "Items"),
        Get(0x75CE2CF6, "[[[[[main+4275470]+1D8]+1B8]+70]+270]+38", "KSatchelUpgrades", "Items", SCTypeCode.UInt32),
        Get(0x02168706, "[[[[main+4275470]+248]+58]+18]+1C", "KZukan", "Pokedex"),
    ];

    /// <summary>SCBlock list for LA_v101 version. / LA_v101 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_LA_v101 =
    [
        Get(0xF25C070E, "[[main+427B470]+218]+68", "MyStatus", "Trainer Data"),
        Get(0x3279D927, "[[main+427B470]+210]+6C", "KMoney", "Money Data", SCTypeCode.UInt32),
        Get(0x9FE2790A, "[[main+427B470]+230]+68", "KItemRegular", "Items"),
        Get(0x59A4D0C3, "[[main+427B470]+230]+AF4", "KItemKey", "Items"),
        Get(0x8E434F0D, "[[main+427B470]+1E8]+68", "KItemStored", "Items"),
        Get(0xF5D9F4A5, "[[main+427B470]+230]+C84", "KItemRecipe", "Items"),
        Get(0x75CE2CF6, "[[[[[main+427B470]+1D8]+1B8]+70]+270]+38", "KSatchelUpgrades", "Items", SCTypeCode.UInt32),
        Get(0x02168706, "[[[[main+427B470]+248]+58]+18]+1C", "KZukan", "Pokedex"),
    ];

    /// <summary>SCBlock list for LA_v102 version. / LA_v102 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_LA_v102 =
    [
        Get(0xF25C070E, "[[main+427C470]+218]+68", "MyStatus", "Trainer Data"),
        Get(0x3279D927, "[[main+427C470]+210]+6C", "KMoney", "Money Data", SCTypeCode.UInt32),
        Get(0x9FE2790A, "[[main+427C470]+230]+68", "KItemRegular", "Items"),
        Get(0x59A4D0C3, "[[main+427C470]+230]+AF4", "KItemKey", "Items"),
        Get(0x8E434F0D, "[[main+427C470]+1E8]+68", "KItemStored", "Items"),
        Get(0xF5D9F4A5, "[[main+427C470]+230]+C84", "KItemRecipe", "Items"),
        Get(0x75CE2CF6, "[[[[[main+427C470]+1D8]+1B8]+70]+270]+38", "KSatchelUpgrades", "Items", SCTypeCode.UInt32),
        Get(0x02168706, "[[[[main+427C470]+248]+58]+18]+1C", "KZukan", "Pokedex"),
    ];

    /// <summary>SCBlock list for LA_v110 / LA_v111 version. / LA_v110 / LA_v111 版本对应的 SCBlock 列表。</summary>
    public static readonly BlockData[] Blocks_LA_v110 =
    [
        Get(0xF25C070E, "[[main+42BA6B0]+218]+68", "MyStatus", "Trainer Data"),
        Get(0x3279D927, "[[main+42BA6B0]+210]+6C", "KMoney", "Money Data", SCTypeCode.UInt32),
        Get(0x75CE2CF6, "[[[[[main+42BA6B0]+1D8]+1D8]]+428]+18", "KSatchelUpgrades", "Items", SCTypeCode.UInt32),
        Get(0x9FE2790A, "[[main+42BA6B0]+230]+68", "KItemRegular", "Items"),
        Get(0x59A4D0C3, "[[main+42BA6B0]+230]+AF4", "KItemKey", "Items"),
        Get(0x8E434F0D, "[[main+42BA6B0]+1E8]+68", "KItemStored", "Items"),
        Get(0xF5D9F4A5, "[[main+42BA6B0]+230]+C84", "KItemRecipe", "Items"),
        Get(0x02168706, "[[[[main+42BA6B0]+248]+58]+18]+1C", "KZukan", "Pokedex"),
    ];

    // LiveHexVersion -> Blockname -> List of <SCBlock Keys, OffsetValues>
    /// <summary>
    /// Maps LiveHexVersion to corresponding BlockData[] (SCBlock location info).
    /// Used to select appropriate pointer/keys list based on version at runtime.
    /// 将 LiveHexVersion 映射到对应的 BlockData[]（SCBlock 定位信息）。
    /// 用于在运行时根据版本选择合适的指针/keys 列表。
    /// </summary>
    public static readonly Dictionary<LiveHeXVersion, BlockData[]> SCBlocks = new()
    {
        { ZA_v202, Blocks_ZA_v201 },
        { ZA_v201, Blocks_ZA_v201 },
        { ZA_v200, Blocks_ZA_v200 },
        { ZA_v103, Blocks_ZA_v103 },
        { ZA_v102, Blocks_ZA_v102 },
        { ZA_v101, Blocks_ZA_v101 },
        { SV_v400, Blocks_SV_v300 },
        { SV_v301, Blocks_SV_v300 },
        { SV_v300, Blocks_SV_v300 },
        { SV_v202, Blocks_SV_v202 },
        { SV_v201, Blocks_SV_v201 },
        { SV_v132, Blocks_SV_v132 },
        { SV_v131, Blocks_SV_v130 },
        { SV_v130, Blocks_SV_v130 },
        { SV_v120, Blocks_SV_v120 },
        { SV_v110, Blocks_SV_v110 },
        { SV_v101, Blocks_SV_v101 },
        { LA_v100, Blocks_LA_v100 },
        { LA_v101, Blocks_LA_v101 },
        { LA_v102, Blocks_LA_v102 },
        { LA_v111, Blocks_LA_v110 },
    };

    /// <summary>
    /// Mapping of certain special block names to UI open commands (used to trigger UI open for consistent behavior when reading certain blocks).
    /// 指定的一些特殊块名称到 UI 打开命令的映射（用于触发 UI 打开以便读取某些块时保持一致行为）。
    /// </summary>
    public override Dictionary<string, string> SpecialBlocks { get; } = new()
    {
        { "Items", "B_OpenItemPouch_Click" },
        { "Pokedex", "B_OpenPokedex_Click" },
        { "Raid", "B_OpenRaids_Click" },
        { "RaidKitakami", "B_OpenRaids_Click" },
        { "RaidBlueberry", "B_OpenRaids_Click" },
        //{ "Trainer Data", "B_OpenTrainerInfo_Click" },
        { "Donuts", "B_Donuts_Click" }
    };


    /// <summary>
    /// Gets the pointer expression for B1S1 (Box 1 Slot 1) base pointer, returning different strings for different versions.
    /// This expression is used to resolve real address via ICommunicatorNX.GetPointerAddress.
    /// 获取 B1S1（第 1 盒第 1 槽）基准指针的指针表达式，根据不同版本返回不同字符串。
    /// 该表达式用于通过 ICommunicatorNX 的 GetPointerAddress 解析真实地址。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标 LiveHeX 版本。</param>
    /// <returns>Returns pointer expression string, or empty string if not found. / 返回指针表达式字符串，找不到则返回空字符串。</returns>
    private static string GetB1S1Pointer(LiveHeXVersion lv) => lv switch
    {
        ZA_v202 => "[[[main+610A710]+B0]+978]",
        ZA_v201 => "[[[main+610A710]+B0]+978]", 
        ZA_v200 => "[[[main+6105710]+B0]+978]",
        ZA_v103 => "[[[main+5F0E250]+B0]+978]",
        ZA_v102 => "[[[main+5F0C250]+B0]+978]",
        ZA_v101 => "[[[main+5F0B250]+B0]+978]", //Thanks Anubis
        SV_v300 or SV_v301 or SV_v400 => "[[[[main+47350d8]+1C0]+30]+9D0]",
        SV_v202 => "[[[[main+4623A30]+198]+30]+9D0]",
        SV_v201 => "[[[[main+4622A30]+198]+30]+9D0]",
        SV_v132 => "[[[main+44C1C18]+130]+9B0]",
        SV_v130 or SV_v131 => "[[[main+44BFBA8]+130]+9B0]",
        SV_v120 => "[[[main+44A98C8]+130]+9B0]",
        SV_v110 => "[[[main+4384B18]+128]+9B0]",
        SV_v101 => "[[[main+42DA8E8]+128]+9B0]",
        LA_v100 => "[[main+4275470]+1F0]+68",
        LA_v101 => "[[main+427B470]+1F0]+68",
        LA_v102 => "[[main+427C470]+1F0]+68",
        LA_v111 => "[[main+42BA6B0]+1F0]+68",
        _ => string.Empty,
    };

    /// <summary>
    /// Gets the save block pointer expression, for resolving save structure location via pointer.
    /// 获取保存块指针表达式，供通过指针解析保存结构位置使用。
    /// </summary>
    /// <param name="lv">Target LiveHeX version. / 目标 LiveHeX 版本。</param>
    /// <returns>Returns pointer expression string, or empty string if not found. / 返回指针表达式字符串，找不到则返回空字符串。</returns>
    public static string GetSaveBlockPointer(LiveHeXVersion lv) => lv switch
    {
        ZA_v202 => "[[main+610A670]+30]",
        ZA_v201 => "[[main+610A670]+30]",
        ZA_v200 => "[[main+6105670]+30]",
        ZA_v103 => "[[main+5F0E1B0]+30]",
        ZA_v102 => "[[main+5F0C1B0]+30]",
        ZA_v101 => "[[main+5F0B1B0]+30]",
        SV_v300 or SV_v301 or SV_v400 => "[[[[[main+47350d8]+D8]]]+30]",
        SV_v202 => "[[[[[main+4617648]+D8]]]+30]",
        SV_v201 => "[[[[[main+4616648]+D8]]]+30]",
        SV_v132 => "[[[[[main+44B71A8]+D8]]]+30]",
        SV_v130 or SV_v131 => "[[[[[main+44B5158]+D8]]]+30]",
        SV_v120 => "[[[[[main+449EEE8]+D8]]]+30]",
        _ => string.Empty,
    };

    /// <summary>
    /// Reads all slot data for the specified box (calculated based on pointer address).
    /// 读取指定盒子的所有槽位数据（基于指针地址计算）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance, providing communication interface and version info. / PokeSysBotMini 实例，提供通讯接口与版本信息。</param>
    /// <param name="box">Box index to read (0-based). / 要读取的盒子索引（0-based）。</param>
    /// <param name="_">Unused length parameter (reserved to match base class signature). / 未使用的长度参数（保留以匹配基类签名）。</param>
    /// <param name="allpkm">Optional list for collecting slot data (usually empty, for base class signature compatibility). / 可选的用于收集各槽位数据的列表（通常为空，用于兼容基类签名）。</param>
    /// <returns>Returns byte span containing box data. Returns concatenated allpkm if communicator does not support pointer mode. / 返回包含盒子数据的字节切片（Span&lt;byte&gt;）。若通讯器不支持指针方式则返回合并的 allpkm。</returns>
    public override Span<byte> ReadBox(PokeSysBotMini psb, int box, int _, List<byte[]> allpkm)
    {
        if (psb.com is not ICommunicatorNX sb)
            return ArrayUtil.ConcatAll(allpkm.ToArray());

        var lv = psb.Version;
        var b1s1 = RequirePointer(sb.GetPointerAddress(GetB1S1Pointer(lv)));
        var boxsize = RamOffsets.GetSlotCount(lv) * RamOffsets.GetSlotSize(lv);
        ArgumentOutOfRangeException.ThrowIfNegative(box);
        var boxstart = checked(b1s1 + (ulong)box * (ulong)boxsize);
        return psb.com.ReadBytes(boxstart, boxsize);
    }

    /// <summary>
    /// Reads data for a single slot (calculates slot start address based on pointer and reads slotsize bytes).
    /// 读取单个槽位的数据（基于指针计算槽位起始地址并读取 slotsize 字节）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="box">Target box index. / 目标盒子索引。</param>
    /// <param name="slot">Target slot index. / 目标槽位索引。</param>
    /// <returns>Returns data byte span for the slot; returns empty slot length byte array if communicator does not support pointers. / 返回该槽位的数据字节切片；若通讯器不支持指针则返回空槽位长度的字节数组。</returns>
    public override Span<byte> ReadSlot(PokeSysBotMini psb, int box, int slot)
    {
        if (psb.com is not ICommunicatorNX sb)
            return new byte[psb.SlotSize];

        var lv = psb.Version;
        var slotsize = RamOffsets.GetSlotSize(lv);
        var b1s1 = RequirePointer(sb.GetPointerAddress(GetB1S1Pointer(lv)));
        var boxsize = RamOffsets.GetSlotCount(lv) * slotsize;
        ArgumentOutOfRangeException.ThrowIfNegative(box);
        var boxstart = checked(b1s1 + (ulong)box * (ulong)boxsize);
        if ((uint)slot >= (uint)RamOffsets.GetSlotCount(lv))
            throw new ArgumentOutOfRangeException(nameof(slot));
        var slotstart = checked(boxstart + (ulong)slot * (ulong)slotsize);
        return psb.com.ReadBytes(slotstart, slotsize);
    }

    /// <summary>
    /// Writes single slot data back to target memory location (using pointer address calculation).
    /// 将单个槽位的数据写回到目标内存位置（使用指针地址计算）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="data">Slot data to write (length should be slotsize). / 要写入的槽位数据（长度应为 slotsize）。</param>
    /// <param name="box">Target box index. / 目标盒子索引。</param>
    /// <param name="slot">Target slot index. / 目标槽位索引。</param>
    public override void SendSlot(PokeSysBotMini psb, ReadOnlySpan<byte> data, int box, int slot)
    {
        if (psb.com is not ICommunicatorNX sb)
            return;

        var lv = psb.Version;
        var slotsize = RamOffsets.GetSlotSize(lv);
        var b1s1 = RequirePointer(sb.GetPointerAddress(GetB1S1Pointer(lv)));
        var boxsize = RamOffsets.GetSlotCount(lv) * slotsize;
        ArgumentOutOfRangeException.ThrowIfNegative(box);
        var boxstart = checked(b1s1 + (ulong)box * (ulong)boxsize);
        if ((uint)slot >= (uint)RamOffsets.GetSlotCount(lv))
            throw new ArgumentOutOfRangeException(nameof(slot));
        var slotstart = checked(boxstart + (ulong)slot * (ulong)slotsize);
        int expected = GameSlotLayout.GetWritePayloadSize(lv);
        if (data.Length != expected)
            throw new InvalidDataException($"Slot payload length {data.Length}; expected {expected}.");
        psb.com.WriteBytes(data, slotstart);
    }

    private static ulong RequirePointer(ulong address) =>
        address != InjectionUtil.INVALID_PTR ? address : throw new InvalidDataException("Pointer resolution failed; refusing memory access.");

    public override void SendBox(PokeSysBotMini psb, Span<byte> boxData, int box)
    {
        if (psb.com is not ICommunicatorNX sb)
            return;
        
        var lv = psb.Version;
        GameSlotLayout.ValidateBoxPayload(lv, boxData.Length);
        if (GameSlotLayout.IsZA(lv))
        {
            for (var i = 0; i < RamOffsets.GetSlotCount(lv); i++)
            {
                var data = boxData.Slice(i * GameSlotLayout.ZARamStride, GameSlotLayout.ZARamStride);
                data[GameSlotLayout.ZAPokemonSize] = (byte)(data[0x08] == 0 ? data[GameSlotLayout.ZAPokemonSize] : 1);
            }
        }
        var b1s1 = RequirePointer(sb.GetPointerAddress(GetB1S1Pointer(lv)));
        var boxsize = RamOffsets.GetSlotCount(lv) * RamOffsets.GetSlotSize(lv);
        ArgumentOutOfRangeException.ThrowIfNegative(box);
        var boxstart = checked(b1s1 + (ulong)box * (ulong)boxsize);
        psb.com.WriteBytes(boxData, boxstart);
    }

    /// <summary>
    /// Reads corresponding SCBlock data from target device based on display name and updates Blocks in SaveFile.
    /// This method looks up SCBlocks mapping for current version, gets corresponding SCBlock by key, reads data from memory and replaces its content.
    /// 根据显示名称从目标设备读取对应的 SCBlock 数据并更新到 SaveFile 中的 Blocks。
    /// 该方法会查找当前版本对应的 SCBlocks 映射，根据 SCBlock key 获取对应 SCBlock 并从内存读取数据替换其内容。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="sav">SaveFile object containing Blocks accessor. / SaveFile 对象，包含 Blocks 访问器。</param>
    /// <param name="block">Display name of the block to read (Display field). / 要读取的块的显示名称（Display 字段）。</param>
    /// <param name="read">Output parameter, returns list of read byte arrays (one array per sub-block). / 输出参数，返回读取的字节数组列表（每个子块一个数组）。</param>
    /// <returns>Returns true on success, false on failure. / 成功返回 true，失败返回 false。</returns>
    public override bool ReadBlockFromString(PokeSysBotMini psb, SaveFile sav, string block, out List<byte[]>? read)
    {
        read = null;
        if (psb.com is not ICommunicatorNX sb)
            return false;

        try
        {
            var offsets = SCBlocks[psb.Version].Where(z => z.Display == block);
            var blocks = sav.GetType().GetProperty("Blocks");
            var allblocks = blocks?.GetValue(sav);
            if (allblocks is not SCBlockAccessor scba)
                return false;

            foreach (var sub in offsets)
            {
                var scbkey = sub.SCBKey;
                var offset = sub.Pointer;
                var scb = scba.GetBlock(scbkey);
                if (scb.Type == SCTypeCode.None && sub.Type != SCTypeCode.None)
                    ReflectUtil.SetValue(scb, "Type", sub.Type);

                var ram = psb.com.ReadBytes(RequirePointer(sb.GetPointerAddress(offset)), scb.Data.Length);
                scb.ChangeData(ram);
                if (read is null)
                {
                    read = [ram.ToArray()];
                    continue;
                }

                read.Add(ram.ToArray());
            }
            return true;
        }
        catch (Exception e)
        {
            Debug.WriteLine(e.StackTrace);
            return false;
        }
    }

    /// <summary>
    /// Writes SCBlock data with corresponding display name from SaveFile back to device memory (writes one by one according to mapped pointers).
    /// 将 SaveFile 中对应显示名称的 SCBlock 数据写回到设备内存（按映射的指针逐个写入）。
    /// </summary>
    /// <param name="psb">PokeSysBotMini instance. / PokeSysBotMini 实例。</param>
    /// <param name="block">Display name of the block (Display field). / 块的显示名称（Display 字段）。</param>
    /// <param name="sav">SaveFile object containing Blocks. / 包含 Blocks 的 SaveFile 对象。</param>
    public override void WriteBlocksFromSAV(PokeSysBotMini psb, string block, SaveFile sav)
    {
        if (psb.com is not ICommunicatorNX sb)
            return;

        var blocks = sav.GetType().GetProperty("Blocks");
        var allblocks = blocks?.GetValue(sav);
        if (allblocks is not SCBlockAccessor scba)
            return;

        var offsets = SCBlocks[psb.Version].Where(z => z.Display == block);
        foreach (var sub in offsets)
        {
            var scbkey = sub.SCBKey;
            var offset = sub.Pointer;
            var scb = scba.GetBlock(scbkey);
            if (sub.Method == RWMethod.Main)
                sb.WriteBytesMain(scb.Data, RequirePointer(sb.GetPointerAddress(offset)));
            else
                sb.WriteBytes(scb.Data, RequirePointer(sb.GetPointerAddress(offset)));
        }
    }

    /// <summary>
    /// Gets trainer data for LA version (reads fixed size from MyStatus pointer).
    /// Returns null if read fails or pointer resolution fails.
    /// 获取 LA 版本的训练师数据（从 MyStatus 指针读取固定大小）。
    /// 返回 null 表示无法读取或指针解析失败。
    /// </summary>
    public static readonly Func<PokeSysBotMini, byte[]?> GetTrainerDataLA = psb =>
    {
        if (psb.com is not ICommunicatorNX sb)
            return null;

        var lv = psb.Version;
        var ptr = SCBlocks[lv].First(z => z.Name == "MyStatus").Pointer;
        var ofs = sb.GetPointerAddress(ptr);
        return ofs == 0 ? null : psb.com.ReadBytes(ofs, LA_MYSTATUS_BLOCK_SIZE).ToArray();
    };

    /// <summary>
    /// Gets trainer data for SV version (reads fixed size from MyStatus pointer).
    /// Returns null if read fails or pointer resolution fails.
    /// 获取 SV 版本的训练师数据（从 MyStatus 指针读取固定大小）。
    /// 返回 null 表示无法读取或指针解析失败。
    /// </summary>
    public static readonly Func<PokeSysBotMini, byte[]?> GetTrainerDataSV = psb =>
    {
        if (psb.com is not ICommunicatorNX sb)
            return null;

        var lv = psb.Version;
        var ptr = SCBlocks[lv].First(z => z.Name == "MyStatus").Pointer;
        var ofs = sb.GetPointerAddress(ptr);
        return ofs == 0 ? null : psb.com.ReadBytes(ofs, SV_MYSTATUS_BLOCK_SIZE).ToArray();
    };

    /// <summary>
    /// Gets trainer data for ZA version (reads fixed size from MyStatus pointer).
    /// Returns null if read fails or pointer resolution fails.
    /// 获取 ZA 版本的训练师数据（从 MyStatus 指针读取固定大小）。
    /// 返回 null 表示无法读取或指针解析失败。
    /// </summary>
    public static readonly Func<PokeSysBotMini, byte[]?> GetTrainerDataZA = psb =>
    {
        if (psb.com is not ICommunicatorNX sb)
            return null;

        var lv = psb.Version;
        var ptr = SCBlocks[lv].First(z => z.Name == "MyStatus").Pointer;
        var ofs = sb.GetPointerAddress(ptr);
        return ofs == 0 ? null : psb.com.ReadBytes(ofs, ZA_MYSTATUS_BLOCK_SIZE).ToArray();
    };
}
