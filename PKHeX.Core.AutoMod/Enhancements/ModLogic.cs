using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using static PKHeX.Core.Species;
using static PKHeX.Core.LegalityCheckResultCode;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Miscellaneous enhancement methods
/// 杂项增强方法工具类。
/// 提供活图鉴生成、随机队伍生成、盒子合法化、遭遇生成等多种增强功能。
/// 包含活图鉴配置、Showdown 导出、地区形态处理、形态道具映射等实用工具方法。
/// </summary>
public static class ModLogic
{
    /// <summary>
    /// Living Dex configuration settings.
    /// 活图鉴配置设置。
    /// 包含是否包含所有形态、是否设置闪光、是否设置头目（Alpha）以及传输目标版本等选项。
    /// </summary>
    public static LivingDexConfig Config { get; set; } = new()
    {
        IncludeForms = false,
        SetShiny = false,
        SetAlpha = false,
        TransferVersion = GameVersion.SL,
    };

    /// <summary>
    /// Gets or sets whether to include all forms in living dex generation.
    /// 获取或设置是否在活图鉴生成中包含所有形态。
    /// </summary>
    public static bool IncludeForms { get; set; }
    
    /// <summary>
    /// Gets or sets whether to generate shiny Pokémon in living dex.
    /// 获取或设置是否在活图鉴中生成闪光宝可梦。
    /// </summary>
    public static bool SetShiny { get; set; }
    
    /// <summary>
    /// Gets or sets whether to generate Alpha Pokémon in living dex (PLA/ZA).
    /// 获取或设置是否在活图鉴中生成头目宝可梦（适用于 PLA/ZA）。
    /// </summary>
    public static bool SetAlpha { get; set; }
    
    /// <summary>
    /// Gets or sets the target game version for living dex transfer.
    /// 获取或设置活图鉴传输的目标游戏版本。
    /// </summary>
    public static GameVersion TransferVersion { get; set; }

    /// <summary>
    /// Exports the <see cref="SaveFile.CurrentBox"/> to <see cref="ShowdownSet"/> as a single string.
    /// 将当前盒子（<see cref="SaveFile.CurrentBox"/>）导出为单个 <see cref="ShowdownSet"/> 字符串。
    /// </summary>
    /// <param name="provider">Save File to export from. 要导出的存档文件提供者。</param>
    /// <returns>Concatenated string of all sets in the current box. 当前盒子中所有配置的连接字符串。</returns>
    public static string GetRegenSetsFromBoxCurrent(this ISaveFileProvider provider) => GetRegenSetsFromBox(provider.SAV, provider.CurrentBox);

    /// <summary>
    /// Exports the <see cref="box"/> to <see cref="ShowdownSet"/> as a single string.
    /// 将指定盒子（<see cref="box"/>）导出为单个 <see cref="ShowdownSet"/> 字符串。
    /// </summary>
    /// <param name="sav">Save File to export from. 要导出的存档文件。</param>
    /// <param name="box">Box to export from. 要导出的盒子索引。</param>
    /// <returns>Concatenated string of all sets in the specified box. 指定盒子中所有配置的连接字符串。</returns>
    public static string GetRegenSetsFromBox(this SaveFile sav, int box)
    {
        Span<PKM> data = sav.GetBoxData(box);
        var sep = Environment.NewLine + Environment.NewLine;
        return data.GetRegenSets(sep);
    }

