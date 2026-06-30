using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

// ReSharper disable AutoPropertyCanBeMadeGetOnly.Global

namespace PKHeX.Core.AutoMod;

public static class BattleTemplateLegality
{
    // public static string ANALYSIS_INVALID { get; set; } = "Specific analysis for this set is unavailable.";
    // public static string EXHAUSTED_ENCOUNTERS { get; set; } = "No valid matching encounter available: (Exhausted {0}/{1} possible encounters).";
    // public static string SPECIES_UNAVAILABLE_FORM { get; set; } = "{0} with form {1} is unavailable in this game.";
    // public static string SPECIES_UNAVAILABLE { get; set; } = "{0} is unavailable in the game.";
    // public static string INVALID_MOVES { get; set; } = "{0} cannot learn the following move(s) in this game: {1}.";
    // public static string ALL_MOVES_INVALID { get; set; } = "All the requested moves for this Pokémon are invalid.";
    // public static string LEVEL_INVALID { get; set; } = "Requested level is lower than the minimum possible level for {0}. Minimum required level is {1}.";
    // public static string SHINY_INVALID { get; set; } = "Requested shiny value (ShinyType.{0}) is not possible for the given set.";
    // public static string ALPHA_INVALID { get; set; } = "Requested Pokémon cannot be an Alpha.";
    // public static string BALL_INVALID { get; set; } = "{0} Ball is not possible for the given set.";
    // public static string ONLY_HIDDEN_ABILITY_AVAILABLE { get; set; } = "You can only obtain {0} with hidden ability in this game.";
    // public static string HIDDEN_ABILITY_UNAVAILABLE { get; set; } = "You cannot obtain {0} with hidden ability in this game.";
    // public static string HOME_TRANSFER_ONLY { get; set; } = "{0} is only available in this game through Home Transfer.";
    // public static string BAD_WORDS { get; set; } = "{0}'s nickname, OT or HT contains a filtered word.";
 
        /// <summary>表示无法对该设置进行具体分析的提示文本。</summary>
    public static string ANALYSIS_INVALID { get; set; } = "该设置的具体分析不可用。";

    /// <summary>当所有可能的遭遇均被耗尽时的提示文本，参数 {0} 为已筛除数量，{1} 为初始总数。</summary>
    public static string EXHAUSTED_ENCOUNTERS { get; set; } = "没有可用的匹配遭遇：已耗尽 {0}/{1} 个可能的遭遇。";

    /// <summary>当指定形态在游戏中不可用时的提示文本，参数 {0} 为物种名，{1} 为形态编号或名称。</summary>
    public static string SPECIES_UNAVAILABLE_FORM { get; set; } = "{0} 的形态 {1} 在本游戏中不可用。";

    /// <summary>当物种在当前游戏版本中不可用时的提示文本，参数 {0} 为物种名。</summary>
    public static string SPECIES_UNAVAILABLE { get; set; } = "{0} 在本游戏中不可用。";

    /// <summary>当部分招式在该游戏中不可学时的提示文本，参数 {0} 为物种名，{1} 为不可学招式的逗号分隔列表。</summary>
    public static string INVALID_MOVES { get; set; } = "{0} 在本游戏中无法学会以下招式：{1}。";

    /// <summary>当请求的所有招式都无效时的提示文本。</summary>
    public static string ALL_MOVES_INVALID { get; set; } = "该宝可梦请求的所有招式均无效。";

    /// <summary>当请求等级在所有可能遭遇中都无法达到时的提示文本，参数 {0} 为物种名，{1} 为最低可达等级。</summary>
    public static string LEVEL_INVALID { get; set; } = "请求的等级低于 {0} 的最低可能等级。最低要求等级为 {1}。";

    /// <summary>当请求的闪光设定不可达时的提示文本，参数 {0} 为 ShinyType 枚举名。</summary>
    public static string SHINY_INVALID { get; set; } = "请求的闪光值 (ShinyType.{0}) 对于该设置不可实现。";

    /// <summary>当请求为头目形态但不可得时的提示文本。</summary>
    public static string ALPHA_INVALID { get; set; } = "请求的宝可梦不能为头目形态。";

