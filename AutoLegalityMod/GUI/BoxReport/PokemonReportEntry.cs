using System;
using System.Collections.Generic;
using System.Drawing;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>
/// Report entry for a single Pokémon.
/// 单只宝可梦的报告条目。
/// </summary>
public class PokemonReportEntry
{
    // Basic identification
    /// <summary>Species ID / 种类ID</summary>
    public ushort Species { get; set; }

    /// <summary>Form ID / 形态ID</summary>
    public byte Form { get; set; }

    /// <summary>Species name / 种类名称</summary>
    public string SpeciesName { get; set; } = "";

    /// <summary>Form name / 形态名称</summary>
    public string FormName { get; set; } = "";

    /// <summary>Nickname / 昵称</summary>
    public string Nickname { get; set; } = "";

    /// <summary>Level / 等级</summary>
    public int Level { get; set; }

    /// <summary>Is shiny / 是否闪光</summary>
    public bool IsShiny { get; set; }

    /// <summary>Is egg / 是否是蛋</summary>
    public bool IsEgg { get; set; }

    /// <summary>Personality ID / 个性值</summary>
    public uint PID { get; set; }

    /// <summary>Encryption Constant / 加密常数</summary>
    public uint EncryptionConstant { get; set; }

    /// <summary>PID/IV method analysis result / PID/个体值方法分析结果</summary>
    public string PIDIVMethod { get; set; } = "";

    /// <summary>Matched encounter name / 匹配到的遭遇名称</summary>
    public string EncounterName { get; set; } = "";

    /// <summary>Matched encounter type / 匹配到的遭遇类型</summary>
    public string EncounterType { get; set; } = "";

    // Location info
    /// <summary>Box index (-1 if not in box) / 盒子索引</summary>
    public int BoxIndex { get; set; } = -1;

    /// <summary>Slot index (-1 if not in box) / 槽位索引</summary>
    public int SlotIndex { get; set; } = -1;

    /// <summary>Box name / 盒子名称</summary>
    public string BoxName { get; set; } = "";

    // Stats and nature
    /// <summary>Nature name / 性格名称</summary>
    public string Nature { get; set; } = "";

    /// <summary>Characteristic text / 个性文本</summary>
    public string Characteristic { get; set; } = "";

    /// <summary>Stat nature name (after mint) / 能力性格名称(薄荷后)</summary>
    public string StatNature { get; set; } = "";

    /// <summary>Has mint nature override / 是否有薄荷修正</summary>
    public bool HasMintNature { get; set; }

    /// <summary>Nature stat modifier display (e.g. "+攻击 -速度" or "无变化") / 性格能力修正显示</summary>
    public string NatureStatModifier { get; set; } = "";

    /// <summary>Ability name / 特性名称</summary>
    public string Ability { get; set; } = "";

    /// <summary>Ability number (1, 2, or H) / 特性编号</summary>
    public int AbilityNumber { get; set; }

    /// <summary>Gender symbol / 性别符号</summary>
    public string Gender { get; set; } = "-";

    /// <summary>Gender value (0=M, 1=F, 2=Genderless) / 性别值</summary>
    public byte GenderValue { get; set; }

    public GenerationSpecificStats? GenerationStats { get; set; }
    public GenerationFieldCapabilities FieldCapabilities { get; set; } = GenerationFieldCapabilities.Modern;

    // IVs
    public int IV_HP { get; set; }
    public int IV_ATK { get; set; }
    public int IV_DEF { get; set; }
    public int IV_SPA { get; set; }
    public int IV_SPD { get; set; }
    public int IV_SPE { get; set; }
    /// <summary>Individual Values string / 个体值字符串</summary>
    public string IVs { get; set; } = "";

    // EVs
    public int EV_HP { get; set; }
    public int EV_ATK { get; set; }
    public int EV_DEF { get; set; }
    public int EV_SPA { get; set; }
    public int EV_SPD { get; set; }
    public int EV_SPE { get; set; }
    /// <summary>Effort Values string / 努力值字符串</summary>
    public string EVs { get; set; } = "";

