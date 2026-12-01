using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

/// <summary>
/// Settings configuration for the AutoLegalityMod plugin.
/// AutoLegalityMod 插件的设置配置。
/// </summary>
public class PluginSettings
{
    private const string Trainer = nameof(Trainer);
    private const string Connection = nameof(Connection);
    private const string Customization = nameof(Customization);
    private const string Legality = nameof(Legality);
    private const string LivingDex = nameof(LivingDex);
    private const string TransferDex = nameof(TransferDex);
    private const string Miscellaneous = nameof(Miscellaneous);
    private const string Development = nameof(Development);

    private static readonly JsonSerializerOptions CachedJsonSerializerOptions = new() { WriteIndented = true };

    [Browsable(false)]
    public string? ConfigPath { get; init; }

    // Trainer
    /// <summary>
    /// Allows overriding trainer data with "OT", "TID", "SID", and "OTGender" as part of a Showdown set.
    /// 允许在Showdown数据中使用“OT”、“TID”、“SID”和“OTGender”来覆盖训练师数据。
    /// </summary>
    [Category(Trainer)]
    // [Description("Allows overriding trainer data with \"OT\", \"TID\", \"SID\", and \"OTGender\" as part of a Showdown set.")]
    [Description("允许在Showdown数据中使用“OT”、“TID”、“SID”和“OTGender”来覆盖训练师数据。")]
    public bool AllowTrainerOverride { get; set; } = true;

    /// <summary>
    /// Enables use of custom trainer data based on the "trainers" folder.
    /// 启用基于“trainers”文件夹的自定义训练师数据。
    /// </summary>
    [Category(Trainer)]
    // [Description("Enables use of custom trainer data based on the \"trainers\" folder.")]
    [Description("启用基于“trainers”文件夹的自定义训练师数据。")]
    public bool UseTrainerFolder { get; set; } = true;

    /// <summary>
    /// Default OT Name to use while generating Pokémon.
    /// 生成宝可梦时使用的默认OT名称。
    /// </summary>
    [Category(Trainer)]
    // [Description("Default OT Name to use while generating Pokémon.")]
    [Description("生成宝可梦时使用的默认OT名称。")]
    public string DefaultOT { get; set; } = "ALM";

    /// <summary>
    /// Default TID to use while generating Pokémon. (TID16)
    /// 生成宝可梦时使用的默认TID。(TID16)
    /// </summary>
    [Category(Trainer)]
    // [Description("Default TID to use while generating Pokémon. (TID16)")]
    [Description("生成宝可梦时使用的默认TID。(TID16)")]
    public ushort DefaultTID16 { get; set; } = 54321;

    /// <summary>
    /// Default SID to use while generating Pokémon. (SID16)
    /// 生成宝可梦时使用的默认SID。(SID16)
    /// </summary>
    [Category(Trainer)]
    // [Description("Default SID to use while generating Pokémon. (SID16)")]
    [Description("生成宝可梦时使用的默认SID。(SID16)")]
    public ushort DefaultSID16 { get; set; } = 12345;

    // Connection
    /// <summary>
    /// Stores the last IP used by LiveHeX.
    /// 存储LiveHeX使用的最新的IP地址。
    /// </summary>
    [Category(Connection)]
    // [Description("Stores the last IP used by LiveHeX.")]
    [Description("存储LiveHeX使用的最新的IP地址。")]
    public string LatestIP { get; set; } = "192.168.1.65";

    /// <summary>
    /// Stores the last port used by LiveHeX.
    /// 存储LiveHeX使用的最新端口。
    /// </summary>
    [Category(Connection)]
    // [Description("Stores the last port used by LiveHeX.")]
    [Description("存储LiveHeX使用的最新端口。")]
    public string LatestPort { get; set; } = "6000";

    /// <summary>
    /// Allows LiveHeX to use USB-Botbase instead of sys-botbase.
    /// 允许LiveHeX使用USB-Botbase而不是sys-botbase。
    /// </summary>
    [Browsable(false)]
    [Category(Connection)]
    // [Description("Allows LiveHeX to use USB-Botbase instead of sys-botbase.")]
    [Description("允许LiveHeX使用USB-Botbase而不是sys-botbase。")]
    public bool USBBotBasePreferred { get; set; }


