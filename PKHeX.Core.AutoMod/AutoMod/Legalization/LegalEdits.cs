namespace PKHeX.Core.AutoMod;

/// <summary>
/// Suggestion edits that rely on a <see cref="LegalityAnalysis"/> being done.
/// 依赖于 <see cref="LegalityAnalysis"/> 的建议性修改工具集合。
/// 提供基于合规性分析建议应用精灵球与缎带等修改的辅助方法。
/// </summary>
public static class LegalEdits
{
    /// <summary>
    /// 当使用 LA（LegalityAnalysis）建议时，是否将常规球替换为带有 LA 前缀的球（例如 Poke -> LAPoke）。
    /// 用于在 LA 场景下应用特殊前缀球的开关。
    /// </summary>
    public static bool ReplaceBallPrefixLA { get; set; }
    
    /// <summary>
    /// 将常规球类型映射为对应的 LA 前缀球类型（若存在映射）。
    /// </summary>
    /// <param name="ball">输入的球类型。</param>
    /// <returns>若存在对应的 LA 前缀球则返回该类型，否则返回原始球类型。</returns>
    private static Ball GetBallLA(Ball ball) => ball switch
    {
        Ball.Poke => Ball.LAPoke,
        Ball.Great => Ball.LAGreat,
        Ball.Ultra => Ball.LAUltra,
        Ball.Heavy => Ball.LAHeavy,
        _ => ball,
    };

    /// <summary>
    /// Set a valid Pokeball based on a legality check's suggestions.
    /// </summary>
    /// <param name="pk">Pokémon to modify</param>
    /// <param name="enc"></param>
    /// <param name="matching">Set matching ball</param>
    /// <param name="force"></param>
    /// <param name="ball"></param>
    
    
    /// <summary>
    /// 根据合规性检查的建议设置合法的精灵球。
    /// 方法可选择性地强制应用指定球、基于颜色/闪光匹配合法球，或在 LA 场景下替换为 LA 前缀球。
    /// </summary>
    /// <param name="pk">要修改的宝可梦实例。</param>
    /// <param name="enc">用于验证球合法性的遭遇模板（若为 MysteryGift 则不修改）。</param>
    /// <param name="matching">若为 true，则尝试按颜色/闪光匹配一个合法的球（当未指定 ball 时使用）。</param>
    /// <param name="force">若为 true，则在指定 ball 时强制应用而不回滚（即使验证失败）。</param>
    /// <param name="ball">可选指定的球类型；若为 <see cref="Ball.None"/> 则不会显式设置球而使用匹配逻辑。</param>
    public static void SetSuggestedBall(this PKM pk, IEncounterTemplate enc, bool matching = true, bool force = false, Ball ball = Ball.None)
    {
        if (enc is MysteryGift)
            return;

        if (ball != Ball.None)
        {
            if (pk.LA && ReplaceBallPrefixLA && pk is not PK8)
                ball = GetBallLA(ball);

            var orig = pk.Ball;
            pk.Ball = (byte)ball;
            if (force || BallVerifier.VerifyBall(enc, ball, pk).IsValid())
                return;
            pk.Ball = orig;
        }
        if (matching)
        {
            bool isShiny = pk.IsShiny;
            var color = !isShiny ? PersonalColorUtil.GetColor(pk) : Aesthetics.GetShinyColor(pk.Species);
            BallApplicator.ApplyBallLegalByColor(pk, color); // TODO: use overload with enc on next NuGet release
        }
    }

    /// <summary>
    /// Sets all ribbon flags according to a legality report.
    /// </summary>
    /// <param name="pk">Pokémon to modify</param>
    /// <param name="set"></param>
    /// <param name="enc">Encounter matched to</param>
    /// <param name="allValid">Set all valid ribbons only</param>
    
    
    /// <summary>
    /// 根据合规性报告设置所有合法的缎带标志，并尝试为支持的世代分配有效的标记索引（若适用）。
    /// </summary>
    /// <param name="pk">要修改的宝可梦实例。</param>
    /// <param name="set">与宝可梦匹配的战斗模板，用于确定可用标记/缎带。</param>
    /// <param name="enc">与宝可梦匹配的遭遇模板，用于验证和随机标记选择。</param>
    /// <param name="allValid">当为 true 时仅设置所有被视为合法的缎带；为 false 则不作修改。</param>
    public static void SetSuggestedRibbons(this PKM pk, IBattleTemplate set, IEncounterTemplate enc, bool allValid)
    {
        if (!allValid)
            return;

        RibbonApplicator.SetAllValidRibbons(pk);
        if (pk is PK8 { Species: not (int)Species.Shedinja } pk8 && pk8.TryGetRandomValidMark(set, enc, out var mark))
            pk8.SetRibbonIndex(mark);
        if (pk is PK9 { Species: not (int)Species.Shedinja } pk9 && pk9.TryGetRandomValidMark(set, enc, out var mark9))
            pk9.SetRibbonIndex(mark9);
    }
}
