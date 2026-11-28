using System;
using System.Linq;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// Modifications for a <see cref="PKM"/> based on a <see cref="IBattleTemplate"/>
/// 基于 <see cref="IBattleTemplate"/> 对 <see cref="PKM"/> 进行显示/合规性相关的修改工具集合。
/// 包含性别、性格、特性、种族/等级、招式、EV/道具等的应用与修正逻辑，用于在再生成/导入时调整 PKM 属性以匹配模板与遭遇约束。
/// </summary>
public static class ShowdownEdits
{
    /// <summary>
    /// Quick Gender Toggle
    /// </summary>
    /// <param name="pk">PKM whose gender needs to be toggled</param>
    /// <param name="set">Showdown Set for Gender reference</param>

    /// <summary>
    /// 快速修正性别字段：按照模板应用指定性别并执行合规性检测，
    /// 若存在 PID 与性别不匹配的合规性问题则尝试切换性别；若仍非法则设置为合理默认性别。
    /// </summary>
    /// <param name="pk">需要被修改的 <see cref="PKM"/> 实例。</param>
    /// <param name="set">用于参考的战斗模板（<see cref="IBattleTemplate"/>）。</param>
    public static void FixGender(this PKM pk, IBattleTemplate set)
    {
        pk.ApplySetGender(set);
        var la = new LegalityAnalysis(pk);
        if (la.Valid)
            return;

        var genderMismatch = la.Results.Any(z => z.Result == LegalityCheckResultCode.PIDGenderMismatch);
        if (genderMismatch)
            pk.Gender = pk.Gender == 0 ? (byte)1 : (byte)0;

        if (pk.Gender is not 0 and not 1)
            pk.Gender = pk.GetSaneGender();
    }

    /// <summary>
    /// Sets the nature of the given <see cref="PKM"/> based on the provided <see cref="IBattleTemplate"/> and <see cref="IEncounterTemplate"/>.
    /// Handles special cases for Toxtricity, neutral natures, and legality checks for generations other than 3 or 4.
    /// </summary>
    /// <param name="pk">The <see cref="PKM"/> to modify.</param>
    /// <param name="set">The <see cref="IBattleTemplate"/> containing the desired nature information.</param>
    /// <param name="enc">The <see cref="IEncounterTemplate"/> providing encounter details for legality checks.</param>

