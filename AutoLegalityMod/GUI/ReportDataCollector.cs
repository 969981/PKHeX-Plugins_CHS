using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;
using PKHeX.Drawing.Misc;
using PKHeX.Drawing.PokeSprite;

namespace AutoModPlugins.GUI;

/// <summary>
/// Collects and aggregates data for Pokémon box reports.
/// 收集和汇总宝可梦盒子报告数据。
/// </summary>
public class ReportDataCollector
{
    private readonly GameStrings _strings;
    private readonly int _languageId;
    private readonly ReportResourceCache? _resources;

    public ReportDataCollector(int languageId) : this(languageId, null) { }

    internal ReportDataCollector(int languageId, ReportResourceCache? resources)
    {
        _resources = resources;
        _languageId = languageId;
        _strings = GameInfo.GetStrings(BoxReportGenerator.GetLanguageCode(languageId));
    }

    /// <summary>
    /// Generates a summary of the save file and Pokémon collection.
    /// 生成存档和宝可梦集合的摘要。
    /// </summary>
    public ReportSummary GenerateSummary(IReadOnlyList<PKM> pkList, SaveFile sav) =>
        GenerateSummary(pkList, sav, countLegality: true);

    internal ReportSummary GenerateSummary(IReadOnlyList<PKM> pkList, SaveFile sav, bool countLegality)
    {
        var summary = new ReportSummary
        {
            TrainerName = NormalizeReportText(sav.OT),
            TrainerGender = sav.Gender switch { 0 => "♂", 1 => "♀", _ => "-" },
            TID16 = sav.TID16,
            SID16 = sav.SID16,
            GameVersion = GameInfo.GetVersionName(sav.Version),
            GameVersionEnum = sav.Version,
            Language = GetLanguageName(sav.Language),
            TotalCount = pkList.Count,
            MaleCount = pkList.Count(p => p.Gender == 0),
            FemaleCount = pkList.Count(p => p.Gender == 1),
            GenderlessCount = pkList.Count(p => p.Gender == 2),
            ShinyCount = pkList.Count(p => p.IsShiny),
            GeneratedAt = DateTime.Now
        };

        // Standalone callers still receive a complete summary. The combined
        // exporter counts the same per-entry analysis while collecting details.
        if (countLegality)
        {
            foreach (var pk in pkList)
                CountLegality(summary, AnalyzeLegality(pk));
        }

        // Group by origin game
        summary.OriginGameCounts = pkList
            .GroupBy(p => p.Version)
            .ToDictionary(
                g => GameInfo.GetVersionName(g.Key),
                g => g.Count()
            );

        // Get full TID/SID for Gen7+
        if (sav.Generation >= 7)
        {
            summary.TrainerTID7 = sav.TrainerTID7;
            summary.TrainerSID7 = sav.TrainerSID7;
        }

        return summary;
    }

    /// <summary>
    /// Collects detailed data for a single Pokémon.
    /// 收集单只宝可梦的详细数据。
    /// </summary>
    public PokemonReportEntry CollectPokemonData(PKM pk, SaveFile sav, int boxIndex = -1, int slotIndex = -1) =>
        CollectPokemonData(pk, sav, boxIndex, slotIndex, null);

    internal readonly record struct ReportLegalityResult(LegalityAnalysis? Analysis, string? Error)
    {
        internal bool IsValid => Analysis?.Valid == true;
    }

    internal static ReportLegalityResult AnalyzeLegality(PKM pk)
    {
        try { return new(new LegalityAnalysis(pk), null); }
        catch (Exception ex) { return new(null, ex.Message); }
    }

    internal static void CountLegality(ReportSummary summary, ReportLegalityResult result)
    {
        if (result.IsValid)
            summary.LegalCount++;
        else
            summary.IllegalCount++;
    }