    // Customization
    /// <summary>
    /// Allows overriding Poké Ball with "Ball" in a Showdown set.
    /// 允许在Showdown数据中使用“Ball”来覆盖精灵球。
    /// </summary>
    [Category(Customization)]
    // [Description("Allows overriding Poké Ball with \"Ball\" in a Showdown set.")]
    [Description("允许在Showdown数据中使用“Ball”来覆盖精灵球。")]
    public bool ForceSpecifiedBall { get; set; } = true;

    /// <summary>
    /// The priority order for what games ALM will try.
    /// ALM 尝试使用的游戏优先顺序。
    /// </summary>
    [Category(Customization)]
    // [Description(
    //     @"The priority order for what games ALM will try.
    //         NewestFirst - will use descending game order latest first.
    //         NativeOnly - will use the GamePair for the current save file only.
    //         PriorityOrder - will use the Priority Order setting"
    // )]
    [Description(
        @"ALM 尝试使用的游戏优先顺序。
            NewestFirst - 将使用降序游戏顺序，最新的优先。
            NativeOnly - 仅使用当前存档文件的 GamePair。
            PriorityOrder - 将使用“优先顺序”设置"
    )]
    public GameVersionPriorityType GameVersionPriority { get; set; } = GameVersionPriorityType.NewestFirst;

    /// <summary>
    /// The order of GameVersions ALM will attempt to legalize from.
    /// ALM 尝试合法化的游戏版本顺序。
    /// </summary>
    [Category(Customization)]
    // [Description("The order of GameVersions ALM will attempt to legalize from.")]
    [Description("ALM 尝试合法化的游戏版本顺序。")]
    public List<GameVersion> PriorityOrder { get; set; } = [.. Enum.GetValues<GameVersion>().Where(GameUtil.IsValidSavedVersion).Reverse()];

    /// <summary>
    /// Adds all ribbons that are legal according to PKHeX legality.
    /// 根据PKHeX合法性添加所有合法的缎带。
    /// </summary>
    [Category(Customization)]
    // [Description("Adds all ribbons that are legal according to PKHeX legality.")]
    [Description("根据PKHeX合法性添加所有合法的缎带。")]
    public bool SetAllLegalRibbons { get; set; } = true;

    /// <summary>
    /// Sets all past-generation Pokémon as Battle Ready for games that support it.
    /// 将所有过去世代的宝可梦设置为支持战斗的游戏的战斗就绪状态。
    /// </summary>
    [Category(Customization)]
    // [Description("Sets all past-generation Pokémon as Battle Ready for games that support it.")]
    [Description("将所有过去世代的宝可梦设置为支持战斗的游戏的战斗就绪状态。")]
    public bool SetBattleVersion { get; set; } = true;

    /// <summary>
    /// Uses saved defaults for the box ribbon batch tools instead of asking every time.
    /// 箱子批量缎带工具使用保存的默认值，而不是每次都弹窗询问。
    /// </summary>
    [Category(Customization)]
    [Description("启用后，箱子批量添加全合规缎带 / 完美状态会直接使用下面保存的默认策略，不再每次弹窗询问。")]
    public bool RibbonBatchUseSavedDefaults { get; set; } = true;

    /// <summary>
    /// Default prerequisite handling for the box ribbon batch tools.
    /// 箱子批量缎带工具的默认前置条件处理方式。
    /// </summary>
    [Category(Customization)]
    [Description("箱子批量缎带工具默认是否尽量补齐亲密度、友好度、华丽大赛属性与第六世代超级锻炼，以便解锁更多本来合法但缺前置的缎带。")]
    public bool RibbonBatchMaximizePrerequisitesByDefault { get; set; } = true;

