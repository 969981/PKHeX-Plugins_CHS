using System.Text.Json;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

var arguments = ParseArguments(args);
if (!arguments.TryGetValue("job", out var jobFile) || !arguments.TryGetValue("result", out var resultFile))
    return 2;

try
{
    var jobJson = File.ReadAllText(jobFile);
    var job = JsonSerializer.Deserialize<WorkerJob>(jobJson);
    if (job is null)
    {
        WriteResult(resultFile, new WorkerResult { Success = false, ErrorMessage = "Failed to parse worker job JSON." });
        return 3;
    }

    job.ApiSettings?.Apply();
    var trainer = job.Trainer.ToTrainer();
    var personal = GameData.GetPersonal(trainer.Version);
    var cfg = job.Config with { UseMultiProcessWorker = false, WorkerCount = 0, WorkerExecutablePath = null };
    var generated = trainer.GenerateLivingDexRange(personal, cfg, job.StartSpeciesInclusive, job.EndSpeciesInclusive);
    var payload = generated.Select(z => Convert.ToBase64String(z.Data)).ToList();
    WriteResult(resultFile, new WorkerResult { Success = true, PokemonDataBase64 = payload });
    return 0;
}
catch (Exception ex)
{
    WriteResult(resultFile, new WorkerResult { Success = false, ErrorMessage = ex.ToString() });
    return 1;
}

static Dictionary<string, string> ParseArguments(string[] args)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i < args.Length; i++)
    {
        var arg = args[i];
        if (!arg.StartsWith("--", StringComparison.Ordinal))
            continue;
        var key = arg[2..];
        if (i + 1 >= args.Length)
            continue;
        result[key] = args[i + 1];
        i++;
    }
    return result;
}

static void WriteResult(string path, WorkerResult result)
{
    var json = JsonSerializer.Serialize(result);
    File.WriteAllText(path, json);
}

internal sealed class WorkerJob
{
    public int StartSpeciesInclusive { get; init; }
    public int EndSpeciesInclusive { get; init; }
    public LivingDexConfig Config { get; init; }
    public WorkerTrainerSnapshot Trainer { get; init; } = new();
    public WorkerApiSettings? ApiSettings { get; init; }
}

internal sealed class WorkerResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public List<string>? PokemonDataBase64 { get; init; }
}

internal sealed class WorkerTrainerSnapshot
{
    public GameVersion Version { get; init; }
    public string OT { get; init; } = "ALM";
    public ushort TID16 { get; init; }
    public ushort SID16 { get; init; }
    public byte Gender { get; init; }
    public int Language { get; init; }
    public byte Generation { get; init; }
    public EntityContext Context { get; init; }

    public ITrainerInfo ToTrainer() => new SimpleTrainerInfo(Version)
    {
        OT = OT,
        TID16 = TID16,
        SID16 = SID16,
        Gender = Gender,
        Language = Language,
        Generation = Generation,
        Context = Context,
    };
}

internal sealed class WorkerApiSettings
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