    internal PokemonReportEntry CollectPokemonData(PKM pk, SaveFile sav, int boxIndex, int slotIndex,
        ReportLegalityResult? precomputedLegality, ReportCollectionPlan? plan = null)
    {
        var needs = plan ?? ReportCollectionPlan.Full;
        var entry = new PokemonReportEntry
        {
            FieldCapabilities = GenerationFieldCapabilities.FromPokemon(pk),
            Species = pk.Species,
            Form = pk.Form,
            SpeciesName = SpeciesName.GetSpeciesName(pk.Species, _languageId),
            FormName = GetFormName(pk),
            Nickname = NormalizeReportText(pk.Nickname),
            Level = pk.CurrentLevel,
            IsShiny = pk.IsShiny,
            IsEgg = pk.IsEgg,
            PID = pk.PID,
            EncryptionConstant = pk.EncryptionConstant,

            // Location info
            BoxIndex = boxIndex,
            SlotIndex = slotIndex,
            BoxName = boxIndex >= 0 && sav is IBoxDetailNameRead boxNames ? NormalizeReportText(boxNames.GetBoxName(boxIndex)) : "",

            // Basic stats
            Nature = _strings.natures[(int)pk.Nature],
            Characteristic = GetCharacteristicText(pk),
            StatNature = _strings.natures[(int)pk.StatAlignment],
            HasMintNature = pk.Nature != pk.StatAlignment,
            NatureStatModifier = GetNatureStatModifier(pk.StatAlignment),
            Ability = GetAbilityDisplayName(pk),
            AbilityNumber = pk.AbilityNumber,
            Gender = pk.Gender switch { 0 => "♂", 1 => "♀", _ => "-" },
            GenderValue = pk.Gender,

            // IVs
            IV_HP = pk.IV_HP,
            IV_ATK = pk.IV_ATK,
            IV_DEF = pk.IV_DEF,
            IV_SPA = pk.IV_SPA,
            IV_SPD = pk.IV_SPD,
            IV_SPE = pk.IV_SPE,
            IVs = $"{pk.IV_HP}/{pk.IV_ATK}/{pk.IV_DEF}/{pk.IV_SPA}/{pk.IV_SPD}/{pk.IV_SPE}",

            // EVs
            EV_HP = pk.EV_HP,
            EV_ATK = pk.EV_ATK,
            EV_DEF = pk.EV_DEF,
            EV_SPA = pk.EV_SPA,
            EV_SPD = pk.EV_SPD,
            EV_SPE = pk.EV_SPE,
            EVs = $"{pk.EV_HP}/{pk.EV_ATK}/{pk.EV_DEF}/{pk.EV_SPA}/{pk.EV_SPD}/{pk.EV_SPE}",

            // OT Info
            OT = NormalizeReportText(pk.OriginalTrainerName),
            TID = pk.TID16,
            SID = pk.SID16,
            OriginalTrainerGender = pk.OriginalTrainerGender switch { 0 => "♂", 1 => "♀", _ => "-" },
            HomeTracker = pk is IHomeTrack ht ? ht.Tracker : 0,
            TSV = pk.TSV,
            TrainerLanguageId = pk.Language,
            TrainerLanguageName = GetLanguageName(pk.Language),

            // Met info
            MetLevel = pk.MetLevel,
            MetLocation = GetLocationName(pk, false),
            EggLocation = pk.IsEgg ? GetLocationName(pk, true) : "",
            OriginGame = GameInfo.GetVersionName(pk.Version),
            OriginGameEnum = pk.Version,

            // Items - use context-specific item strings to match the PKM's game
            HeldItem = GetHeldItemName(pk),
            HeldItemId = pk.HeldItem,
            Ball = pk.Ball < _strings.balllist.Length ? _strings.balllist[pk.Ball] : $"Ball {pk.Ball}",
            BallId = pk.Ball,

            // Friendship
            Friendship = pk.CurrentFriendship,
            OriginalTrainerFriendship = pk.OriginalTrainerFriendship,

            // Fateful encounter
            FatefulEncounter = pk.FatefulEncounter,

            // Language
            LanguageId = pk.Language,
            LanguageName = GetLanguageName(pk.Language),
        };

        // Moves
        CollectMoveData(pk, entry, needs.MoveIcons);

        // Base stats
        CollectBaseStats(pk, entry);

        // Actual stats
        CollectActualStats(pk, entry);

        // Met date
        if (pk.MetDate is { } metDate)
            entry.MetDate = metDate;

        // Game-specific data
        CollectGameSpecificData(pk, entry);
        entry.GenerationStats = GenerationSpecificStats.FromPokemon(pk, _strings.types, _strings.movelist);

        // Ribbons
        CollectRibbonData(pk, entry, needs.RibbonIcons);

        // Icons
        if (needs.TypeIcons || needs.ItemIcons || needs.BallIcons || needs.TeraIcons)
            CollectIconData(pk, entry, needs);

        // Legality
        try
        {
            var legality = precomputedLegality ?? AnalyzeLegality(pk);
            var la = legality.Analysis;
            if (la is null)
                throw new InvalidOperationException(legality.Error ?? "Legality analysis failed.");
            entry.IsLegal = la.Valid;
            entry.LegalityReportSimple = la.Valid ? "✅ 合法 (Legal)" : "❌ 不合法 (Illegal)";
            if (needs.VerboseLegality)
                entry.LegalityReportVerbose = la.Report(BoxReportGenerator.GetLanguageCode(_languageId), verbose: true);

            if (needs.Encounter && la.EncounterOriginal is { } encounter)
            {
                entry.EncounterName = encounter.Name ?? "";
                entry.EncounterType = encounter.GetType().Name;
            }
        }
        catch (Exception ex)
        {
            entry.IsLegal = false;
            entry.LegalityReportSimple = "⚠ 无法分析 (Analysis failed)";
            entry.LegalityReportVerbose = ex.Message;
        }

        try
        {
            if (needs.Rng)
                entry.PIDIVMethod = MethodFinder.Analyze(pk).Type.ToString();
        }
        catch
        {
            entry.PIDIVMethod = "";
        }

        return entry;
    }

