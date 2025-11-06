using static PKHeX.Core.EntityContext;
using static PKHeX.Core.Species;

namespace PKHeX.Core.AutoMod;

/// <summary>
/// 彩蛋工具类，基于给定的实体上下文（世代/版本）返回对应的“梗”宝可梦想（物种）或昵称。
/// 用于在自动化或测试场景中为不同世代选择预设的有趣物种与默认昵称。
/// </summary>
public static class EasterEggs
{
    /// <summary>
    /// 根据指定的 <see cref="EntityContext"/> 返回对应的“梗”物种（<see cref="Species"/>）。
    /// </summary>
    /// <param name="context">实体上下文，表示目标世代或子版本。</param>
    /// <returns>返回一个 <see cref="Species"/> 值，代表在该上下文下用于彩蛋/默认的物种。</returns>
    public static Species GetMemeSpecies(EntityContext context) => context switch
    {
        Gen1 => Diglett,
        Gen2 => Shuckle,
        Gen3 => Ludicolo,
        Gen4 => Bidoof,
        Gen5 => Stunfisk,
        Gen6 => Sliggoo,
        Gen7 => Cosmog,
        Gen8 => Chewtle,

        Gen7b => Meltan,
        Gen8a => Porygon,
        Gen8b => Bidoof,
        Gen9 => Wiglett,
        _ => Mew,
    };

    /// <summary>
    /// 根据指定的 <see cref="EntityContext"/> 返回对应的“梗”昵称（字符串）。
    /// </summary>
    /// <param name="context">实体上下文，表示目标世代或子版本。</param>
    /// <returns>返回用于该上下文的默认/梗式昵称字符串。</returns>
    public static string GetMemeNickname(EntityContext context) => context switch
    {
        Gen1 => "HOWDOIHAK",
        Gen2 => "DONT FCKLE",
        Gen3 => "CANTA",
        Gen4 => "U R A DOOF",
        Gen5 => "PANCAKE",
        Gen6 => "SHOOT DAT GOO",
        Gen7 => "GET IN BAG",
        Gen8 => "CUTLE",
        Gen9 => "WIGGLE",

        Gen7b => "MATT'S NUT",
        Gen8a => "BAD DATA BOI",
        Gen8b => "CHIBIDOOF",
        _ => "OwG",
    };
}