    /// <summary>
    /// 根据模板与遭遇信息设置性格（Nature）。
    /// 处理 Toxtricity 的特殊形态需求、中性性格的限制，以及对非第 3/4 世代的合规性回滚检测。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">包含期望性格信息的 <see cref="IBattleTemplate"/>。</param>
    /// <param name="enc">用于合规性检测的遭遇模板 <see cref="IEncounterTemplate"/>。</param>
    public static void SetNature(PKM pk, IBattleTemplate set, IEncounterTemplate enc)
    {
        if (pk.Nature == set.Nature || set.Nature == Nature.Random)
            return;

        bool allowMintAdjusted = APILegality.AllowsMintAdjustedNature(pk);
        if (enc.Generation <= 2 && pk.Format >= 7)
        {
            if (pk.MetLevel == 2)
            {
                if (!IsValidNatureMetLevel2(pk, set.Nature) && pk.CurrentLevel != 2)
                    pk.MetLevel = 3;
            }
        }
        var val = set.Nature <= Nature.Quirky ? set.Nature : Nature.Hardy;
        if (pk.Species == (ushort)Species.Toxtricity)
        {
            if (allowMintAdjusted)
                pk.StatAlignment = val;

            if (pk.Form == ToxtricityUtil.GetAmpLowKeyResult(val))
                pk.Nature = val; // StatAlignment already set

            if (pk.Format >= 8 && pk.StatAlignment != pk.Nature && pk.StatAlignment != Nature.Serious && (pk.StatAlignment > Nature.Quirky || (int)pk.StatAlignment % 6 == 0)) // Only Serious Mint for Neutral Natures
                pk.StatAlignment = Nature.Serious;

            return;
        }
        if (enc is IEncounter9a || enc is WA9)
        {
            if (allowMintAdjusted)
            {
                pk.StatAlignment = val;
                if (pk.StatAlignment is 0 or Nature.Docile or Nature.Bashful or >= Nature.Quirky) // Only Serious Mint for Neutral Natures
                    pk.StatAlignment = Nature.Serious;
            }
            return;
        }

        if (enc.Generation is not (3 or 4))
        {
            var orig = pk.Nature;
            if (!allowMintAdjusted && pk.Format >= 8)
            {
                var origStatAlignment = pk.StatAlignment;
                if (orig == val)
                {
                    pk.StatAlignment = val;
                    return;
                }

                var la = new LegalityAnalysis(pk);
                pk.Nature = val;
                pk.StatAlignment = val;
                var la2 = new LegalityAnalysis(pk);
                var enc1 = la.EncounterMatch;
                var enc2 = la2.EncounterMatch;
                if (enc is not IEncounterEgg && ((!ReferenceEquals(enc1, enc2) && enc1 is not IEncounterEgg) || la2.Results.Any(z => z.Identifier is CheckIdentifier.Nature or CheckIdentifier.Encounter && !z.Valid)))
                {
                    pk.Nature = orig;
                    pk.StatAlignment = origStatAlignment;
                }
            }
            else
            {
                pk.SetNature(val);
                if (orig == val)
                    return;

                var la = new LegalityAnalysis(pk);
                pk.Nature = val;
                var la2 = new LegalityAnalysis(pk);
                var enc1 = la.EncounterMatch;
                var enc2 = la2.EncounterMatch;
                if (enc is not IEncounterEgg && ((!ReferenceEquals(enc1, enc2) && enc1 is not IEncounterEgg) || la2.Results.Any(z => z.Identifier is CheckIdentifier.Nature or CheckIdentifier.Encounter && !z.Valid)))
                    pk.Nature = orig;
            }
        }
        else
        {
            pk.SetNature(val);
            if (!allowMintAdjusted && pk.Format >= 8)
                pk.StatAlignment = pk.Nature;
        }

        if (pk.Format >= 8 && pk.StatAlignment != pk.Nature && pk.StatAlignment is 0 or Nature.Docile or Nature.Bashful or >= Nature.Quirky) // Only Serious Mint for Neutral Natures
            pk.StatAlignment = Nature.Serious;
    }

    private static bool IsValidNatureMetLevel2(PKM pk, Nature nature)
    {
        if (pk.CurrentLevel <= 2)
            return true;

        var growth = pk.PersonalInfo.EXPGrowth;
        var table = Experience.GetTable(growth);
        var minExpLevel2 = table[1];
        var maxExp = pk.CurrentLevel >= Experience.MaxLevel ? table[^1] : table[pk.CurrentLevel] - 1;
        return IsNaturePossibleInRange(minExpLevel2, maxExp, nature);
    }

    private static bool IsNaturePossibleInRange(uint minExp, uint maxExp, Nature nature)
    {
        if (maxExp < minExp)
            return false;

        var range = maxExp - minExp;
        if (range >= 24)
            return true;

        var target = (uint)nature % 25;
        var start = minExp % 25;
        var offset = (target + 25 - start) % 25;
        return minExp + offset <= maxExp;
    }

    /// <summary>
    /// Sets the ability of the given <see cref="PKM"/> based on the provided <see cref="IBattleTemplate"/> and <see cref="AbilityPermission"/> preference.
    /// Handles hidden abilities, ability number selection, and special cases for transferred Pokémon.
    /// </summary>
    /// <param name="pk">The <see cref="PKM"/> to modify.</param>
    /// <param name="set">The <see cref="IBattleTemplate"/> containing the desired ability information.</param>
    /// <param name="preference">The <see cref="AbilityPermission"/> indicating the preferred ability slot.</param>