    // Legacy string terminators and malformed UTF-16 are not printable report text.
    // Preserve all valid Unicode scalars, including supplementary characters.
    internal static string NormalizeReportText(string value)
    {
        System.Text.StringBuilder? result = null;
        for (int i = 0; i < value.Length;)
        {
            int length = char.IsHighSurrogate(value[i]) && i + 1 < value.Length &&
                char.IsLowSurrogate(value[i + 1]) ? 2 : 1;
            int scalar = length == 2 ? char.ConvertToUtf32(value, i) : value[i];
            bool invalid = (length == 1 && char.IsSurrogate(value[i])) ||
                (scalar < 32 && scalar is not (9 or 10 or 13)) ||
                scalar is >= 0xFDD0 and <= 0xFDEF ||
                (scalar & 0xFFFF) is 0xFFFE or 0xFFFF;
            if (invalid)
            {
                result ??= new System.Text.StringBuilder(value.Length).Append(value, 0, i);
            }
            else if (result != null)
            {
                result.Append(value, i, length);
            }
            i += length;
        }
        return result?.ToString() ?? value;
    }

    private string GetCharacteristicText(PKM pk)
    {
        var index = pk.Characteristic;
        return index >= 0 && index < _strings.characteristics.Length ? _strings.characteristics[index] : "";
    }

    private System.Drawing.Bitmap? GetIcon(ReportIconKind kind, int id) =>
        _resources is null ? ReportResourceCache.LoadIcon(kind, id) : _resources.GetIcon(kind, id);

    private void CollectIconData(PKM pk, PokemonReportEntry entry, ReportCollectionPlan needs)
    {
        try
        {
            // Type icons
            if (needs.TypeIcons)
                entry.Type1Icon = GetIcon(ReportIconKind.Type, entry.Type1);
            if (needs.TypeIcons && !string.IsNullOrEmpty(entry.Type2Name))
            {
                entry.Type2Icon = GetIcon(ReportIconKind.Type, entry.Type2);
            }

            // Tera type icons (SV)
            if (needs.TeraIcons && entry.HasTeraType && entry.TeraTypeOriginal <= TeraTypeUtil.MaxType)
            {
                entry.TeraTypeOriginalIcon = GetIcon(ReportIconKind.Type, entry.TeraTypeOriginal);
            }
            if (needs.TeraIcons && entry.HasTeraType && entry.TeraTypeCurrent <= TeraTypeUtil.MaxType)
            {
                entry.TeraTypeCurrentIcon = GetIcon(ReportIconKind.Type, entry.TeraTypeCurrent);
            }

            // Ball icon
            if (needs.BallIcons)
                entry.BallIcon = GetIcon(ReportIconKind.Ball, entry.BallId);

            // Held item icon - use SpriteItem for correct old-gen ID conversion
            // Note: Resources use 'aitem_' or 'bitem_' prefix, not plain 'item_'
            if (needs.ItemIcons && entry.HeldItemId > 0)
            {
                entry.HeldItemIcon = GetIcon(ReportIconKind.Item, pk.SpriteItem);
            }
        }
        catch
        {
            // Ignore icon loading errors
        }
    }

