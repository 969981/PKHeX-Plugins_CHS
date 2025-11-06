/// <summary>
/// 指示在选择或匹配游戏版本时应使用的优先级策略。
/// 用于决定在存在多个可用游戏版本时如何选择目标版本。
/// </summary>
public enum GameVersionPriorityType
{
    /// <summary>
    /// 仅使用原生（本地）版本。
    /// 不会考虑将其他版本作为候选，优先仅使用与当前环境完全匹配的版本。
    /// </summary>
    NativeOnly,

    /// <summary>
    /// 优先选择最新版本（Newest first）。
    /// 当多个版本可用时，按版本号/发布时间选择最新的版本。
    /// </summary>
    NewestFirst,

    /// <summary>
    /// 按事先定义的优先顺序选择版本（Priority order）。
    /// 适用于需要按照特定顺序（例如用户或配置指定）来选择版本的场景。
    /// </summary>
    PriorityOrder
}