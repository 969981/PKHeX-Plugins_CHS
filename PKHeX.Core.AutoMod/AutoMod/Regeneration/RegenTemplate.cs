// ReSharper disable AutoPropertyCanBeMadeGetOnly.Global

using System;
using System.Linq;
using System.Text;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 表示用于从 ShowdownSet 或 PKM 构建的再生成（Regen）模板。
/// 提供属性存储宝可梦模板信息，并负责对输入数据进行必要的清理与格式化以生成导出文本。
/// </summary>
public sealed class RegenTemplate : IBattleTemplate
{
    public ushort Species { get; set; }
    public EntityContext Context { get; set; }
    public string Nickname { get; set; }
    public byte? Gender { get; set; }
    public int HeldItem { get; set; }
    public int Ability { get; set; }
    public byte Level { get; set; }
    public bool Shiny { get; set; }
    public byte Friendship { get; set; }
    public Nature Nature { get; set; }
    public string FormName { get; set; }
    public byte Form { get; set; }
    public sbyte HiddenPowerType { get; set; }
    public bool CanGigantamax { get; set; }
    public byte DynamaxLevel { get; set; }
    public MoveType TeraType { get; set; }

    public int[] EVs { get; }
    public int[] IVs { get; }
    public ushort[] Moves { get; set; }

    public RegenSet Regen { get; set; } = RegenSet.Default;
    public string Text => GetSummary();

    private string? ParentLines;
    private readonly PKM? ParentPKM;

    /// <summary>
    /// 使用给定的 ShowdownSet 构造 RegenTemplate（内部构造器）。
    /// 负责从 ShowdownSet 拷贝字段并在需要时执行数据规范化与清洁。
    /// </summary>
    /// <param name="set">源 ShowdownSet。</param>
    /// <param name="gen">目标世代（用于 EV 限制等）。</param>
    /// <param name="_">可选原始文本（未直接使用，仅占位以复用签名）。</param>
    private RegenTemplate(ShowdownSet set, byte gen = Latest.Generation, string _ = "")
    {
        Species = set.Species;
        Context = set.Context;
        Nickname = set.Nickname;
        Gender = set.Gender;
        HeldItem = set.HeldItem;
        Ability = set.Ability;
        // 调整等级 50 强制为 100，这个就是默认生成宝可梦都是100级的原因
        Level = (set.Level == 50 && APILegality.ForceLevel100for50) ? (byte)100 : set.Level;
        // 直接使用原始等级
        // Level = set.Level;
        Shiny = set.Shiny;
        Friendship = set.Friendship;
        Nature = set.Nature;
        FormName = set.FormName;
        Form = set.Form;
        EVs = SanitizeEVs(set.EVs, gen);
        IVs = set.IVs;
        HiddenPowerType = set.HiddenPowerType;
        Moves = set.Moves;
        CanGigantamax = set.CanGigantamax;
        DynamaxLevel = set.DynamaxLevel;
        TeraType = set.TeraType;

        ParentLines = set.GetText(APILegality.ExportFormat == BattleTemplateDisplayStyle.Legacy ? BattleTemplateExportSettings.CommunityStandard : BattleTemplateExportSettings.Showdown);
        SanitizeMoves(set, Moves);
    }

    /// <summary>
    /// 使用 ShowdownSet 构造公开构造器，构造后会进行形态/招式/Tera 类型等的规范化处理，并根据无效行初始化 <see cref="Regen"/>。
    /// </summary>
    /// <param name="set">源 ShowdownSet。</param>
    /// <param name="gen">目标世代。</param>
    public RegenTemplate(ShowdownSet set, byte gen = Latest.Generation) : this(set, gen, set.Text)
    {
        this.SanitizeForm(gen);
        this.SanitizeBattleMoves();
        this.SanitizeTeraTypes();

        var shiny = Shiny ? Core.Shiny.Always : Core.Shiny.Never;
        if (set.InvalidLines.Count == 0)
        {
            Regen.Extra.ShinyType = shiny;
            return;
        }

        Regen = new RegenSet(set.InvalidLines, gen, shiny);
        Shiny = Regen.Extra.IsShiny;
        if (Ability == -1)
            Ability = RegenUtil.GetRegenAbility(set.Species, gen, Regen.Extra.Ability);
    }

