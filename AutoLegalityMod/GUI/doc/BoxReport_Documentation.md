# 梦想佳 (DreamHome) 宝可梦盒子报告工具

## 概述 (Overview)

宝可梦盒子报告工具是 PKHeX 梦想佳 (DreamHome) 插件的一部分，提供将宝可梦盒子数据导出为多种格式报告的功能。

## 功能特性 (Features)

### 1. 导出范围选择 (Export Scope)
- **当前宝可梦**: 仅导出主界面当前查看的宝可梦
- **当前队伍**: 导出队伍中的所有宝可梦
- **当前盒子**: 导出当前选中盒子内的所有宝可梦
- **全部盒子**: 导出存档内所有盒子中的宝可梦

### 2. 导出内容选项 (Content Options)
- **基础信息**: PID, 种类, 性格, 特性, 等级, 个体值 (IVs), 努力值 (EVs), 训练家信息
- **招式**: 四个招式及其 PP 值
- **精灵图片**: 宝可梦的盒子精灵图标
- **合法性报告**: 详细的合法性检测结果

### 3. 导出格式 (Export Formats)
- **Markdown (.md)**: 图文混排的文本报告，适合网页展示或笔记
- **PNG (.png)**: 卡片式汇总图片
- **PDF (.pdf)**: 便携式文档格式

### 4. 多语言支持 (Language Support)
支持 9 种语言:
- 简体中文 (CHS)
- 繁體中文 (CHT)
- English
- 日本語
- 한국어
- Français
- Deutsch
- Español
- Italiano

## 使用方法 (Usage)

1. 在 PKHeX 主界面打开存档文件
2. 点击菜单栏 **Tools > Custom Tools > Export Box Report**
3. 在弹出的对话框中:
   - 选择导出范围
   - 勾选需要包含的内容
   - 选择导出格式
   - 选择语言
4. 点击 **开始导出** 按钮
5. 选择保存目录
6. 等待导出完成

## 输出示例 (Output Examples)

### Markdown 格式
```markdown
# 宝可梦盒子报告 (Pokémon Box Report)

生成时间: 2025-01-15 10:30:00
共 30 只宝可梦

---

![Pikachu](report_assets/025_12345678.png)

## Pikachu ★ (Lv.50)

### 基础信息
- **PID**: `12345678`
- **性别**: ♂
- **性格**: Timid
- **特性**: Static
- **个体值 (IVs)**: 31/31/31/31/31/31
- **努力值 (EVs)**: 0/0/0/252/4/252
- **训练家**: Ash (TID: 12345, SID: 54321)

### 招式
- Thunderbolt (PP: 15)
- Quick Attack (PP: 30)
- Iron Tail (PP: 15)
- Volt Tackle (PP: 15)

### 合法性: ✅ 合法 (Legal)

---
```

### PNG 格式
生成的 PNG 图片为卡片式布局，每行显示 3 只宝可梦，包含:
- 精灵图片
- 基础信息
- 招式
- 合法性状态

### PDF 格式
PDF 文件包含与 PNG 相同的内容，但封装为 PDF 格式便于打印和分享。

## 技术说明 (Technical Notes)

### 依赖项 (Dependencies)
- `PKHeX.Core`: 核心功能库
- `PKHeX.Drawing.PokeSprite`: 精灵图片渲染
- `PKHeX.Drawing`: 基础绘图功能

### 类结构 (Class Structure)
- `BoxReportDialog`: WinForms 对话框，提供用户界面
- `BoxReportGenerator`: 核心报告生成逻辑
- `BoxReportOptions`: 报告配置选项
- `BoxReportResult`: 报告生成结果
- `PokemonReportEntry`: 单只宝可梦的报告数据

### PDF 生成说明
当前实现使用简化方式生成 PDF:
1. 首先生成 PNG 图片
2. 将图片转换为 JPEG
3. 嵌入到简单的 PDF 结构中

如需更复杂的 PDF 排版，建议使用专业 PDF 库如 iTextSharp 或 PdfSharp。

## 单元测试 (Unit Tests)

测试文件: `AutoModTests/BoxReportGeneratorTests.cs`

包含以下测试用例:
- `GetLanguageCode_ReturnsCorrectCode`: 测试语言代码转换
- `BoxReportOptions_DefaultValues_AreCorrect`: 测试选项默认值
- `PokemonReportEntry_DefaultValues_AreEmpty`: 测试条目默认值
- `BoxReportResult_DefaultValues_AreCorrect`: 测试结果默认值
- `GenerateReport_Markdown_CreatesFile`: 测试 Markdown 生成
- `GenerateReport_PNG_CreatesFile`: 测试 PNG 生成
- `GenerateReport_PDF_CreatesFile`: 测试 PDF 生成
- `GenerateReport_MultiplePokemon_CountsCorrectly`: 测试多宝可梦计数
- `GenerateReport_AllFormats_CreatesAllFiles`: 测试所有格式
- `GenerateReport_EmptyList_ReturnsZeroCount`: 测试空列表处理

运行测试:
```bash
dotnet test PKHeX-Plugins/PKHeX-Plugins-santacrab2/AutoModTests/AutoModTests.csproj
```

## 更新日志 (Changelog)

### v1.0.0 (2025-01-15)
- 初始版本
- 支持 Markdown, PNG, PDF 导出
- 支持 9 种语言
- 支持精灵图片导出
- 添加合法性报告功能

## 开发者信息 (Developer Info)

### 文件位置
- 对话框: `AutoLegalityMod/GUI/BoxReportDialog.cs`
- 生成器: `AutoLegalityMod/GUI/BoxReportGenerator.cs`
- 菜单集成: `AutoLegalityMod/Plugins/CustomTools/CustomTools.BoxReport.cs`
- 测试: `AutoModTests/BoxReportGeneratorTests.cs`

### 扩展开发
如需添加新的导出格式:
1. 在 `BoxReportOptions` 中添加新的布尔属性
2. 在 `BoxReportDialog.Designer.cs` 中添加对应的复选框
3. 在 `BoxReportGenerator.GenerateReport` 中添加格式处理逻辑
4. 添加对应的单元测试

## 许可证 (License)

本功能遵循 PKHeX 项目的开源许可证。
