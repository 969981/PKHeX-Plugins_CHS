using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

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
    [Category(Trainer)]
    // [Description("Allows overriding trainer data with \"OT\", \"TID\", \"SID\", and \"OTGender\" as part of a Showdown set.")]
    [Description("允许在Showdown数据中使用“OT”、“TID”、“SID”和“OTGender”来覆盖训练师数据。")]
    public bool AllowTrainerOverride { get; set; } = true;

    [Category(Trainer)]
    // [Description("Enables use of custom trainer data based on the \"trainers\" folder.")]
    [Description("启用基于“trainers”文件夹的自定义训练师数据。")]
    public bool UseTrainerFolder { get; set; } = true;

    [Category(Trainer)]
    // [Description("Default OT Name to use while generating Pokémon.")]
    [Description("生成宝可梦时使用的默认OT名称。")]
    public string DefaultOT { get; set; } = "ALM";

    [Category(Trainer)]
    // [Description("Default TID to use while generating Pokémon. (TID16)")]
    [Description("生成宝可梦时使用的默认TID。(TID16)")]
    public ushort DefaultTID16 { get; set; } = 54321;

    [Category(Trainer)]
    // [Description("Default SID to use while generating Pokémon. (SID16)")]
    [Description("生成宝可梦时使用的默认SID。(SID16)")]
    public ushort DefaultSID16 { get; set; } = 12345;

    // Connection
    [Category(Connection)]
    // [Description("Stores the last IP used by LiveHeX.")]
    [Description("存储LiveHeX使用的最新的IP地址。")]
    public string LatestIP { get; set; } = "192.168.1.65";

    [Category(Connection)]
    // [Description("Stores the last port used by LiveHeX.")]
    [Description("存储LiveHeX使用的最新端口。")]
    public string LatestPort { get; set; } = "6000";

    [Browsable(false)]
    [Category(Connection)]
    // [Description("Allows LiveHeX to use USB-Botbase instead of sys-botbase.")]
    [Description("允许LiveHeX使用USB-Botbase而不是sys-botbase。")]
    public bool USBBotBasePreferred { get; set; }


    // Customization
    [Category(Customization)]
    // [Description("Allows overriding Poké Ball with \"Ball\" in a Showdown set.")]
    [Description("允许在Showdown数据中使用“Ball”来覆盖精灵球。")]
    public bool ForceSpecifiedBall { get; set; } = true;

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

    [Category(Customization)]
    // [Description("The order of GameVersions ALM will attempt to legalize from.")]
    [Description("ALM 尝试合法化的游戏版本顺序。")]
    public List<GameVersion> PriorityOrder { get; set; } = [.. Enum.GetValues<GameVersion>().Where(GameUtil.IsValidSavedVersion).Reverse()];

    [Category(Customization)]
    // [Description("Adds all ribbons that are legal according to PKHeX legality.")]
    [Description("根据PKHeX合法性添加所有合法的缎带。")]
    public bool SetAllLegalRibbons { get; set; } = true;

    [Category(Customization)]
    // [Description("Sets all past-generation Pokémon as Battle Ready for games that support it.")]
    [Description("将所有过去世代的宝可梦设置为支持战斗的游戏的战斗就绪状态。")]
    public bool SetBattleVersion { get; set; } = true;

    [Category(Customization)]
    // [Description("Attempts to choose a matching Poké Ball based on Pokémon color.")]
    [Description("尝试根据宝可梦的颜色选择匹配的精灵球。")]
    public bool SetMatchingBalls { get; set; } = true;

    // 生成的宝可梦等级都是100级的原因
    [Category(Customization)]
    // [Description("Force Showdown sets with level 50 to level 100")]
    [Description("将等级为50的Showdown数据强制调整为等级100")]
    public bool ForceLevel100for50 { get; set; } = true;

    [Category(Customization)]
    // [Description("Export format for ALM Showdown Template")]
    [Description("以ALM Showdown 模板为导出格式")]
    public BattleTemplateDisplayStyle ExportFormat { get; set; } = BattleTemplateDisplayStyle.Showdown;

    // Legality
    [Category(Legality)]
    // [Description("Global timeout per Pokémon being generated (in seconds)")]
    [Description("生成每只宝可梦的全局超时时间（以秒为单位）")]
    public int Timeout { get; set; } = 15;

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

    [Category(Legality)]
    // [Description("Produces an Easter Egg Pokémon if the provided set is illegal.")]
    [Description("如果提供的数据不合法，则生成一个彩蛋宝可梦。")]
    public bool EnableEasterEggs { get; set; }

    // Living Dex
    [Category(LivingDex)]
    // [Description("Generate all forms of the Pokémon. Note that some generations may not have enough box space for all forms.")]
    [Description("生成宝可梦的所有形态。请注意，某些世代可能没有足够的盒子空间来容纳所有形态。")]
    public bool IncludeForms { get; set; }

    [Category(LivingDex)]
    // [Description("Try to generate the shiny version of the Pokémon if possible.")]
    [Description("如果可能，尝试生成宝可梦的闪光版本。")]
    public bool SetShiny { get; set; }

    [Category(LivingDex)]
    // [Description("Try to generate the alpha version of the Pokémon if possible.")]
    [Description("如果可能，尝试生成头目宝可梦。")]
    public bool SetAlpha { get; set; }

    [Category(TransferDex)]
    // [Description("Generate Transfer Living Dex destination game")]
    [Description("生成传输生活图鉴目标游戏")]
    public GameVersion TransferVersion { get; set; } = Latest.Version;

    // Miscellaneous
    [Category(Miscellaneous)]
    // [Description("Used for \"Generate Smogon Sets\". If set to true, ALM will ask for approval for each set before attempting to generate it.")]
    [Description("用于“生成Smogon数据”。如果设置为true，ALM将在尝试生成每个数据之前请求批准。")]
    public bool PromptForSmogonImport { get; set; }

    [Category(Miscellaneous)]
    // [Description("Sets markings on the Pokémon based on IVs.")]
    [Description("根据IV设置宝可梦的标记。")]
    public bool UseMarkings { get; set; } = true;

    [Category(Miscellaneous)]
    // [Description("Sets IVs of 31 to blue and 30 to red if enabled. Otherwise, sets IVs of 31 to blue and 0 to red.")]
    [Description("如果启用，则将31的IV设置为蓝色，30的IV设置为红色。否则，将31的IV设置为蓝色，0的IV设置为红色。")]
    public bool UseCompetitiveMarkings { get; set; } = true;

    [Category(Miscellaneous)]
    // [Description("Sets the types to use when generating a random team of Pokémon.")]
    [Description("设置生成随机宝可梦队伍时使用的类型。")]
    public MoveType[] RandomTypes { get; set; } = [];

    // Development
    [Category(Development)]
    // [Description("If enabled, ignores version mismatch warnings until the next PKHeX.Core release. Also bypasses Switch connection checks.")]
    [Description("如果启用，则忽略版本不匹配警告，直到下一个PKHeX.Core版本发布。还绕过Switch连接检查。")]
    public bool EnableDevMode { get; set; }

    [Browsable(false)]
    public string LatestAllowedVersion { get; set; } = "0.0.0.0";

    public void Save()
    {
        string output = JsonSerializer.Serialize(this, CachedJsonSerializerOptions);
        using StreamWriter sw = new(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "almconfig.json"));
        sw.WriteLine(output);
    }
}