    /// <summary>
    /// 根据模板与偏好设置调整特性（Ability）。
    /// 处理隐藏特性、特性序号选择，以及转移/世代相关的特例逻辑以尽量匹配模板特性需求。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">包含期望特性信息的 <see cref="IBattleTemplate"/>。</param>
    /// <param name="preference">偏好特性选择（<see cref="AbilityPermission"/> 枚举）。</param>
    public static void SetAbility(PKM pk, IBattleTemplate set, AbilityPermission preference)
    {
        if (pk.ZA)
            return;
        if (pk.Ability != set.Ability)
            pk.RefreshAbility(pk is PK5 { HiddenAbility: true } ? 2 : pk.AbilityNumber >> 1);
        if (pk.Ability != set.Ability && pk.Context >= EntityContext.Gen6 && set.Ability != -1)
            pk.RefreshAbility(pk is PK5 { HiddenAbility: true } ? 2 : pk.PersonalInfo.GetIndexOfAbility(set.Ability));
        if (preference <= 0)
            return;

        var pi = pk.PersonalInfo;
        var pref = preference.GetSingleValue();
        // Set unspecified abilities
        if (set.Ability == -1)
        {
            pk.RefreshAbility(pref);
            if (pk is PK5 pk5 && preference == AbilityPermission.OnlyHidden)
                pk5.HiddenAbility = true;
        }
        // Set preferred ability number if applicable
        if (pref == 2 && pi is IPersonalAbility12H h && h.AbilityH == set.Ability)
            pk.AbilityNumber = (int)preference;
        // 3/4/5 transferred to 6+ will have ability 1 if both abilitynum 1 and 2 are the same. Capsule cant convert 1 -> 2 if the abilities arnt unique
        if (pk is { Format: >= 6, Generation: 3 or 4 or 5, AbilityNumber: not 4 } && pi is IPersonalAbility12 a && a.Ability1 == a.Ability2)
            pk.AbilityNumber = 1;
        if (pk is G3PKM && pi is IPersonalAbility12 b && b.Ability1 == b.Ability2)
            pk.AbilityNumber = 1;
    }

    /// <summary>
    /// Set Species and Level with nickname (Helps with PreEvos)
    /// </summary>
    /// <param name="pk">PKM to modify</param>
    /// <param name="set">Set to use as reference</param>
    /// <param name="form">Form to apply</param>
    /// <param name="enc">Encounter detail</param>
    /// <param name="lang">Language to apply</param>


