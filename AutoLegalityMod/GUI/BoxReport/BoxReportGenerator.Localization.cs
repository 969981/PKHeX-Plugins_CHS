using System;
using System.Collections.Generic;

namespace AutoModPlugins.GUI;

public partial class BoxReportGenerator
{
    private BoxReportText ReportText => BoxReportText.ForLanguage(_languageId);

    private string[] GetReportStatLabels() => _languageId switch
    {
        1 => ["HP", "こうげき", "ぼうぎょ", "とくこう", "とくぼう", "すばやさ"],
        3 => ["PV", "Attaque", "Défense", "Atq. Spé.", "Déf. Spé.", "Vitesse"],
        4 => ["PS", "Attacco", "Difesa", "Att. Sp.", "Dif. Sp.", "Velocità"],
        5 => ["KP", "Angriff", "Verteidigung", "Sp.-Ang.", "Sp.-Vert.", "Initiative"],
        7 or 11 => ["PS", "Ataque", "Defensa", "At. Esp.", "Def. Esp.", "Velocidad"],
        8 => ["HP", "공격", "방어", "특수공격", "특수방어", "스피드"],
        10 => ["HP", "攻擊", "防禦", "特攻", "特防", "速度"],
        9 => ["HP", "攻击", "防御", "特攻", "特防", "速度"],
        _ => ["HP", "Attack", "Defense", "Sp.Atk", "Sp.Def", "Speed"],
    };
}

/// <summary>
/// User-facing labels used by every report renderer.
/// 所有导出格式共用的用户界面标签；宝可梦、招式和地点名称由 PKHeX 游戏字符串提供。
/// </summary>
internal sealed class BoxReportText
{
    private readonly IReadOnlyDictionary<string, string> _values;

    private BoxReportText(IReadOnlyDictionary<string, string> values) => _values = values;

    private string Get(string key) => _values.TryGetValue(key, out var value) ? value : English._values[key];

    public string Title => Get(nameof(Title));
    public string SaveSummary => Get(nameof(SaveSummary));
    public string Image => Get(nameof(Image));
    public string Item => Get(nameof(Item));
    public string Egg => Get(nameof(Egg));
    public string Value => Get(nameof(Value));
    public string Trainer => Get(nameof(Trainer));
    public string FullId => Get(nameof(FullId));
    public string GameVersion => Get(nameof(GameVersion));
    public string Language => Get(nameof(Language));
    public string GeneratedAt => Get(nameof(GeneratedAt));
    public string Statistics => Get(nameof(Statistics));
    public string TotalPokemon => Get(nameof(TotalPokemon));
    public string Male => Get(nameof(Male));
    public string Female => Get(nameof(Female));
    public string Genderless => Get(nameof(Genderless));
    public string Shiny => Get(nameof(Shiny));
    public string Legal => Get(nameof(Legal));
    public string Illegal => Get(nameof(Illegal));
    public string OriginGameDistribution => Get(nameof(OriginGameDistribution));
    public string Contents => Get(nameof(Contents));
    public string Nickname => Get(nameof(Nickname));
    public string Location => Get(nameof(Location));
    public string Slot => Get(nameof(Slot));
    public string Type => Get(nameof(Type));
    public string BasicInfo => Get(nameof(BasicInfo));
    public string AdvancedInfo => Get(nameof(AdvancedInfo));
    public string Identity => Get(nameof(Identity));
    public string PID => Get(nameof(PID));
    public string EC => Get(nameof(EC));
    public string Rng => Get(nameof(Rng));
    public string Encounter => Get(nameof(Encounter));
    public string EncounterName => Get(nameof(EncounterName));
    public string EncounterType => Get(nameof(EncounterType));
    public string PIDIVMethod => Get(nameof(PIDIVMethod));
    public string Gender => Get(nameof(Gender));
    public string Nature => Get(nameof(Nature));
    public string Characteristic => Get(nameof(Characteristic));
    public string MintAdjusted => Get(nameof(MintAdjusted));
    public string Ability => Get(nameof(Ability));
    public string HeldItem => Get(nameof(HeldItem));
    public string Ball => Get(nameof(Ball));
    public string Stats => Get(nameof(Stats));
    public string BaseStats => Get(nameof(BaseStats));
    public string IVs => Get(nameof(IVs));
    public string EVs => Get(nameof(EVs));
    public string ActualStats => Get(nameof(ActualStats));
    public string Total => Get(nameof(Total));
    public string HomeTracker => Get(nameof(HomeTracker));
    public string Moves => Get(nameof(Moves));
    public string RelearnMoves => Get(nameof(RelearnMoves));
    public string GameSpecific => Get(nameof(GameSpecific));
    public string Scale => Get(nameof(Scale));
    public string HeightWeight => Get(nameof(HeightWeight));
    public string TeraType => Get(nameof(TeraType));
    public string DynamaxLevel => Get(nameof(DynamaxLevel));
    public string Gigantamax => Get(nameof(Gigantamax));
    public string Alpha => Get(nameof(Alpha));
    public string AdditionalInfo => Get(nameof(AdditionalInfo));
    public string OriginGame => Get(nameof(OriginGame));
    public string MetLocation => Get(nameof(MetLocation));
    public string EggLocation => Get(nameof(EggLocation));
    public string MetLevel => Get(nameof(MetLevel));
    public string MetDate => Get(nameof(MetDate));
    public string Friendship => Get(nameof(Friendship));
    public string OriginalTrainerFriendship => Get(nameof(OriginalTrainerFriendship));
    public string FatefulEncounter => Get(nameof(FatefulEncounter));
    public string Yes => Get(nameof(Yes));
    public string Ribbons => Get(nameof(Ribbons));
    public string Legality => Get(nameof(Legality));
    public string ExpandDetailedReport => Get(nameof(ExpandDetailedReport));
    public string PagePrefix => Get(nameof(PagePrefix));
    public string PageSuffix => Get(nameof(PageSuffix));
    public string LegalStatus => Get(nameof(LegalStatus));
    public string IllegalStatus => Get(nameof(IllegalStatus));