    private void CollectMoveData(PKM pk, PokemonReportEntry entry, bool includeIcons)
    {
        var context = pk.Context;
        entry.Moves =
        [
            CreateMoveInfo(pk.Move1, pk.Move1_PP, pk.GetMovePP(pk.Move1, pk.Move1_PPUps), pk.Move1_PPUps, context, includeIcons),
            CreateMoveInfo(pk.Move2, pk.Move2_PP, pk.GetMovePP(pk.Move2, pk.Move2_PPUps), pk.Move2_PPUps, context, includeIcons),
            CreateMoveInfo(pk.Move3, pk.Move3_PP, pk.GetMovePP(pk.Move3, pk.Move3_PPUps), pk.Move3_PPUps, context, includeIcons),
            CreateMoveInfo(pk.Move4, pk.Move4_PP, pk.GetMovePP(pk.Move4, pk.Move4_PPUps), pk.Move4_PPUps, context, includeIcons),
        ];

        // Relearn moves (if available)
        entry.RelearnMoves =
        [
            GetMoveName(pk.RelearnMove1),
            GetMoveName(pk.RelearnMove2),
            GetMoveName(pk.RelearnMove3),
            GetMoveName(pk.RelearnMove4),
        ];
    }

    private MoveInfo CreateMoveInfo(ushort moveId, int currentPP, int maxPP, int ppUps, EntityContext context, bool includeIcons)
    {
        var info = new MoveInfo
        {
            MoveId = moveId,
            Name = GetMoveName(moveId),
            CurrentPP = currentPP,
            MaxPP = maxPP,
            PPUps = ppUps
        };

        // Get move type from PKHeX.Core.MoveInfo
        if (moveId > 0)
        {
            var moveType = PKHeX.Core.MoveInfo.GetType(moveId, context);
            info.TypeId = moveType;
            info.TypeName = moveType < _strings.types.Length ? _strings.types[moveType] : "";
            // Get move type icon
            try
            {
                if (includeIcons)
                    info.TypeIcon = GetIcon(ReportIconKind.SmallType, moveType);
            }
            catch { }
        }

        return info;
    }

    private void CollectBaseStats(PKM pk, PokemonReportEntry entry)
    {
        var pi = pk.PersonalInfo;
        entry.BaseStats = new StatSet
        {
            HP = pi.HP,
            ATK = pi.ATK,
            DEF = pi.DEF,
            SPA = pi.SPA,
            SPD = pi.SPD,
            SPE = pi.SPE
        };
        entry.BST = pi.HP + pi.ATK + pi.DEF + pi.SPA + pi.SPD + pi.SPE;

        // Types
        // GB personal tables store cartridge type IDs (Electric = 23),
        // while the localized strings and icon resources use modern IDs (Electric = 12).
        entry.Type1 = NormalizePersonalType(pi.Type1, pk.Format);
        entry.Type2 = NormalizePersonalType(pi.Type2, pk.Format);
        entry.Type1Name = GetReportTypeName(entry.Type1);
        entry.Type2Name = entry.Type1 != entry.Type2 ? GetReportTypeName(entry.Type2) : "";
    }

    internal static byte NormalizePersonalType(byte type, byte format) =>
        (byte)((MoveType)type).GetMoveTypeGeneration(format);

    private string GetReportTypeName(int type) =>
        (uint)type < _strings.types.Length ? _strings.types[type] : $"Type {type}";

    private void CollectActualStats(PKM pk, PokemonReportEntry entry)
    {
        Span<ushort> stats = stackalloc ushort[6];
        pk.LoadStats(pk.PersonalInfo, stats);
        entry.ActualStats = new StatSet
        {
            HP = stats[0],
            ATK = stats[1],
            DEF = stats[2],
            SPA = stats[4],
            SPD = stats[5],
            SPE = stats[3]
        };
    }

