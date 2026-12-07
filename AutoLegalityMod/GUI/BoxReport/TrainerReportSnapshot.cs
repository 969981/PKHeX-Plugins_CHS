using System;
using System.Collections.Generic;
using System.Linq;
using PKHeX.Core;

namespace AutoModPlugins.GUI;

/// <summary>Read-only capture of the whole save, independent of the selected Pokémon range.</summary>
internal sealed record TrainerReportSnapshot(
    IReadOnlyList<TrainerCurrencyRow> Currency,
    IReadOnlyList<TrainerInventoryRow> Inventory)
{
    internal static TrainerReportSnapshot Capture(SaveFile sav, GameStrings strings, bool currency, bool inventory)
    {
        var balances = new List<TrainerCurrencyRow>();
        var items = new List<TrainerInventoryRow>();
        if (currency)
        {
            balances.Add(new("money", sav.Money));
            switch (sav)
            {
                case SAV8SWSH sw:
                    balances.Add(new("battle", sw.Misc.BP));
                    balances.Add(new("watts", sw.MyStatus.Watt));
                    break;
                case SAV8BS bd:
                    balances.Add(new("battle", bd.BattleTower.BP));
                    break;
                case SAV8LA la:
                    if (la.Blocks.HasBlock(SaveBlockAccessor8LA.KMeritCurrent))
                        balances.Add(new("merit", la.GetValue<uint>(SaveBlockAccessor8LA.KMeritCurrent)));
                    break;
                case SAV9SV sv:
                    balances.Add(new("league", sv.LeaguePoints));
                    if (sv.SaveRevision >= 2)
                        balances.Add(new("blueberry", sv.BlueberryPoints));
                    break;
                case SAV9ZA za:
                    if (za.Blocks.HasBlock(SaveBlockAccessor9ZA.KTicketPointsZARoyale))
                        balances.Add(new("royale", za.TicketPointsRoyale));
                    if (za.Blocks.HasBlock(SaveBlockAccessor9ZA.KTicketPointsZARoyaleInfinite))
                        balances.Add(new("infinite", za.TicketPointsRoyaleInfinite));
                    if (za.Blocks.HasBlock(SaveBlockAccessor9ZA.KHyperspaceSurveyPoints))
                        balances.Add(new("survey", za.GetValue<uint>(SaveBlockAccessor9ZA.KHyperspaceSurveyPoints)));
                    break;
            }
        }
        if (inventory)
        {
            var names = strings.GetItemStrings(sav.Context);
            foreach (var pouch in sav.Inventory.Pouches)
            {
                foreach (var group in pouch.Items.Where(i => i.Index > 0 && i.Count > 0).GroupBy(i => i.Index).OrderBy(g => g.Key))
                {
                    var id = group.Key;
                    var name = (uint)id < names.Length ? names[id] : "";
                    items.Add(new(pouch.Type.ToString(), id, string.IsNullOrWhiteSpace(name) ? $"#{id}" : name, group.Sum(i => (long)i.Count)));
                }
            }
        }
        return new(balances, items);
    }

    internal static string CurrencyName(string key, int language) => (key, language) switch
    {
        ("money", 9) => "金钱", ("money", 10) => "金錢", ("money", _) => "Money",
        ("battle", 9 or 10) => "对战点数 BP", ("battle", _) => "Battle Points (BP)",
        ("watts", 9 or 10) => "瓦特 W", ("watts", _) => "Watts (W)",
        ("merit", 9 or 10) => "友好点数 MP", ("merit", _) => "Merit Points (MP)",
        ("league", 9 or 10) => "联盟支付点 LP", ("league", _) => "League Points (LP)",
        ("blueberry", 9 or 10) => "蓝乐活 BP", ("blueberry", _) => "Blueberry Points (BP)",
        ("royale", 9 or 10) => "Z-A 对战券点数", ("royale", _) => "Z-A Royale ticket points",
        ("infinite", 9 or 10) => "无限对战券点数", ("infinite", _) => "Infinite Royale ticket points",
        ("survey", 9 or 10) => "异次元调查点数", ("survey", _) => "Hyperspace survey points",
        _ => key,
    };
    internal static string PouchName(string key, int language) => language is not (9 or 10) ? key : key switch
    {
        "Items" => "道具", "KeyItems" => "重要道具", "TMHMs" => "招式学习器",
        "Medicine" => "回复道具", "Berries" => "树果", "Balls" => "精灵球",
        "BattleItems" => "战斗道具", "Treasures" => "宝物", "Ingredients" => "食材",
        "Candy" => "糖果", "ZCrystals" => "Z纯晶", "Clothing" => "服饰",
        "Materials" => "材料", "Picnic" => "野餐用品", "TeraShards" => "太晶碎块",
        _ => key,
    };
}
internal sealed record TrainerCurrencyRow(string Key, long Value);
internal sealed record TrainerInventoryRow(string Pouch, int ItemId, string Name, long Count);