    // Base stats
    /// <summary>Base stat values / 种族值</summary>
    public StatSet? BaseStats { get; set; }

    /// <summary>Base stat total / 种族值总和</summary>
    public int BST { get; set; }

    // Actual stats
    /// <summary>Actual stat values / 能力值</summary>
    public StatSet? ActualStats { get; set; }

    // Types
    /// <summary>Primary type ID / 主属性ID</summary>
    public int Type1 { get; set; }

    /// <summary>Secondary type ID / 副属性ID</summary>
    public int Type2 { get; set; }

    /// <summary>Primary type name / 主属性名称</summary>
    public string Type1Name { get; set; } = "";

    /// <summary>Secondary type name / 副属性名称</summary>
    public string Type2Name { get; set; } = "";

    // OT Info
    /// <summary>Original Trainer name / 初训家名称</summary>
    public string OT { get; set; } = "";

    /// <summary>Trainer ID / 表ID</summary>
    public ushort TID { get; set; }

    /// <summary>Secret ID / 里ID</summary>
    public ushort SID { get; set; }

    /// <summary>Original Trainer Gender symbol / 初训家性别符号</summary>
    public string OriginalTrainerGender { get; set; } = "-";

    /// <summary>HOME Tracker ID / HOME追踪码</summary>
    public ulong HomeTracker { get; set; }

    /// <summary>Trainer Shiny Value / 训练家闪光值</summary>
    public uint TSV { get; set; }

    /// <summary>Trainer language ID / 训练家语言ID</summary>
    public int TrainerLanguageId { get; set; }

    /// <summary>Trainer language name / 训练家语言名称</summary>
    public string TrainerLanguageName { get; set; } = "";

    // Met info
    /// <summary>Met level / 相遇等级</summary>
    public int MetLevel { get; set; }

    /// <summary>Met location name / 相遇地点</summary>
    public string MetLocation { get; set; } = "";

    /// <summary>Egg location name / 孵化地点</summary>
    public string EggLocation { get; set; } = "";

    /// <summary>Met date / 相遇日期</summary>
    public DateOnly? MetDate { get; set; }

    /// <summary>Origin game name / 来源版本名称</summary>
    public string OriginGame { get; set; } = "";

    /// <summary>Origin game version / 来源版本</summary>
    public GameVersion OriginGameEnum { get; set; }

    // Items
    /// <summary>Held item name / 携带道具名称</summary>
    public string HeldItem { get; set; } = "";

    /// <summary>Held item ID / 携带道具ID</summary>
    public int HeldItemId { get; set; }

    /// <summary>Relative path to held item icon / 携带道具图标相对路径</summary>
    public string? HeldItemIconPath { get; set; }

    /// <summary>Ball name / 精灵球名称</summary>
    public string Ball { get; set; } = "";

    /// <summary>Ball ID / 精灵球ID</summary>
    public int BallId { get; set; }

    // Friendship
    /// <summary>Current friendship / 当前亲密度</summary>
    public int Friendship { get; set; }

    /// <summary>Original trainer friendship / 原训练家亲密度</summary>
    public int OriginalTrainerFriendship { get; set; }

    /// <summary>Fateful encounter / 命中注定</summary>
    public bool FatefulEncounter { get; set; }

    // Language
    /// <summary>Language ID / 语言ID</summary>
    public int LanguageId { get; set; }

    /// <summary>Language name / 语言名称</summary>
    public string LanguageName { get; set; } = "";

    // Moves
    /// <summary>Move info array / 招式信息数组</summary>
    public MoveInfo[]? Moves { get; set; }

    /// <summary>Relearn move names / 回忆招式名称</summary>
    public string[]? RelearnMoves { get; set; }

    // Game-specific
    /// <summary>Original Tera type (SV) / 原始太晶属性</summary>
    public bool HasTeraType { get; set; }
    public byte TeraTypeOriginal { get; set; }

