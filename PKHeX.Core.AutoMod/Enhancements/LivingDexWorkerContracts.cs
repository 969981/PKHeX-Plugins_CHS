using System.Collections.Generic;

namespace PKHeX.Core.AutoMod;

internal sealed class LivingDexWorkerJob
{
    public int StartSpeciesInclusive { get; init; }
    public int EndSpeciesInclusive { get; init; }
    public LivingDexConfig Config { get; init; }
    public LivingDexWorkerTrainerSnapshot Trainer { get; init; } = new();
    public LivingDexWorkerApiSettings ApiSettings { get; init; } = new();
}

internal sealed class LivingDexWorkerResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public List<string>? PokemonDataBase64 { get; init; }
}

internal sealed class LivingDexWorkerTrainerSnapshot
{
    public GameVersion Version { get; init; }
    public string OT { get; init; } = "ALM";
    public ushort TID16 { get; init; }
    public ushort SID16 { get; init; }
    public byte Gender { get; init; }
    public int Language { get; init; }
    public byte Generation { get; init; }
    public EntityContext Context { get; init; }

    public static LivingDexWorkerTrainerSnapshot FromTrainer(ITrainerInfo trainer) => new()
    {
        Version = trainer.Version,
        OT = trainer.OT,
        TID16 = trainer.TID16,
        SID16 = trainer.SID16,
        Gender = trainer.Gender,
        Language = trainer.Language,
        Generation = trainer.Generation,
        Context = trainer.Context,
    };

    public ITrainerInfo ToTrainer()
    {
        var tr = new SimpleTrainerInfo(Version)
        {
            OT = OT,
            TID16 = TID16,
            SID16 = SID16,
            Gender = Gender,
            Language = Language,
            Generation = Generation,
            Context = Context,
        };
        return tr;
    }
}

internal sealed class LivingDexWorkerApiSettings
{
    public bool UseTrainerData { get; init; }
    public bool SetMatchingBalls { get; init; }
    public bool ForceSpecifiedBall { get; init; }
    public bool SetAllLegalRibbons { get; init; }
    public bool UseCompetitiveMarkings { get; init; }
    public bool UseMarkings { get; init; }
    public bool EnableDevMode { get; init; }
    public GameVersionPriorityType GameVersionPriority { get; init; }
    public List<GameVersion> PriorityOrder { get; init; } = [];
    public bool SetBattleVersion { get; init; }
    public bool AllowTrainerOverride { get; init; }
    public bool ForceLevel100for50 { get; init; }
    public BattleTemplateDisplayStyle ExportFormat { get; init; }
    public MoveType[] RandTypes { get; init; } = [];
    public int Timeout { get; init; }

    public static LivingDexWorkerApiSettings CaptureCurrent() => new()
    {
        UseTrainerData = APILegality.UseTrainerData,
        SetMatchingBalls = APILegality.SetMatchingBalls,
        ForceSpecifiedBall = APILegality.ForceSpecifiedBall,
        SetAllLegalRibbons = APILegality.SetAllLegalRibbons,
        UseCompetitiveMarkings = APILegality.UseCompetitiveMarkings,
        UseMarkings = APILegality.UseMarkings,
        EnableDevMode = APILegality.EnableDevMode,
        GameVersionPriority = APILegality.GameVersionPriority,
        PriorityOrder = [.. APILegality.PriorityOrder],
        SetBattleVersion = APILegality.SetBattleVersion,
        AllowTrainerOverride = APILegality.AllowTrainerOverride,
        ForceLevel100for50 = APILegality.ForceLevel100for50,
        ExportFormat = APILegality.ExportFormat,
        RandTypes = APILegality.RandTypes,
        Timeout = APILegality.Timeout,
    };

    public void Apply()
    {
        APILegality.UseTrainerData = UseTrainerData;
        APILegality.SetMatchingBalls = SetMatchingBalls;
        APILegality.ForceSpecifiedBall = ForceSpecifiedBall;
        APILegality.SetAllLegalRibbons = SetAllLegalRibbons;
        APILegality.UseCompetitiveMarkings = UseCompetitiveMarkings;
        APILegality.UseMarkings = UseMarkings;
        APILegality.EnableDevMode = EnableDevMode;
        APILegality.GameVersionPriority = GameVersionPriority;
        APILegality.PriorityOrder = [.. PriorityOrder];
        APILegality.SetBattleVersion = SetBattleVersion;
        APILegality.AllowTrainerOverride = AllowTrainerOverride;
        APILegality.ForceLevel100for50 = ForceLevel100for50;
        APILegality.ExportFormat = ExportFormat;
        APILegality.RandTypes = RandTypes;
        APILegality.Timeout = Timeout;
    }
}