    /// <summary>当请求的精灵球在该游戏不可用时的提示文本，参数 {0} 为精灵球名称或编号。</summary>
    public static string BALL_INVALID { get; set; } = "{0} 精灵球对于该设置不可用。";

    /// <summary>当该物种仅能以隐藏特性获得时的提示文本，参数 {0} 为物种名。</summary>
    public static string ONLY_HIDDEN_ABILITY_AVAILABLE { get; set; } = "在本游戏中你只能以隐藏特性获取 {0}。";

    /// <summary>当请求隐藏特性但在目标版本中无法获得时的提示文本，参数 {0} 为物种名。</summary>
    public static string HIDDEN_ABILITY_UNAVAILABLE { get; set; } = "在本游戏中无法以隐藏特性获取 {0}。";

    /// <summary>当物种仅能通过 Home 转移获得时的提示文本，参数 {0} 为物种名。</summary>
    public static string HOME_TRANSFER_ONLY { get; set; } = "{0} 仅可通过 Home 转移在本游戏中获得。";

    /// <summary>当昵称、原始训练家名或处理后训练家名包含被过滤词语时的提示文本，参数 {0} 为物种名。</summary>
    public static string BAD_WORDS { get; set; } = "{0} 的昵称、OT 或 HT 包含被过滤的词语。";

    /// <summary>当最终失败结果仍然非法时附加的提示文本，参数 {0} 为简化后的合法性错误。</summary>
    public static string FINAL_ILLEGAL_RESULT { get; set; } = "最终生成结果仍非法：{0}";

    /// <summary>当检测到多个批量约束分组可分别放宽时的直接冲突结论，参数 {0}、{1} 为约束分组摘要。</summary>
    public static string CONSTRAINT_CONFLICT_SUMMARY { get; set; } = "检测到可能的约束冲突：{0} 与 {1} 可能无法同时满足。";

    /// <summary>当检测到三个或更多批量约束分组可分别放宽时的直接冲突结论，参数 {0} 为约束分组摘要列表。</summary>
    public static string CONSTRAINT_CONFLICT_SUMMARY_MULTI { get; set; } = "检测到可能的约束冲突：以下约束分组分别放宽后都可合法生成，说明它们之间至少存在一组组合冲突：{0}。";

    /// <summary>批量约束诊断标题。</summary>
    public static string BATCH_DIAGNOSTIC_HEADER { get; set; } = "排查详情：";

    /// <summary>当前遭遇筛选统计信息，参数 {0} 为当前剩余候选数量，参数 {1} 为初始候选数量。</summary>
    public static string ENCOUNTER_REMAINING_SUMMARY { get; set; } = "遭遇筛选统计：当前分析路径保留 {0}/{1} 个候选遭遇。";

    /// <summary>移除某组约束后可生成的提示文本，参数 {0} 为约束分组名，参数 {1} 为约束字段列表。</summary>
    public static string RELAX_GROUP_SUCCESS { get; set; } = "移除{0}（{1}）后可合法生成。";