    private string GetTeraTypeName(byte type)
    {
        int index = type == TeraTypeUtil.Stellar ? TeraTypeUtil.StellarTypeDisplayStringIndex : type;
        return index < _strings.types.Length && (type <= TeraTypeUtil.MaxType || type == TeraTypeUtil.Stellar)
            ? _strings.types[index] : $"Type {type}";
    }

    private void CollectGameSpecificData(PKM pk, PokemonReportEntry entry)
    {
        // Tera Type (Scarlet/Violet)
        if (pk is ITeraType tera)
        {
            entry.HasTeraType = true;
            entry.TeraTypeOriginal = (byte)tera.TeraTypeOriginal;
            entry.TeraTypeCurrent = (byte)tera.TeraType;
            entry.TeraTypeOriginalName = GetTeraTypeName(entry.TeraTypeOriginal);
            entry.TeraTypeCurrentName = GetTeraTypeName(entry.TeraTypeCurrent);
            entry.HasTeraTypeOverride = tera.TeraTypeOriginal != tera.TeraType;
        }

        // Dynamax (Sword/Shield)
        if (pk is IDynamaxLevel dmax)
        {
            entry.HasDynamaxLevel = true;
            entry.DynamaxLevel = dmax.DynamaxLevel;
        }
        if (pk is IGigantamax gmax)
        {
            entry.CanGigantamax = gmax.CanGigantamax;
        }

        // Alpha (Legends Arceus)
        if (pk is IAlpha alpha)
        {
            entry.IsAlpha = alpha.IsAlpha;
        }

        // Scale (SV)
        if (pk is IScaledSize3 scaled3)
        {
            entry.HasScale = true;
            entry.Scale = scaled3.Scale;
        }
        if (pk is IScaledSize scaled)
        {
            entry.HasHeightWeight = true;
            entry.HeightScalar = scaled.HeightScalar;
            entry.WeightScalar = scaled.WeightScalar;
        }

        // Affection (Gen 6-7)
        if (pk is IAffection affection)
        {
            entry.Affection = affection.OriginalTrainerAffection;
        }

        // Contest Stats
        if (pk is IContestStats contest)
        {
            entry.ContestStats = new ContestStatSet
            {
                Cool = contest.ContestCool,
                Beauty = contest.ContestBeauty,
                Cute = contest.ContestCute,
                Smart = contest.ContestSmart,
                Tough = contest.ContestTough,
                Sheen = contest.ContestSheen
            };
        }

        // Markings
        if (pk is IAppliedMarkings7 markings7)
        {
            entry.Markings = GetMarkingsString7(markings7);
        }
        else if (pk is IAppliedMarkings3 markings3)
        {
            entry.Markings = GetMarkingsString3(markings3);
        }
    }

    private void CollectRibbonData(PKM pk, PokemonReportEntry entry, bool includeIcons)
    {
        if (pk is IRibbonIndex ribbonIndex)
        {
            var ribbons = new List<string>();
            var ribbonInfos = new List<RibbonInfo>();

            for (var i = (RibbonIndex)0; i < RibbonIndex.MAX_COUNT; i++)
            {
                if (ribbonIndex.GetRibbon((int)i))
                {
                    var ribbonInfo = new RibbonInfo
                    {
                        Index = i,
                        PropertyName = $"Ribbon{i}"
                    };

                    // Get localized ribbon name using RibbonStrings
                    if (_strings.Ribbons.GetNameSafe(ribbonInfo.PropertyName, out var localizedName))
                    {
                        ribbonInfo.Name = localizedName;
                        ribbons.Add(localizedName);
                    }
                    else
                    {
                        // Fallback to enum name if localized name not found
                        ribbonInfo.Name = i.ToString();
                        ribbons.Add(i.ToString());
                    }

                    // Get ribbon icon
                    try
                    {
                        if (includeIcons)
                            ribbonInfo.Icon = GetIcon(ReportIconKind.Ribbon, (int)i);
                    }
                    catch { }

                    ribbonInfos.Add(ribbonInfo);
                }
            }
            entry.Ribbons = ribbons;
            entry.RibbonInfos = ribbonInfos;
            entry.RibbonCount = ribbons.Count;
        }
    }

