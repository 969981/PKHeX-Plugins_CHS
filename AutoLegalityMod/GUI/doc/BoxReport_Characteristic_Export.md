# BoxReport 个性导出说明

更新时间: 2026-06-26

## 目的

为盒子报告导出补充宝可梦的 `个性 (Characteristic)` 文本，并明确区分以下三个概念：

- `性格 (Nature)`: 影响能力修正的性格，可能存在薄荷修正后的 `能力性格`
- `个性 (Characteristic)`: 游戏内展示的个性短句，由个体值与相关算法推导
- `个性值 (PID)`: `Personality ID`，报告中仍以十六进制 `PID` 单独展示

## 当前实现

- `ReportDataCollector` 从 `PKM.Characteristic` 读取索引，并按导出语言解析本地化文本
- `Markdown / PDF / DOCX / Excel` 都会在基础信息区域导出 `个性`
- 不支持个性的旧世代个体会导出为空字符串，不额外伪造文案

## Excel 列位

Excel 数据表中，`个性` 列位于：

`性格 -> 个性 -> 性格修正 -> 能力性格`

这样可以把玩家最容易混淆的两个字段放在一起看。