    /// <summary>
    /// 设置物种、形态与等级并处理昵称与语言等相关字段（有助于处理进化/前置进化场景）。
    /// 包括对形态道具、Toxtricity 性格约束、能力、初始经验以及昵称本地化与过滤的处理。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">参考的战斗模板（<see cref="IBattleTemplate"/>）。</param>
    /// <param name="form">要应用的形态索引。</param>
    /// <param name="enc">用于参考的遭遇模板（<see cref="IEncounterTemplate"/>）。</param>
    /// <param name="lang">可选的语言设置；null 表示使用当前语言。</param>
    public static void SetSpeciesLevel(this PKM pk, IBattleTemplate set, byte form, IEncounterTemplate enc, LanguageID? lang)
    {
        var currentlang = (LanguageID)pk.Language;
        pk.ApplySetGender(set);
        pk.SetRecordFlags(set.Moves); // Set record flags before evolution (TODO: what if middle evolution has exclusive record moves??)

        var evolutionRequired = enc.Species != set.Species;
        var formchange = form != pk.Form;
        var UnownFormSet = pk.Species == (ushort)Species.Unown && enc.Generation is 3 or 4;
        if (evolutionRequired)
            pk.Species = set.Species;

        if (formchange && !UnownFormSet)
            pk.Form = form;
        if (enc.Version is GameVersion.BD or GameVersion.SP && pk.Species == (ushort)Species.Unown)
            pk.MetLocation = GetBDSPUnownMetLocation(form);
        if ((evolutionRequired || formchange) && pk is IScaledSizeValue sv)
        {
            sv.HeightAbsolute = sv.CalcHeightAbsolute;
            sv.WeightAbsolute = sv.CalcWeightAbsolute;
        }

        // Don't allow invalid Toxtricity nature, set random Nature first and then StatAlignment later
        if (pk.Species == (int)Species.Toxtricity)
        {
            while (true)
            {
                var result = ToxtricityUtil.GetAmpLowKeyResult(pk.Nature);
                if (result == pk.Form)
                    break;

                pk.Nature = (Nature)Util.Rand.Next(25);
            }
        }

        pk.SetSuggestedFormArgument(pk.Species, pk.Form, pk.Context, new LegalityAnalysis(pk).Info.EvoChainsAllGens, enc.Species);
        if (evolutionRequired || formchange || (pk.Ability != set.Ability && set.Ability != -1))
        {
            var abilitypref = (AbilityPermission)pk.PersonalInfo.GetIndexOfAbility(set.Ability);
            SetAbility(pk, set, abilitypref);
        }
        if (pk.CurrentLevel != set.Level)
            pk.CurrentLevel = set.Level;

        if (pk.MetLevel > pk.CurrentLevel)
            pk.MetLevel = pk.CurrentLevel;

        if (set.Level != 100 && set.Level == enc.LevelMin && pk.Format is 3 or 4)
            pk.EXP = Experience.GetEXP((byte)(enc.LevelMin + 1), PersonalTable.HGSS[enc.Species].EXPGrowth) - 1;

        var finallang = lang ?? currentlang;
        if (finallang == LanguageID.None)
            finallang = LanguageID.English;

        pk.Language = (int)finallang;

        // check if nickname even needs to be updated
        if (set.Nickname.Length == 0 && finallang == currentlang && !evolutionRequired)
            return;

        if (enc is IFixedTrainer { IsFixedTrainer: true })
        {
            if (enc is EncounterTrade1 && pk.Context >= EntityContext.Gen7)
            {
                pk.OriginalTrainerName = (LanguageID)pk.Language switch
                {
                    LanguageID.Japanese => "トレーナー",
                    LanguageID.French => "Dresseur",
                    LanguageID.Italian => "Allenatore",
                    LanguageID.Spanish => "Entrenador",
                    _ => "Trainer",
                };
            }
        }
        // don't bother checking EncounterTrade nicknames for length validity
        if (enc is IFixedNickname { IsFixedNickname: true } et)
        {
            // Nickname matches the requested nickname already
            if (pk.Nickname == set.Nickname)
                return;
            // This should be illegal except Meister Magikarp in BD/SP, however trust the user and set corresponding OT
            var nick = et.GetNickname(pk.Language);
            if (!string.IsNullOrWhiteSpace(nick))
            {
                pk.Nickname = nick;
                return;
            }
        }

        var gen = enc.Generation;
        var maxlen = Legal.GetMaxLengthNickname(gen, finallang);
        var newnick = RegenUtil.MutateNickname(set.Nickname, finallang, pk.Version);
        if (pk.Format < 3 && newnick.Length == 0)
            newnick = SpeciesName.GetSpeciesName(pk.Species, (int)finallang);
        var nickname = newnick.Length > maxlen ? newnick[..maxlen] : newnick;
        if (!WordFilter.IsFiltered(nickname, pk.Context, out _, out _) && newnick != SpeciesName.GetSpeciesName(pk.Species, (int)finallang))
            pk.SetNickname(nickname);
        else
            pk.ClearNickname();
    }

    /// <summary>
    /// Applies specified gender (if it exists. Else choose specied gender)
    /// </summary>
    /// <param name="pk">PKM to modify</param>
    /// <param name="set">Template to grab the set gender</param>


    /// <summary>
    /// 应用模板中指定的性别（如存在），否则选择合理默认性别。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">用于读取期望性别的 <see cref="IBattleTemplate"/>。</param>
    private static void ApplySetGender(this PKM pk, IBattleTemplate set)
    {
        pk.Gender = set.Gender ?? pk.GetSaneGender();
    }