    /// <summary>
    /// Default BattleVersion handling for Sword/Shield ribbon batch operations.
    /// 剑盾箱子批量缎带操作的默认 BattleVersion 处理方式。
    /// </summary>
    [Category(Customization)]
    [Description("在《剑 / 盾》存档中，箱子批量缎带工具默认是否尝试为可转入剑盾的前代宝可梦设置 BattleVersion。")]
    public bool RibbonBatchSetBattleVersionForSWSHByDefault { get; set; } = true;

    /// <summary>
    /// Default move reset handling when BattleVersion is applied in Sword/Shield.
    /// 剑盾设置 BattleVersion 时的默认洗技能处理方式。
    /// </summary>
    [Category(Customization)]
    [Description("在《剑 / 盾》存档中，若默认要设置 BattleVersion，则此项决定是否默认同时重置当前技能与重学技能为对战就绪状态。关闭后只配全合法缎带，不主动改技能。")]
    public bool RibbonBatchResetMovesForBattleVersionByDefault { get; set; }

    /// <summary>
    /// Attempts to choose a matching Poké Ball based on Pokémon color.
    /// 尝试根据宝可梦的颜色选择匹配的精灵球。
    /// </summary>
    [Category(Customization)]
    // [Description("Attempts to choose a matching Poké Ball based on Pokémon color.")]
    [Description("尝试根据宝可梦的颜色选择匹配的精灵球。")]
    public bool SetMatchingBalls { get; set; } = true;

    /// <summary>
    /// Strictly matches requested IVs, Nature, EVs, and Moves from the import template.
    /// 严格匹配导入模板中请求的个体值、性格、努力值与技能。
    /// </summary>
    [Category(Customization)]
    [Description("严格匹配导入模板中请求的个体值、性格、努力值与技能；关闭后将放宽这些限制以优先生成合法个体。")]
    public bool MatchRequestedBuild { get; set; } = true;

    /// <summary>
    /// Controls how requested nature should be matched.
    /// 控制如何匹配请求性格。
    /// </summary>
    [Category(Customization)]
    [Description("控制请求性格的匹配方式：忽略、仅匹配原生性格，或在支持能力修正的版本中允许薄荷性格匹配。")]
    public RequestedNatureMatchPolicy RequestedNatureMatchPolicy { get; set; } = RequestedNatureMatchPolicy.AllowMintAdjusted;

    /// <summary>
    /// Applies requested EVs after a legal candidate is generated.
    /// 在生成出合法个体后，是否继续应用请求的努力值。
    /// </summary>
    [Category(Customization)]
    [Description("在生成出合法个体后应用导入模板中的请求努力值；关闭后仍可匹配性格与其他构筑字段，但不写入请求 EV。")]
    public bool MatchRequestedEVs { get; set; } = true;

    /// <summary>
    /// Controls how IVs are relaxed for older encounters with PID/IV correlation constraints.
    /// 控制在 PID/个体值相关性受限的旧世代遭遇中，如何放宽请求个体值。
    /// </summary>
    [Category(Customization)]
    [Description("控制在三至五代等 PID/个体值相关性较强的场景里，如何处理请求 IV。可保持严格请求、优先更高天然个体，或在当前已覆盖的强相关闪光场景中额外保留显式请求的 0 Atk / 0 Spe。")]
    public CorrelationConstrainedIVStrategy ConstrainedIVStrategy { get; set; } = CorrelationConstrainedIVStrategy.StrictRequestedIVs;

    // 生成的宝可梦等级都是100级的原因
    /// <summary>
    /// Force Showdown sets with level 50 to level 100.
    /// 将等级为50的Showdown数据强制调整为等级100。
    /// </summary>
    [Category(Customization)]
    // [Description("Force Showdown sets with level 50 to level 100")]
    [Description("将等级为50的Showdown数据强制调整为等级100")]
    public bool ForceLevel100for50 { get; set; } = true;

    /// <summary>
    /// Export format for ALM Showdown Template.
    /// 以ALM Showdown 模板为导出格式。
    /// </summary>
    [Category(Customization)]
    // [Description("Export format for ALM Showdown Template")]
    [Description("以ALM Showdown 模板为导出格式")]
    public BattleTemplateDisplayStyle ExportFormat { get; set; } = BattleTemplateDisplayStyle.Showdown;