    /// <summary>当多个约束分组分别移除后都可生成时的组合冲突提示文本。</summary>
    public static string MULTI_GROUP_CONFLICT { get; set; } = "说明这些约束很可能存在组合冲突，建议优先逐组放宽后重试。";
    
        
    /// <summary>
    /// 针对单个对战模板执行合法性分析并返回可读的分析/错误信息。
    /// </summary>
    /// <param name="set">要分析的对战模板（实现 IBattleTemplate）。</param>
    /// <param name="sav">训练师/存档信息，用于确定目标版本与生成代数。</param>
    /// <param name="failed">用于尝试生成或检查的基础 PKM 实例（可能含临时修改）。</param>
    /// <returns>返回一条描述问题或最终筛选结果的本地化字符串；若合法性完全通过则返回关于遭遇耗尽的说明。</returns>
    public static string SetAnalysis(this IBattleTemplate set, ITrainerInfo sav, PKM failed)
    {
        if (failed.Version == 0)
            failed.Version = sav.Version;

        var species_name = SpeciesName.GetSpeciesNameGeneration(set.Species, (int)LanguageID.English, sav.Generation);

        // Species checks
        var gv = sav.Version;
        if (!gv.ExistsInGame(set.Species, set.Form))
        {
            // Species does not exist in the game
            return set.Form == 0 ? string.Format(SPECIES_UNAVAILABLE, species_name) : string.Format(SPECIES_UNAVAILABLE_FORM, species_name, set.FormName);
        }

        // Species exists -- check if it has at least one move.
        // If it has no moves, and it didn't generate, that makes the mon still illegal in game (moves are set to legal ones)
        Memory<ushort> moves = set.Moves;
        var empty = moves.Span.IndexOf<ushort>(0);
        if (empty != -1)
            moves = moves[..empty];

        // Reusable data
        var destVer = sav.Version;
        if (destVer <= 0 && sav is SaveFile s)
            destVer = s.Version;

        var versions = APILegality.FilteredGameList(failed, destVer, APILegality.AllowBatchCommands, set);

        // Move checks
        var bestCombination = GetValidMovesetWithMostPresent(set, sav, moves, failed, versions);
        if (bestCombination.Length != moves.Length)
        {
            if (bestCombination.Length == 0)
                return ALL_MOVES_INVALID;
            var sb = new StringBuilder();
            AddMovesNotPresentIn(moves.Span, bestCombination, sb);
            return string.Format(INVALID_MOVES, species_name, sb);
        }

        // All moves possible, get encounters
        var encounters = EncounterMovesetGenerator.GenerateEncounters(pk: failed, moves, versions).ToList();
        var initialcount = encounters.Count;
        if (set is RegenTemplate { Regen.EncounterFilters: { } x })
            encounters.RemoveAll(enc => !BatchEditingUtil.IsFilterMatch(x, enc));

        // No available encounters
        if (encounters.Count == 0)
            return string.Format(EXHAUSTED_ENCOUNTERS, initialcount, initialcount);

        // Level checks, check if level is impossible to achieve
        if (encounters.All(z => !APILegality.IsRequestedLevelValid(set, z)))
            return string.Format(LEVEL_INVALID, species_name, encounters.Min(z => z.LevelMin));

        encounters.RemoveAll(enc => !APILegality.IsRequestedLevelValid(set, enc));

        // Shiny checks, check if shiny is impossible to achieve
        Shiny shinytype = set.Shiny ? Shiny.Always : Shiny.Never;
        if (set is RegenTemplate { Regen.HasExtraSettings: true } ret)
            shinytype = ret.Regen.Extra.ShinyType;

        if (encounters.All(z => !APILegality.IsRequestedShinyValid(set, z)))
            return string.Format(SHINY_INVALID, shinytype);

        encounters.RemoveAll(enc => !APILegality.IsRequestedShinyValid(set, enc));

        // Alpha checks
        if (encounters.All(z => !APILegality.IsRequestedAlphaValid(set, z, destVer)))
            return ALPHA_INVALID;

        encounters.RemoveAll(enc => !APILegality.IsRequestedAlphaValid(set, enc, destVer));
        if (WordFilter.IsFiltered(failed.Nickname, failed.Context, out _, out _) || WordFilter.IsFiltered(failed.OriginalTrainerName, failed.Context, out _, out _) || WordFilter.IsFiltered(failed.HandlingTrainerName, failed.Context, out _, out _))
            return string.Format(BAD_WORDS, species_name);

        // Ability checks
        var abilityreq = APILegality.GetRequestedAbility(failed, set);
        if (abilityreq == AbilityRequest.NotHidden && encounters.All(z => z is { Ability: AbilityPermission.OnlyHidden }))
            return string.Format(ONLY_HIDDEN_ABILITY_AVAILABLE, species_name);

        if (abilityreq == AbilityRequest.Hidden && encounters.All(z => z.Generation is 3 or 4) && destVer.Generation < 8)
            return string.Format(HIDDEN_ABILITY_UNAVAILABLE, species_name);

        // Home Checks
        if (!APILegality.AllowHOME)
        {
            if (encounters.All(z => HomeTrackerUtil.IsRequired(z, failed)))
                return string.Format(HOME_TRANSFER_ONLY, species_name);

            encounters.RemoveAll(enc => HomeTrackerUtil.IsRequired(enc, failed));
        }

        // Ball checks
        if (set is RegenTemplate { Regen.HasExtraSettings: true } regt)
        {
            var ball = regt.Regen.Extra.Ball;
            if (encounters.All(z => !APILegality.IsRequestedBallValid(set, z)))
                return string.Format(BALL_INVALID, ball);

            encounters.RemoveAll(enc => !APILegality.IsRequestedBallValid(set, enc));
        }

        return BuildDetailedFailureMessage(set, sav, failed, initialcount, encounters.Count);
    }

