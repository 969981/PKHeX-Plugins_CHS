# PKHeX-Plugins 项目结构与功能说明

> 本文档详细介绍了 PKHeX-Plugins (santacrab2 分支) 项目的目录结构与各模块功能。

---

## 📋 目录

- [项目概述](#项目概述)
- [解决方案结构](#解决方案结构)
- [目录树总览](#目录树总览)
- [各模块详细说明](#各模块详细说明)
  - [AutoLegalityMod (插件主体)](#autolegalitymod-插件主体)
  - [PKHeX.Core.AutoMod (核心自动合法化引擎)](#pkhexcoreautomod-核心自动合法化引擎)
  - [PKHeX.Core.Enhancements (增强功能库)](#pkhexcoreenhancements-增强功能库)
  - [PKHeX.Core.Injection (实时注入模块)](#pkhexcoreinjection-实时注入模块)
  - [AutoModTests (单元测试)](#automodtests-单元测试)
  - [Doc (文档)](#doc-文档)

---

## 项目概述

**PKHeX-Plugins** 是 [PKHeX](https://github.com/kwsch/PKHeX) 存档编辑器的插件集合，提供以下核心能力：

- **自动合法化 (Auto Legality Mod, ALM)**：自动将 Showdown 格式的宝可梦数据转化为合法的游戏内宝可梦。
- **实时远程编辑 (LiveHeX)**：通过 SysBot/NTR 协议与 Switch/3DS 主机实时通信，读写存档数据。
- **批量工具 (Custom Tools)**：批量更换训练家信息、批量合法化、转蛋、生成宝可梦报告等实用工具。
- **活体图鉴 (Living Dex)**：一键生成完整活体图鉴、闪光图鉴等。
- **Smogon 集成**：从 Smogon 获取推荐配置并生成宝可梦。

---

## 解决方案结构

项目由以下 **4 个主要项目 + 1 个测试项目** 组成：

| 项目 | 类型 | 说明 |
|------|------|------|
| `AutoLegalityMod` | WinForms 插件 (DLL) | 插件 UI、菜单注册、设置管理 |
| `PKHeX.Core.AutoMod` | 类库 (DLL) | 合法化核心逻辑，无 UI 依赖 |
| `PKHeX.Core.Enhancements` | 类库 (DLL) | 增强功能（Smogon、队伍解析等） |
| `PKHeX.Core.Injection` | 类库 (DLL) | LiveHeX 远程注入通信协议 |
| `AutoModTests` | 测试项目 | xUnit 单元测试与集成测试 |

---

## 目录树总览

```
PKHeX-Plugins-santacrab2/
│
├── 📄 PKHeX-Plugins.slnx                  # 解决方案文件
├── 📄 Directory.Build.props                # 全局构建属性
├── 📄 README.md                            # 项目说明
├── 📄 LICENSE                              # MIT 许可证
├── 📄 CODE_OF_CONDUCT.md                   # 行为准则
├── 📄 CONTRIBUTING.md                      # 贡献指南
├── 📄 azure-pipelines.yml                  # CI/CD 管道配置
├── 📄 setup_stable.ps1                     # 稳定版环境搭建脚本
├── 📄 setup_bleedingedge.ps1               # 前沿版环境搭建脚本
│
├── 📁 AutoLegalityMod/                     # 🔌 插件主体 (WinForms UI)
│   ├── 📄 AutoModPlugins.csproj            #    项目文件
│   ├── 📄 PluginSettings.cs                #    全局插件设置
│   ├── 📄 app.config                       #    应用配置
│   ├── 📄 FodyWeavers.xml                  #    Fody IL 编织配置
│   │
│   ├── 📁 GUI/                             #    用户界面
│   │   ├── 📄 ShowdownSetLoader.cs         #       Showdown 格式导入 UI
│   │   ├── 📄 LiveHexUI.cs                 #       LiveHeX 远程编辑 UI
│   │   ├── 📄 LiveHexUI.Designer.cs        #       LiveHeX UI 设计器代码
│   │   ├── 📄 ALMSettings.cs               #       ALM 设置窗口
│   │   ├── 📄 ALMError.cs                  #       错误对话框
│   │   ├── 📄 ALMStatusBar.cs              #       状态栏组件
│   │   ├── 📄 SimpleHexEditor.cs           #       简易 Hex 编辑器
│   │   ├── 📄 RandomMetDateModifier.cs     #       随机相遇日期修改器
│   │   ├── 📄 BoxReportDialog.cs           #       盒子报告对话框
│   │   ├── 📄 ReportDataCollector.cs       #       报告数据采集器
│   │   ├── 📄 WinFormsTranslator.cs        #       多语言翻译系统
│   │   ├── 📄 WinFormsUtil.cs              #       WinForms 工具类
│   │   │
│   │   └── 📁 BoxReport/                   #       盒子报告生成模块
│   │       ├── 📄 BoxReportGenerator.cs     #          报告生成器 (核心)
│   │       ├── 📄 BoxReportGenerator.Markdown.cs  #   Markdown 格式导出
│   │       ├── 📄 BoxReportGenerator.PDF.cs       #   PDF 格式导出
│   │       ├── 📄 BoxReportGenerator.DOCX.cs      #   DOCX 格式导出
│   │       ├── 📄 BoxReportGenerator.Image.cs     #   图片格式导出
│   │       ├── 📄 BoxReportOptions.cs       #          报告选项配置
│   │       ├── 📄 BoxReportResult.cs        #          报告结果枚举
│   │       ├── 📄 PokemonReportEntry.cs     #          宝可梦报告条目模型
│   │       └── 📄 CjkFontResolver.cs       #          CJK 字体解析器
│   │
│   ├── 📁 Plugins/                         #    插件注册与功能入口
│   │   ├── 📄 AutoModPlugin.cs             #       主插件入口 (菜单注册)
│   │   ├── 📄 PasteImporter.cs             #       粘贴导入器
│   │   ├── 📄 SmogonGenner.cs              #       Smogon 套装生成
│   │   ├── 📄 URLGenning.cs                #       URL 生成器
│   │   ├── 📄 LegalizeBoxes.cs             #       批量合法化盒子
│   │   ├── 📄 LivingDex.cs                 #       活体图鉴生成
│   │   ├── 📄 TransferLivingDex.cs         #       传送活体图鉴
│   │   ├── 📄 ExportBoxToShowdown.cs       #       导出盒子为 Showdown
│   │   ├── 📄 LiveHex.cs                   #       LiveHeX 插件入口
│   │   ├── 📄 ApplyOTToAllBoxes.cs         #       批量应用训练家信息
│   │   ├── 📄 OTReplacer.cs                #       训练家信息替换器
│   │   ├── 📄 TrainerTemplates.cs           #       训练家模板管理
│   │   ├── 📄 MGDBDownloader.cs            #       神秘礼物数据库下载
│   │   ├── 📄 PKSMBankPlugin.cs            #       PKSM Bank 支持
│   │   ├── 📄 SettingsEditor.cs            #       设置编辑器
│   │   │
│   │   └── 📁 CustomTools/                 #       自定义批量工具集
│   │       ├── 📄 CustomTools.cs            #          工具菜单注册
│   │       ├── 📄 CustomTools.Util.cs       #          工具通用方法
│   │       ├── 📄 CustomTools.OT.cs         #          批量修改训练家
│   │       ├── 📄 CustomTools.Gender.cs     #          批量修改性别
│   │       ├── 📄 CustomTools.ConvertToEgg.cs #        批量转蛋
│   │       ├── 📄 CustomTools.Legalize.cs   #          批量合法化
│   │       ├── 📄 CustomTools.MetDate.cs    #          批量修改日期
│   │       ├── 📄 CustomTools.Relearn.cs    #          批量重学技能
│   │       ├── 📄 CustomTools.Ribbons.cs    #          批量修改缎带
│   │       ├── 📄 CustomTools.SmartStat.cs  #          智能个体值调整
│   │       ├── 📄 CustomTools.Tracker.cs    #          清除追踪器
│   │       ├── 📄 CustomTools.Trash.cs      #          清除垃圾字节
│   │       ├── 📄 CustomTools.Completionist.cs #      完美主义者模式
│   │       └── 📄 CustomTools.BoxReport.cs  #          盒子报告入口
│   │
│   ├── 📁 Resources/                       #    静态资源
│   │   ├── 📁 text/                        #       多语言翻译文件
│   │   │   ├── 📄 almlang_de.txt           #          德语
│   │   │   ├── 📄 almlang_en.txt           #          英语
│   │   │   ├── 📄 almlang_es.txt           #          西班牙语
│   │   │   ├── 📄 almlang_fr.txt           #          法语
│   │   │   ├── 📄 almlang_it.txt           #          意大利语
│   │   │   ├── 📄 almlang_ja.txt           #          日语
│   │   │   ├── 📄 almlang_ko.txt           #          韩语
│   │   │   ├── 📄 almlang_zh-Hans.txt      #          简体中文
│   │   │   └── 📄 almlang_zh-Hant.txt      #          繁体中文
│   │   ├── 📁 img/                         #       图片资源
│   │   └── 📁 scripts/                     #       辅助脚本
│   │
│   └── 📁 Properties/                      #    程序集属性
│
├── 📁 PKHeX.Core.AutoMod/                  # ⚙️ 核心自动合法化引擎
│   ├── 📄 PKHeX.Core.AutoMod.csproj        #    项目文件
│   │
│   ├── 📁 AutoMod/                         #    自动合法化核心
│   │   ├── 📄 APILegality.cs               #       合法化 API 入口 (核心)
│   │   ├── 📄 AutoModErrorCode.cs          #       错误码定义
│   │   │
│   │   ├── 📁 Legalization/                #       合法化处理
│   │   │   ├── 📄 Legalizer.cs             #          合法化器 (主流程)
│   │   │   ├── 📄 LegalEdits.cs            #          合法编辑操作
│   │   │   ├── 📄 LegalizationResult.cs    #          合法化结果
│   │   │   ├── 📄 ShowdownEdits.cs         #          Showdown 数据编辑
│   │   │   ├── 📄 SimpleEdits.cs           #          简单编辑操作
│   │   │   └── 📄 AbilityRequest.cs        #          特性请求处理
│   │   │
│   │   ├── 📁 Regeneration/                #       宝可梦重新生成
│   │   │   ├── 📄 RegenTemplate.cs         #          重生模板
│   │   │   ├── 📄 RegenTemplateExtensions.cs #        模板扩展方法
│   │   │   ├── 📄 RegenSet.cs              #          重生配置集
│   │   │   ├── 📄 RegenSetting.cs          #          重生设置
│   │   │   └── 📄 RegenUtil.cs             #          重生工具方法
│   │   │
│   │   ├── 📁 Trainers/                    #       训练家数据管理
│   │   │   ├── 📄 TrainerSettings.cs       #          训练家设置
│   │   │   ├── 📄 PokeTrainerDetails.cs    #          训练家详细信息
│   │   │   └── 📄 GameVersionPriorityType.cs #        版本优先级枚举
│   │   │
│   │   ├── 📁 Seeds/                       #       种子数据
│   │   │
│   │   ├── 📁 Util/                        #       工具方法
│   │   │   ├── 📄 Version.cs               #          版本管理
│   │   │   ├── 📄 InternalNetUtil.cs       #          内部网络工具
│   │   │   ├── 📄 LivingDexUtils.cs        #          活体图鉴工具
│   │   │   └── 📄 SettingsUtil.cs          #          设置工具
│   │   │
│   │   └── 📁 doc/                         #       内部文档
│   │
│   ├── 📁 Enhancements/                    #    增强功能
│   │   ├── 📄 ModLogic.cs                  #       增强逻辑入口
│   │   ├── 📄 Aesthetics.cs               #       外观美化 (闪光、球种等)
│   │   ├── 📄 BattleTemplateLegality.cs   #       对战模板合法性检查
│   │   ├── 📄 SmogonSetGenerator.cs       #       Smogon 配置生成器
│   │   ├── 📄 GlyphLegality.cs            #       字形合法性检查
│   │   └── 📄 EasterEggs.cs               #       彩蛋功能
│   │
│   └── 📁 deps/                            #    依赖项
│
├── 📁 PKHeX.Core.Enhancements/             # 🌟 增强功能库
│   ├── 📄 PKHeX.Core.Enhancements.csproj   #    项目文件
│   │
│   ├── 📁 Enhancements/                    #    增强功能
│   │   ├── 📄 EventsGallery.cs             #       活动画廊 (神秘礼物)
│   │   ├── 📄 NetUtil.cs                   #       网络工具
│   │   ├── 📄 PKMPreview.cs               #       宝可梦预览
│   │   └── 📄 PKSMUtil.cs                  #       PKSM Bank 工具
│   │
│   └── 📁 Teams/                           #    队伍管理
│       ├── 📄 ShowdownTeamSet.cs           #       Showdown 队伍集
│       ├── 📄 ShowdownUtil.cs              #       Showdown 工具方法
│       └── 📄 TeamPasteInfo.cs             #       队伍粘贴信息
│
├── 📁 PKHeX.Core.Injection/                # 💉 实时注入模块 (LiveHeX)
│   ├── 📄 PKHeX.Core.Injection.csproj      #    项目文件
│   ├── 📄 BlockData.cs                     #    存档 Block 数据结构
│   │
│   ├── 📁 BotController/                   #    Bot 控制器
│   │   ├── 📄 ICommunicator.cs             #       通信接口定义
│   │   ├── 📄 LiveHexController.cs         #       LiveHeX 控制器
│   │   ├── 📄 PokeSysBotMini.cs            #       SysBot 精简版
│   │   ├── 📄 NTRAPIFramework.cs           #       NTR API 框架
│   │   ├── 📄 SwitchCommand.cs             #       Switch 命令集
│   │   ├── 📄 Decoder.cs                   #       数据解码器
│   │   └── 📁 Controllers/                 #       具体控制器实现
│   │       ├── 📄 NTRClient.cs             #          NTR 客户端 (3DS)
│   │       ├── 📄 SysBotMini.cs            #          SysBot 网络版
│   │       └── 📄 UsbBotMini.cs            #          SysBot USB 版
│   │
│   ├── 📁 Protocols/                       #    通信协议
│   │   ├── 📄 LPBDSP.cs                    #       晶灿钻石/明亮珍珠协议
│   │   ├── 📄 LPBasic.cs                   #       基础协议
│   │   ├── 📄 LPLGPE.cs                    #       Let's Go 皮卡丘/伊布协议
│   │   └── 📄 LPPointer.cs                #       指针协议 (剑盾/朱紫等)
│   │
│   ├── 📁 LiveHeXOffsets/                  #    内存偏移量
│   │   ├── 📄 RamOffsets.cs                #       RAM 偏移量映射
│   │   ├── 📄 Offsets8.cs                  #       第8世代偏移量
│   │   └── 📄 LiveHeXBlocks.cs             #       LiveHeX Block 定义
│   │
│   ├── 📁 Enums/                           #    枚举定义
│   │   ├── 📄 LiveHeXVersion.cs            #       LiveHeX 版本枚举
│   │   ├── 📄 LiveHeXValidation.cs         #       验证枚举
│   │   ├── 📄 SwitchButton.cs              #       Switch 按键枚举
│   │   └── 📄 SwitchStick.cs              #       Switch 摇杆枚举
│   │
│   ├── 📁 InjectionBase/                   #    注入基础类
│   │   └── 📄 InjectionBase.cs             #       注入基类 (读写主机内存)
│   │
│   └── 📁 Util/                            #    工具方法
│       ├── 📄 InjectionUtil.cs             #       注入工具方法
│       └── 📄 ArrayUtil.cs                 #       数组工具方法
│
├── 📁 AutoModTests/                        # 🧪 单元测试
│   ├── 📄 AutoModTests.csproj              #    测试项目文件
│   ├── 📄 TestUtil.cs                      #    测试工具方法
│   ├── 📄 FeatureMonitor.cs                #    功能监控
│   │
│   ├── 📄 AlphaShinyDiagnosticTests.cs     #    Alpha/闪光诊断测试
│   ├── 📄 BoxReportGeneratorTests.cs       #    盒子报告生成测试
│   ├── 📄 CollectionDemoTests.cs           #    集合演示测试
│   ├── 📄 ConvertToEggTests.cs             #    转蛋功能测试
│   ├── 📄 CustomToolsUtilTests.cs          #    自定义工具测试
│   ├── 📄 EggTests.cs                      #    蛋生成测试
│   ├── 📄 FeatureTests.cs                  #    特性功能测试
│   ├── 📄 GenderEditTests.cs              #    性别编辑测试
│   ├── 📄 LegalityTests.cs                #    合法性测试
│   ├── 📄 LivingDexTests.cs               #    活体图鉴测试
│   ├── 📄 LivingDexPerformanceTests.cs    #    活体图鉴性能测试
│   ├── 📄 LocalizationTests.cs            #    本地化测试
│   ├── 📄 LogicTests.cs                   #    逻辑测试
│   ├── 📄 MightiestEncounterTests.cs      #    最强太晶团测试
│   ├── 📄 PerformanceSimulation.cs        #    性能模拟测试
│   ├── 📄 ShinyEggDexTests.cs             #    闪光蛋图鉴测试
│   ├── 📄 ShowdownSetGenningTests.cs      #    Showdown 生成测试
│   ├── 📄 SmartStatTests.cs               #    智能个体值测试
│   ├── 📄 SpecificGameTests.cs            #    特定游戏测试
│   ├── 📄 TeamTests.cs                    #    队伍测试
│   ├── 📄 TrackerClearTests.cs            #    清除追踪器测试
│   ├── 📄 TransferDexTests.cs             #    传送图鉴测试
│   ├── 📄 WebSetFetch.cs                  #    网络配置获取测试
│   │
│   ├── 📁 ShowdownSets/                    #    Showdown 测试数据集
│   ├── 📁 Legality/                        #    合法性测试数据
│   ├── 📁 Output/                          #    测试输出
│   └── 📁 TestResults/                     #    测试结果
│
├── 📁 Doc/                                 # 📖 项目文档
│   ├── 📁 DevGuide/                        #    开发者指南
│   ├── 📁 UserGuide/                       #    用户使用指南
│   ├── 📁 CoreLogic/                       #    核心逻辑文档
│   ├── 📁 Bug_fix/                         #    Bug 修复记录
│   ├── 📁 ChangeLog/                       #    更新日志
│   └── 📁 Showdown/                        #    Showdown 相关文档
│
├── 📁 .github/                             # GitHub 配置 (Actions, Issue 模板等)
│
└── 📁 pkNX.Tests/                          # pkNX 相关测试
```

---

## 各模块详细说明

### AutoLegalityMod (插件主体)

这是用户直接交互的 **WinForms 插件层**，负责在 PKHeX 中注册菜单、处理 UI 交互、加载设置。

#### 核心功能

| 功能 | 入口文件 | 说明 |
|------|----------|------|
| 插件注册 | `AutoModPlugin.cs` | 注册所有菜单项到 PKHeX |
| Showdown 导入 | `ShowdownSetLoader.cs` | 从 Showdown 格式文本生成合法宝可梦 |
| LiveHeX 编辑 | `LiveHexUI.cs` | 远程实时读写 Switch/3DS 存档 |
| 盒子报告 | `BoxReportDialog.cs` + `BoxReport/` | 生成 Markdown/PDF/DOCX/Image 多格式报告 |
| 批量工具 | `CustomTools/` | 批量 OT 替换、转蛋、性别修改等 |
| 设置管理 | `PluginSettings.cs` | 全局插件设置读写 |
| 多语言 | `WinFormsTranslator.cs` + `Resources/text/` | 支持 9 种语言 |

#### 自定义工具 (CustomTools) 清单

| 工具 | 文件 | 功能描述 |
|------|------|----------|
| OT 替换 | `CustomTools.OT.cs` | 批量替换盒子中宝可梦的训练家信息 |
| 性别修改 | `CustomTools.Gender.cs` | 批量修改宝可梦性别 |
| 转蛋 | `CustomTools.ConvertToEgg.cs` | 将宝可梦批量转化为蛋 |
| 合法化 | `CustomTools.Legalize.cs` | 批量合法化选中的盒子 |
| 日期修改 | `CustomTools.MetDate.cs` | 批量修改相遇日期 |
| 重学技能 | `CustomTools.Relearn.cs` | 批量设置重学技能 |
| 缎带修改 | `CustomTools.Ribbons.cs` | 批量修改缎带 |
| 智能个体值 | `CustomTools.SmartStat.cs` | 智能调整个体值为最佳合法值 |
| 追踪器清除 | `CustomTools.Tracker.cs` | 清除 Home 追踪器数据 |
| 垃圾清除 | `CustomTools.Trash.cs` | 清除垃圾字节 |
| 完美主义者 | `CustomTools.Completionist.cs` | 完美主义者模式 (全缎带等) |
| 盒子报告 | `CustomTools.BoxReport.cs` | 生成盒子信息报告 |

---

### PKHeX.Core.AutoMod (核心自动合法化引擎)

这是 **无 UI 依赖** 的核心引擎，负责将 Showdown 格式数据转化为合法宝可梦的所有逻辑。

#### 架构层次

```mermaid
graph TD
    A[APILegality.cs<br/>合法化 API 入口] --> B[Legalizer.cs<br/>合法化主流程]
    B --> C[ShowdownEdits.cs<br/>Showdown 数据编辑]
    B --> D[SimpleEdits.cs<br/>简单属性编辑]
    B --> E[LegalEdits.cs<br/>合法性编辑]
    A --> F[RegenTemplate.cs<br/>重生模板]
    F --> G[RegenSet.cs<br/>重生配置]
    F --> H[RegenUtil.cs<br/>重生工具]
    A --> I[TrainerSettings.cs<br/>训练家设置]
    A --> J[Aesthetics.cs<br/>外观美化]
    A --> K[SmogonSetGenerator.cs<br/>Smogon 配置生成]
```

#### 子模块说明

| 子模块 | 说明 |
|--------|------|
| **Legalization/** | 合法化处理流程：将不合法的宝可梦数据修正为合法 |
| **Regeneration/** | 宝可梦重新生成：基于模板从头生成合法宝可梦 |
| **Trainers/** | 训练家数据管理：管理生成宝可梦时使用的训练家信息 |
| **Util/** | 工具方法：版本管理、网络请求、活体图鉴等辅助功能 |

---

### PKHeX.Core.Enhancements (增强功能库)

提供 Smogon 集成、队伍管理、PKSM Bank 互操作等增强功能。

| 文件 | 功能 |
|------|------|
| `EventsGallery.cs` | 从网络下载并管理活动/神秘礼物数据 |
| `NetUtil.cs` | 网络请求封装 |
| `PKMPreview.cs` | 宝可梦预览信息生成 |
| `PKSMUtil.cs` | PKSM Bank 文件格式互操作 |
| `ShowdownTeamSet.cs` | Showdown 队伍套装解析与管理 |
| `ShowdownUtil.cs` | Showdown 格式转换工具 |
| `TeamPasteInfo.cs` | 队伍 Paste 信息解析 |

---

### PKHeX.Core.Injection (实时注入模块)

实现与 Nintendo Switch / 3DS 主机的 **实时内存通信**，是 LiveHeX 功能的底层支撑。

#### 通信架构

```mermaid
graph LR
    A[LiveHexUI<br/>用户界面] --> B[LiveHexController<br/>控制器]
    B --> C[ICommunicator<br/>通信接口]
    C --> D[SysBotMini<br/>网络版]
    C --> E[UsbBotMini<br/>USB 版]
    C --> F[NTRClient<br/>3DS]
    B --> G[InjectionBase<br/>注入基类]
    G --> H[LPBDSP<br/>钻石珍珠]
    G --> I[LPPointer<br/>剑盾/朱紫]
    G --> J[LPLGPE<br/>Let's Go]
    G --> K[LPBasic<br/>基础协议]
```

#### 支持的游戏

| 协议文件 | 支持游戏 |
|----------|----------|
| `LPPointer.cs` | 宝可梦 剑/盾、阿尔宙斯、朱/紫 |
| `LPBDSP.cs` | 宝可梦 晶灿钻石/明亮珍珠 |
| `LPLGPE.cs` | 宝可梦 Let's Go 皮卡丘/伊布 |
| `LPBasic.cs` | 基础通用协议 |

#### 通信方式

| 控制器 | 说明 |
|--------|------|
| `SysBotMini.cs` | 通过网络 (TCP) 连接 Switch 上的 sys-botbase |
| `UsbBotMini.cs` | 通过 USB 连接 Switch 上的 sys-botbase |
| `NTRClient.cs` | 通过 NTR CFW 连接 3DS |

---

### AutoModTests (单元测试)

基于 **xUnit** 测试框架，覆盖项目核心功能。

| 测试分类 | 测试文件 | 覆盖内容 |
|----------|----------|----------|
| 合法化核心 | `LegalityTests.cs`, `ShowdownSetGenningTests.cs` | Showdown 解析与合法化 |
| 活体图鉴 | `LivingDexTests.cs`, `LivingDexPerformanceTests.cs` | 图鉴生成正确性与性能 |
| 蛋生成 | `EggTests.cs`, `ConvertToEggTests.cs`, `ShinyEggDexTests.cs` | 蛋转换与闪光蛋 |
| Alpha/闪光 | `AlphaShinyDiagnosticTests.cs` | PA8/PA9 Alpha 闪光属性 |
| 批量工具 | `CustomToolsUtilTests.cs`, `GenderEditTests.cs` | 自定义工具集 |
| 盒子报告 | `BoxReportGeneratorTests.cs` | 多格式报告生成 |
| 个体值 | `SmartStatTests.cs` | 智能个体值计算 |
| 追踪器 | `TrackerClearTests.cs` | Home 追踪器清除 |
| 传送图鉴 | `TransferDexTests.cs` | 跨世代传送 |
| 本地化 | `LocalizationTests.cs` | 多语言翻译完整性 |
| 队伍 | `TeamTests.cs`, `WebSetFetch.cs` | 队伍解析与网络获取 |
| 特定游戏 | `SpecificGameTests.cs`, `MightiestEncounterTests.cs` | 特定世代/活动兼容性 |

---

## 🔗 项目依赖关系

```mermaid
graph BT
    A[AutoLegalityMod<br/>插件 UI] --> B[PKHeX.Core.AutoMod<br/>合法化引擎]
    A --> C[PKHeX.Core.Enhancements<br/>增强功能]
    A --> D[PKHeX.Core.Injection<br/>远程注入]
    A --> E[PKHeX.WinForms<br/>PKHeX 主程序]
    B --> F[PKHeX.Core<br/>PKHeX 核心库]
    C --> F
    D --> F
    T[AutoModTests<br/>单元测试] --> B
    T --> C
```

> **注意：** `PKHeX.Core` 和 `PKHeX.WinForms` 是外部依赖 (来自 PKHeX 主项目)，不包含在本仓库中。

---

*文档生成日期：2026-02-14*