    /// <summary>
    /// Gets the held item name using context-specific item strings.
    /// 使用上下文相关的道具字符串获取携带道具名称。
    /// </summary>
    private string GetHeldItemName(PKM pk)
    {
        if (pk.HeldItem <= 0)
            return "";
        var items = _strings.GetItemStrings(pk.Context);
        return (uint)pk.HeldItem < items.Length ? items[pk.HeldItem] : $"Item {pk.HeldItem}";
    }

    /// <summary>
    /// Gets the ability name with slot indicator (1), (2), or (H).
    /// 获取带有特性槽位指示符 (1)、(2) 或 (H) 的特性名称。
    /// </summary>
    private string GetAbilityDisplayName(PKM pk)
    {
        // Gen1/2 have no ability field; upstream exposes -1 as the sentinel.
        var ability = pk.Ability;
        if (ability < 0)
            return "";
        var abilityName = (uint)ability < _strings.abilitylist.Length
            ? _strings.abilitylist[ability]
            : $"Ability {ability}";
        var slot = GetAbilitySlotLabel(pk.AbilityNumber);
        return $"{abilityName}{slot}";
    }

    /// <summary>
    /// Converts an ability number bitmask to a display label.
    /// 将特性编号位掩码转换为显示标签。
    /// </summary>
    internal static string GetAbilitySlotLabel(int abilityNumber) => abilityNumber switch
    {
        1 => "(1)",
        2 => "(2)",
        4 => "(H)",
        _ => abilityNumber > 0 ? $"({abilityNumber})" : "",
    };

    /// <summary>
    /// Gets the nature stat modifier display string.
    /// Stats index: 0=ATK, 1=DEF, 2=SPE, 3=SPA, 4=SPD.
    /// 获取性格能力修正显示字符串。
    /// </summary>
    private string GetNatureStatModifier(Nature nature)
    {
        var (up, dn) = nature.GetNatureModification();
        if (up == dn || (byte)nature >= 25)
            return GetNeutralLabel();

        var statNames = GetLocalizedStatNames();
        return $"+{statNames[up]} -{statNames[dn]}";
    }

    private string GetNeutralLabel() => _languageId switch
    {
        1 => "変化なし",   // ja
        3 => "Neutre",     // fr
        4 => "Neutrale",   // it
        5 => "Neutral",    // de
        7 => "Neutro",     // es
        8 => "변화 없음",  // ko
        9 => "无变化",     // zh-Hans
        10 => "無變化",    // zh-Hant
        _ => "Neutral",    // en
    };

    /// <summary>
    /// Returns localized stat names in nature-amp order: ATK, DEF, SPE, SPA, SPD.
    /// 按性格修正顺序返回本地化的能力名称。
    /// </summary>
    private string[] GetLocalizedStatNames() => _languageId switch
    {
        1 =>  ["こうげき", "ぼうぎょ", "すばやさ", "とくこう", "とくぼう"],           // ja
        3 =>  ["Attaque", "Défense", "Vitesse", "Atq. Spé.", "Déf. Spé."],          // fr
        4 =>  ["Attacco", "Difesa", "Velocità", "Att. Sp.", "Dif. Sp."],             // it
        5 =>  ["Angriff", "Verteidigung", "Initiative", "Sp.-Ang.", "Sp.-Vert."],    // de
        7 =>  ["Ataque", "Defensa", "Velocidad", "At. Esp.", "Def. Esp."],           // es
        8 =>  ["공격", "방어", "스피드", "특수공격", "특수방어"],                       // ko
        9 =>  ["攻击", "防御", "速度", "特攻", "特防"],                                // zh-Hans
        10 => ["攻擊", "防禦", "速度", "特攻", "特防"],                                // zh-Hant
        _ =>  ["Attack", "Defense", "Speed", "Sp.Atk", "Sp.Def"],                    // en
    };

    private string GetMoveName(ushort moveId)
    {
        if (moveId == 0) return "-";
        return moveId < _strings.movelist.Length ? _strings.movelist[moveId] : $"Move {moveId}";
    }

    private string GetFormName(PKM pk)
    {
        if (pk.Form == 0) return "";
        var forms = FormConverter.GetFormList(pk.Species, _strings.types, _strings.forms, GameInfo.GenderSymbolASCII, pk.Context);
        return pk.Form < forms.Length ? forms[pk.Form] : $"Form {pk.Form}";
    }