    private static string BuildDetailedFailureMessage(IBattleTemplate set, ITrainerInfo sav, PKM failed, int initialCount, int remainingCount)
    {
        var baseMessage = string.Format(EXHAUSTED_ENCOUNTERS, initialCount - remainingCount, initialCount);
        var legality = new LegalityAnalysis(failed);
        var invalid = legality.Valid ? null : GetPrimaryInvalidReason(legality.Report(false));
        if (set is RegenTemplate regen && TryGetRelaxedConstraintDiagnostics(regen, sav, out var diagnostics))
        {
            var details = new List<string>();
            if (BuildConstraintConflictSummary(diagnostics) is { Length: > 0 } summary)
                details.Add(summary);
            if (!string.IsNullOrWhiteSpace(invalid))
                details.Add(string.Format(FINAL_ILLEGAL_RESULT, invalid));
            details.Add(BATCH_DIAGNOSTIC_HEADER);
            details.Add(string.Format(ENCOUNTER_REMAINING_SUMMARY, remainingCount, initialCount));
            details.AddRange(diagnostics.Select(FormatRelaxedConstraintDiagnostic));

            if (diagnostics.Count > 1)
                details.Add(MULTI_GROUP_CONFLICT);

            return string.Join(Environment.NewLine, details);
        }

        var fallbackDetails = new List<string>();
        if (!string.IsNullOrWhiteSpace(invalid))
            fallbackDetails.Add(string.Format(FINAL_ILLEGAL_RESULT, invalid));

        if (fallbackDetails.Count == 0)
            return baseMessage;

        return $"{baseMessage}{Environment.NewLine}{string.Join(Environment.NewLine, fallbackDetails)}";
    }

    private static bool TryGetRelaxedConstraintDiagnostics(RegenTemplate regen, ITrainerInfo sav, out List<RelaxedConstraintDiagnostic> diagnostics)
    {
        diagnostics = [];
        if (!regen.Regen.HasBatchSettings)
            return false;

        var groups = new (string Label, string[] Properties)[]
        {
            ("标记约束", [.. regen.Regen.Batch.Instructions
                .Where(z => z.PropertyName.StartsWith("RibbonMark", StringComparison.Ordinal))
                .Select(z => z.PropertyName)
                .Distinct(StringComparer.Ordinal)]),
            ("体型约束", [.. regen.Regen.Batch.Instructions
                .Where(z => z.PropertyName is nameof(PK9.HeightScalar) or nameof(PK9.WeightScalar) or nameof(IScaledSize3.Scale))
                .Select(z => z.PropertyName)
                .Distinct(StringComparer.Ordinal)]),
            ("日期约束", [.. regen.Regen.Batch.Instructions
                .Where(z => z.PropertyName is nameof(PKM.MetDate))
                .Select(z => z.PropertyName)
                .Distinct(StringComparer.Ordinal)]),
        };

        var successCount = 0;
        foreach (var group in groups)
        {
            if (group.Properties.Length == 0)
                continue;

            if (!TryGenerateWithoutProperties(regen, sav, group.Properties, out _))
                continue;

            diagnostics.Add(new RelaxedConstraintDiagnostic(group.Label, group.Properties));
            successCount++;
        }

        return successCount != 0;
    }

