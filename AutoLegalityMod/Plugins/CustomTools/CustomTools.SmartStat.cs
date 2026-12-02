using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using PKHeX.Core;
using PKHeX.Core.AutoMod;

namespace AutoModPlugins;

public partial class CustomTools
{
    private void SetSmartEVsNatureBoxes(object? sender, EventArgs e)
    {
        var sav = SaveFileEditor.SAV;
        if (sav == null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }

        var confirmResult = WinFormsUtil.Prompt(MessageBoxButtons.YesNo,
            "是否为所有盒子中的宝可梦批量设置“智能努力值与性格”？\n\n" +
            "系统将根据每只宝可梦的种族值自动判断其定位：\n" +
            "1. 物理/特殊速攻手：分配攻击与速度，对应性格/薄荷\n" +
            "2. 空间队手：低速宝可梦将分配 HP 与攻击，设置 0 速度个体，-速度性格\n" +
            "3. 坦克/盾牌：分配 HP 与双防，对应性格/薄荷\n\n" +
            "注意：此操作会覆盖现有的努力值；支持薄荷时仅调整能力性格，其他属性仅在合法时修改。无法安全修改的个体会跳过。");

        if (confirmResult != DialogResult.Yes)
            return;

        var ivMode = MessageBox.Show(
            "是否额外尝试全图鉴推荐的六项 IV？\n\n" +
            "是：尝试推荐 IV（通常31，特攻手0攻击、空间队0速度），只在完整合法且保持来源时接受。\n" +
            "否：保持原有智能努力值与性格策略（默认）。\n取消：不执行。",
            "推荐IV选择", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (ivMode == DialogResult.Cancel)
            return;
        bool recommendIVs = ivMode == DialogResult.Yes;
        int? count = RunStagedCandidateBatch(sav, "智能努力值与性格", (source, _) => GetSmartStatCandidate(source, recommendIVs),
            importSettings: EntityImportSettings.None,
            mutationPolicy: recommendIVs ? BatchMutationPolicy.SmartStatsWithIVs : BatchMutationPolicy.SmartStats);
        if (count is null)
            return;

        if (count > 0)
        {
            SaveFileEditor.ReloadSlots();
            WinFormsUtil.Alert($"智能分配完成！已处理 {count} 只宝可梦。");
        }
    }

    private void RunSmogonCachePrefetch()
    {
        var sav = SaveFileEditor.SAV;
        if (sav is null)
        {
            WinFormsUtil.Alert("没有打开的存档文件！");
            return;
        }
        if (MessageBox.Show("根据当前盒子中的宝可梦，逐一下载尚未缓存或已过期的 Smogon 配置。\n" +
            "同种族、形态及游戏格式只处理一次，已有新鲜缓存直接复用。\n" +
            "可取消，已经下载的缓存会保留；不会修改任何存档数据。\n\n是否继续？",
            "Smogon 配置预下载", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        int network = 0, fresh = 0, stale = 0, unavailable = 0, failed = 0;
        var plan = ShowCandidateBatchProgress(sav, "Smogon 配置预下载", (snapshot, token, progress) =>
        {
            var visited = new HashSet<(Type Format, ushort Species, byte Form)>();
            return PrepareCandidateBatch(snapshot, (source, _) =>
            {
                token.ThrowIfCancellationRequested();
                if (!SupportsTraditionalEVs(source) || source.IsEgg ||
                    !visited.Add((source.GetType(), source.Species, source.Form)))
                    return null;
                try
                {
                    var info = new SmogonSetGenerator(source, cacheOnly: true);
                    if (info.PageSource != SmogonPageSource.FreshCache)
                    {
                        token.ThrowIfCancellationRequested();
                        info = new SmogonSetGenerator(source);
                    }
                    switch (info.PageSource)
                    {
                        case SmogonPageSource.Network:
                            network++;
                            break;
                        case SmogonPageSource.FreshCache:
                            fresh++;
                            break;
                        case SmogonPageSource.StaleCache:
                            stale++;
                            break;
                        default:
                            unavailable++;
                            break;
                    }
                }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or
                    System.Threading.Tasks.TaskCanceledException or System.IO.IOException)
                {
                    failed++;
                }
                // No candidate is returned and the plan is never committed.
                return null;
            }, token, progress);
        });
        WinFormsUtil.Alert((plan is null ? "预下载中止（已完成的缓存仍保留）" : "预下载完成") +
            $"\n联网更新：{network}\n新鲜缓存：{fresh}\n旧缓存回退：{stale}\n无可用配置：{unavailable}\n请求失败：{failed}");
    }

    private static readonly string[] SmogonFormatPreferences = ["全部可用格式", "OU", "UU", "RU", "NU", "PU", "Ubers", "VGC", "Doubles OU", "LC"];

    private static bool TrySelectSmogonFormat(out string? preference)
    {
        preference = null;
        using var dialog = new Form
        {
            Text = "选择对战格式", Width = 380, Height = 180,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false
        };
        var label = new Label { Left = 16, Top = 16, Width = 330, Text = "优先使用指定格式；无合法配置时回退本地推荐。" };
        var formats = new ComboBox { Left = 16, Top = 42, Width = 330, DropDownStyle = ComboBoxStyle.DropDownList };
        formats.Items.AddRange(SmogonFormatPreferences);
        formats.SelectedIndex = 0;
        var ok = new Button { Left = 174, Top = 82, Width = 80, Text = "确定", DialogResult = DialogResult.OK };
        var cancel = new Button { Left = 266, Top = 82, Width = 80, Text = "取消", DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange([label, formats, ok, cancel]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog() != DialogResult.OK)
            return false;
        preference = formats.SelectedIndex <= 0 ? null : SmogonFormatPreferences[formats.SelectedIndex];
        return true;
    }

    private void RunCachedSmogonBuildBatch()
    {
        if (!TrySelectSmogonFormat(out var preference))
            return;
        var choice = MessageBox.Show(
            "优先使用本地 Smogon 推荐配置；未缓存或无合法配置时，使用本地种族值推荐。不会发起网络请求。\n\n" +
            "是：同时尝试推荐招式（必须完整合法）。\n" +
            "否（默认）：只调整努力值与能力性格。\n取消：停止操作。\n原始 IV、PID、训练家、特性、道具及捕获来源保持不变。",
            "本地 Smogon 推荐配置", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (choice == DialogResult.Cancel)
            return;
        bool moves = choice == DialogResult.Yes;
        var profiles = new Dictionary<(Type Format, ushort Species, byte Form), ShowdownSet[]>();
        RunAttributeBatch("本地 Smogon 推荐配置", source =>
        {
            if (!SupportsTraditionalEVs(source) || source.IsEgg)
                return null;
            var key = (source.GetType(), source.Species, source.Form);
            if (!profiles.TryGetValue(key, out var sets))
            {
                var info = new SmogonSetGenerator(source, cacheOnly: true);
                sets = info.SelectSets(preference).ToArray();
                profiles.Add(key, sets);
            }
            return GetCachedSmogonBuildCandidate(source, sets, moves);
        }, moves ? BatchMutationPolicy.CachedBuildWithMoves : BatchMutationPolicy.CachedBuild);
    }

    internal static PKM? GetCachedSmogonBuildCandidate(PKM source, IEnumerable<ShowdownSet> sets, bool includeMoves)
    {
        if (!SupportsTraditionalEVs(source) || source.IsEgg)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid)
            return null;
        foreach (var set in sets)
        {
            if (set.Species != source.Species || set.Form != source.Form || set.InvalidLines.Count != 0 ||
                (set.Ability >= 0 && set.Ability != source.Ability))
                continue;
            var candidate = TryBuild(set.EVs, set.Nature, includeMoves ? set.Moves : null, out bool accepted);
            if (accepted)
                return candidate;
        }
        // Offline fallback intentionally does not use the legacy smart-stat
        // routine, which can also adjust IVs. This mode promises to keep IVs.
        var profile = LivingDexRecommendedBuild.GetProfile(source);
        Span<int> evs = stackalloc int[6];
        profile.CopyEVs(evs);
        return TryBuild(evs, source.Format < 5 ? source.Nature : profile.Nature, null, out _);

        PKM? TryBuild(ReadOnlySpan<int> requestedEVs, Nature nature, ushort[]? moves, out bool accepted)
        {
            accepted = false;
            if (requestedEVs.Length != 6 || (uint)nature >= 25)
                return null;
            int total = 0;
            foreach (int ev in requestedEVs)
            {
                if ((uint)ev > (source.Format < 6 ? 255u : 252u))
                    return null;
                total += ev;
            }
            if (total > 510)
                return null;
            var candidate = source.Clone();
            candidate.SetEVs(requestedEVs);
            if (candidate.Format >= 8)
                candidate.StatAlignment = nature;
            else if (candidate.Format >= 5)
                candidate.Nature = nature;
            else if (candidate.Nature != nature)
                return null;
            if (moves is not null)
            {
                if (moves.Length != 4 || moves[0] == 0)
                    return null;
                candidate.SetMoves(moves, false);
            }
            candidate.ResetPartyStats();
            candidate.RefreshChecksum();
            if (candidate.PID != source.PID || candidate.EncryptionConstant != source.EncryptionConstant ||
                candidate.ID32 != source.ID32 || candidate.IsShiny != source.IsShiny ||
                candidate.Form != source.Form || candidate.Gender != source.Gender ||
                candidate.Ability != source.Ability || candidate.HeldItem != source.HeldItem ||
                candidate.CurrentLevel != source.CurrentLevel || candidate.MetLevel != source.MetLevel ||
                !HasSameIVs(source, candidate))
                return null;
            var final = new LegalityAnalysis(candidate);
            accepted = final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal);
            return accepted && !candidate.Data.SequenceEqual(source.Data) ? candidate : null;
        }
    }

    internal static void ApplySmartEVsNature(PKM pk)
    {
        var archetype = GetArchetype(pk);
        ApplyArchetype(pk, archetype);
        pk.Heal();
    }

    internal static Archetype GetArchetype(PKM pk) => LivingDexRecommendedBuild.GetProfile(pk).Nature switch
    {
        Nature.Jolly => Archetype.PhysicalSweeper,
        Nature.Timid => Archetype.SpecialSweeper,
        Nature.Brave => Archetype.TrickRoomPhysical,
        Nature.Quiet => Archetype.TrickRoomSpecial,
        Nature.Impish => Archetype.PhysicalTank,
        Nature.Careful => Archetype.SpecialTank,
        Nature.Hasty => Archetype.MixedSweeper,
        _ => Archetype.Balanced
    };

    // Traditional EV formats only. GB stat experience, Let's Go AVs and
    // Legends effort-level formats have different rules.
    private static bool SupportsTraditionalEVs(PKM pk) =>
        pk is PK3 or PK4 or PK5 or PK6 or PK7 or PK8 or PB8 or PK9;

    internal static PKM? GetSmartStatCandidate(PKM source, bool recommendIVs = false)
    {
        if (!SupportsTraditionalEVs(source) || source.IsEgg)
            return null;
        var original = new LegalityAnalysis(source);
        if (!original.Valid)
            return null;

        var candidate = source.Clone();
        Span<int> evs = stackalloc int[6];
        var profile = LivingDexRecommendedBuild.GetProfile(source);
        profile.CopyEVs(evs);
        var nature = profile.Nature;
        bool trickRoom = nature is Nature.Brave or Nature.Quiet;
        candidate.SetEVs(evs);
        candidate.RefreshChecksum();
        if (!new LegalityAnalysis(candidate).Valid)
            return null;

        if (trickRoom && candidate.IV_SPE != 0)
        {
            int originalSpeed = candidate.IV_SPE;
            candidate.IV_SPE = 0;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.IV_SPE = originalSpeed;
        }
        // Never alter an original modern nature just to change stat bonuses.
        // Gen3/4 PID-derived nature must not be rewritten.
        if (candidate.Format >= 8)
        {
            var previous = candidate.StatAlignment;
            candidate.StatAlignment = nature;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.StatAlignment = previous;
        }
        else if (candidate.Format >= 5)
        {
            var previous = candidate.Nature;
            candidate.Nature = nature;
            candidate.RefreshChecksum();
            if (!new LegalityAnalysis(candidate).Valid)
                candidate.Nature = previous;
        }
        candidate.RefreshChecksum();
        if (recommendIVs && source.Generation == source.Format && !source.FatefulEncounter &&
            original.EncounterOriginal is not IFixedTrainer { IsFixedTrainer: true })
        {
            var ivCandidate = candidate.Clone();
            Span<int> ivs = stackalloc int[6];
            profile.CopyIVs(ivs);
            ivCandidate.SetIVs(ivs);
            ivCandidate.RefreshChecksum();
            var ivAnalysis = new LegalityAnalysis(ivCandidate);
            if (ivAnalysis.Valid && Equals(ivAnalysis.EncounterOriginal, original.EncounterOriginal) &&
                ivCandidate.PID == source.PID && ivCandidate.EncryptionConstant == source.EncryptionConstant &&
                ivCandidate.IsShiny == source.IsShiny && ivCandidate.ID32 == source.ID32 &&
                ivCandidate.IV_HP == ivs[0] && ivCandidate.IV_ATK == ivs[1] &&
                ivCandidate.IV_DEF == ivs[2] && ivCandidate.IV_SPE == ivs[3] &&
                ivCandidate.IV_SPA == ivs[4] && ivCandidate.IV_SPD == ivs[5])
                candidate = ivCandidate;
        }
        if (candidate.Data.SequenceEqual(source.Data))
            return null;
        candidate.ResetPartyStats();
        candidate.RefreshChecksum();
        var final = new LegalityAnalysis(candidate);
        return final.Valid && Equals(final.EncounterOriginal, original.EncounterOriginal) &&
            candidate.PID == source.PID && candidate.EncryptionConstant == source.EncryptionConstant &&
            candidate.ID32 == source.ID32 && candidate.IsShiny == source.IsShiny &&
            candidate.Form == source.Form && candidate.Gender == source.Gender &&
            candidate.Ability == source.Ability ? candidate : null;
    }

    internal static void ApplyArchetype(PKM pk, Archetype type)
    {
        if (!SupportsTraditionalEVs(pk))
            return;
        Span<int> evs = stackalloc int[6];
        var (targetNature, isTrickRoom) = GetArchetypeBuild(type, evs);
        pk.SetEVs(evs);
        if (isTrickRoom)
        {
            int original = pk.IV_SPE;
            pk.IV_SPE = 0;
            pk.RefreshChecksum();
            if (!new LegalityAnalysis(pk).Valid)
                pk.IV_SPE = original;
        }
        if (pk.Format >= 8)
            pk.StatAlignment = targetNature;
        else if (pk.Format >= 5)
        {
            var original = pk.Nature;
            pk.Nature = targetNature;
            pk.RefreshChecksum();
            if (!new LegalityAnalysis(pk).Valid)
                pk.Nature = original;
        }
        pk.RefreshChecksum();
    }

    private static (Nature Nature, bool TrickRoom) GetArchetypeBuild(Archetype type, Span<int> evs)
    {
        var profile = type switch
        {
            Archetype.PhysicalSweeper => LivingDexRecommendedBuild.Profile.PhysicalSweeper,
            Archetype.SpecialSweeper => LivingDexRecommendedBuild.Profile.SpecialSweeper,
            Archetype.TrickRoomPhysical => LivingDexRecommendedBuild.Profile.TrickRoomPhysical,
            Archetype.TrickRoomSpecial => LivingDexRecommendedBuild.Profile.TrickRoomSpecial,
            Archetype.PhysicalTank => LivingDexRecommendedBuild.Profile.PhysicalTank,
            Archetype.SpecialTank => LivingDexRecommendedBuild.Profile.SpecialTank,
            Archetype.MixedSweeper => LivingDexRecommendedBuild.Profile.MixedSweeper,
            _ => LivingDexRecommendedBuild.Profile.Balanced,
        };
        profile.CopyEVs(evs);
        return (profile.Nature, profile.Nature is Nature.Brave or Nature.Quiet);
    }

    public enum Archetype
    {
        PhysicalSweeper,
        SpecialSweeper,
        PhysicalTank,
        SpecialTank,
        TrickRoomPhysical,
        TrickRoomSpecial,
        MixedSweeper,
        Balanced
    }
}
