# 活体图鉴生成原理解析 (Living Dex Generation)

本文档分析了 AutoLegalityMod 如何批量生成全图鉴（Living Dex）的宝可梦数据。该功能的核心逻辑位于 `PKHeX.Core.AutoMod\Enhancements\ModLogic.cs` 中。

## 1. 触发入口 (Entry Point)

当用户点击菜单中的 "Generate Living Dex" 时，插件执行 `LivingDex.cs` 中的 `GenLivingDex` 方法：

```csharp
// LivingDex.cs
private async void GenLivingDex(object? sender, EventArgs e)
{
    // 1. 弹出确认框 (Alt键检测是否生成蛋)
    // 2. 启动后台任务调用生成逻辑
    var dex = await Task.Run(() => egg ? sav.GenerateLivingEggDex(...) : sav.GenerateLivingDex(...));
    
    // 3. 将生成的宝可梦填充到盒子 (IngestToBoxes)
    // 4. 处理放不下的宝可梦 (导出到文件夹)
}
```

---

## 2. 核心生成算法 (Core Algorithm)

核心方法是 `ModLogic.GenerateLivingDex`。它按个人表顺序流式处理目标，并通过回调逐个输出结果；这样可以保持 `TargetResults`、失败记录和盒子写入顺序一致。

### A. 遍历与筛选 (Iteration & Filtering)
程序顺序遍历整个图鉴 ID 范围 (1 到 MaxSpeciesID)：

```csharp
// ModLogic.cs
for (var id = 1; id <= personal.MaxSpeciesID; id++)
{
    var s = (ushort)id;
    // 1. 检查物种是否存在于当前游戏中
    if (!personal.IsSpeciesInGame(s)) continue;

    // 2. 确定形态数量 (Form Count)
    // 如果配置为 IncludeForms，则尝试生成所有形态；否则根据版本智能选择"基础形态"
    var numForms = personal[s].FormCount;
    // ...
}
```

### B. 形态选择 (Form Selection)
为了确保生成的宝可梦在当前游戏合法，程序有一个智能的形态选择逻辑 `GetBaseForm`：
*   **区域形态支持**: 如果你在玩《宝可梦 剑》，它会自动选择喵喵的伽勒尔形态 (Form 2) 而不是关都形态 (Form 1)，除非你特别配置了包含所有形态。
*   **无效形态过滤**: 自动跳过战斗形态（如 Mega 进化）、合体形态（如奈克洛兹玛黄昏之鬃）或当前游戏不支持的图腾形态。

### C. 合法化生成 (Legalization via Encounter)
对于每一个确定的 (Species, Form) 组合，程序调用 `AddPKM` -> `GetRandomEncounter`：

1.  **构建模板**: 创建一个空白 PKM，设置好物种、形态、性别和可能的专属道具（如苍响的腐朽之剑）。
2.  **转 ShowdownSet**: 将这个半成品的 PKM 转换为 Showdown 文本格式。
    *   *自动附加属性*: 根据配置自动在文本中添加 `Shiny: Yes` 或 `Alpha: Yes` (PLA)。
3.  **API 调用**: 将这个 Showdown 文本传给 `APILegality` (即常用的 AutoMod 核心)。
    ```csharp
    var almres = tr.TryAPIConvert(set, t);
    ```
    这步操作会去数据库寻找一个合法的遭遇（Encounter），并生成最终合法的 PKM 数据。

### D. 目标结果与流式输出 (Results & Streaming)
每个实际纳入的 `(Species, Form, FormArgument)` 都会产生一个 `LivingDexTargetResult`。成功结果通过 `Action<PKM>` 流式输出；失败结果保留失败原因和最终合法性报告。`Summary.Generated` 必须与回调数量一致，目标键和输出键必须唯一。

### E. 跨世代形态回退 (Compatible Transfer Fallback)
当目标版本的原生遭遇表无法提供一个仍可合法保存的形态时，生成器会尝试兼容来源：

* Vivillon 家族图案从 Gen6/Gen7 选择符合 3DS 地区规则的来源训练家，规范化请求图案后再转入目标格式。
* SW/SH 的 Zygarde 形态 0/1 从 Gen7 转入，并设置合法的当前处理人状态。
* 目标版本无法保存的形态（例如 Gen7 Original Color Magearna 形态 1，以及 ZA 中已知的非盒装形态）在目标枚举阶段跳过，不伪造失败目标。

完整矩阵、红绿测试记录和命令见 [全系列全图鉴生成验证记录_2026-07-30.md](../Testing/全系列全图鉴生成验证记录_2026-07-30.md)。

---

## 3. 填充盒子 (Ingest To Boxes)

生成列表后，`LivingDex.IngestToBoxes` 将它们放入盒子：
*   它会跳过被“覆盖保护”的槽位。
*   如果当前存档装不下，多余的宝可梦会被收集起来，提示用户保存为本地文件。

## 4. 总结

全活体图鉴生成实际上是 **Showdown 导入逻辑的批量自动化版本**。它不是凭空创造数据，而是为每一个图鉴编号构建一个“虚拟的 Showdown Set”，然后让 AutoLegalityMod 的核心引擎去寻找合法的遭遇来源。