    // Legality
    /// <summary>Controls whether one-click legalization may regenerate an encounter after local repair fails.</summary>
    [Category(Legality)]
    [DisplayName("一键合法化修复策略")]
    [Description("ExistingFallback：允许局部修复失败后完整重生成；LocalOnly：仅局部修复；PreferIdentity：有兼容候选或候选搜索未完成时阻止重生成，其他情况允许回退。适用于当前个体、当前盒子及全部盒子。")]
    public RepairRegenerationPolicy RepairPolicy { get; set; } = RepairRegenerationPolicy.ExistingFallback;

    [Category(Legality)]
    [DisplayName("预览合法化字段差异")]
    [Description("当前个体合法化成功后，在写入编辑器前展示修改内容并要求确认；不影响批量合法化。")]
    public bool ShowRepairChangePreview { get; set; } = true;

    /// <summary>
    /// Global timeout per Pokémon being generated (in seconds).
    /// 生成每只宝可梦的全局超时时间（以秒为单位）。
    /// </summary>
    [Category(Legality)]
    // [Description("Global timeout per Pokémon being generated (in seconds)")]
    [Description("生成每只宝可梦的全局超时时间（以秒为单位）")]
    public int Timeout { get; set; } = 15;

    /// <summary>
    /// Defines the order in which Pokémon encounters are prioritized.
    /// 定义宝可梦遭遇的优先顺序。
    /// </summary>
    [Category(Legality)]
    // [Description("Defines the order in which Pokémon encounters are prioritized")]
    [Description("定义宝可梦遭遇的优先顺序")]
    public List<EncounterTypeGroup> PrioritizeEncounters { get; set; } =
    [
        EncounterTypeGroup.Egg,
        EncounterTypeGroup.Static,
        EncounterTypeGroup.Trade,
        EncounterTypeGroup.Slot,
        EncounterTypeGroup.Mystery,
    ];

    /// <summary>
    /// Produces an Easter Egg Pokémon if the provided set is illegal.
    /// 如果提供的数据不合法，则生成一个彩蛋宝可梦。
    /// </summary>
    [Category(Legality)]
    // [Description("Produces an Easter Egg Pokémon if the provided set is illegal.")]
    [Description("如果提供的数据不合法，则生成一个彩蛋宝可梦。")]
    public bool EnableEasterEggs { get; set; }

    // Living Dex
    /// <summary>
    /// Generate all forms of the Pokémon. Note that some generations may not have enough box space for all forms.
    /// 生成宝可梦的所有形态。请注意，某些世代可能没有足够的盒子空间来容纳所有形态。
    /// </summary>
    [Category(LivingDex)]
    // [Description("Generate all forms of the Pokémon. Note that some generations may not have enough box space for all forms.")]
    [Description("生成宝可梦的所有形态。请注意，某些世代可能没有足够的盒子空间来容纳所有形态。")]
    public bool IncludeForms { get; set; }

    /// <summary>
    /// Try to generate the shiny version of the Pokémon if possible.
    /// 如果可能，尝试生成宝可梦的闪光版本。
    /// </summary>
    [Category(LivingDex)]
    // [Description("Try to generate the shiny version of the Pokémon if possible.")]
    [Description("如果可能，尝试生成宝可梦的闪光版本。")]
    public bool SetShiny { get; set; }

    /// <summary>
    /// Try to generate the alpha version of the Pokémon if possible.
    /// 如果可能，尝试生成头目宝可梦。
    /// </summary>
    [Category(LivingDex)]
    // [Description("Try to generate the alpha version of the Pokémon if possible.")]
    [Description("如果可能，尝试生成头目宝可梦。")]
    public bool SetAlpha { get; set; }

    /// <summary>
    /// Requests a recommended battle build for Living Dex entries.
    /// 为 Living Dex 个体请求推荐对战构筑。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用后，Living Dex 会按种族值请求推荐性格、努力值、满个体与建议招式；若不合法则按现有合法化回退。")]
    public bool UseRecommendedBattleBuild { get; set; } = true;

