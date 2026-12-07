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
            void AddBlock(SCBlockAccessor accessor, uint key, string label)
            {
                if (accessor.TryGetBlock(key, out var block) && block.Type == SCTypeCode.UInt32)
                    balances.Add(new(label, (uint)block.GetValue()));
            }
            switch (sav)
            {
                case SAV8LA la: AddBlock(la.Blocks, SaveBlockAccessor8LA.KMoney, "money"); break;
                case SAV9SV sv: AddBlock(sv.Blocks, SaveBlockAccessor9SV.KMoney, "money"); break;
                case SAV9ZA za: AddBlock(za.Blocks, SaveBlockAccessor9ZA.KMoney, "money"); break;
                default: balances.Add(new("money", sav.Money)); break;
            }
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
                    AddBlock(la.Blocks, SaveBlockAccessor8LA.KMeritCurrent, "merit");
                    break;
                case SAV9SV sv:
                    AddBlock(sv.Blocks, SaveBlockAccessor9SV.KLeaguePoints, "league");
                    if (sv.SaveRevision >= 2)
                        AddBlock(sv.Blocks, SaveBlockAccessor9SV.KBlueberryPoints, "blueberry");
                    break;
                case SAV9ZA za:
                    AddBlock(za.Blocks, SaveBlockAccessor9ZA.KTicketPointsZARoyale, "royale");
                    AddBlock(za.Blocks, SaveBlockAccessor9ZA.KTicketPointsZARoyaleInfinite, "infinite");
                    AddBlock(za.Blocks, SaveBlockAccessor9ZA.KHyperspaceSurveyPoints, "survey");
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
        "BattleItems" => "战斗道具", "Treasure" or "Treasures" => "宝物", "Ingredients" => "食材",
        "Candy" => "糖果", "ZCrystals" => "Z纯晶", "Clothing" => "服饰",
        "Materials" => "材料", "Picnic" => "野餐用品", "TeraShards" => "太晶碎块",
        _ => key,
    };
}
internal sealed record TrainerCurrencyRow(string Key, long Value);
internal sealed record TrainerInventoryRow(string Pouch, int ItemId, string Name, long Count);