    private string GetLocationName(PKM pk, bool isEggLocation)
    {
        var loc = isEggLocation ? pk.EggLocation : pk.MetLocation;
        return GameInfo.GetLocationName(isEggLocation, loc, pk.Format, pk.Generation, pk.Version);
    }

    private string GetLanguageName(int language) => _languageId switch
    {
        1 => language switch
        {
            1 => "日本語", 2 => "英語", 3 => "フランス語", 4 => "イタリア語", 5 => "ドイツ語",
            7 => "スペイン語", 8 => "韓国語", 9 => "中国語（簡体字）", 10 => "中国語（繁体字）",
            11 => "スペイン語（ラテンアメリカ）", _ => "不明"
        },
        3 => language switch
        {
            1 => "Japonais", 2 => "Anglais", 3 => "Français", 4 => "Italien", 5 => "Allemand",
            7 => "Espagnol", 8 => "Coréen", 9 => "Chinois simplifié", 10 => "Chinois traditionnel",
            11 => "Espagnol (Amérique latine)", _ => "Inconnu"
        },
        4 => language switch
        {
            1 => "Giapponese", 2 => "Inglese", 3 => "Francese", 4 => "Italiano", 5 => "Tedesco",
            7 => "Spagnolo", 8 => "Coreano", 9 => "Cinese semplificato", 10 => "Cinese tradizionale",
            11 => "Spagnolo (America Latina)", _ => "Sconosciuto"
        },
        5 => language switch
        {
            1 => "Japanisch", 2 => "Englisch", 3 => "Französisch", 4 => "Italienisch", 5 => "Deutsch",
            7 => "Spanisch", 8 => "Koreanisch", 9 => "Chinesisch (vereinfacht)", 10 => "Chinesisch (traditionell)",
            11 => "Spanisch (Lateinamerika)", _ => "Unbekannt"
        },
        7 or 11 => language switch
        {
            1 => "Japonés", 2 => "Inglés", 3 => "Francés", 4 => "Italiano", 5 => "Alemán",
            7 => "Español", 8 => "Coreano", 9 => "Chino simplificado", 10 => "Chino tradicional",
            11 => "Español (Latinoamérica)", _ => "Desconocido"
        },
        8 => language switch
        {
            1 => "일본어", 2 => "영어", 3 => "프랑스어", 4 => "이탈리아어", 5 => "독일어",
            7 => "스페인어", 8 => "한국어", 9 => "중국어(간체)", 10 => "중국어(번체)",
            11 => "스페인어(라틴 아메리카)", _ => "알 수 없음"
        },
        10 => language switch
        {
            1 => "日文", 2 => "英文", 3 => "法文", 4 => "義大利文", 5 => "德文",
            7 => "西班牙文", 8 => "韓文", 9 => "簡體中文", 10 => "繁體中文",
            11 => "拉丁美洲西班牙文", _ => "未知"
        },
        9 => language switch
        {
            1 => "日文", 2 => "英语", 3 => "法语", 4 => "意大利语", 5 => "德语",
            7 => "西班牙语", 8 => "韩语", 9 => "简体中文", 10 => "繁體中文",
            11 => "拉丁美洲西班牙语", _ => "未知"
        },
        _ => language switch
        {
            1 => "Japanese", 2 => "English", 3 => "French", 4 => "Italian", 5 => "German",
            7 => "Spanish", 8 => "Korean", 9 => "Simplified Chinese", 10 => "Traditional Chinese",
            11 => "Spanish (Latin America)", _ => "Unknown"
        }
    };

    private static string GetMarkingsString7(IAppliedMarkings7 markings)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(GetMarkChar(markings.MarkingCircle));
        sb.Append(GetMarkChar(markings.MarkingTriangle));
        sb.Append(GetMarkChar(markings.MarkingSquare));
        sb.Append(GetMarkChar(markings.MarkingHeart));
        sb.Append(GetMarkChar(markings.MarkingStar));
        sb.Append(GetMarkChar(markings.MarkingDiamond));
        return sb.ToString();
    }

    private static char GetMarkChar(MarkingColor value) => value switch
    {
        MarkingColor.Blue => '●',
        MarkingColor.Pink => '◆',
        _ => '○'
    };

    private static string GetMarkingsString3(IAppliedMarkings3 markings)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(markings.MarkingCircle ? '●' : '○');
        sb.Append(markings.MarkingTriangle ? '▲' : '△');
        sb.Append(markings.MarkingSquare ? '■' : '□');
        sb.Append(markings.MarkingHeart ? '♥' : '♡');
        return sb.ToString();
    }
}