    /// <summary>
    /// 使用 PKM 构造器；会基于 PKM 初始化模板并应用性别修正与再生成设置。
    /// </summary>
    /// <param name="pk">源 PKM 实例。</param>
    /// <param name="gen">目标世代。</param>
    public RegenTemplate(PKM pk, byte gen = Latest.Generation)
    {
        Species = pk.Species;
        Context = pk.Context;
        Nickname = pk.Nickname;
        Gender = pk.Gender < 2 ? pk.Gender : (byte)2;
        HeldItem = pk.HeldItem;
        Ability = pk.Ability;
        Level = pk.CurrentLevel == 50 && APILegality.ForceLevel100for50 ? (byte)100 : pk.CurrentLevel;
        Shiny = pk.IsShiny;
        Friendship = pk.CurrentFriendship;
        Nature = pk.StatAlignment;
        TeraType = MoveType.Any;
        DynamaxLevel = 10;
        Form = pk.Form;
        FormName = ShowdownParsing.GetStringFromForm(Form, BattleTemplateLocalization.Default.Strings, Species, Context);
        EVs = new int[6];
        IVs = new int[6];
        pk.GetEVs(EVs);
        pk.GetIVs(IVs);
        Moves = new ushort[4];
        pk.GetMoves(Moves);
        if (Moves.Contains((ushort)Move.HiddenPower))
            HiddenPowerType = (sbyte)HiddenPower.GetType(IVs, Context);
        else
            HiddenPowerType = -1;
        if (pk is PK8 g)
        {
            CanGigantamax = g.CanGigantamax;
            DynamaxLevel = g.DynamaxLevel;
        }
        if (pk is ITeraType t)
            TeraType = t.TeraType;
        if (pk is IHyperTrain h)
        {
            for (int i = 0; i < 6; i++)
            {
                if (h.IsHyperTrained(i))
                    IVs[i] = pk.MaxIV;
            }
        }

        this.SanitizeForm(gen);
        this.SanitizeBattleMoves();
        this.SanitizeTeraTypes();
        ParentPKM = pk;
        this.FixGender(pk.PersonalInfo);
        if (!pk.IsNicknamed)
            Nickname = string.Empty;

        Regen = new RegenSet(pk);
        Shiny = Regen.Extra.IsShiny;
    }

    /// <summary>
    /// 根据世代对 EV 值进行规范化（超出上限则截断）。
    /// </summary>
    /// <param name="evs">输入 EV 值切片。</param>
    /// <param name="gen">目标世代（用于决定每项 EV 的最大值）。</param>
    /// <returns>返回一个新的 EV 数组，已应用最大值限制。</returns>
    private static int[] SanitizeEVs(ReadOnlySpan<int> evs, byte gen)
    {
        var copy = evs.ToArray();
        int maxEV = gen >= 6 ? 252 : gen >= 3 ? 255 : 65535;
        for (int i = 0; i < evs.Length; i++)
        {
            if (copy[i] > maxEV)
                copy[i] = maxEV;
        }
        return copy;
    }

    /// <summary>
    /// 对招式进行简单的规范化：
    /// - 如果已指定首个招式（moves[0] != 0），则认为招式已具体指定而无需修改。
    /// - 对 Keldeo 根据形态设定缺省招式以避免形态不匹配的问题。
    /// </summary>
    /// <typeparam name="T">实现 <see cref="IBattleTemplate"/> 的模板类型。</typeparam>
    /// <param name="set">调用者模板实例（用于读取物种/形态）。</param>
    /// <param name="moves">招式 Span（可写）。</param>
    private static void SanitizeMoves<T>(T set, Span<ushort> moves) where T : IBattleTemplate
    {
        // Specified moveset, no need to sanitize
        if (moves[0] != 0)
            return;

        // Sanitize keldeo moves to avoid form mismatches
        if (set.Species == (ushort)Core.Species.Keldeo)
            moves[0] = set.Form == 0 ? (ushort)Move.AquaJet : (ushort)Move.SecretSword;
    }

    /// <summary>
    /// 生成并返回用于导出的再生成文本摘要。
    /// 该方法会合并父级 Showdown 文本（除招式行外）与再生成设置的文本，并在末尾附上招式段。
    /// </summary>
    /// <returns>按导出格式组织的多行文本。</returns>
    private string GetSummary()
    {
        var sb = new StringBuilder();
        var text = GetParentLines();
        var regen = Regen.GetSummary();
        bool hasRegen = !string.IsNullOrWhiteSpace(regen);

        // Add Showdown content except moves
        var split = text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        var group = split.Where(z => !IsIgnored(z, Regen)).GroupBy(z => z.StartsWith("- ")).ToArray();
        if (group.Length == 0)
            return sb.ToString();

        sb.AppendJoin(Environment.NewLine, group[0]).AppendLine(); // Not Moves

        // Add non-Showdown content
        if (hasRegen)
            sb.AppendLine(regen.Trim());

        // Add Moves
        if (group.Length > 1)
            sb.AppendJoin(Environment.NewLine, group[1]).AppendLine(); // Moves

        return sb.ToString();
    }

    private string GetParentLines()
    {
        if (ParentLines is not null)
            return ParentLines;
        if (ParentPKM is null)
            return string.Empty;

        var settings = APILegality.ExportFormat == BattleTemplateDisplayStyle.Legacy
            ? BattleTemplateExportSettings.CommunityStandard
            : BattleTemplateExportSettings.Showdown;
        return ParentLines = new ShowdownSet(ParentPKM).GetText(settings);
    }

    /// <summary>
    /// 判断给定的父级文本行是否应在摘要中被忽略（例如当 Regen 存在额外设置时忽略 Showdown 的 "Shiny: " 行）。
    /// </summary>
    /// <param name="s">输入的文本行切片。</param>
    /// <param name="regen">当前再生成设置。</param>
    /// <returns>如果该行应被忽略则返回 true，否则返回 false。</returns>
    private static bool IsIgnored(ReadOnlySpan<char> s, RegenSet regen)
    {
        return regen.HasExtraSettings && s.StartsWith("Shiny: ");
    }
}