    /// <summary>
    /// Gets a living dex (one per species, not every form)
    /// 生成活图鉴（每个物种一只，不包含所有形态）。
    /// 使用默认的 <see cref="Config"/> 配置。
    /// </summary>
    /// <param name="sav">Save File to receive the generated <see cref="PKM"/>. 接收生成的 <see cref="PKM"/> 的存档文件。</param>
    /// <param name="personal">Personal table containing species and form data. 包含物种和形态数据的个体表。</param>
    /// <returns>Consumable list of newly generated <see cref="PKM"/> data. 新生成的 <see cref="PKM"/> 数据的可消费列表。</returns>
    public static IEnumerable<PKM> GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal) => sav.GenerateLivingDex(personal, Config);

    /// <summary>
    /// Gets a living dex (one per species, not every form)
    /// 生成活图鉴（每个物种一只，可选择是否包含所有形态）。
    /// 支持并行生成以提高性能，包含对特殊物种（如 Alcremie）的特殊处理。
    /// </summary>
    /// <param name="sav">Save File to receive the generated <see cref="PKM"/>. 接收生成的 <see cref="PKM"/> 的存档文件。</param>
    /// <param name="personal">Personal table containing species and form data. 包含物种和形态数据的个体表。</param>
    /// <param name="cfg">Configuration specifying living dex options. 指定活图鉴选项的配置。</param>
    /// <returns>Consumable list of newly generated <see cref="PKM"/> data. 新生成的 <see cref="PKM"/> 数据的可消费列表。</returns>
    public static IEnumerable<PKM> GenerateLivingDex(this ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg)
    {
        // Living Dex generation needs a much higher timeout than the default (15s).
        // Many species (especially Gen 3 with PID/IV correlation) need more time.
        // 全图鉴生成需要比默认值（15秒）更长的超时时间。
        // 许多物种（尤其是具有 PID/IV 关联的 Gen 3）需要更长时间。
        var origTimeout = APILegality.Timeout;
        APILegality.Timeout = Math.Max(origTimeout, 300);
        try
        {
        return cfg.UseMultiProcessWorker && TryGenerateLivingDexMultiProcess(sav, personal, cfg, out var multiProcessResult)
            ? multiProcessResult
            : GenerateLivingDexRange(sav, personal, cfg, 1, personal.MaxSpeciesID);
        }
        finally
        {
            APILegality.Timeout = origTimeout;
        }
    }

    public static IEnumerable<PKM> GenerateLivingDexRange(this ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg, int startSpeciesInclusive, int endSpeciesInclusive)
    {
        if (startSpeciesInclusive < 1)
            startSpeciesInclusive = 1;
        if (endSpeciesInclusive > personal.MaxSpeciesID)
            endSpeciesInclusive = personal.MaxSpeciesID;
        if (endSpeciesInclusive < startSpeciesInclusive)
            return [];

        var estimated = Math.Max(8, endSpeciesInclusive - startSpeciesInclusive + 1);
        var pklist = new List<PKM>(estimated);
        // Sequential deduplication: HashSet is sufficient since we no longer use parallel execution
        // 串行去重：由于不再使用并行执行，HashSet 即可满足需求
        var includeForms = cfg.IncludeForms;
        var seen = includeForms ? new HashSet<(ushort Species, byte Form)>() : null;
        // Always use the current save trainer for Living Dex generation.
        // This avoids trainer-folder fallback mismatches that can reduce coverage for older games.
        // Living Dex should reflect the active save context, not an external trainer profile.
        // Living Dex 生成始终使用当前存档训练家，避免 trainer folder 回退数据导致旧世代覆盖率下降。
        var tr = sav;
        var context = sav.Context;
        var generation = sav.Generation;
        var setShiny = cfg.SetShiny;
        var setAlpha = cfg.SetAlpha;
        var str = GameInfo.Strings;
        var fullRange = startSpeciesInclusive == 1 && endSpeciesInclusive == personal.MaxSpeciesID;
        if (fullRange)
            TrackingCount = 0;
        // Sequential execution: TryAPIConvert (the core legalization engine) is NOT thread-safe.
        // Parallel.For caused non-deterministic species loss (e.g. Gen3 386→235) because
        // concurrent calls corrupt internal state. Sequential execution is the only reliable fix.
        // 串行执行：TryAPIConvert（核心合法化引擎）不是线程安全的。
        // Parallel.For 导致非确定性物种丢失（如 Gen3 386→235），因为并发调用会破坏内部状态。
        // 串行执行是唯一可靠的修复方案。
        for (int id = startSpeciesInclusive; id <= endSpeciesInclusive; id++)
        {
            var s = (ushort)id;
            if (!personal.IsSpeciesInGame(s))
            {
                if (fullRange)
                    TrackingCount++;
                continue;
            }

            var num_forms = personal[s].FormCount;
            if (num_forms == 1 && includeForms) // Validate through form lists
                num_forms = (byte)FormConverter.GetFormList(s, str.types, str.forms, GameInfo.GenderSymbolUnicode, context).Length;
            if (s == (ushort)Alcremie)
                num_forms = (byte)(num_forms * 6);
            uint formarg = 0;
            byte acform = 0;
            for (byte f = 0; f < num_forms; f++)
            {
                var form = includeForms ? f : GetBaseForm((Species)s, f, sav);
                if (s == (ushort)Alcremie)
                {
                    form = acform;
                    if (f % 6 == 0)
                    {
                        acform++;
                        formarg = 0;
                    }
                    else
                    {
                        formarg++;
                    }
                }

                if (!personal.IsPresentInGame(s, form) || FormInfo.IsLordForm(s, form, context) || FormInfo.IsBattleOnlyForm(s, form, generation) || FormInfo.IsFusedForm(s, form, generation) || (FormInfo.IsTotemForm(s, form) && context is not EntityContext.Gen7))
                    continue;
                var pk = AddPKM(sav, tr, s, form, setShiny, setAlpha);
                if (pk is null || pk.Species != s || (includeForms && pk.Form != form))
                    continue;

                // Alcremie (869) allows multiple forms with same species+form (different formarg)
                // Alcremie (869) 允许相同 species+form 但不同 formarg 的多个条目
                if (includeForms && pk.Species != 869 && !seen!.Add((pk.Species, pk.Form)))
                    continue;

                if (s == (ushort)Alcremie)
                    pk.ChangeFormArgument(formarg);
                pklist.Add(pk);
                if (!includeForms)
                    break;
            }
            if (fullRange)
                TrackingCount++;
        }

        return pklist;
    }
    
    /// <summary>
    /// Gets or sets the tracking count for living dex generation progress.
    /// 获取或设置活图鉴生成进度的跟踪计数。
    /// </summary>
    public static int TrackingCount { get; set; }
    
    /// <summary>
    /// Generates a living dex for transfer between games, considering both source and destination game restrictions.
    /// 生成用于游戏间传输的活图鉴，同时考虑源游戏和目标游戏的限制。
    /// 使用默认的 <see cref="Config"/> 配置。
    /// </summary>
    /// <param name="src">The source trainer information. 源训练家信息。</param>
    /// <returns>An enumerable of generated <see cref="PKM"/> objects valid for transfer. 可用于传输的生成的 <see cref="PKM"/> 对象的可枚举集合。</returns>
    public static IEnumerable<PKM> GenerateTransferLivingDex(this ITrainerInfo src) => src.GenerateTransferLivingDex(Config);
    
    /// <summary>
    /// Generates a living dex for transfer between games, considering both source and destination game restrictions.
    /// 生成用于游戏间传输的活图鉴，同时考虑源游戏和目标游戏的限制。
    /// 确保生成的宝可梦在源游戏和目标游戏中均存在且合法。
    /// </summary>
    /// <param name="src">The source trainer information. 源训练家信息。</param>
    /// <param name="cfg">The living dex configuration specifying transfer options. 指定传输选项的活图鉴配置。</param>
    /// <returns>An enumerable of generated <see cref="PKM"/> objects valid for transfer. 可用于传输的生成的 <see cref="PKM"/> 对象的可枚举集合。</returns>
    public static IEnumerable<PKM> GenerateTransferLivingDex(this ITrainerInfo src, LivingDexConfig cfg)
    {
        // Temporarily increase timeout for dex generation
        // 临时增加超时时间用于图鉴生成
        var origTimeout = APILegality.Timeout;
        APILegality.Timeout = Math.Max(origTimeout, 300);
        try
        {
        return GenerateTransferLivingDexCore(src, cfg);
        }
        finally
        {
            APILegality.Timeout = origTimeout;
        }
    }

    private static IEnumerable<PKM> GenerateTransferLivingDexCore(ITrainerInfo src, LivingDexConfig cfg)
    {
        var srcPersonal = GameData.GetPersonal(src.Version);

        // Destination restrictions
        var destPersonal = GameData.GetPersonal(cfg.TransferVersion);
        var context = cfg.TransferVersion.Context;
        var generation = cfg.TransferVersion.Generation;

        var pklist = new List<PKM>(srcPersonal.MaxSpeciesID);
        // Sequential deduplication: HashSet is sufficient since we no longer use parallel execution
        // 串行去重：由于不再使用并行执行，HashSet 即可满足需求
        var includeForms = cfg.IncludeForms;
        var seen = includeForms ? new HashSet<(ushort Species, byte Form)>() : null;
        var setShiny = cfg.SetShiny;
        var setAlpha = cfg.SetAlpha;
        var str = GameInfo.Strings;
        // Use the source save trainer to keep transfer generation deterministic and tied to active save data.
        // 使用源存档训练家以保持传输图鉴生成的确定性，并与当前存档上下文一致。
        var tr = src;

        // Sequential execution: TryAPIConvert is NOT thread-safe (see GenerateLivingDex comments)
        // 串行执行：TryAPIConvert 不是线程安全的（参见 GenerateLivingDex 注释）
        for (int id = 1; id <= srcPersonal.MaxSpeciesID; id++)
        {
            var s = (ushort)id;
            if (!srcPersonal.IsSpeciesInGame(s))
                continue;
            if (!destPersonal.IsSpeciesInGame(s))
                continue;
            var num_forms = srcPersonal[s].FormCount;
            if (num_forms == 1 && includeForms) // Validate through form lists
                num_forms = (byte)FormConverter.GetFormList(s, str.types, str.forms, GameInfo.GenderSymbolUnicode, context).Length;

            for (byte f = 0; f < num_forms; f++)
            {
                if (!destPersonal.IsPresentInGame(s, f) || FormInfo.IsLordForm(s, f, context) || FormInfo.IsBattleOnlyForm(s, f, generation) || FormInfo.IsFusedForm(s, f, generation) || (FormInfo.IsTotemForm(s, f) && context is not EntityContext.Gen7))
                    continue;
                var form = includeForms ? f : GetBaseForm((Species)s, f, src);
                var pk = AddPKM(src, tr, s, form, setShiny, setAlpha);
                if (pk is null || pk.Species != s || (includeForms && pk.Form != form))
                    continue;

                // Deduplication: Add returns false if key already exists
                // 去重：如果 key 已存在则 Add 返回 false
                if (includeForms && !seen!.Add((pk.Species, pk.Form)))
                    continue;

                pklist.Add(pk);
                if (!includeForms)
                    break;
            }
        }

        return pklist;
    }

    /// <summary>
    /// Checks if a species has a regional form in Scarlet/Violet.
    /// 检查物种是否在朱/紫中有地区形态。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has a regional form in SV. 若物种在 SV 中有地区形态则返回 true。</returns>
    private static bool IsRegionalSV(Species s) => s is Tauros or Wooper;
    
    /// <summary>
    /// Checks if a species has a regional form in Legends: Arceus.
    /// 检查物种是否在传说阿尔宙斯中有地区形态（洗翠形态）。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has a Hisuian form. 若物种有洗翠形态则返回 true。</returns>
    private static bool IsRegionalLA(Species s) => s is Growlithe or Arcanine or Voltorb or Electrode or Typhlosion or Qwilfish or Sneasel or Samurott or Lilligant or Zorua or Zoroark or Braviary or Sliggoo or Goodra or Avalugg or Decidueye;
    
    /// <summary>
    /// Checks if a species has a regional form in Sword/Shield.
    /// 检查物种是否在剑/盾中有地区形态（伽勒尔形态）。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has a Galarian form. 若物种有伽勒尔形态则返回 true。</returns>
    private static bool IsRegionalSH(Species s) => s is Meowth or Slowpoke or Ponyta or Rapidash or Slowbro or Slowking or Farfetchd or Weezing or MrMime or Articuno or Moltres or Zapdos or Corsola or Zigzagoon or Linoone or Darumaka or Darmanitan or Yamask or Stunfisk;
    
    /// <summary>
    /// Checks if a species has a regional form in Sun/Moon.
    /// 检查物种是否在日/月中有地区形态（阿罗拉形态）。
    /// </summary>
    /// <param name="s">Species to check. 要检查的物种。</param>
    /// <returns>True if the species has an Alolan form. 若物种有阿罗拉形态则返回 true。</returns>
    private static bool IsRegionalSM(Species s) => s is Rattata or Raticate or Raichu or Sandshrew or Sandslash or Vulpix or Ninetales or Diglett or Dugtrio or Meowth or Persian or Geodude or Graveler or Golem or Grimer or Muk or Marowak;

    /// <summary>
    /// Gets the base form for a species based on regional form availability in the save file's game version.
    /// 根据存档游戏版本中的地区形态可用性获取物种的基础形态。
    /// 对于有地区形态的物种，返回对应的地区形态索引；否则返回原始形态。
    /// </summary>
    /// <param name="s">Species to get base form for. 要获取基础形态的物种。</param>
    /// <param name="f">Current form index. 当前形态索引。</param>
    /// <param name="sav">Trainer information containing game version. 包含游戏版本的训练家信息。</param>
    /// <returns>The base form index for the species. 物种的基础形态索引。</returns>
    public static byte GetBaseForm(Species s, byte f, ITrainerInfo sav)
    {
        var HasRegionalForm = sav.Version switch
        {
            GameVersion.VL or GameVersion.SL => IsRegionalSV(s),
            GameVersion.PLA => IsRegionalLA(s),
            GameVersion.SH or GameVersion.SW => IsRegionalSH(s),
            GameVersion.SN or GameVersion.MN or GameVersion.UM or GameVersion.US => IsRegionalSM(s),
            _ => false,
        };
        if (HasRegionalForm)
        {
            if (sav.Version is GameVersion.SW or GameVersion.SH && s is Slowbro or Meowth or Darmanitan)
                return 2;
            return 1;
        }

        return f;
    }

    /// <summary>
    /// Adds a PKM to the living dex by generating a random encounter.
    /// 通过生成随机遭遇将 PKM 添加到活图鉴。
    /// 支持第1世代到第2世代的转换（用于 VC 传输场景）。
    /// </summary>
    /// <param name="sav">Save file context. 存档文件上下文。</param>
    /// <param name="tr">Trainer information. 训练家信息。</param>
    /// <param name="species">Species ID to generate. 要生成的物种ID。</param>
    /// <param name="form">Form to generate. 要生成的形态。</param>
    /// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
    /// <param name="alpha">Whether to generate as Alpha (PLA/ZA). 是否生成为头目（PLA/ZA）。</param>
    /// <returns>Generated PKM, or null if generation failed. 生成的 PKM，若生成失败则返回 null。</returns>
    private static PKM? AddPKM(ITrainerInfo sav, ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha)
    {
        if (sav.GetRandomEncounter(species, form, shiny, alpha, out var pk) && pk is { Species: not 0 })
        {
            pk.Heal();
            return pk;
        }

        // If we didn't get an encounter, we still need to consider a Gen1->Gen2 trade.
        // 如果未获得遭遇，仍需考虑第1世代到第2世代的交易场景
        if (sav is not { Generation: 2 })
            return null;

        tr = new SimpleTrainerInfo(GameVersion.YW) { Language = tr.Language, OT = tr.OT, TID16 = tr.TID16 };
        var enc = tr.GetRandomEncounter(species, form, shiny, alpha, out var pkm);
        if (enc && pkm is PK1 pk1)
            return pk1.ConvertToPK2();
        return null;
    }

    /// <summary>
    /// Gets a legal <see cref="PKM"/> from a random in-game encounter's data.
    /// 从随机的游戏内遭遇数据获取合法的 <see cref="PKM"/>。
    /// 自动转换到目标类型以确保兼容性。
    /// </summary>
    /// <param name="tr">Trainer Data to use in generating the encounter. 用于生成遭遇的训练家数据。</param>
    /// <param name="species">Species ID to generate. 要生成的物种ID。</param>
    /// <param name="form">Form to generate; if left null, picks first encounter. 要生成的形态；若为 null 则选择第一个遭遇。</param>
    /// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
    /// <param name="alpha">Whether to generate as Alpha. 是否生成为头目。</param>
    /// <param name="pk">Result legal pkm. 生成的合法 PKM 结果。</param>
    /// <returns>True if a valid result was generated, false if the result should be ignored. 若成功生成合法结果则返回 true，否则返回 false。</returns>
    public static bool GetRandomEncounter(this ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha, out PKM? pk)
    {
        var blank = EntityBlank.GetBlank(tr);
        pk = GetRandomEncounter(blank, tr, species, form, shiny, alpha);
        if (pk is null)
            return false;

        pk = EntityConverter.ConvertToType(pk, blank.GetType(), out _);
        return pk is not null;
    }

    /// <summary>
    /// Gets a legal <see cref="PKM"/> from a random in-game encounter's data.
    /// 从随机的游戏内遭遇数据获取合法的 <see cref="PKM"/>。
    /// 处理特殊物种（如 Meowstic、Indeedee、Keldeo、Zygarde 等）的特殊逻辑。
    /// </summary>
    /// <param name="blank">Template data that will have its properties modified. 将被修改属性的模板数据。</param>
    /// <param name="tr">Trainer Data to use in generating the encounter. 用于生成遭遇的训练家数据。</param>
    /// <param name="species">Species ID to generate. 要生成的物种ID。</param>
    /// <param name="form">Form to generate; if left null, picks first encounter. 要生成的形态；若为 null 则选择第一个遭遇。</param>
    /// <param name="shiny">Whether to generate as shiny. 是否生成为闪光。</param>
    /// <param name="alpha">Whether to generate as Alpha. 是否生成为头目。</param>
    /// <returns>Result legal pkm, null if data should be ignored. 合法的 PKM 结果，若应忽略数据则返回 null。</returns>
    private static PKM? GetRandomEncounter(PKM blank, ITrainerInfo tr, ushort species, byte form, bool shiny, bool alpha)
    {
        blank.Species = species;
        blank.Gender = blank.GetSaneGender();
        if (species is ((ushort)Meowstic) or ((ushort)Indeedee))
        {
            blank.Gender = form;
            blank.Form = blank.Gender;
        }
        else
        {
            blank.Form = form;
        }

        var template = EntityBlank.GetBlank(tr);
        var item = GetFormSpecificItem(tr.Version, tr.Generation, blank.Species, blank.Form);
        if (item is not null)
            blank.HeldItem = (int)item;

        if (blank is { Species: (ushort)Keldeo, Form: 1 })
            blank.Move1 = (ushort)Move.SecretSword;

        if (blank.GetIsFormInvalid(tr.Generation,tr.Context, blank.Form))
            return null;

        var baseSetText = GetShowdownFirstLine(blank);
        var setText = baseSetText;
        if (species == (ushort)Zygarde && form == 2)
            setText += "-C";
        if (species == (ushort)Zygarde && form == 3)
            setText += "-50%-C";
        // Only add Shiny if requested AND the species is not shiny-locked.
        // Special case: Gen 6 Pokeball Vivillon (form 18) is shiny-locked but not in the IsShinyLockedSpeciesForm list.
        // 仅在请求闪光且物种不是闪光锁定时添加。
        // 特殊情况：Gen 6 的精灵球花纹蝶（form 18）是闪光锁定的，但不在 IsShinyLockedSpeciesForm 列表中。
        if (shiny && !SimpleEdits.IsShinyLockedSpeciesForm(species, blank.Form))
        {
            if (!(tr.Generation == 6 && blank.Species == (ushort)Vivillon && blank.Form == 18))
                setText += Environment.NewLine + "Shiny: Yes";
        }

        // Alpha tag only for PLA/ZA and if the template supports it
        // 头目标识仅适用于 PLA/ZA 且模板支持它
        if (template is IAlphaReadOnly && alpha && tr.Version >= GameVersion.PLA)
            setText += Environment.NewLine + "Alpha: Yes";

        var sset = new ShowdownSet(setText);
        var set = new RegenTemplate(sset) { Nickname = string.Empty };
        template.ApplySetDetails(set);

        var t = template.Clone();
        var almres = tr.TryAPIConvert(set, t);
        var pk = almres.Created;
        var success = almres.Status;

        if (success == LegalizationResult.Regenerated)
            return pk;

        sset = new ShowdownSet(baseSetText);
        set = new RegenTemplate(sset) { Nickname = string.Empty };
        template.ApplySetDetails(set);

        t = template.Clone();
        almres = tr.TryAPIConvert(set, t);
        pk = almres.Created;
        success = almres.Status;
        if (pk.Species is (ushort)Gholdengo)
        {
            pk.SetSuggestedFormArgument(pk.Species, pk.Form, pk.Context, new LegalityAnalysis(pk).Info.EvoChainsAllGens);
            pk.SetSuggestedMoves();
            success = LegalizationResult.Regenerated;
        }

        return success == LegalizationResult.Regenerated ? pk : null;
    }

    private static string GetShowdownFirstLine(PKM pk)
    {
        var text = new ShowdownSet(pk).Text;
        int index = text.IndexOf('\r');
        if (index < 0)
            index = text.IndexOf('\n');
        return index >= 0 ? text[..index] : text;
    }

    /// <summary>
    /// Checks if a form is invalid for the given generation and context.
    /// 检查给定世代和上下文中某个形态是否无效。
    /// 处理战斗专属形态、阿罗拉形态跨世代限制等特殊情况。
    /// </summary>
    /// <param name="pk">PKM to check. 要检查的 PKM。</param>
    /// <param name="generation">Generation context. 世代上下文。</param>
    /// <param name="ctx">Entity context. 实体上下文。</param>
    /// <param name="form">Form to check. 要检查的形态。</param>
    /// <returns>True if the form is invalid. 若形态无效则返回 true。</returns>
    private static bool GetIsFormInvalid(this PKM pk, byte generation, EntityContext ctx, byte form)
    {
        var species = pk.Species;
        switch ((Species)species)
        {
            case Floette when form == 5 && ctx < EntityContext.Gen9a:
            case Shaymin or Furfrou or Hoopa when form != 0 && generation <= 6:
            case Arceus when generation == 4 && form == 9: // ??? form
            case Scatterbug or Spewpa when form == 19:
                return true;
        }
        if (FormInfo.IsBattleOnlyForm(species, form, generation))
            return true;

        if (form == 0)
            return false;

        if (species == 25 || SimpleEdits.AlolanOriginForms.Contains(species))
        {
            if (generation >= 7 && pk.Generation is < 7 and not 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets the form-specific held item for certain species (Arceus, Silvally, Genesect, Giratina, Zacian, Zamazenta).
    /// 获取特定物种（阿尔宙斯、银伴战兽、盖诺赛克特、骑拉帝纳、苍响、藏玛然特）的形态专属持有物品。
    /// 返回对应形态所需的持有物品ID，如石板、存储碟、卡带、白金玉珠、锈剑、锈盾等。
    /// </summary>
    /// <param name="game">Game version. 游戏版本。</param>
    /// <param name="generation">Generation. 世代。</param>
    /// <param name="species">Species ID. 物种ID。</param>
    /// <param name="form">Form index. 形态索引。</param>
    /// <returns>Item ID for the form, or null if no specific item. 形态对应的物品ID，若无特定物品则返回 null。</returns>
    private static int? GetFormSpecificItem(GameVersion game, byte generation, ushort species, byte form)
    {
        if (game == GameVersion.PLA)
            return null;

        return species switch
        {
            (ushort)Arceus => generation != 4 || form < 9 ? SimpleEdits.GetArceusHeldItemFromForm(form) : SimpleEdits.GetArceusHeldItemFromForm(form - 1),
            (ushort)Silvally => SimpleEdits.GetSilvallyHeldItemFromForm(form),
            (ushort)Genesect => SimpleEdits.GetGenesectHeldItemFromForm(form),
            (ushort)Giratina => form == 1 && generation < 9 ? 112 : form == 1 ? 1779 : null, // Griseous Orb
            (ushort)Zacian => form == 1 ? 1103 : null, // Rusted Sword
            (ushort)Zamazenta => form == 1 ? 1104 : null, // Rusted Shield
            _ => null,
        };
    }

    /// <summary>
    /// Legalizes all <see cref="PKM"/> in the specified <see cref="box"/>.
    /// 合法化指定盒子（<see cref="box"/>）中的所有 <see cref="PKM"/>。
    /// </summary>
    /// <param name="sav">Save File to legalize. 要合法化的存档文件。</param>
    /// <param name="box">Box to legalize. 要合法化的盒子索引。</param>
    /// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
    public static int LegalizeBox(this SaveFile sav, int box)
    {
        if ((uint)box >= sav.BoxCount)
            return -1;

        var data = sav.GetBoxData(box);
        var ctr = sav.LegalizeAll(data);
        if (ctr > 0)
            sav.SetBoxData(data, box);

        return ctr;
    }

    /// <summary>
    /// Legalizes all <see cref="PKM"/> in all boxes.
    /// 合法化所有盒子中的所有 <see cref="PKM"/>。
    /// </summary>
    /// <param name="sav">Save File to legalize. 要合法化的存档文件。</param>
    /// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
    public static int LegalizeBoxes(this SaveFile sav)
    {
        if (!sav.HasBox)
            return -1;

        var ctr = 0;
        for (int i = 0; i < sav.BoxCount; i++)
        {
            var result = sav.LegalizeBox(i);
            if (result < 0)
                return result;

            ctr += result;
        }
        return ctr;
    }

    /// <summary>
    /// Legalizes all <see cref="PKM"/> in the provided <see cref="data"/>.
    /// 合法化提供的 <see cref="data"/> 中的所有 <see cref="PKM"/>。
    /// 对每个非法宝可梦尝试合法化，并治疗生命值。
    /// </summary>
    /// <param name="sav">Save File context to legalize with. 用于合法化的存档文件上下文。</param>
    /// <param name="data">Data to legalize. 要合法化的数据。</param>
    /// <returns>Count of Pokémon that are now legal. 现在合法的宝可梦数量。</returns>
    public static int LegalizeAll(this SaveFile sav, IList<PKM> data)
    {
        var ctr = 0;
        for (int i = 0; i < data.Count; i++)
        {
            var pk = data[i];
            if (pk.Species == 0)
                continue;

            var la = new LegalityAnalysis(pk);
            if (la.Valid)
                continue;

            var result = sav.LegalizeWithTrashAndTerminator(pk, la);
            result.Heal();
            if (!new LegalityAnalysis(result).Valid)
                continue; // failed to legalize

            data[i] = result;
            ctr++;
        }

        return ctr;
    }

    /// <summary>
    /// Legalizes a Pokémon by attempting trash/final-terminator repair first, then falling back to regeneration.
    /// 优先尝试修复垃圾字节/最终结束符；若仍不合法则回退到重生成合法化。
    /// </summary>
    /// <param name="sav">Save file trainer context. 存档训练家上下文。</param>
    /// <param name="pk">Pokémon to legalize. 要合法化的宝可梦。</param>
    /// <param name="la">Existing legality analysis if already available. 可选的已计算合法性分析。</param>
    /// <returns>A legalized (or best effort) Pokémon instance. 合法化后的（或尽力处理后的）宝可梦实例。</returns>
    public static PKM LegalizeWithTrashAndTerminator(this SaveFile sav, PKM pk, LegalityAnalysis? la = null)
    {
        la ??= new LegalityAnalysis(pk);
        if (la.Valid)
            return pk;

        var repaired = pk.Clone();
        if (repaired.TryRepairTrashAndTerminatorInPlace(la))
        {
            var afterRepair = new LegalityAnalysis(repaired);
            if (afterRepair.Valid)
                return repaired;

            return sav.Legalize(repaired, afterRepair);
        }

        return sav.Legalize(pk, la);
    }

    /// <summary>
    /// Returns whether the legality analysis contains trash-byte/final-terminator related issues.
    /// 判断合法性结果中是否包含垃圾字节/最终结束符相关问题。
    /// </summary>
    public static bool HasTrashOrFinalTerminatorIssues(this LegalityAnalysis analysis)
        => analysis.Results.Any(static z => IsTrashByteCode(z.Result));

    /// <summary>
    /// Attempts in-place repair for trash-byte/final-terminator issues.
    /// 原地尝试修复垃圾字节/最终结束符问题。
    /// </summary>
    /// <param name="pk">Pokémon instance to repair. 要修复的宝可梦实例。</param>
    /// <param name="analysis">Optional precomputed legality analysis. 可选的预计算合法性分析。</param>
    /// <returns>True if a repair action was applied. 若执行了修复动作则返回 true。</returns>
    public static bool TryRepairTrashAndTerminatorInPlace(this PKM pk, LegalityAnalysis? analysis = null)
    {
        analysis ??= new LegalityAnalysis(pk);
        if (!analysis.HasTrashOrFinalTerminatorIssues())
            return false;

        var changed = false;

        // Re-encode visible strings to normalize string buffers.
        var nickname = pk.Nickname;
        pk.Nickname = nickname;
        var ot = pk.OriginalTrainerName;
        pk.OriginalTrainerName = ot;
        changed = true;

        if (pk.HandlingTrainerTrash.Length != 0)
        {
            var ht = pk.HandlingTrainerName;
            pk.HandlingTrainerName = ht;
        }

        // HOME / modern formats: enforce final UTF-16 terminator (00 00) at the tail.
        if (pk.Format >= 8 || pk.Context == EntityContext.Gen7b)
        {
            changed |= EnsureUTF16FinalTerminator(pk.NicknameTrash);
            changed |= EnsureUTF16FinalTerminator(pk.OriginalTrainerTrash);
            changed |= EnsureUTF16FinalTerminator(pk.HandlingTrainerTrash);
        }
        else if (pk is PK3 pk3)
        {
            // Gen3 OT follows FF-prefill + zero tail pattern in legality checks.
            changed |= EnsureGen3FinalTerminator(pk3.OriginalTrainerTrash, pk3.Japanese ? 6 : 7);
        }

        if (changed)
            pk.RefreshChecksum();
        return changed;
    }

    private static bool EnsureUTF16FinalTerminator(Span<byte> trash)
    {
        if (trash.Length < 2)
            return false;

        var index = trash.Length - 2;
        if (trash[index] == 0 && trash[index + 1] == 0)
            return false;

        trash[index] = 0;
        trash[index + 1] = 0;
        return true;
    }

    private static bool EnsureGen3FinalTerminator(Span<byte> trash, int preFill)
    {
        if (trash.Length == 0)
            return false;

        var original = trash.ToArray();
        var first = TrashBytes8.GetTerminatorIndex(trash);
        if (first < 0)
            first = Math.Clamp(preFill - 1, 0, trash.Length - 1);
        else
            first = Math.Clamp(first, 0, trash.Length - 1);

        trash[first] = StringConverter3.TerminatorByte;

        var ffEnd = Math.Min(preFill, trash.Length);
        for (int i = first + 1; i < ffEnd; i++)
            trash[i] = StringConverter3.TerminatorByte;

        for (int i = ffEnd; i < trash.Length; i++)
            trash[i] = 0;

        return !trash.SequenceEqual(original);
    }

    private static bool IsTrashByteCode(LegalityCheckResultCode code)
        => code is >= TrashBytesExpected and <= TrashBytesResetViaTransfer;
    
    /// <summary>
    /// Generates a team of six random legal Pokémon for the given trainer and personal table.
    /// 为给定的训练家和个体表生成六只随机合法宝可梦的队伍。
    /// 使用默认的个体表。
    /// </summary>
    /// <param name="tr">Trainer information to use for generating Pokémon. 用于生成宝可梦的训练家信息。</param>
    /// <returns>An array of six legal <see cref="PKM"/> objects. 六只合法 <see cref="PKM"/> 对象的数组。</returns>
    public static PKM[] GetSixRandomMons(this ITrainerInfo tr) =>
        tr.GetSixRandomMons(GameData.GetPersonal(tr.Version));

    /// <summary>
    /// Generates a team of six random legal Pokémon for the given trainer and personal table.
    /// 为给定的训练家和个体表生成六只随机合法宝可梦的队伍。
    /// 优先使用 Smogon 配置，若失败则使用自动生成的配置（100级、最大EV、随机招式）。
    /// 支持按属性类型筛选（若配置了 <see cref="APILegality.RandTypes"/>）。
    /// </summary>
    /// <param name="tr">Trainer information to use for generating Pokémon. 用于生成宝可梦的训练家信息。</param>
    /// <param name="personal">Personal table containing species and form data. 包含物种和形态数据的个体表。</param>
    /// <returns>An array of six legal <see cref="PKM"/> objects. 六只合法 <see cref="PKM"/> 对象的数组。</returns>
    public static PKM[] GetSixRandomMons(this ITrainerInfo tr, IPersonalTable personal)
    {
        var result = new PKM[6];
        Span<int> ivs = stackalloc int[6];
        Span<ushort> selectedSpecies = stackalloc ushort[6];
        var rng = Util.Rand;

        int ctr = 0;
        MoveType[] types = APILegality.RandTypes;
        byte destGeneration = tr.Generation;
        var destVersion = tr.Version;

        while (ctr != 6)
        {
            var spec = (ushort)rng.Next(personal.MaxSpeciesID);

            if (selectedSpecies.Contains(spec))
                continue;

            byte form = 0;
            var rough = EntityBlank.GetBlank(tr);
            rough.Species = spec;
            rough.Gender = rough.GetSaneGender();

            if (!personal.IsSpeciesInGame(spec))
                continue;

            if (types.Length != 0)
            {
                var pi = rough.PersonalInfo;
                if (!types.Contains((MoveType)pi.Type1) || !types.Contains((MoveType)pi.Type2))
                    continue;
            }

            var formnumb = personal[spec].FormCount;
            if (formnumb == 1)
                formnumb = (byte)FormConverter.GetFormList(spec, GameInfo.Strings.types, GameInfo.Strings.forms, GameInfo.GenderSymbolUnicode, tr.Context).Length;

            do
            {
                if (formnumb == 0)
                    break;
                form = rough.Form = (byte)rng.Next(formnumb);
            }
            while (!personal.IsPresentInGame(spec, form) || FormInfo.IsLordForm(spec, form, tr.Context) || FormInfo.IsBattleOnlyForm(spec, form, destGeneration) || FormInfo.IsFusedForm(spec, form, destGeneration) || (FormInfo.IsTotemForm(spec, form) && tr.Context is not EntityContext.Gen7));

            if (spec is ((ushort)Meowstic) or ((ushort)Indeedee))
            {
                rough.Gender = rough.Form;
                form = rough.Form = rough.Gender;
            }

            var item = GetFormSpecificItem(destVersion, destGeneration, spec, form);
            if (item is not null)
                rough.HeldItem = (int)item;

            if (rough is { Species: (ushort)Keldeo, Form: 1 })
                rough.Move1 = (ushort)Move.SecretSword;

            if (GetIsFormInvalid(rough, destGeneration,tr.Context, form))
                continue;

            try
            {
                var goodset = new SmogonSetGenerator(rough);
                if (goodset is { Valid: true, Sets.Count: not 0 })
                {
                    var checknull = tr.GetLegalFromSet(goodset.Sets[rng.Next(goodset.Sets.Count)]);
                    if (checknull.Status != LegalizationResult.Regenerated)
                        continue;
                    checknull.Created.ResetPartyStats();
                    selectedSpecies[ctr] = spec;
                    result[ctr++] = checknull.Created;
                    continue;
                }
            }
            catch (Exception) { Debug.Write("Smogon Issues"); }

            var showstring = new ShowdownSet(rough).Text.Split('\r')[0];
            showstring += "\nLevel: 100\n";
            ivs.Clear();
            EffortValues.SetMax(ivs, rough);
            showstring += $"EVs: {ivs[0]} HP / {ivs[1]} Atk / {ivs[2]} Def / {ivs[3]} SpA / {ivs[4]} SpD / {ivs[5]} Spe\n";
            var m = new ushort[4];
            rough.GetMoveSet(m, true);

            var moves = GameInfo.GetStrings("en").Move;
            showstring += $"- {moves[m[0]]}\n- {moves[m[1]]}\n- {moves[m[2]]}\n- {moves[m[3]]}";
            showstring += "\n\n";
            var nullcheck = tr.GetLegalFromSet(new ShowdownSet(showstring));
            if (nullcheck.Status != LegalizationResult.Regenerated)
                continue;
            var pk = nullcheck.Created;
            pk.ResetPartyStats();
            selectedSpecies[ctr] = spec;
            result[ctr++] = pk;
        }

        return result;
    }
    
    /// <summary>
    /// Generates a living egg dex (one egg per species) for the given trainer and personal table.
    /// 为给定的训练家和个体表生成活蛋图鉴（每个物种一个蛋）。
    /// 使用并行处理提高生成速度，仅包含可以产蛋的物种。
    /// </summary>
    /// <param name="sav">Trainer information to use for generating eggs. 用于生成蛋的训练家信息。</param>
    /// <param name="personal">Personal table containing species data. 包含物种数据的个体表。</param>
    /// <returns>An enumerable of generated <see cref="PKM"/> egg objects, one per species. 生成的 <see cref="PKM"/> 蛋对象的可枚举集合，每个物种一个。</returns>
    public static IEnumerable<PKM> GenerateLivingEggDex(this ITrainerInfo sav, IPersonalTable personal)
    {
        // Temporarily increase timeout for dex generation
        // 临时增加超时时间用于图鉴生成
        var origTimeout = APILegality.Timeout;
        APILegality.Timeout = Math.Max(origTimeout, 300);
        try
        {
        return GenerateLivingEggDexCore(sav, personal);
        }
        finally
        {
            APILegality.Timeout = origTimeout;
        }
    }

    private static IEnumerable<PKM> GenerateLivingEggDexCore(ITrainerInfo sav, IPersonalTable personal)
    {
        var pklist = new List<PKM>(personal.MaxSpeciesID);
        
        // For egg generation, always use the save file's trainer info directly
        // to ensure compatibility with the current save context
        // 生成蛋时，始终直接使用存档的训练家信息以确保与当前存档上下文兼容
        var tr = sav;
        var context = sav.Context;
        var generator = EncounterGenerator.GetGenerator(sav.Version, sav.Generation);
        
        int successCount = 0;
        int failCount = 0;
        
        // Reset tracking count for progress bar
        // 重置跟踪计数以支持进度条
        TrackingCount = 0;

        Debug.WriteLine($"Starting egg dex generation for Gen{sav.Generation} {sav.Version}, Language={sav.Language}");
        Debug.WriteLine($"MaxSpeciesID: {personal.MaxSpeciesID}");
        if (!generator.CanGenerateEggs)
        {
            TrackingCount = personal.MaxSpeciesID;
            Debug.WriteLine($"Egg dex generation skipped: {sav.Version} (Gen{sav.Generation}) does not support eggs.");
            return pklist;
        }

        // Sequential execution: the legalization engine (TryAPIConvert / GenerateEgg) is NOT thread-safe.
        // 串行执行：合法化引擎（TryAPIConvert / GenerateEgg）不是线程安全的。
        for (int id = 1; id <= personal.MaxSpeciesID; id++)
        {
            var s = (Species)id;
            if (!personal.IsSpeciesInGame((ushort)s))
            {
                TrackingCount++;
                continue;
            }
            if (!Breeding.CanHatchAsEgg((ushort)s) || !Breeding.CanHatchAsEgg((ushort)s, 0, context))
            {
                TrackingCount++;
                continue;
            }

            try
            {
                // ShowdownSet only parses English species names
                // The generated egg will inherit language from trainer info (tr)
                // ShowdownSet 只能解析英文物种名
                // 生成的蛋会从训练家信息 (tr) 继承语言
                var blank = EntityBlank.GetBlank(tr);
                blank.Species = (ushort)s;
                blank.Form = 0;
                var pk = tr.GenerateEgg(new RegenTemplate(blank, tr.Generation), out var result);
                if (result == LegalizationResult.Regenerated && pk.IsEgg)
                {
                    pklist.Add(pk);
                    successCount++;
                }
                else
                {
                    failCount++;
                    if (failCount <= 10) // Only log first 10 failures to avoid spam
                        Debug.WriteLine($"Failed to generate egg for {s}: result={result}, IsEgg={pk?.IsEgg}");
                }
            }
            catch (Exception ex)
            {
                failCount++;
                if (failCount <= 10) // Only log first 10 failures
                    Debug.WriteLine($"Exception generating egg for {s}: {ex.Message}");
            }
            finally
            {
                TrackingCount++;
            }
        }
        
        Debug.WriteLine($"Egg dex generation complete: {successCount} success, {failCount} failures, {pklist.Count} eggs in list");
        return pklist;
    }

    private static bool TryGenerateLivingDexMultiProcess(ITrainerInfo sav, IPersonalTable personal, LivingDexConfig cfg, out List<PKM> pklist)
    {
        pklist = [];
        try
        {
            var workerPath = ResolveWorkerExecutablePath(cfg.WorkerExecutablePath);
            if (string.IsNullOrWhiteSpace(workerPath) || !File.Exists(workerPath))
                return false;

            var workerCount = GetWorkerCount(cfg.WorkerCount, personal.MaxSpeciesID);
            if (workerCount <= 1)
                return false;

            var ranges = BuildSpeciesRanges(personal.MaxSpeciesID, workerCount);
            if (ranges.Count == 0)
                return false;

            var tempRoot = Path.Combine(Path.GetTempPath(), $"alm_livingdex_worker_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempRoot);
            try
            {
                var processes = new List<(Process Process, string ResultFile)>(ranges.Count);
                for (int i = 0; i < ranges.Count; i++)
                {
                    var (start, end) = ranges[i];
                    var job = new LivingDexWorkerJob
                    {
                        StartSpeciesInclusive = start,
                        EndSpeciesInclusive = end,
                        Trainer = LivingDexWorkerTrainerSnapshot.FromTrainer(sav),
                        Config = cfg with { UseMultiProcessWorker = false, WorkerCount = 0, WorkerExecutablePath = null },
                        ApiSettings = LivingDexWorkerApiSettings.CaptureCurrent(),
                    };

                    var jobFile = Path.Combine(tempRoot, $"job_{i:D2}.json");
                    var resultFile = Path.Combine(tempRoot, $"result_{i:D2}.json");
                    File.WriteAllText(jobFile, JsonSerializer.Serialize(job));
                    var process = StartWorkerProcess(workerPath, jobFile, resultFile);
                    if (process is null)
                        return false;
                    processes.Add((process, resultFile));
                }

                foreach (var (process, _) in processes)
                {
                    if (!process.WaitForExit(30 * 60 * 1000))
                        return false;
                    if (process.ExitCode != 0)
                        return false;
                }

                var includeForms = cfg.IncludeForms;
                var seen = includeForms ? new HashSet<(ushort Species, byte Form)>() : null;
                foreach (var (_, resultFile) in processes)
                {
                    if (!File.Exists(resultFile))
                        return false;
                    var content = File.ReadAllText(resultFile);
                    var result = JsonSerializer.Deserialize<LivingDexWorkerResult>(content);
                    if (result is null || !result.Success || result.PokemonDataBase64 is null)
                        return false;

                    foreach (var b64 in result.PokemonDataBase64)
                    {
                        var data = Convert.FromBase64String(b64);
                        var pk = EntityFormat.GetFromBytes(data, sav.Context);
                        if (pk is null || pk.Species == 0)
                            continue;
                        if (includeForms && pk.Species != (ushort)Alcremie && !seen!.Add((pk.Species, pk.Form)))
                            continue;
                        pklist.Add(pk);
                    }
                }

                pklist = [.. pklist.OrderBy(z => z.Species).ThenBy(z => z.Form)];
                TrackingCount = personal.MaxSpeciesID;
                return pklist.Count > 0;
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { /* ignored */ }
            }
        }
        catch
        {
            return false;
        }
    }

    private static Process? StartWorkerProcess(string workerPath, string jobFile, string resultFile)
    {
        var psi = new ProcessStartInfo
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        if (workerPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = "dotnet";
            psi.ArgumentList.Add(workerPath);
        }
        else
        {
            psi.FileName = workerPath;
        }

        psi.ArgumentList.Add("--job");
        psi.ArgumentList.Add(jobFile);
        psi.ArgumentList.Add("--result");
        psi.ArgumentList.Add(resultFile);
        return Process.Start(psi);
    }

    public static List<(int Start, int End)> BuildSpeciesRanges(int maxSpecies, int requestedWorkers)
    {
        if (maxSpecies <= 0)
            return [];

        var workers = GetWorkerCount(requestedWorkers, maxSpecies);
        var chunk = (int)Math.Ceiling(maxSpecies / (double)workers);
        var ranges = new List<(int Start, int End)>(workers);
        for (int start = 1; start <= maxSpecies; start += chunk)
        {
            var end = Math.Min(maxSpecies, start + chunk - 1);
            ranges.Add((start, end));
        }

        return ranges;
    }

    private static int GetWorkerCount(int requestedWorkers, int maxSpecies)
    {
        var logical = Math.Max(2, Environment.ProcessorCount);
        var workers = requestedWorkers > 0 ? requestedWorkers : logical;
        workers = Math.Min(workers, logical);
        workers = Math.Min(workers, Math.Max(1, maxSpecies / 2));
        return Math.Max(1, workers);
    }

    private static string? ResolveWorkerExecutablePath(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var full = Path.GetFullPath(configuredPath);
            if (File.Exists(full))
                return full;
        }

        var baseDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (string.IsNullOrWhiteSpace(baseDir))
            return null;

        var candidates = new[]
        {
            Path.Combine(baseDir, "PKHeX.Core.AutoMod.Worker.exe"),
            Path.Combine(baseDir, "PKHeX.Core.AutoMod.Worker.dll"),
            Path.Combine(baseDir, "PKHeX-Plugins", "PKHeX-Plugins-santacrab2", "PKHeX.Core.AutoMod.Worker", "bin", "Debug", "net10.0", "PKHeX.Core.AutoMod.Worker.exe"),
            Path.Combine(baseDir, "PKHeX-Plugins", "PKHeX-Plugins-santacrab2", "PKHeX.Core.AutoMod.Worker", "bin", "Debug", "net10.0", "PKHeX.Core.AutoMod.Worker.dll"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }
}
