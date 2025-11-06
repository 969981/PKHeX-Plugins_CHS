namespace PKHeX.Core.Injection;

/// <summary>
/// 表示第8代（或对应版本）在内存中各数据块偏移的容器类。
/// 每个字段为内存中对应数据块的基地址（以 uint 表示）。
/// 该类用于将复杂偏移组织为可复用的对象（例如 <see cref="Rigel2"/>）。
/// </summary>
public sealed class Offsets8
{
    /// <summary>
    /// 盒子信息（Box information）在内存中的偏移。
    /// 表示保存盒子/存储格相关数据的基地址。
    /// </summary>
    public uint BoxInfo;
    /// <summary>
    /// 队伍（Party）信息在内存中的偏移。
    /// 表示当前队伍或玩家携带宝可梦数据的位置。
    /// </summary>
    public uint PartyInfo;
    /// <summary>
    /// 物品（Items）块的内存偏移。
    /// 表示背包或持有物品数据的基地址。
    /// </summary>
    public uint Items;
    /// <summary>
    /// 玩家状态（MyStatus）块的内存偏移。
    /// 包含玩家基本信息（例如名字、ID、语言等）。
    /// </summary>
    public uint MyStatus;
    /// <summary>
    /// 其它杂项（Misc）块的内存偏移。
    /// 包含地图/游戏状态等杂项数据的位置。
    /// </summary>
    public uint Misc;
    /// <summary>
    /// KZukan（图鉴/相关 SCBlocks）块的内存偏移。
    /// 用于存放特定图鉴或扩展数据。
    /// </summary>
    public uint KZukan; // SCBlocks
    /// <summary>
    /// KZukanR1（KZukan 的扩展分区 R1）内存偏移。
    /// </summary>
    public uint KZukanR1; // SCBlocks
    /// <summary>
    /// KZukanR2（KZukan 的扩展分区 R2）内存偏移。
    /// </summary>
    public uint KZukanR2; // SCBlocks
    /// <summary>
    /// KRentalTeam1（租借队伍1）块的内存偏移，用于联机租借队伍数据（SCBlocks）。
    /// </summary>
    public uint KRentalTeam1; // SCBlocks

    // public uint KRentalTeam2;       // SCBlocks
    /// <summary>
    /// KRentalTeam3（租借队伍3）块的内存偏移（SCBlocks）。
    /// </summary>
    public uint KRentalTeam3; // SCBlocks
    /// <summary>
    /// KRentalTeam4（租借队伍4）块的内存偏移（SCBlocks）。
    /// </summary>
    public uint KRentalTeam4; // SCBlocks
    /// <summary>
    /// KRentalTeam5（租借队伍5）块的内存偏移（SCBlocks）。
    /// </summary>
    public uint KRentalTeam5; // SCBlocks
    /// <summary>
    /// KRentalTeam6（租借队伍6）块的内存偏移（SCBlocks）。
    /// </summary>
    public uint KRentalTeam6; // SCBlocks
    /// <summary>
    /// 盒子布局（BoxLayout）在内存中的偏移。
    /// 控制每个盒子的显示顺序或布局信息。
    /// </summary>
    public uint BoxLayout;
    /// <summary>
    /// 已游玩（Played）时间/标记相关的内存偏移。
    /// </summary>
    public uint Played;
    /// <summary>
    /// 融合（Fused）相关数据块偏移（若游戏存在融合机制）。
    /// </summary>
    public uint Fused;
    /// <summary>
    /// 日托（Daycare）相关数据块偏移。
    /// </summary>
    public uint Daycare;
    /// <summary>
    /// 记录（Records）数据块偏移（例如游玩记录、成就等）。
    /// </summary>
    public uint Records;
    /// <summary>
    /// 训练家卡片（TrainerCard）数据块偏移。
    /// </summary>
    public uint TrainerCard;
    /// <summary>
    /// 服装/时装（Fashion）数据块偏移。
    /// </summary>
    public uint Fashion;
    /// <summary>
    /// 突袭（Raid）相关数据块偏移。
    /// </summary>
    public uint Raid;
    /// <summary>
    /// 突袭盔甲（RaidArmor）相关数据块偏移。
    /// </summary>
    public uint RaidArmor;
    /// <summary>
    /// 突袭王冠（RaidCrown）相关数据块偏移。
    /// </summary>
    public uint RaidCrown;
    /// <summary>
    /// 标题画面（TitleScreen）相关数据块偏移。
    /// </summary>
    public uint TitleScreen;
    /// <summary>
    /// 队伍索引（TeamIndexes）在内存中的偏移，用于标示当前或历史队伍顺序等。
    /// </summary>
    public uint TeamIndexes;
    /// <summary>
    /// 名望时间（FameTime）或相关计时器的内存偏移。
    /// </summary>
    public uint FameTime;

    /// <summary>
    /// Rigel2 offsets in the ram that correspond to the same data that is found in the saveblock
    /// Rigel2 在 RAM 中对应的偏移集合。
    /// 该静态只读实例填充了常见字段的具体偏移值，便于在支持的版本中复用。
    /// </summary>
    public static readonly Offsets8 Rigel2 = new()
    {
        MyStatus = 0x45068F18,
        Items = 0x45067A98,
        Raid = 0x450C8A70,
        RaidArmor = 0x450C94D8,
        RaidCrown = 0x450C9F40,
        Misc = 0x45072DF0,
        TrainerCard = 0x45127098,
        Fashion = 0x450748E8,
        KZukan = 0x45069120,
        KZukanR1 = 0x4506DC20,
        KZukanR2 = 0x450703B0,
    };
}
