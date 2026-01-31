using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>
/// Collects and aggregates data for Pokémon box reports.
/// 收集和汇总宝可梦盒子报告数据。
/// </summary>
public class ReportDataCollector
{
    private readonly GameStrings _strings;
    private readonly int _languageId;

    public ReportDataCollector(int languageId)
    {
        _languageId = languageId;
        _strings = GameInfo.GetStrings(BoxReportGenerator.GetLanguageCode(languageId));
    }

    /// <summary>
    /// Generates a summary of the save file and Pokémon collection.
    /// 生成存档和宝可梦集合的摘要。
    /// </summary>
    public ReportSummary GenerateSummary(IReadOnlyList<PKM> pkList, SaveFile sav)
    {
        var summary = new ReportSummary
        {
            TrainerName = sav.OT,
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

        // Count legal/illegal
        foreach (var pk in pkList)
        {
            var la = new LegalityAnalysis(pk);
            if (la.Valid)
                summary.LegalCount++;
            else
                summary.IllegalCount++;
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
    public PokemonReportEntry CollectPokemonData(PKM pk, SaveFile sav, int boxIndex = -1, int slotIndex = -1)
    {
        var entry = new PokemonReportEntry
        {
            Species = pk.Species,
            Form = pk.Form,
            SpeciesName = SpeciesName.GetSpeciesName(pk.Species, _languageId),
            FormName = GetFormName(pk),
            Nickname = pk.Nickname,
            Level = pk.CurrentLevel,
            IsShiny = pk.IsShiny,
            IsEgg = pk.IsEgg,
            PID = pk.PID,
            EncryptionConstant = pk.EncryptionConstant,

            // Location info
            BoxIndex = boxIndex,
            SlotIndex = slotIndex,
            BoxName = boxIndex >= 0 && sav is IBoxDetailNameRead boxNames ? boxNames.GetBoxName(boxIndex) : "",

            // Basic stats
            Nature = _strings.natures[(int)pk.Nature],
            StatNature = _strings.natures[(int)pk.StatNature],
            HasMintNature = pk.Nature != pk.StatNature,
            Ability = pk.Ability < _strings.abilitylist.Length ? _strings.abilitylist[pk.Ability] : $"Ability {pk.Ability}",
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
            OT = pk.OriginalTrainerName,
            TID = pk.TID16,
            SID = pk.SID16,

            // Met info
            MetLevel = pk.MetLevel,
            MetLocation = GetLocationName(pk, false),
            EggLocation = pk.IsEgg ? GetLocationName(pk, true) : "",
            OriginGame = GameInfo.GetVersionName(pk.Version),
            OriginGameEnum = pk.Version,

            // Items
            HeldItem = pk.HeldItem > 0 ? _strings.itemlist[pk.HeldItem] : "",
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
        CollectMoveData(pk, entry);

        // Base stats
        CollectBaseStats(pk, entry);

        // Actual stats
        CollectActualStats(pk, entry);

        // Met date
        if (pk.MetDate is { } metDate)
            entry.MetDate = metDate;

        // Game-specific data
        CollectGameSpecificData(pk, entry);

        // Ribbons
        CollectRibbonData(pk, entry);

        // Legality
        var la = new LegalityAnalysis(pk);
        entry.IsLegal = la.Valid;
        entry.LegalityReportSimple = la.Valid ? "✅ 合法 (Legal)" : "❌ 不合法 (Illegal)";
        entry.LegalityReportVerbose = la.Report(BoxReportGenerator.GetLanguageCode(_languageId), verbose: true);

        return entry;
    }

    private void CollectMoveData(PKM pk, PokemonReportEntry entry)
    {
        entry.Moves =
        [
            new MoveInfo { MoveId = pk.Move1, Name = GetMoveName(pk.Move1), CurrentPP = pk.Move1_PP, MaxPP = pk.GetMovePP(pk.Move1, pk.Move1_PPUps), PPUps = pk.Move1_PPUps },
            new MoveInfo { MoveId = pk.Move2, Name = GetMoveName(pk.Move2), CurrentPP = pk.Move2_PP, MaxPP = pk.GetMovePP(pk.Move2, pk.Move2_PPUps), PPUps = pk.Move2_PPUps },
            new MoveInfo { MoveId = pk.Move3, Name = GetMoveName(pk.Move3), CurrentPP = pk.Move3_PP, MaxPP = pk.GetMovePP(pk.Move3, pk.Move3_PPUps), PPUps = pk.Move3_PPUps },
            new MoveInfo { MoveId = pk.Move4, Name = GetMoveName(pk.Move4), CurrentPP = pk.Move4_PP, MaxPP = pk.GetMovePP(pk.Move4, pk.Move4_PPUps), PPUps = pk.Move4_PPUps },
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
        entry.BST = pi.GetBaseStatTotal();

        // Types
        entry.Type1 = pi.Type1;
        entry.Type2 = pi.Type2;
        entry.Type1Name = _strings.types[pi.Type1];
        entry.Type2Name = pi.Type1 != pi.Type2 ? _strings.types[pi.Type2] : "";
    }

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

    private void CollectGameSpecificData(PKM pk, PokemonReportEntry entry)
    {
        // Tera Type (Scarlet/Violet)
        if (pk is ITeraType tera)
        {
            entry.TeraTypeOriginal = (byte)tera.TeraTypeOriginal;
            entry.TeraTypeCurrent = (byte)tera.TeraType;
            entry.TeraTypeOriginalName = _strings.types[(int)tera.TeraTypeOriginal];
            entry.TeraTypeCurrentName = _strings.types[(int)tera.TeraType];
            entry.HasTeraTypeOverride = tera.TeraTypeOriginal != tera.TeraType;
        }

        // Dynamax (Sword/Shield)
        if (pk is IDynamaxLevel dmax)
        {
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
            entry.Scale = scaled3.Scale;
        }
        else if (pk is IScaledSize scaled)
        {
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

    private void CollectRibbonData(PKM pk, PokemonReportEntry entry)
    {
        if (pk is IRibbonIndex ribbonIndex)
        {
            var ribbons = new List<string>();
            for (var i = (RibbonIndex)0; i < RibbonIndex.MAX_COUNT; i++)
            {
                if (ribbonIndex.GetRibbon((int)i))
                {
                    // Use the enum name as ribbon name
                    ribbons.Add(i.ToString());
                }
            }
            entry.Ribbons = ribbons;
            entry.RibbonCount = ribbons.Count;
        }
    }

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

    private static string GetLanguageName(int language) => language switch
    {
        1 => "日本語",
        2 => "English",
        3 => "Français",
        4 => "Italiano",
        5 => "Deutsch",
        7 => "Español",
        8 => "한국어",
        9 => "简体中文",
        10 => "繁體中文",
        _ => "Unknown"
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
    public ushort MoveId { get; set; }
    public string Name { get; set; } = "";
    public int CurrentPP { get; set; }
    public int MaxPP { get; set; }
    public int PPUps { get; set; }
}

/// <summary>
/// Stat set for base/actual stats.
/// 种族值/能力值集合。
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