    /// <summary>
    /// Function to check if there is any PID Gender Mismatch
    /// </summary>
    /// <param name="pkm">PKM to modify</param>
    /// <param name="enc">Base encounter</param>
    /// <returns>boolean indicating if the gender is valid</returns>


    /// <summary>
    /// 验证当前 PKM 的性别是否有效（包含 PID 校验及与遭遇的双性->固定性别进化兼容性检查）。
    /// </summary>
    /// <param name="pkm">要检查的 <see cref="PKM"/>。</param>
    /// <param name="enc">遭遇模板，用于确定原始物种性别等（<see cref="IEncounterTemplate"/>）。</param>
    /// <returns>若性别与 PID/遭遇约束兼容则返回 true，否则 false。</returns>
    public static bool IsValidGenderPID(this PKM pkm, IEncounterTemplate enc)
    {
        bool genderValid = pkm.IsGenderValid();
        if (!genderValid)
            return IsValidGenderMismatch(pkm);

        // check for mixed->fixed gender incompatibility by checking the gender of the original species
        return !SpeciesCategory.IsFixedGenderFromDual(pkm.Species) || IsValidFixedGenderFromBiGender(pkm, enc.Species);
    }

    /// <summary>
    /// Helper function to check if bigender => fixed gender evolution is valid
    /// </summary>
    /// <param name="pkm">pkm to modify</param>
    /// <param name="original">original species (encounter)</param>
    /// <returns>boolean indicating validaity</returns>

    /// <summary>
    /// 辅助函数：检查从双性（bigender）进化到固定性别是否与原始遭遇种类匹配。
    /// </summary>
    /// <param name="pkm">要检查的 <see cref="PKM"/>。</param>
    /// <param name="original">原始遭遇物种编号。</param>
    /// <returns>若进化后性别与原始遭遇可能的性别一致则返回 true，否则 false。</returns>
    private static bool IsValidFixedGenderFromBiGender(PKM pkm, ushort original)
    {
        var current = pkm.Gender;
        if (current == 2) // Shedinja, genderless
            return true;

        var gender = EntityGender.GetFromPID(original, pkm.EncryptionConstant);
        return gender == current;
    }

    /// <summary>
    /// Check if a gender mismatch is a valid possibility
    /// </summary>
    /// <param name="pkm">PKM to modify</param>
    /// <returns>boolean indicating validity</returns>


    /// <summary>
    /// 检查是否存在 PID 与性别不匹配的特殊合法性情况（例如 Shedinja、Azurill 的某些传送/版本约束）。
    /// </summary>
    /// <param name="pkm">要检查的 <see cref="PKM"/>。</param>
    /// <returns>若满足特例条件认为性别有效则返回 true，否则 false。</returns>
    private static bool IsValidGenderMismatch(PKM pkm) => pkm.Species switch
    {
        // Shedinja evolution gender glitch, should match original Gender
        (int)Species.Shedinja when pkm.Format == 4 => pkm.Gender == EntityGender.GetFromPIDAndRatio(pkm.EncryptionConstant, 0x7F), // 50M-50F
        // Evolved from Azurill after transferring to keep gender
        (int)Species.Marill or (int)Species.Azumarill when pkm.Format >= 6 => pkm.Gender == 1 && (pkm.EncryptionConstant & 0xFF) > 0x3F,
        _ => false,
    };

    /// <summary>
    /// Set Moves for a specific PKM. These should not affect legality after being vetted by GeneratePKMs
    /// </summary>
    /// <param name="pk">PKM to modify</param>
    /// <param name="set">Showdown Set to refer</param>
    /// <param name="enc">Encounter to reference</param>