    /// <summary>
    /// Requests the recommended nature when recommended Living Dex battle builds are enabled.
    /// 启用推荐构筑时请求推荐性格。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用推荐构筑时，是否请求推荐性格。总开关关闭时此项不生效。")]
    public bool UseRecommendedBattleNature { get; set; } = true;

    /// <summary>
    /// Requests recommended IVs when recommended Living Dex battle builds are enabled.
    /// 启用推荐构筑时请求推荐个体值。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用推荐构筑时，是否请求推荐 IV。总开关关闭时此项不生效。")]
    public bool UseRecommendedBattleIVs { get; set; } = true;

    /// <summary>
    /// Requests recommended EVs when recommended Living Dex battle builds are enabled.
    /// 启用推荐构筑时请求推荐努力值。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用推荐构筑时，是否请求推荐 EV。总开关关闭时此项不生效。")]
    public bool UseRecommendedBattleEVs { get; set; } = true;

    /// <summary>
    /// Requests recommended moves when recommended Living Dex battle builds are enabled.
    /// 启用推荐构筑时请求推荐招式。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用推荐构筑时，是否请求推荐招式。总开关关闭时此项不生效。")]
    public bool UseRecommendedBattleMoves { get; set; } = true;

    /// <summary>
    /// Requests the lowest legal level for regular Living Dex entries.
    /// 普通 Living Dex 生成时请求最低合法等级。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用后，普通 Living Dex 会从低等级开始尝试生成合法个体；关闭时保持旧行为。")]
    public bool UseLivingDexMinimumLevel { get; set; }

    /// <summary>
    /// Controls whether requested moves or the lower level should win when both cannot be legal together.
    /// 控制请求招式与最低等级不能同时合法时，优先保留哪一边。
    /// </summary>
    [Category(LivingDex)]
    [Description("最低等级生成的冲突策略：PreferMoves 会先保留技能并按需提高等级；PreferMinimumLevel 会先保留低等级并允许去掉冲突技能。")]
    public LivingDexMinimumLevelPriority LivingDexMinimumLevelPriority { get; set; } = LivingDexMinimumLevelPriority.PreferMoves;

    /// <summary>
    /// Optional custom Showdown sets for Living Dex recommended builds.
    /// Living Dex 推荐构筑使用的可选自定义 Showdown 文本。
    /// </summary>
    [Category(LivingDex)]
    [Description("可选：为 Living Dex 推荐构筑提供自定义 Showdown 文本；按物种/形态匹配，自定义字段优先，缺失字段由推荐构筑补齐。")]
    public string LivingDexCustomShowdownSets { get; set; } = string.Empty;

    /// <summary>
    /// Optional target version for regular Living Dex generation.
    /// 普通 Living Dex 生成的可选目标版本。
    /// </summary>
    [Category(LivingDex)]
    [Description("普通 Living Dex 的可选目标版本。Any 表示沿用当前存档版本和全局版本优先级；选择具体版本时会优先按该版本生成。")]
    public GameVersion LivingDexTargetVersion { get; set; } = GameVersion.Any;

    /// <summary>
    /// Optional origin generation preference for regular Living Dex generation.
    /// 普通 Living Dex 生成的可选来源世代偏好。
    /// </summary>
    [Category(LivingDex)]
    [Description("普通 Living Dex 的可选来源世代偏好。0 表示自动；指定具体游戏版本时，具体版本优先。")]
    public byte LivingDexTargetGeneration { get; set; }

    /// <summary>
    /// Enable the multi-process workerized Living Dex generation path.
    /// 启用多进程 Worker 化的 Living Dex 生成路径。
    /// </summary>
    [Category(LivingDex)]
    [Description("启用多进程 Worker 化的 Living Dex 生成路径。")]
    public bool UseMultiProcessWorker { get; set; }

    /// <summary>
    /// Worker process count for multi-process Living Dex generation.
    /// 仅在启用多进程时生效；小于等于 0 表示自动。
    /// </summary>
    [Category(LivingDex)]
    [Description("多进程 Living Dex 的 Worker 数量（<=0 自动）。")]
    public int WorkerCount { get; set; }