    private static string? BuildConstraintConflictSummary(IReadOnlyList<RelaxedConstraintDiagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
            return null;
        if (diagnostics.Count == 1)
            return null;
        if (diagnostics.Count == 2)
            return string.Format(CONSTRAINT_CONFLICT_SUMMARY, FormatConstraintGroup(diagnostics[0]), FormatConstraintGroup(diagnostics[1]));
        return string.Format(CONSTRAINT_CONFLICT_SUMMARY_MULTI, string.Join("；", diagnostics.Select(FormatConstraintGroup)));
    }

    private static string FormatRelaxedConstraintDiagnostic(RelaxedConstraintDiagnostic diagnostic) =>
        string.Format(RELAX_GROUP_SUCCESS, diagnostic.Label, string.Join(", ", diagnostic.Properties));

    private static string FormatConstraintGroup(RelaxedConstraintDiagnostic diagnostic) =>
        $"{diagnostic.Label}（{string.Join(", ", diagnostic.Properties)}）";

    private static bool TryGenerateWithoutProperties(RegenTemplate original, ITrainerInfo sav, IReadOnlyCollection<string> propertyNames, out PKM? generated)
    {
        generated = null;
        var relaxedText = RemoveBatchInstructions(original.Text, propertyNames);
        if (string.Equals(relaxedText, original.Text, StringComparison.Ordinal))
            return false;

        var relaxed = new RegenTemplate(new ShowdownSet(relaxedText), sav.Generation);
        var result = sav.GetLegalFromSet(relaxed);
        if (result.Status != LegalizationResult.Regenerated)
            return false;

        generated = result.Created;
        return new LegalityAnalysis(generated).Valid;
    }

