# PKHeX-Plugins Project Structure and Module Documentation

本文档详细介绍了 `PKHeX-Plugins` (ALM) 项目的架构、各个模块的功能以及核心组件的作用。该项目主要为 SaveEditor (PKHeX) 提供自动合法化 (Auto Legality) 和 实时注入 (LiveHeX) 功能。

## 目录
- [PKHeX-Plugins Project Structure and Module Documentation](#pkhex-plugins-project-structure-and-module-documentation)
  - [目录](#目录)
  - [项目概览](#项目概览)
  - [项目结构](#项目结构)
  - [模块详解](#模块详解)
    - [AutoLegalityMod (插件入口与UI)](#autolegalitymod-插件入口与ui)
    - [PKHeX.Core.AutoMod (核心逻辑)](#pkhexcoreautomod-核心逻辑)
    - [PKHeX.Core.Injection (实时注入)](#pkhexcoreinjection-实时注入)
    - [PKHeX.Core.Enhancements (增强功能)](#pkhexcoreenhancements-增强功能)
  - [核心功能插件](#核心功能插件)

---

## 项目概览

`PKHeX-Plugins` 是一个针对 [PKHeX](https://github.com/kwsch/PKHeX) 的扩展集合。它最主要的功能是 **Auto Legality Mod (ALM)**，即根据给定的宝可梦数据（通常是 Showdown 格式或非法的 PKM 文件），自动生成一个合法的、数据匹配的宝可梦。此外，它还包含了 **LiveHeX**，允许通过 sys-bot-base 或 USB-Botbase 直接与运行游戏的 Switch/3DS 主机进行通信，通过内存读写来修改游戏存档。

## 项目结构

解决方案 `PKHeX-Plugins.sln` 包含以下主要项目：

| 项目名称                    | 描述                                                                                                           |
| :-------------------------- | :------------------------------------------------------------------------------------------------------------- |
| **AutoLegalityMod**         | 主插件项目。包含 GUI 界面代码、菜单项集成以及各个功能插件的具体实现。这是最终生成 `.dll` 供 PKHeX 加载的地方。 |
| **PKHeX.Core.AutoMod**      | 核心逻辑库。由 `AutoLegalityMod` 引用。包含合法化算法、训练家数据处理、Showdown 文本解析与生成等底层逻辑。     |
| **PKHeX.Core.Injection**    | 注入逻辑库。处理与游戏主机的通信（Socket/USB），实现内存读写指令（LiveHeX 功能的核心）。                       |
| **PKHeX.Core.Enhancements** | 提供一些额外的增强功能和扩展方法，辅助核心逻辑。                                                               |
| **AutoModTests**            | 单元测试项目，用于验证合法化逻辑的正确性。                                                                     |

---

## 模块详解

### AutoLegalityMod (插件入口与UI)
位于 `AutoLegalityMod/` 目录。
这是用户直接交互的层。它利用 PKHeX 的插件接口 (`IPlugin`) 将功能注入到主程序的 Tools 菜单中。

*   **Plugins/**: 包含具体的插件实现类。
    *   `AutoModPlugin.cs`: 核心插件入口，负责初始化菜单。
    *   `LiveHex.cs`: LiveHeX 功能的入口，处理连接和交互逻辑。
    *   `LegalizeBoxes.cs`: 批量合法化箱子的功能。
    *   `MGDBDownloader.cs`: 自动下载和更新 Mystery Gift 数据库。
    *   `URLGenning.cs`: 支持从特定 URL 生成宝可梦。
    *   `ExportBoxToShowdown.cs`: 将箱子里的宝可梦导出为 Showdown 文本。

*   **GUI/**: 包含插件的各种窗口界面（如 LiveHeX 的连接窗口、设置窗口等）。

### PKHeX.Core.AutoMod (核心逻辑)
位于 `PKHeX.Core.AutoMod/` 目录。
这是 ALM 的“大脑”。它不依赖于 UI，只负责数据处理。

*   **AutoMod/APILegality.cs**: 合法化的核心 API。`Legalize()` 方法就在这里，它尝试将输入的非法数据转换为合法数据。
*   **AutoMod/Legalization/**: 包含具体的合法化策略。
    *   例如：如何匹配遭遇数据 (Encounter)，如何匹配招式 (Moves)，如何处理 PID/IV 关系等。
*   **AutoMod/Regeneration/**: 负责从 Showdown 文本生成合法 PKM 数据的逻辑。
*   **AutoMod/Trainers/**: 管理训练家信息数据库 (TID/SID/OT)，用于在生成时匹配合适的训练家信息。

### PKHeX.Core.Injection (实时注入)
位于 `PKHeX.Core.Injection/` 目录。
负责与硬件通信。

*   **BotController/**: 包含不同平台的控制逻辑 (Switch, 3DS)。
    *   `LiveHexController.cs`: LiveHeX 的主控制器。
    *   `SwitchCommand.cs`: 定义了发送给 Switch 的具体命令（如读取偏移量、写入字节）。
*   **Protocols/**: 定义通信协议（如 USB, TCP/Socket）。
*   **InjectionBase/**: 注入功能的基类定义。

### PKHeX.Core.Enhancements (增强功能)
位于 `PKHeX.Core.Enhancements/` 目录。
提供辅助工具。
*   **Enhancements/**: 一些通用的 PKHeX 扩展方法。
*   **Teams/**: 处理团队相关的逻辑。

---

## 核心功能插件

在 `AutoLegalityMod/Plugins` 中可以看到几个关键功能的具体实现：

1.  **Auto Mod (合法化)**:
    *   虽然没有单独的文件叫 `AutoMod.cs`，但其功能散布在 `AutoModPlugin.cs` 和 `PKHeX.Core.AutoMod` 中。
    *   功能：读取剪贴板的 Showdown 文本 -> 解析 -> 调用 `APILegality` -> 生成合法 PKM -> 设置到编辑器。

2.  **LiveHeX (实时修改)** (`LiveHex.cs`):
    *   连接到破解的 Switch/3DS。
    *   读取游戏内存中的当前箱子/队伍数据并显示在 PKHeX 中。
    *   将在 PKHeX 中修改后的数据直接写入游戏内存。
    *   支持读取/写入指针 (RAM Pointers)。

3.  **Legalize Boxes (批量合法化)** (`LegalizeBoxes.cs`):
    *   遍历当前存档的所有箱子。
    *   对每个非法的宝可梦尝试进行自动修复。
    *   通常用于将以前随意修改的“非法”存档转变为可通过合法性检测的存档。

4.  **MGDB Downloader (礼物库下载)** (`MGDBDownloader.cs`):
    *   从 GitHub 自动下载最新的 Mystery Gift Event Gallery。
    *   确保 AutoMod 在匹配 Event 宝可梦时有最新的数据源。

5.  **Living Dex (活体图鉴)** (`LivingDex.cs`):
    *   一键生成包含所有宝可梦的活体图鉴并放入箱子。
