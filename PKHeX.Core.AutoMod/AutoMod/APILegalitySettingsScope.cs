using System;
using System.Linq;
using System.Threading;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Serializes temporary APILegality setting changes and restores the caller state on disposal.
/// 序列化临时合法化配置变更，并在释放时恢复调用方状态。
/// </summary>
public sealed class APILegalitySettingsScope : IDisposable
{
    private static readonly object SyncRoot = new();

    private readonly bool _useTrainerData;
    private readonly bool _setMatchingBalls;
    private readonly bool _forceSpecifiedBall;
    private readonly bool _setAllLegalRibbons;
    private readonly bool _matchRequestedBuild;
    private readonly RequestedNatureMatchPolicy _requestedNatureMatchPolicy;
    private readonly bool _matchRequestedEVs;
    private readonly CorrelationConstrainedIVStrategy _constrainedIVStrategy;
    private readonly bool _useCompetitiveMarkings;
    private readonly bool _useMarkings;
    private readonly bool _enableDevMode;
    private readonly string _latestAllowedVersion;
    private readonly GameVersionPriorityType _gameVersionPriority;
    private readonly GameVersion[] _priorityOrder;
    private readonly bool _setBattleVersion;
    private readonly bool _allowTrainerOverride;
    private readonly bool _allowBatchCommands;
    private readonly bool _forceLevel100for50;
    private readonly BattleTemplateDisplayStyle _exportFormat;
    private readonly MoveType[] _randTypes;
    private readonly int _timeout;
    private readonly EncounterTypeGroup[] _encounterPriority;
    private readonly string _defaultOT;
    private readonly ushort _defaultTID16;
    private readonly ushort _defaultSID16;
    private readonly bool _enableEasterEggs;
    private readonly bool _replaceBallPrefixLA;
    private bool _disposed;

    public APILegalitySettingsScope()
    {
        Monitor.Enter(SyncRoot);

        _useTrainerData = APILegality.UseTrainerData;
        _setMatchingBalls = APILegality.SetMatchingBalls;
        _forceSpecifiedBall = APILegality.ForceSpecifiedBall;
        _setAllLegalRibbons = APILegality.SetAllLegalRibbons;
        _matchRequestedBuild = APILegality.MatchRequestedBuild;
        _requestedNatureMatchPolicy = APILegality.RequestedNatureMatchPolicy;
        _matchRequestedEVs = APILegality.MatchRequestedEVs;
        _constrainedIVStrategy = APILegality.ConstrainedIVStrategy;
        _useCompetitiveMarkings = APILegality.UseCompetitiveMarkings;
        _useMarkings = APILegality.UseMarkings;
        _enableDevMode = APILegality.EnableDevMode;
        _latestAllowedVersion = APILegality.LatestAllowedVersion;
        _gameVersionPriority = APILegality.GameVersionPriority;
        _priorityOrder = APILegality.PriorityOrder?.ToArray() ?? [];
        _setBattleVersion = APILegality.SetBattleVersion;
        _allowTrainerOverride = APILegality.AllowTrainerOverride;
        _allowBatchCommands = APILegality.AllowBatchCommands;
        _forceLevel100for50 = APILegality.ForceLevel100for50;
        _exportFormat = APILegality.ExportFormat;
        _randTypes = APILegality.RandTypes?.ToArray() ?? [];
        _timeout = APILegality.Timeout;
        _encounterPriority = EncounterMovesetGenerator.PriorityList?.ToArray() ?? [];
        _defaultOT = TrainerSettings.DefaultOT;
        _defaultTID16 = TrainerSettings.DefaultTID16;
        _defaultSID16 = TrainerSettings.DefaultSID16;
        _enableEasterEggs = Legalizer.EnableEasterEggs;
        _replaceBallPrefixLA = LegalEdits.ReplaceBallPrefixLA;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        APILegality.UseTrainerData = _useTrainerData;
        APILegality.SetMatchingBalls = _setMatchingBalls;
        APILegality.ForceSpecifiedBall = _forceSpecifiedBall;
        APILegality.SetAllLegalRibbons = _setAllLegalRibbons;
        APILegality.MatchRequestedBuild = _matchRequestedBuild;
        APILegality.RequestedNatureMatchPolicy = _requestedNatureMatchPolicy;
        APILegality.MatchRequestedEVs = _matchRequestedEVs;
        APILegality.ConstrainedIVStrategy = _constrainedIVStrategy;
        APILegality.UseCompetitiveMarkings = _useCompetitiveMarkings;
        APILegality.UseMarkings = _useMarkings;
        APILegality.EnableDevMode = _enableDevMode;
        APILegality.LatestAllowedVersion = _latestAllowedVersion;
        APILegality.GameVersionPriority = _gameVersionPriority;
        APILegality.PriorityOrder = [.. _priorityOrder];
        APILegality.SetBattleVersion = _setBattleVersion;
        APILegality.AllowTrainerOverride = _allowTrainerOverride;
        APILegality.AllowBatchCommands = _allowBatchCommands;
        APILegality.ForceLevel100for50 = _forceLevel100for50;
        APILegality.ExportFormat = _exportFormat;
        APILegality.RandTypes = [.. _randTypes];
        APILegality.Timeout = _timeout;
        EncounterMovesetGenerator.PriorityList = [.. _encounterPriority];
        TrainerSettings.DefaultOT = _defaultOT;
        TrainerSettings.DefaultTID16 = _defaultTID16;
        TrainerSettings.DefaultSID16 = _defaultSID16;
        Legalizer.EnableEasterEggs = _enableEasterEggs;
        LegalEdits.ReplaceBallPrefixLA = _replaceBallPrefixLA;

        _disposed = true;
        Monitor.Exit(SyncRoot);
    }
}