/// <summary>
/// Summary statistics for a report.
/// 报告的统计摘要。
/// </summary>
public class ReportSummary
{
    public string TrainerName { get; set; } = "";
    public string TrainerGender { get; set; } = "-";
    public ushort TID16 { get; set; }
    public ushort SID16 { get; set; }
    public uint TrainerTID7 { get; set; }
    public uint TrainerSID7 { get; set; }
    public string GameVersion { get; set; } = "";
    public GameVersion GameVersionEnum { get; set; }
    public string Language { get; set; } = "";
    public int TotalCount { get; set; }
    public int MaleCount { get; set; }
    public int FemaleCount { get; set; }
    public int GenderlessCount { get; set; }
    public int ShinyCount { get; set; }
    public int LegalCount { get; set; }
    public int IllegalCount { get; set; }
    public Dictionary<string, int> OriginGameCounts { get; set; } = [];
    public DateTime GeneratedAt { get; set; }
}

/// <summary>
/// Move information for reports.
/// 报告用招式信息。
/// </summary>
public class MoveInfo
{
    /// <summary>Move ID / 招式ID</summary>
    public ushort MoveId { get; set; }

    /// <summary>Move name / 招式名称</summary>
    public string Name { get; set; } = "";

    /// <summary>Move type ID / 招式属性ID</summary>
    public byte TypeId { get; set; }

    /// <summary>Move type name / 招式属性名称</summary>
    public string TypeName { get; set; } = "";

    /// <summary>Move type icon / 招式属性图标</summary>
    public System.Drawing.Bitmap? TypeIcon { get; set; }

    /// <summary>Current PP / 当前PP</summary>
    public int CurrentPP { get; set; }

    /// <summary>Max PP / 最大PP</summary>
    public int MaxPP { get; set; }

    /// <summary>PP Ups applied / PP增强次数</summary>
    public int PPUps { get; set; }

    /// <summary>Move category (0=Status, 1=Physical, 2=Special) / 招式分类</summary>
    public byte Category { get; set; }

    /// <summary>Move power (0 for status moves) / 招式威力</summary>
    public byte Power { get; set; }

    /// <summary>Move accuracy (0 for always-hit moves) / 命中率</summary>
    public byte Accuracy { get; set; }
}

/// <summary>
/// Stat set for base/actual stats.
/// ÖÖ×åÖµ/ÄÜÁ¦Öµ¼¯ºÏ¡£
/// </summary>
public class StatSet
{
    public int HP { get; set; }
    public int ATK { get; set; }
    public int DEF { get; set; }
    public int SPA { get; set; }
    public int SPD { get; set; }
    public int SPE { get; set; }

    public override string ToString() => $"{HP}/{ATK}/{DEF}/{SPA}/{SPD}/{SPE}";
}

/// <summary>
/// Contest stat set.
/// 华丽大赛属性集合。
/// </summary>
public class ContestStatSet
{
    public byte Cool { get; set; }
    public byte Beauty { get; set; }
    public byte Cute { get; set; }
    public byte Smart { get; set; }
    public byte Tough { get; set; }
    public byte Sheen { get; set; }
}

/// <summary>
/// Ribbon information for reports.
/// 报告用缎带信息。
/// </summary>
public class RibbonInfo
{
    /// <summary>Ribbon index / 缎带索引</summary>
    public RibbonIndex Index { get; set; }

    /// <summary>Ribbon property name / 缎带属性名</summary>
    public string PropertyName { get; set; } = "";

    /// <summary>Localized ribbon name / 本地化缎带名称</summary>
    public string Name { get; set; } = "";

    /// <summary>Ribbon icon / 缎带图标</summary>
    public System.Drawing.Bitmap? Icon { get; set; }

    /// <summary>Relative path to saved icon file / 图标文件的相对路径</summary>
    public string? IconPath { get; set; }
}