    /// <summary>
    /// Optional absolute/relative worker executable path.
    /// 可选 Worker 可执行文件路径，留空则自动探测。
    /// </summary>
    [Category(LivingDex)]
    [Description("Worker 可执行文件路径（留空自动探测）。")]
    public string WorkerExecutablePath { get; set; } = string.Empty;

    /// <summary>
    /// Generate Transfer Living Dex destination game.
    /// 生成传输生活图鉴目标游戏。
    /// </summary>
    [Category(TransferDex)]
    // [Description("Generate Transfer Living Dex destination game")]
    [Description("生成传输生活图鉴目标游戏")]
    public GameVersion TransferVersion { get; set; } = Latest.Version;

    // Miscellaneous
    /// <summary>
    /// Used for "Generate Smogon Sets". If set to true, ALM will ask for approval for each set before attempting to generate it.
    /// 用于“生成Smogon数据”。如果设置为true，ALM将在尝试生成每个数据之前请求批准。
    /// </summary>
    [Category(Miscellaneous)]
    // [Description("Used for \"Generate Smogon Sets\". If set to true, ALM will ask for approval for each set before attempting to generate it.")]
    [Description("用于“生成Smogon数据”。如果设置为true，ALM将在尝试生成每个数据之前请求批准。")]
    public bool PromptForSmogonImport { get; set; }

    /// <summary>
    /// Sets markings on the Pokémon based on IVs.
    /// 根据IV设置宝可梦的标记。
    /// </summary>
    [Category(Miscellaneous)]
    // [Description("Sets markings on the Pokémon based on IVs.")]
    [Description("根据IV设置宝可梦的标记。")]
    public bool UseMarkings { get; set; } = true;

    /// <summary>
    /// Sets IVs of 31 to blue and 30 to red if enabled. Otherwise, sets IVs of 31 to blue and 0 to red.
    /// 如果启用，则将31的IV设置为蓝色，30的IV设置为红色。否则，将31的IV设置为蓝色，0的IV设置为红色。
    /// </summary>
    [Category(Miscellaneous)]
    // [Description("Sets IVs of 31 to blue and 30 to red if enabled. Otherwise, sets IVs of 31 to blue and 0 to red.")]
    [Description("如果启用，则将31的IV设置为蓝色，30的IV设置为红色。否则，将31的IV设置为蓝色，0的IV设置为红色。")]
    public bool UseCompetitiveMarkings { get; set; } = true;

    /// <summary>
    /// Sets the types to use when generating a random team of Pokémon.
    /// 设置生成随机宝可梦队伍时使用的类型。
    /// </summary>
    [Category(Miscellaneous)]
    // [Description("Sets the types to use when generating a random team of Pokémon.")]
    [Description("设置生成随机宝可梦队伍时使用的类型。")]
    public MoveType[] RandomTypes { get; set; } = [];

    // Development
    /// <summary>
    /// If enabled, ignores version mismatch warnings until the next PKHeX.Core release. Also bypasses Switch connection checks.
    /// 如果启用，则忽略版本不匹配警告，直到下一个PKHeX.Core版本发布。还绕过Switch连接检查。
    /// </summary>
    [Category(Development)]
    // [Description("If enabled, ignores version mismatch warnings until the next PKHeX.Core release. Also bypasses Switch connection checks.")]
    [Description("如果启用，则忽略版本不匹配警告，直到下一个PKHeX.Core版本发布。还绕过Switch连接检查。")]
    public bool EnableDevMode { get; set; }

    [Browsable(false)]
    public string LatestAllowedVersion { get; set; } = "0.0.0.0";
    [Browsable(false)]
    public decimal refreshRate { get; set; } = 1000;
    
    /// <summary>
    /// Saves the current configuration to the almconfig.json file.
    /// 保存当前配置到 almconfig.json 文件。
    /// </summary>
    public void Save()
    {
        string output = JsonSerializer.Serialize(this, CachedJsonSerializerOptions);
        using StreamWriter sw = new(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "almconfig.json"));
        sw.WriteLine(output);
    }
}