    private static string RemoveBatchInstructions(string text, IReadOnlyCollection<string> propertyNames)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var kept = lines.Where(line => !propertyNames.Any(p => IsInstructionLineForProperty(line, p)));
        return string.Join(Environment.NewLine, kept).TrimEnd();
    }

    private static bool IsInstructionLineForProperty(string line, string propertyName)
    {
        var trimmed = line.Trim();
        return trimmed.StartsWith($".{propertyName}=", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetPrimaryInvalidReason(string report)
    {
        foreach (var line in report.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = line.Trim();
            if (TryStripInvalidPrefix(trimmed, out var reason))
                return reason;
        }

        return null;
    }

    private static bool TryStripInvalidPrefix(string line, out string reason)
    {
        foreach (var prefix in InvalidPrefixes)
        {
            if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            reason = line[prefix.Length..].Trim();
            if (reason.Length == 0)
                reason = line.Trim();
            return true;
        }

        reason = string.Empty;
        return false;
    }
    
    /// <summary>
    /// 将缺失的招式名称追加到给定的 <see cref="StringBuilder"/> 中，用于生成不可学招式的列表文本。
    /// </summary>
    /// <param name="check">原始请求的招式列表（待检查）。</param>
    /// <param name="set">实际可用的招式列表（子集）。</param>
    /// <param name="sb">用于追加结果文本的 <see cref="StringBuilder"/>。</param>
    private static void AddMovesNotPresentIn(ReadOnlySpan<ushort> check, ReadOnlySpan<ushort> set, StringBuilder sb)
    {
        foreach (var move in check)
        {
            if (set.Contains(move))
                continue;
            if (move == 0)
                continue;
            if (sb.Length > 0)
                sb.Append(", ");
            sb.Append($"{(Move)move}");
        }
    }

    /// <summary>
    /// 在给定版本与模板限制下，寻找与模板中最多请求招式兼容的有效招式组合并返回该组合的切片。
    /// 如果当前请求已合法直接返回请求本身；否则尝试通过递归移除招式来找到最大兼容子集。
    /// </summary>
    /// <param name="set">要检查的对战模板。</param>
    /// <param name="sav">训练师/存档信息。</param>
    /// <param name="moves">请求的招式（可能包含尾部填充的 0）。</param>
    /// <param name="blank">用于生成与检测的基础 PKM 实例。</param>
    /// <param name="versions">允许的游戏版本集合。</param>
    /// <returns>返回表示有效招式组合的只读切片（长度为找到的有效招式数量）。</returns>
    private static ReadOnlySpan<ushort> GetValidMovesetWithMostPresent(IBattleTemplate set, ITrainerInfo sav, Memory<ushort> moves, PKM blank, ReadOnlyMemory<GameVersion> versions)
    {
        if (sav.Generation <= 2)
            blank.EXP = 0; // no relearn moves in gen 1/2 so pass level 1 to generator

        // Eager check: current moveset is valid
        if (HasAnyEncounterForMoves(set, blank, moves, versions))
            return moves.Span;

        // Okay, at least one move is invalid. Recursively permute combinations to find the moveset with most moves valid.
        moves = moves.ToArray(); // copy to not disturb the original array.
        var count = Recurse(set, moves, blank, versions, [..moves.Span]);
        // The moves array is now the most-populated combination of moves that are valid.
        return moves.Span[..count];
    }

    /// <summary>
    /// 递归尝试移除招式以查找最大的可行子集，返回该子集的大小（计数）。
    /// 算法使用广度优先式的排列/移除策略，然后对更小组合进行递归检查。
    /// </summary>
    /// <param name="set">要检查的对战模板。</param>
    /// <param name="request">当前请求的招式内存视图（长度随递归改变）。</param>
    /// <param name="blank">用于生成检测的 PKM 模板。</param>
    /// <param name="versions">允许的游戏版本集合。</param>
    /// <param name="moves">当前正在尝试的招式列表（按顺序可移除与恢复）。</param>
    /// <returns>返回当前找到的最大可行招式数量；若找不到则返回 0。</returns>
    private static int Recurse(IBattleTemplate set, Memory<ushort> request, PKM blank, ReadOnlyMemory<GameVersion> versions, List<ushort> moves)
    {
        if (moves.Count <= 1)
            return 0;

        // Breadth first search to find the most valid moveset -- remove one move and check, and restore if not.
        request = request[..(moves.Count - 1)];
        for (int i = 0; i < moves.Count; i++)
        {
            // Original order doesn't matter, skip an array copy shift when reinserting
            // This essentially cycles them like a queue
            var move = moves[0];
            moves.RemoveAt(0);
            moves.CopyTo(request.Span);
            if (HasAnyEncounterForMoves(set, blank, request, versions))
                return moves.Count;
            moves.Add(move);
        }

        // If above failed, recurse the same as above with more moves removed.
        for (int i = 0; i < moves.Count; i++)
        {
            var move = moves[0];
            moves.RemoveAt(0);
            var count = Recurse(set, request, blank, versions, moves);
            if (count != 0) // ignore 0, the removed move might be valid in a different combination
                return count;
            moves.Add(move);
        }
        return 0;
    }

    /// <summary>
    /// 将给定的招式集合应用到临时 PKM 并判断是否存在至少一个符合过滤/版本要求的遭遇可生成该招式组合。
    /// </summary>
    /// <param name="set">要检查的对战模板（可能包含额外的过滤器）。</param>
    /// <param name="blank">用于设置招式并用于生成遭遇的 PKM 实例。</param>
    /// <param name="moves">要测试的招式集合（只读内存视图）。</param>
    /// <param name="versions">允许的游戏版本集合。</param>
    /// <returns>如存在至少一个合格遭遇则返回 true，否则返回 false。</returns>
    private static bool HasAnyEncounterForMoves(IBattleTemplate set, PKM blank, ReadOnlyMemory<ushort> moves, ReadOnlyMemory<GameVersion> versions)
    {
        // Do we even need to set the moves to the template?
        Span<ushort> tmp = stackalloc ushort[4];
        moves.Span.CopyTo(tmp);
        blank.SetMoves(tmp);

        var encounters = EncounterMovesetGenerator.GenerateEncounters(blank, moves, versions);
        if (set is not RegenTemplate { Regen.EncounterFilters: { Count: not 0 } x })
            return encounters.Any();
        encounters = encounters.Where(enc => BatchEditingUtil.IsFilterMatch(x, enc));
        return encounters.Any();
    }

    private sealed record RelaxedConstraintDiagnostic(string Label, string[] Properties);

    private static readonly string[] InvalidPrefixes =
    [
        "Invalid:",
        "非法：",
        "非法:",
        "無效：",
        "無效:",
    ];
}