    /// <summary>
    /// 为指定的 PKM 设置招式（Moves），同时在必要时基于合规性建议替换无效招式或设置重学招式。
    /// 适用于 ALM 流程，确保招式在生成后通过合规性检测。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">参考的战斗模板（<see cref="IBattleTemplate"/>）。</param>
    /// <param name="enc">遭遇模板（<see cref="IEncounterTemplate"/>），用于重学招式的建议。</param>
    public static void SetALMMoves(this PKM pk, IBattleTemplate set, IEncounterTemplate enc)
    {
        // If no moves are requested, just keep the encounter moves
        if (set.Moves[0] != 0)
            pk.SetMoves(set.Moves, Legal.IsPPUpAvailable(pk));

        var la = new LegalityAnalysis(pk);
        
        //         if (enc is IEncounter9a or WA9 && set.Moves.Count(z=>z != 0) < 4)
        if (set.Moves.Count(z => z != 0) < 4)
        {
            Span<ushort> suggmoves = stackalloc ushort[4];
            la.GetSuggestedCurrentMoves(suggmoves);
            ushort[] movesArr = [.. set.Moves];
            int srcIndex = 0;
            for (int i = 0; i < movesArr.Length; i++)
            {
                if (movesArr[i] == 0)
                {
                    // Skip any source values already in target
                    while (srcIndex < suggmoves.Length && movesArr.Contains(suggmoves[srcIndex]))
                        srcIndex++;

                    if (srcIndex < suggmoves.Length)
                        movesArr[i] = suggmoves[srcIndex];
                }
            }
            pk.SetMoves(movesArr, Legal.IsPPUpAvailable(pk));

        }
        la = new LegalityAnalysis(pk);
        if (set.Moves[0] != 0 && la.Info.Moves.Any(z => z.Judgement == Severity.Invalid))
        {
            for (int i = 0; i < la.Info.Moves.Length; i++)
            {
                if (set.Moves[i] == 0 && la.Info.Moves[i].Judgement == Severity.Invalid)
                    pk.SetMove(i, 0);
            }
            pk.FixMoves();
            la = new LegalityAnalysis(pk);
        }

        // Remove invalid encounter moves (eg. Kyurem Encounter -> Requested Kyurem black)
        if (set.Moves[0] == 0 && la.Info.Moves.Any(z => z.Judgement == Severity.Invalid))
        {
            Span<ushort> moves = stackalloc ushort[4];
            la.GetSuggestedCurrentMoves(moves);
            pk.SetMoves(moves, pk is not PA8 and not PA9);

            var suggestedAnalysis = new LegalityAnalysis(pk);
            if (suggestedAnalysis.Info.Moves.Any(z => z.Judgement == Severity.Invalid))
            {
                suggestedAnalysis.GetSuggestedCurrentMoves(moves, MoveSourceType.Encounter);
                pk.SetMoves(moves, pk is not PA8 and not PA9);

                suggestedAnalysis = new LegalityAnalysis(pk);
                for (int i = 0; i < suggestedAnalysis.Info.Moves.Length; i++)
                {
                    if (suggestedAnalysis.Info.Moves[i].Judgement == Severity.Invalid)
                        pk.SetMove(i, 0);
                }
            }
            pk.FixMoves();
        }

        if (la.Parsed && !pk.FatefulEncounter)
        {
            // For dexnav. Certain encounters come with "random" relearn moves, and our requested moves might require one of them.
            Span<ushort> moves = stackalloc ushort[4];
            la.GetSuggestedRelearnMoves(moves, enc);
            pk.ClearRelearnMoves();
            pk.SetRelearnMoves(moves);
        }
        la = new LegalityAnalysis(pk);
        if (la.Info.Relearn.Any(z => z.Judgement == Severity.Invalid))
            pk.ClearRelearnMoves();

    }