    private static BoxReportText Create(IReadOnlyDictionary<string, string> values) => new(values);

    private static BoxReportText FromEnglish(params (string Key, string Value)[] overrides)
    {
        var values = new Dictionary<string, string>(English._values, StringComparer.Ordinal);
        foreach (var (key, value) in overrides)
            values[key] = value;
        return Create(values);
    }

    /// <summary>English labels are the fallback for unsupported/missing translations.</summary>
    public static readonly BoxReportText English = Create(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(Title)] = "Pokemon Box Report",
        [nameof(SaveSummary)] = "Save Summary",
        [nameof(Image)] = "Image",
        [nameof(Item)] = "Item",
        [nameof(Egg)] = "Egg",
        [nameof(Value)] = "Value",
        [nameof(Trainer)] = "Trainer",
        [nameof(FullId)] = "Full ID",
        [nameof(GameVersion)] = "Game Version",
        [nameof(Language)] = "Language",
        [nameof(GeneratedAt)] = "Generated At",
        [nameof(Statistics)] = "Statistics",
        [nameof(TotalPokemon)] = "Pokemon Count",
        [nameof(Male)] = "Male (♂)",
        [nameof(Female)] = "Female (♀)",
        [nameof(Genderless)] = "Genderless",
        [nameof(Shiny)] = "Shiny",
        [nameof(Legal)] = "Legal",
        [nameof(Illegal)] = "Illegal",
        [nameof(OriginGameDistribution)] = "Origin Games",
        [nameof(Contents)] = "Contents",
        [nameof(Nickname)] = "Nickname",
        [nameof(Location)] = "Location",
        [nameof(Slot)] = "Slot",
        [nameof(Type)] = "Type",
        [nameof(BasicInfo)] = "Basic Info",
        [nameof(AdvancedInfo)] = "Advanced Info",
        [nameof(Identity)] = "Identity",
        [nameof(PID)] = "PID",
        [nameof(EC)] = "EC",
        [nameof(Rng)] = "RNG / PID Method",
        [nameof(Encounter)] = "Encounter Source",
        [nameof(EncounterName)] = "Encounter Name",
        [nameof(EncounterType)] = "Encounter Type",
        [nameof(PIDIVMethod)] = "PID/IV Method",
        [nameof(Gender)] = "Gender",
        [nameof(Nature)] = "Nature",
        [nameof(Characteristic)] = "Characteristic",
        [nameof(MintAdjusted)] = "Minted",
        [nameof(Ability)] = "Ability",
        [nameof(HeldItem)] = "Held Item",
        [nameof(Ball)] = "Ball",
        [nameof(Stats)] = "Stats",
        [nameof(BaseStats)] = "Base Stats",
        [nameof(IVs)] = "IVs",
        [nameof(EVs)] = "EVs",
        [nameof(ActualStats)] = "Actual Stats",
        [nameof(Total)] = "Total",
        [nameof(HomeTracker)] = "HOME Tracker",
        [nameof(Moves)] = "Moves",
        [nameof(RelearnMoves)] = "Relearn Moves",
        [nameof(GameSpecific)] = "Game-Specific Data",
        [nameof(Scale)] = "Scale",
        [nameof(HeightWeight)] = "Height/Weight Scalar",
        [nameof(TeraType)] = "Tera Type",
        [nameof(DynamaxLevel)] = "Dynamax Level",
        [nameof(Gigantamax)] = "Gigantamax",
        [nameof(Alpha)] = "Alpha",
        [nameof(AdditionalInfo)] = "Additional Info",
        [nameof(OriginGame)] = "Origin Game",
        [nameof(MetLocation)] = "Met Location",
        [nameof(EggLocation)] = "Egg Location",
        [nameof(MetLevel)] = "Met Level",
        [nameof(MetDate)] = "Met Date",
        [nameof(Friendship)] = "Friendship",
        [nameof(OriginalTrainerFriendship)] = "Original Trainer Friendship",
        [nameof(FatefulEncounter)] = "Fateful Encounter",
        [nameof(Yes)] = "Yes",
        [nameof(Ribbons)] = "Ribbons",
        [nameof(Legality)] = "Legality",
        [nameof(ExpandDetailedReport)] = "Click to expand detailed report",
        [nameof(PagePrefix)] = "Page ",
        [nameof(PageSuffix)] = "",
        [nameof(LegalStatus)] = "✓ Legal",
        [nameof(IllegalStatus)] = "✗ Illegal",
    });

    /// <summary>Simplified Chinese labels retained as the historical default.</summary>
    public static readonly BoxReportText Chinese = FromEnglish(
        (nameof(Title), "宝可梦盒子报告"), (nameof(SaveSummary), "存档摘要"), (nameof(Image), "图片"), (nameof(Item), "项目"), (nameof(Egg), "蛋"), (nameof(Value), "值"),
        (nameof(Trainer), "训练家"), (nameof(FullId), "完整ID"), (nameof(GameVersion), "游戏版本"), (nameof(Language), "语言"),
        (nameof(GeneratedAt), "生成时间"), (nameof(Statistics), "统计"), (nameof(TotalPokemon), "宝可梦总数"),
        (nameof(Male), "公 (♂)"), (nameof(Female), "母 (♀)"), (nameof(Genderless), "无性别"), (nameof(Shiny), "闪光"),
        (nameof(Legal), "合法"), (nameof(Illegal), "非法"), (nameof(OriginGameDistribution), "来源版本分布"), (nameof(Contents), "目录"),
        (nameof(Nickname), "昵称"), (nameof(Location), "位置"), (nameof(Slot), "槽位"), (nameof(Type), "属性"),
        (nameof(BasicInfo), "基础信息"), (nameof(AdvancedInfo), "高级信息"), (nameof(Identity), "标识信息"), (nameof(PID), "PID"),
        (nameof(EC), "EC"), (nameof(Rng), "RNG / PID 方法"), (nameof(Encounter), "遭遇来源"), (nameof(EncounterName), "遭遇名称"),
        (nameof(EncounterType), "遭遇类型"), (nameof(PIDIVMethod), "PID/IV 方法"), (nameof(Gender), "性别"), (nameof(Nature), "性格"),
        (nameof(Characteristic), "个性"), (nameof(MintAdjusted), "薄荷修正"), (nameof(Ability), "特性"), (nameof(HeldItem), "携带物"),
        (nameof(Ball), "精灵球"), (nameof(Stats), "能力值"), (nameof(BaseStats), "种族值"), (nameof(IVs), "个体值"),
        (nameof(EVs), "努力值"), (nameof(ActualStats), "实际值"), (nameof(Total), "总计"), (nameof(HomeTracker), "HOME追踪码"),
        (nameof(Moves), "招式"), (nameof(RelearnMoves), "回忆技能"), (nameof(GameSpecific), "游戏特殊属性"), (nameof(Scale), "体型"),
        (nameof(HeightWeight), "身高/体重标量"), (nameof(TeraType), "太晶属性"), (nameof(DynamaxLevel), "极巨化等级"),
        (nameof(Gigantamax), "超极巨化"), (nameof(Alpha), "头目 (Alpha)"), (nameof(AdditionalInfo), "附加信息"),
        (nameof(OriginGame), "来源版本"), (nameof(MetLocation), "相遇地点"), (nameof(EggLocation), "孵化地点"), (nameof(MetLevel), "相遇等级"),
        (nameof(MetDate), "相遇日期"), (nameof(Friendship), "亲密度"), (nameof(OriginalTrainerFriendship), "原训练家亲密度"),
        (nameof(FatefulEncounter), "命中注定"), (nameof(Yes), "是"), (nameof(Ribbons), "缎带"), (nameof(Legality), "合法性"),
        (nameof(ExpandDetailedReport), "点击展开详细报告"), (nameof(PagePrefix), "第 "), (nameof(PageSuffix), " 页"),
        (nameof(LegalStatus), "✓ 合法"), (nameof(IllegalStatus), "✗ 非法"));

    public static readonly BoxReportText TraditionalChinese = FromEnglish(
        (nameof(Title), "寶可夢盒子報告"), (nameof(SaveSummary), "存檔摘要"), (nameof(Image), "圖片"), (nameof(Item), "項目"), (nameof(Egg), "蛋"), (nameof(Value), "值"),
        (nameof(Trainer), "訓練家"), (nameof(FullId), "完整ID"), (nameof(GameVersion), "遊戲版本"), (nameof(Language), "語言"),
        (nameof(GeneratedAt), "產生時間"), (nameof(Statistics), "統計"), (nameof(TotalPokemon), "寶可夢總數"),
        (nameof(Male), "雄 (♂)"), (nameof(Female), "雌 (♀)"), (nameof(Genderless), "無性別"), (nameof(Shiny), "閃光"),
        (nameof(Legal), "合法"), (nameof(Illegal), "非法"), (nameof(OriginGameDistribution), "來源版本分布"), (nameof(Contents), "目錄"),
        (nameof(Nickname), "暱稱"), (nameof(Location), "位置"), (nameof(Slot), "欄位"), (nameof(Type), "屬性"),
        (nameof(BasicInfo), "基本資訊"), (nameof(AdvancedInfo), "進階資訊"), (nameof(Identity), "識別資訊"), (nameof(Rng), "RNG / PID 方法"),
        (nameof(Encounter), "遭遇來源"), (nameof(EncounterName), "遭遇名稱"), (nameof(EncounterType), "遭遇類型"), (nameof(PIDIVMethod), "PID/IV 方法"),
        (nameof(Gender), "性別"), (nameof(Nature), "性格"), (nameof(Characteristic), "個性"), (nameof(MintAdjusted), "薄荷修正"),
        (nameof(Ability), "特性"), (nameof(HeldItem), "攜帶物"), (nameof(Ball), "精靈球"), (nameof(Stats), "能力值"),
        (nameof(BaseStats), "種族值"), (nameof(IVs), "個體值"), (nameof(EVs), "努力值"), (nameof(ActualStats), "實際值"),
        (nameof(Total), "總計"), (nameof(HomeTracker), "HOME追蹤碼"), (nameof(Moves), "招式"), (nameof(RelearnMoves), "回憶技能"),
        (nameof(GameSpecific), "遊戲特殊屬性"), (nameof(Scale), "體型"), (nameof(HeightWeight), "身高/體重倍率"), (nameof(TeraType), "太晶屬性"),
        (nameof(DynamaxLevel), "極巨化等級"), (nameof(Gigantamax), "超極巨化"), (nameof(Alpha), "頭目 (Alpha)"),
        (nameof(AdditionalInfo), "附加資訊"), (nameof(OriginGame), "來源版本"), (nameof(MetLocation), "相遇地點"), (nameof(EggLocation), "孵化地點"),
        (nameof(MetLevel), "相遇等級"), (nameof(MetDate), "相遇日期"), (nameof(Friendship), "親密度"), (nameof(OriginalTrainerFriendship), "原訓練家親密度"),
        (nameof(FatefulEncounter), "命中注定"), (nameof(Yes), "是"), (nameof(Ribbons), "緞帶"), (nameof(Legality), "合法性"),
        (nameof(ExpandDetailedReport), "點擊展開詳細報告"), (nameof(PagePrefix), "第 "), (nameof(PageSuffix), " 頁"),
        (nameof(LegalStatus), "✓ 合法"), (nameof(IllegalStatus), "✗ 非法"));

    public static readonly BoxReportText Japanese = FromEnglish(
        (nameof(Title), "ポケモンボックスレポート"), (nameof(SaveSummary), "セーブ概要"), (nameof(Item), "項目"), (nameof(Egg), "タマゴ"), (nameof(Value), "値"),
        (nameof(Trainer), "トレーナー"), (nameof(FullId), "完全ID"), (nameof(GameVersion), "ゲームバージョン"), (nameof(Language), "言語"),
        (nameof(GeneratedAt), "生成日時"), (nameof(Statistics), "統計"), (nameof(TotalPokemon), "ポケモン数"), (nameof(Male), "♂ オス"),
        (nameof(Female), "♀ メス"), (nameof(Genderless), "性別なし"), (nameof(Shiny), "色違い"), (nameof(Legal), "合法"), (nameof(Illegal), "不正"),
        (nameof(OriginGameDistribution), "出身ゲーム"), (nameof(Contents), "内容"), (nameof(Nickname), "ニックネーム"), (nameof(Location), "場所"),
        (nameof(Slot), "スロット"), (nameof(Type), "タイプ"), (nameof(BasicInfo), "基本情報"), (nameof(AdvancedInfo), "詳細情報"),
        (nameof(Identity), "識別情報"), (nameof(Rng), "RNG / PID方式"), (nameof(Encounter), "出会い情報"), (nameof(EncounterName), "出会い名"),
        (nameof(EncounterType), "出会い種別"), (nameof(PIDIVMethod), "PID/IV方式"), (nameof(Gender), "性別"), (nameof(Nature), "性格"),
        (nameof(Characteristic), "個性"), (nameof(MintAdjusted), "ミント適用"), (nameof(Ability), "特性"), (nameof(HeldItem), "持ち物"),
        (nameof(Ball), "ボール"), (nameof(Stats), "能力値"), (nameof(BaseStats), "種族値"), (nameof(IVs), "個体値"), (nameof(EVs), "努力値"),
        (nameof(ActualStats), "実数値"), (nameof(Total), "合計"), (nameof(HomeTracker), "HOMEトラッカー"), (nameof(Moves), "わざ"),
        (nameof(RelearnMoves), "思い出し技"), (nameof(GameSpecific), "ゲーム固有情報"), (nameof(Scale), "サイズ"), (nameof(HeightWeight), "身長/体重倍率"),
        (nameof(TeraType), "テラスタイプ"), (nameof(DynamaxLevel), "ダイマックスレベル"), (nameof(Gigantamax), "キョダイマックス"), (nameof(Alpha), "オヤブン (Alpha)"),
        (nameof(AdditionalInfo), "追加情報"), (nameof(OriginGame), "出身ゲーム"), (nameof(MetLocation), "出会った場所"), (nameof(EggLocation), "タマゴ場所"),
        (nameof(MetLevel), "出会ったレベル"), (nameof(MetDate), "出会った日"), (nameof(Friendship), "なつき度"),
        (nameof(OriginalTrainerFriendship), "元トレーナーなつき度"), (nameof(FatefulEncounter), "運命的な出会い"), (nameof(Yes), "はい"),
        (nameof(Ribbons), "リボン"), (nameof(Legality), "合法性"), (nameof(ExpandDetailedReport), "詳細レポートを展開"), (nameof(PagePrefix), "ページ "),
        (nameof(PageSuffix), ""), (nameof(LegalStatus), "✓ 合法"), (nameof(IllegalStatus), "✗ 不正"));

    public static readonly BoxReportText French = FromEnglish(
        (nameof(Title), "Rapport de boîte Pokémon"), (nameof(SaveSummary), "Résumé de la sauvegarde"), (nameof(Item), "Élément"), (nameof(Value), "Valeur"),
        (nameof(Trainer), "Dresseur"), (nameof(FullId), "ID complet"), (nameof(GameVersion), "Version du jeu"), (nameof(Language), "Langue"),
        (nameof(GeneratedAt), "Généré le"), (nameof(Statistics), "Statistiques"), (nameof(TotalPokemon), "Nombre de Pokémon"), (nameof(Male), "Mâle (♂)"),
        (nameof(Female), "Femelle (♀)"), (nameof(Genderless), "Asexué"), (nameof(Shiny), "Chromatique"), (nameof(Legal), "Légal"), (nameof(Illegal), "Illégal"),
        (nameof(OriginGameDistribution), "Jeux d'origine"), (nameof(Contents), "Contenu"), (nameof(Nickname), "Surnom"), (nameof(Location), "Emplacement"),
        (nameof(Slot), "Case"), (nameof(Type), "Type"), (nameof(BasicInfo), "Informations de base"), (nameof(AdvancedInfo), "Informations avancées"),
        (nameof(Identity), "Identité"), (nameof(Rng), "RNG / méthode PID"), (nameof(Encounter), "Rencontre"), (nameof(EncounterName), "Nom de rencontre"),
        (nameof(EncounterType), "Type de rencontre"), (nameof(PIDIVMethod), "Méthode PID/IV"), (nameof(Gender), "Sexe"), (nameof(Nature), "Nature"),
        (nameof(Characteristic), "Caractéristique"), (nameof(MintAdjusted), "Ajustée par menthe"), (nameof(Ability), "Talent"), (nameof(HeldItem), "Objet tenu"),
        (nameof(Ball), "Ball"), (nameof(Stats), "Statistiques"), (nameof(BaseStats), "Stats de base"), (nameof(IVs), "IV"), (nameof(EVs), "EV"),
        (nameof(ActualStats), "Stats actuelles"), (nameof(Total), "Total"), (nameof(HomeTracker), "Suivi HOME"), (nameof(Moves), "Capacités"),
        (nameof(RelearnMoves), "Capacités réapprises"), (nameof(GameSpecific), "Données spécifiques au jeu"), (nameof(Scale), "Taille"), (nameof(HeightWeight), "Facteur taille/poids"),
        (nameof(TeraType), "Type Téracristal"), (nameof(DynamaxLevel), "Niveau Dynamax"), (nameof(Gigantamax), "Gigamax"), (nameof(Alpha), "Alpha"),
        (nameof(AdditionalInfo), "Informations supplémentaires"), (nameof(OriginGame), "Jeu d'origine"), (nameof(MetLocation), "Lieu de rencontre"), (nameof(EggLocation), "Lieu de l'œuf"),
        (nameof(MetLevel), "Niveau de rencontre"), (nameof(MetDate), "Date de rencontre"), (nameof(Friendship), "Amitié"), (nameof(OriginalTrainerFriendship), "Amitié du dresseur d'origine"),
        (nameof(FatefulEncounter), "Rencontre fatidique"), (nameof(Yes), "Oui"), (nameof(Ribbons), "Rubans"), (nameof(Legality), "Légalité"),
        (nameof(ExpandDetailedReport), "Afficher le rapport détaillé"), (nameof(PagePrefix), "Page "), (nameof(PageSuffix), ""),
        (nameof(LegalStatus), "✓ Légal"), (nameof(IllegalStatus), "✗ Illégal"));

    public static readonly BoxReportText German = FromEnglish(
        (nameof(Title), "Pokémon-Boxbericht"), (nameof(SaveSummary), "Zusammenfassung des Spielstands"), (nameof(Item), "Eintrag"), (nameof(Value), "Wert"),
        (nameof(Trainer), "Trainer"), (nameof(FullId), "Vollständige ID"), (nameof(GameVersion), "Spielversion"), (nameof(Language), "Sprache"),
        (nameof(GeneratedAt), "Erstellt am"), (nameof(Statistics), "Statistik"), (nameof(TotalPokemon), "Pokémon-Anzahl"), (nameof(Male), "Männlich (♂)"),
        (nameof(Female), "Weiblich (♀)"), (nameof(Genderless), "Geschlechtslos"), (nameof(Shiny), "Schillernd"), (nameof(Legal), "Legal"), (nameof(Illegal), "Illegal"),
        (nameof(OriginGameDistribution), "Ursprungsspiele"), (nameof(Contents), "Inhalt"), (nameof(Nickname), "Spitzname"), (nameof(Location), "Ort"),
        (nameof(Slot), "Platz"), (nameof(Type), "Typ"), (nameof(BasicInfo), "Grundinformationen"), (nameof(AdvancedInfo), "Erweiterte Informationen"),
        (nameof(Identity), "Identität"), (nameof(Rng), "RNG / PID-Methode"), (nameof(Encounter), "Begegnung"), (nameof(EncounterName), "Begegnungsname"),
        (nameof(EncounterType), "Begegnungsart"), (nameof(PIDIVMethod), "PID/IV-Methode"), (nameof(Gender), "Geschlecht"), (nameof(Nature), "Wesen"),
        (nameof(Characteristic), "Charakter"), (nameof(MintAdjusted), "Minzbeeinflusst"), (nameof(Ability), "Fähigkeit"), (nameof(HeldItem), "Getragenes Item"),
        (nameof(Ball), "Ball"), (nameof(Stats), "Werte"), (nameof(BaseStats), "Basiswerte"), (nameof(IVs), "DV"), (nameof(EVs), "FP"),
        (nameof(ActualStats), "Aktuelle Werte"), (nameof(Total), "Gesamt"), (nameof(HomeTracker), "HOME-Tracker"), (nameof(Moves), "Attacken"),
        (nameof(RelearnMoves), "Erinnerte Attacken"), (nameof(GameSpecific), "Spielspezifische Daten"), (nameof(Scale), "Größe"), (nameof(HeightWeight), "Größen-/Gewichtsfaktor"),
        (nameof(TeraType), "Tera-Typ"), (nameof(DynamaxLevel), "Dynamax-Level"), (nameof(Gigantamax), "Gigadynamax"), (nameof(Alpha), "Alpha"),
        (nameof(AdditionalInfo), "Zusatzinformationen"), (nameof(OriginGame), "Ursprungsspiel"), (nameof(MetLocation), "Begegnungsort"), (nameof(EggLocation), "Eiablageort"),
        (nameof(MetLevel), "Begegnungslevel"), (nameof(MetDate), "Begegnungsdatum"), (nameof(Friendship), "Freundschaft"), (nameof(OriginalTrainerFriendship), "Freundschaft zum Originaltrainer"),
        (nameof(FatefulEncounter), "Schicksalhafte Begegnung"), (nameof(Yes), "Ja"), (nameof(Ribbons), "Bänder"), (nameof(Legality), "Legalität"),
        (nameof(ExpandDetailedReport), "Detaillierten Bericht öffnen"), (nameof(PagePrefix), "Seite "), (nameof(PageSuffix), ""),
        (nameof(LegalStatus), "✓ Legal"), (nameof(IllegalStatus), "✗ Illegal"));

    public static readonly BoxReportText Spanish = FromEnglish(
        (nameof(Title), "Informe de cajas Pokémon"), (nameof(SaveSummary), "Resumen de la partida"), (nameof(Item), "Elemento"), (nameof(Value), "Valor"),
        (nameof(Trainer), "Entrenador"), (nameof(FullId), "ID completo"), (nameof(GameVersion), "Versión del juego"), (nameof(Language), "Idioma"),
        (nameof(GeneratedAt), "Generado el"), (nameof(Statistics), "Estadísticas"), (nameof(TotalPokemon), "Cantidad de Pokémon"), (nameof(Male), "Macho (♂)"),
        (nameof(Female), "Hembra (♀)"), (nameof(Genderless), "Sin género"), (nameof(Shiny), "Variocolor"), (nameof(Legal), "Legal"), (nameof(Illegal), "Ilegal"),
        (nameof(OriginGameDistribution), "Juegos de origen"), (nameof(Contents), "Contenido"), (nameof(Nickname), "Apodo"), (nameof(Location), "Ubicación"),
        (nameof(Slot), "Casilla"), (nameof(Type), "Tipo"), (nameof(BasicInfo), "Información básica"), (nameof(AdvancedInfo), "Información avanzada"),
        (nameof(Identity), "Identidad"), (nameof(Rng), "RNG / método PID"), (nameof(Encounter), "Encuentro"), (nameof(EncounterName), "Nombre del encuentro"),
        (nameof(EncounterType), "Tipo de encuentro"), (nameof(PIDIVMethod), "Método PID/IV"), (nameof(Gender), "Género"), (nameof(Nature), "Naturaleza"),
        (nameof(Characteristic), "Característica"), (nameof(MintAdjusted), "Ajuste de menta"), (nameof(Ability), "Habilidad"), (nameof(HeldItem), "Objeto equipado"),
        (nameof(Ball), "Poké Ball"), (nameof(Stats), "Estadísticas"), (nameof(BaseStats), "Estadísticas base"), (nameof(IVs), "IV"), (nameof(EVs), "EV"),
        (nameof(ActualStats), "Estadísticas actuales"), (nameof(Total), "Total"), (nameof(HomeTracker), "Rastreador HOME"), (nameof(Moves), "Movimientos"),
        (nameof(RelearnMoves), "Movimientos recordados"), (nameof(GameSpecific), "Datos específicos del juego"), (nameof(Scale), "Tamaño"), (nameof(HeightWeight), "Factor de altura/peso"),
        (nameof(TeraType), "Tipo Tera"), (nameof(DynamaxLevel), "Nivel Dynamax"), (nameof(Gigantamax), "Gigamax"), (nameof(Alpha), "Alpha"),
        (nameof(AdditionalInfo), "Información adicional"), (nameof(OriginGame), "Juego de origen"), (nameof(MetLocation), "Lugar de encuentro"), (nameof(EggLocation), "Lugar del huevo"),
        (nameof(MetLevel), "Nivel de encuentro"), (nameof(MetDate), "Fecha de encuentro"), (nameof(Friendship), "Amistad"), (nameof(OriginalTrainerFriendship), "Amistad del entrenador original"),
        (nameof(FatefulEncounter), "Encuentro fatídico"), (nameof(Yes), "Sí"), (nameof(Ribbons), "Cintas"), (nameof(Legality), "Legalidad"),
        (nameof(ExpandDetailedReport), "Abrir informe detallado"), (nameof(PagePrefix), "Página "), (nameof(PageSuffix), ""),
        (nameof(LegalStatus), "✓ Legal"), (nameof(IllegalStatus), "✗ Ilegal"));

    public static readonly BoxReportText Italian = FromEnglish(
        (nameof(Title), "Rapporto box Pokémon"), (nameof(SaveSummary), "Riepilogo del salvataggio"), (nameof(Item), "Elemento"), (nameof(Value), "Valore"),
        (nameof(Trainer), "Allenatore"), (nameof(FullId), "ID completo"), (nameof(GameVersion), "Versione del gioco"), (nameof(Language), "Lingua"),
        (nameof(GeneratedAt), "Generato il"), (nameof(Statistics), "Statistiche"), (nameof(TotalPokemon), "Numero di Pokémon"), (nameof(Male), "Maschio (♂)"),
        (nameof(Female), "Femmina (♀)"), (nameof(Genderless), "Senza sesso"), (nameof(Shiny), "Cromatico"), (nameof(Legal), "Legale"), (nameof(Illegal), "Illegale"),
        (nameof(OriginGameDistribution), "Giochi d'origine"), (nameof(Contents), "Contenuto"), (nameof(Nickname), "Soprannome"), (nameof(Location), "Posizione"),
        (nameof(Slot), "Slot"), (nameof(Type), "Tipo"), (nameof(BasicInfo), "Informazioni di base"), (nameof(AdvancedInfo), "Informazioni avanzate"),
        (nameof(Identity), "Identità"), (nameof(Rng), "RNG / metodo PID"), (nameof(Encounter), "Incontro"), (nameof(EncounterName), "Nome dell'incontro"),
        (nameof(EncounterType), "Tipo d'incontro"), (nameof(PIDIVMethod), "Metodo PID/IV"), (nameof(Gender), "Sesso"), (nameof(Nature), "Natura"),
        (nameof(Characteristic), "Caratteristica"), (nameof(MintAdjusted), "Modificato dalla menta"), (nameof(Ability), "Abilità"), (nameof(HeldItem), "Strumento tenuto"),
        (nameof(Ball), "Poké Ball"), (nameof(Stats), "Statistiche"), (nameof(BaseStats), "Statistiche base"), (nameof(IVs), "IV"), (nameof(EVs), "EV"),
        (nameof(ActualStats), "Statistiche attuali"), (nameof(Total), "Totale"), (nameof(HomeTracker), "Tracker HOME"), (nameof(Moves), "Mosse"),
        (nameof(RelearnMoves), "Mosse ricordate"), (nameof(GameSpecific), "Dati specifici del gioco"), (nameof(Scale), "Taglia"), (nameof(HeightWeight), "Fattore altezza/peso"),
        (nameof(TeraType), "Tipo Teracristal"), (nameof(DynamaxLevel), "Livello Dynamax"), (nameof(Gigantamax), "Gigamax"), (nameof(Alpha), "Alpha"),
        (nameof(AdditionalInfo), "Informazioni aggiuntive"), (nameof(OriginGame), "Gioco d'origine"), (nameof(MetLocation), "Luogo d'incontro"), (nameof(EggLocation), "Luogo dell'uovo"),
        (nameof(MetLevel), "Livello d'incontro"), (nameof(MetDate), "Data d'incontro"), (nameof(Friendship), "Affetto"), (nameof(OriginalTrainerFriendship), "Affetto dell'allenatore originale"),
        (nameof(FatefulEncounter), "Incontro fatidico"), (nameof(Yes), "Sì"), (nameof(Ribbons), "Nastri"), (nameof(Legality), "Legalità"),
        (nameof(ExpandDetailedReport), "Apri rapporto dettagliato"), (nameof(PagePrefix), "Pagina "), (nameof(PageSuffix), ""),
        (nameof(LegalStatus), "✓ Legale"), (nameof(IllegalStatus), "✗ Illegale"));

    public static readonly BoxReportText Korean = FromEnglish(
        (nameof(Title), "포켓몬 박스 보고서"), (nameof(SaveSummary), "세이브 요약"), (nameof(Item), "항목"), (nameof(Value), "값"),
        (nameof(Trainer), "트레이너"), (nameof(FullId), "전체 ID"), (nameof(GameVersion), "게임 버전"), (nameof(Language), "언어"),
        (nameof(GeneratedAt), "생성 시간"), (nameof(Statistics), "통계"), (nameof(TotalPokemon), "포켓몬 수"), (nameof(Male), "수컷 (♂)"),
        (nameof(Female), "암컷 (♀)"), (nameof(Genderless), "성별 없음"), (nameof(Shiny), "색이 다른 포켓몬"), (nameof(Legal), "적법"), (nameof(Illegal), "불법"),
        (nameof(OriginGameDistribution), "출신 게임"), (nameof(Contents), "내용"), (nameof(Nickname), "별명"), (nameof(Location), "위치"),
        (nameof(Slot), "슬롯"), (nameof(Type), "타입"), (nameof(BasicInfo), "기본 정보"), (nameof(AdvancedInfo), "고급 정보"),
        (nameof(Identity), "식별 정보"), (nameof(Rng), "RNG / PID 방식"), (nameof(Encounter), "만남 정보"), (nameof(EncounterName), "만남 이름"),
        (nameof(EncounterType), "만남 종류"), (nameof(PIDIVMethod), "PID/IV 방식"), (nameof(Gender), "성별"), (nameof(Nature), "성격"),
        (nameof(Characteristic), "개성"), (nameof(MintAdjusted), "민트 적용"), (nameof(Ability), "특성"), (nameof(HeldItem), "지닌 물건"),
        (nameof(Ball), "볼"), (nameof(Stats), "능력치"), (nameof(BaseStats), "종족값"), (nameof(IVs), "개체값"), (nameof(EVs), "노력값"),
        (nameof(ActualStats), "실제 능력치"), (nameof(Total), "합계"), (nameof(HomeTracker), "HOME 추적기"), (nameof(Moves), "기술"),
        (nameof(RelearnMoves), "기억 기술"), (nameof(GameSpecific), "게임 특수 데이터"), (nameof(Scale), "크기"), (nameof(HeightWeight), "키/몸무게 배율"),
        (nameof(TeraType), "테라 타입"), (nameof(DynamaxLevel), "다이맥스 레벨"), (nameof(Gigantamax), "거다이맥스"), (nameof(Alpha), "우두머리 (Alpha)"),
        (nameof(AdditionalInfo), "추가 정보"), (nameof(OriginGame), "출신 게임"), (nameof(MetLocation), "만난 장소"), (nameof(EggLocation), "알 장소"),
        (nameof(MetLevel), "만난 레벨"), (nameof(MetDate), "만난 날짜"), (nameof(Friendship), "친밀도"), (nameof(OriginalTrainerFriendship), "원래 트레이너 친밀도"),
        (nameof(FatefulEncounter), "운명적인 만남"), (nameof(Yes), "예"), (nameof(Ribbons), "리본"), (nameof(Legality), "적법성"),
        (nameof(ExpandDetailedReport), "상세 보고서 펼치기"), (nameof(PagePrefix), "페이지 "), (nameof(PageSuffix), ""),
        (nameof(LegalStatus), "✓ 적법"), (nameof(IllegalStatus), "✗ 불법"));

    public static readonly BoxReportText SpanishLatin = Spanish;

    public static BoxReportText ForLanguage(int languageId) => languageId switch
    {
        1 => Japanese,
        2 => English,
        3 => French,
        4 => Italian,
        5 => German,
        7 => Spanish,
        8 => Korean,
        9 => Chinese,
        10 => TraditionalChinese,
        11 => SpanishLatin,
        _ => English,
    };
}