    /// <summary>Current Tera type (SV) / 当前太晶属性</summary>
    public byte TeraTypeCurrent { get; set; }

    /// <summary>Original Tera type name / 原始太晶属性名称</summary>
    public string TeraTypeOriginalName { get; set; } = "";

    /// <summary>Current Tera type name / 当前太晶属性名称</summary>
    public string TeraTypeCurrentName { get; set; } = "";

    /// <summary>Has Tera type override / 是否有太晶属性修正</summary>
    public bool HasTeraTypeOverride { get; set; }

    /// <summary>Original Tera type icon / 原始太晶属性图标</summary>
    public Bitmap? TeraTypeOriginalIcon { get; set; }

    /// <summary>Current Tera type icon / 当前太晶属性图标</summary>
    public Bitmap? TeraTypeCurrentIcon { get; set; }

    /// <summary>Dynamax level (SwSh) / 极巨化等级</summary>
    public bool HasDynamaxLevel { get; set; }
    public byte DynamaxLevel { get; set; }

    /// <summary>Can Gigantamax (SwSh) / 是否能超极巨化</summary>
    public bool CanGigantamax { get; set; }

    /// <summary>Is Alpha (PLA) / 是否是头目</summary>
    public bool IsAlpha { get; set; }

    /// <summary>Scale value (SV) / 大小值</summary>
    public bool HasScale { get; set; }
    public byte Scale { get; set; }

    /// <summary>Height scalar / 身高比例</summary>
    public bool HasHeightWeight { get; set; }
    public byte HeightScalar { get; set; }

    /// <summary>Weight scalar / 体重比例</summary>
    public byte WeightScalar { get; set; }

    /// <summary>Affection (Gen 6-7) / 友好度</summary>
    public int Affection { get; set; }

    /// <summary>Contest stats / 华丽大赛属性</summary>
    public ContestStatSet? ContestStats { get; set; }

    /// <summary>Markings string / 标记字符串</summary>
    public string Markings { get; set; } = "";

    // Ribbons
    /// <summary>Ribbon names / 缎带名称列表</summary>
    public List<string>? Ribbons { get; set; }

    /// <summary>Ribbon detailed info list / 缎带详细信息列表</summary>
    public List<RibbonInfo>? RibbonInfos { get; set; }

    /// <summary>Ribbon count / 缎带数量</summary>
    public int RibbonCount { get; set; }

    // Legality
    /// <summary>Is legal / 是否合法</summary>
    public bool IsLegal { get; set; }

    /// <summary>Simple legality report / 简约合法性报告</summary>
    public string LegalityReportSimple { get; set; } = "";

    /// <summary>Verbose legality report / 详细合法性报告</summary>
    public string LegalityReportVerbose { get; set; } = "";

    /// <summary>Legality report text (legacy) / 合法性报告文本</summary>
    public string LegalityReport { get; set; } = "";

    // Sprites and Icons
    /// <summary>Sprite file path / 精灵图片路径</summary>
    public string SpritePath { get; set; } = "";

    /// <summary>Sprite relative path for Markdown / Markdown用相对路径</summary>
    public string SpriteRelativePath { get; set; } = "";

    /// <summary>Sprite image in memory / 内存中的精灵图片</summary>
    public Bitmap? SpriteImage { get; set; }

    /// <summary>Type 1 icon image / 主属性图标</summary>
    public Bitmap? Type1Icon { get; set; }

    /// <summary>Type 2 icon image / 副属性图标</summary>
    public Bitmap? Type2Icon { get; set; }

    /// <summary>Ball icon image / 精灵球图标</summary>
    public Bitmap? BallIcon { get; set; }

    /// <summary>Held item icon image / 持有物图标</summary>
    public Bitmap? HeldItemIcon { get; set; }

    /// <summary>Alpha icon image / 头目图标</summary>
    public Bitmap? AlphaIcon { get; set; }
}