    /// <summary>
    /// 为繁殖/蛋招式场景设置招式：合并请求招式并保留电击招式（Volt Tackle）在 Pichu 的特殊逻辑，
    /// 并基于合规性建议处理遇到的无效招式与重学招式。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">参考的战斗模板（<see cref="IBattleTemplate"/>）。</param>
    /// <param name="enc">遭遇模板（<see cref="IEncounterTemplate"/>），用于重学招式的建议。</param>
    public static void SetEggMoves(this PKM pk, IBattleTemplate set, IEncounterTemplate enc)
    {
        var moverequests = set.Moves.Where(z => !pk.Moves.Contains(z) && z != 0).ToList();
        var moves = pk.Moves.Where(z => z != 0).ToList();
        var voltTackle = moverequests.Contains((ushort)Move.VoltTackle) && pk.Species == (ushort)Species.Pichu;
        moverequests.Remove((ushort)Move.VoltTackle);
        for (int i = 0; i < moverequests.Count; i++)
        {
            if (moves.Count == 4)
                moves.RemoveAt(0);
            moves.Add(moverequests[i]);
        }
        if (voltTackle)
        {
            if (moves.Count == 4)
                moves.RemoveAt(0);
            moves.Add((ushort)Move.VoltTackle);
        }
        if (moves.Count != 0)
            pk.SetMoves(moves.ToArray(), false);

        var la = new LegalityAnalysis(pk);
        // Remove invalid encounter moves (eg. Kyurem Encounter -> Requested Kyurem black)
        if (set.Moves[0] == 0 && la.Info.Moves.Any(z => z.Judgement == Severity.Invalid))
        {
            Span<ushort> Moves = stackalloc ushort[4];
            la.GetSuggestedCurrentMoves(Moves);
            pk.SetMoves(Moves, pk is not PA8);
            pk.FixMoves();
        }

        if (la.Parsed && !pk.FatefulEncounter)
        {
            // For dexnav. Certain encounters come with "random" relearn moves, and our requested moves might require one of them.
            Span<ushort> Moves = stackalloc ushort[4];
            la.GetSuggestedRelearnMoves(Moves, enc);
            pk.ClearRelearnMoves();
            pk.SetRelearnMoves(Moves);
        }
        la = new LegalityAnalysis(pk);
        if (la.Info.Relearn.Any(z => z.Judgement == Severity.Invalid))
            pk.ClearRelearnMoves();
    }
    /// <summary>
    /// Set EVs and Items for a specific PKM. These should not affect legality after being vetted by GeneratePKMs
    /// </summary>
    /// <param name="pk">PKM to modify</param>
    /// <param name="set">Showdown Set to refer</param>
    /// <param name="enc">Encounter to reference</param>

    /// <summary>
    /// 为指定 PKM 应用 EV 值与觉醒类数值。
    /// 对于觉醒（Awakened）类型的 PKM 使用专门的设置函数；对于 GB（第1/2 代）格式在未指定 EV 时应用最大 EV。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">参考的战斗模板（<see cref="IBattleTemplate"/>）。</param>
    public static void SetEV(this PKM pk, IBattleTemplate set)
    {
        if (pk is IAwakened)
        {
            pk.SetAwakenedValues(set);
            return;
        }
        // In Generation 1/2 Format sets, when EVs are not specified at all, it implies maximum EVs instead!
        // Under this scenario, just apply maximum EVs (65535).
        if (pk is GBPKM gb && set.EVs.All(z => z == 0))
        {
            gb.MaxEVs();
            return;
        }
        if (set.IsChampions)
            pk.SetEVsChampions(set.EVs);
        else
            pk.SetEVs(set.EVs);
    }
    /// <summary>
    /// Convert Champions EVs to regular EVs and set them for the PKM. Champions EVs are on a different scale, so they need to be converted before being applied.
    /// </summary>
    /// <param name="pk"></param>
    /// <param name="evs"></param>
    public static void SetEVsChampions(this PKM pk, ReadOnlySpan<int> evs)
    {
        Span<int> final = stackalloc int[6];
        EffortValues.ConvertFromChampions(evs, final);
        pk.SetEVs(final);
    }
    /// <summary>
    /// Set encounter trade IVs for a specific encounter trade
    /// </summary>
    /// <param name="pk">Pokemon to modify</param>

    /// <summary>
    /// 为特定遭遇交易设置 IV：保证至少若干完美 IV（minFlawless）。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    public static void SetEncounterTradeIVs(this PKM pk)
    {
        pk.SetRandomIVs(minFlawless: 3);
    }

    /// <summary>
    /// Set held items after sanity checking for forms and invalid items
    /// </summary>
    /// <param name="pk">Pokemon to modify</param>
    /// <param name="set">IBattleset to grab the item</param>

    /// <summary>
    /// 基于模板设置持有物品并进行合理性检查（包括形态相关道具修正与道具合法性限制）。
    /// 若道具在所属世代非法或不允许则移除道具。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    /// <param name="set">用于参考的战斗模板（<see cref="IBattleTemplate"/>）。</param>
    public static void SetHeldItem(this PKM pk, IBattleTemplate set)
    {
        pk.ApplyHeldItem(set.HeldItem, set.Context);
        pk.FixInvalidFormItems(); // arceus, silvally, giratina, genesect fix
        if (!ItemRestrictions.IsHeldItemAllowed(pk) || pk is PB7)
            pk.HeldItem = 0; // Remove the item if the item is illegal in its generation
    }

    /// <summary>
    /// Fix invalid form items
    /// </summary>
    /// <param name="pk">Pokemon to modify</param>

    /// <summary>
    /// 修复因形态/道具不匹配导致的道具与形态冲突。
    /// 处理 Arceus/Silvally/Genesect 的形态道具映射、Giratina/Dialga/Palkia 的特定形态道具，及 Ogerpon 的形态道具分配。
    /// </summary>
    /// <param name="pk">要修改的 <see cref="PKM"/>。</param>
    private static void FixInvalidFormItems(this PKM pk)
    {
        // Ignore games where items don't exist in the first place. They would still allow forms
        if (pk.LA)
            return;

        switch ((Species)pk.Species)
        {
            case Species.Arceus:
            case Species.Silvally:
            case Species.Genesect:
                bool valid = FormItem.TryGetForm(pk.Species, pk.HeldItem, pk.Format, out byte pkform);
                if (!valid)
                    break;

                pk.HeldItem = pk.Form != pkform ? 0 : pk.HeldItem;
                pk.Form = pk.Form != pkform ? (byte)0 : pkform;
                break;
            case Species.Giratina
                when pk is { Form: 1, HeldItem: not 112 and not 1779 }:
                if (pk.Context >= EntityContext.Gen9)
                    pk.HeldItem = 1779;
                else
                    pk.HeldItem = 112;

                break;
            case Species.Dialga when pk is { Form: 1, HeldItem: not 1777 }:
                pk.HeldItem = 1777;
                break;
            case Species.Palkia when pk is { Form: 1, HeldItem: not 1778 }:
                pk.HeldItem = 1778;
                break;
            case Species.Ogerpon:
                if (pk.Form != 0)
                    pk.HeldItem = FormItem.GetItemOgerpon(pk.Form);
                break;
        }
    }

    /// <summary>
    /// 根据 Ogerpon 的形态返回一个有效的 Tera 类型（用于第九世代 TeraType 修正）。
    /// </summary>
    /// <param name="form">Ogerpon 的形态索引。</param>
    /// <returns>对应的 <see cref="MoveType"/>（若无则返回覆盖 None 的枚举值）。</returns>
    public static MoveType GetValidOpergonTeraType(byte form) => (form & 3) switch
    {
        0 => MoveType.Grass,
        1 => MoveType.Water,
        2 => MoveType.Fire,
        3 => MoveType.Rock,
        _ => (MoveType)TeraTypeUtil.OverrideNone,
    };

    /// <summary>
    /// 根据 BD/SP 中 Unown 的形态返回对应的 MetLocation（用于设置 MetLocation）。
    /// </summary>
    /// <param name="form">Unown 的形态索引。</param>
    /// <returns>BD/SP 中对应的 MetLocation ID。</returns>
    public static ushort GetBDSPUnownMetLocation(byte form)
    {
        return (form) switch
        {
            < 3 or > 5 and < 8 or > 8 and < 13 or > 13 and < 17 or > 17 and < 26 => 227,
            3 => 240,
            4 => 239,
            5 => 229,
            8 => 237,
            13 => 238,
            17 => 231,
            > 25 => 225,
        };
    }
}
