# QuestPDF 原生库初始化失败修复 (Costura.Fody 冲突)

## 问题描述

盒子报告生成器 (Box Report Generator) 对话框中，QuestPDF 引擎选项显示：
```
QuestPDF (不可用: QuestPDF native library initialization failed: The type initi...)
```

QuestPDF 初始化时触发 `TypeInitializationException`，原生库 `QuestPdfSkia.dll` 无法被正确加载。

## 根因分析

### 正常加载链路（不使用 Costura 时）

```
PKHeX 主程序
  └→ PluginLoadContext.Load("AutoModPlugins")     // 加载插件 DLL
       └→ PluginLoadContext.Load("QuestPDF")       // 加载 QuestPDF 到同一个 ALC
            └→ QuestPDF.Settings 静态构造函数触发
                 └→ NativeLibrary.Load("QuestPdfSkia")
                      └→ PluginLoadContext.LoadUnmanagedDll("QuestPdfSkia")  ← 回调被触发 ✅
                           └→ runtimes/win-x64/native/QuestPdfSkia.dll ✅
```

### 使用 Costura 时的实际加载链路（问题所在）

```
PKHeX 主程序
  └→ PluginLoadContext.Load("AutoModPlugins")     // 加载插件 DLL
       └→ 代码引用 QuestPDF 类型
            └→ PluginLoadContext.Load("QuestPDF")  // 尝试解析
                 └→ Resolver 找不到 → 回退到 Default ALC
                      └→ Costura 的 AssemblyResolve 钩子从嵌入资源还原 QuestPDF.dll
                           └→ QuestPDF 被加载到 Default AssemblyLoadContext ⚠️
                                └→ QuestPDF.Settings 静态构造函数触发
                                     └→ NativeLibrary.Load("QuestPdfSkia")
                                          └→ Default ALC 没有 LoadUnmanagedDll 重写 ❌
                                               └→ TypeInitializationException ❌
```

**核心问题**：Costura.Fody 将 `QuestPDF.dll` 嵌入到 `AutoModPlugins.dll` 中。
运行时，Costura 的 `AppDomain.AssemblyResolve` 钩子将 QuestPDF 还原并加载到了
**Default AssemblyLoadContext**（而不是 PKHeX 的 PluginLoadContext）。
由于 Default ALC 没有重写 `LoadUnmanagedDll`，QuestPDF 内部调用
`NativeLibrary.Load("QuestPdfSkia")` 时无法找到原生库。

### 为什么不能从 Costura 中排除 QuestPDF？

尝试过在 `FodyWeavers.xml` 中排除 QuestPDF，让其作为独立 DLL 部署。
但这导致了新的问题：`FileNotFoundException`。

原因：`AssemblyDependencyResolver` 对 NuGet 包类型的依赖，
会去 NuGet 全局包缓存中查找（`~/.nuget/packages/questpdf/...`），
而不是在插件目录中查找。在最终用户的机器上没有 NuGet 缓存，所以托管 DLL 也找不到了。

## 最终修复方案：原生库预加载

**策略**：保持 QuestPDF 被 Costura 嵌入（不修改 FodyWeavers.xml），
但在调用 `QuestPDF.Settings` 之前，手动将原生 DLL 预加载到进程中。

### 原理

当通过 `NativeLibrary.TryLoad(fullPath)` 预先加载一个原生 DLL 时，
Windows 的 DLL 加载器会按文件名缓存它。之后当 QuestPDF 通过
`NativeLibrary.Load("QuestPdfSkia")` 只传名字来加载时，
Windows 发现进程中已经有一个名为 `QuestPdfSkia.dll` 的模块已加载，
就直接返回那个已加载的句柄，从而成功。

### 修改文件

#### QuestPdfHelper.cs — 添加 `PreloadNativeLibraries()` 方法

在 `Probe()` 方法中，于 `InitializeQuestPdf()` 之前调用 `PreloadNativeLibraries()`：

```csharp
private static void Probe()
{
    try
    {
        PreloadNativeLibraries();  // ← 新增：预加载原生库
        InitializeQuestPdf();
        _available = true;
    }
    catch (TypeInitializationException ex) { ... }
}
```

`PreloadNativeLibraries()` 按依赖顺序加载：
```
libwinpthread-1 → libgcc_s_seh-1 → libstdc++-6 → zlib1 → qpdf → QuestPdfSkia
```

搜索路径：`plugins/santacrab2/runtimes/win-x64/native/` 优先，
回退到 `plugins/santacrab2/` 根目录。

### 修复后的加载链路

```
PKHeX 主程序
  └→ PluginLoadContext.Load("AutoModPlugins")
       └→ QuestPdfHelper.IsAvailable (首次访问)
            └→ PreloadNativeLibraries()
                 └→ NativeLibrary.TryLoad("runtimes/win-x64/native/QuestPdfSkia.dll") ✅
                 └→ NativeLibrary.TryLoad("runtimes/win-x64/native/qpdf.dll") ✅
                 └→ ...其他依赖库... ✅
            └→ InitializeQuestPdf()
                 └→ QuestPDF.Settings.License = Community
                      └→ 静态构造函数运行
                           └→ NativeLibrary.Load("QuestPdfSkia")
                                └→ Windows DLL 加载器发现已有同名模块 → 直接返回 ✅
```

## 关键教训

> **Costura.Fody 与依赖原生库的托管 DLL 存在 ALC 冲突。**
> 当 Costura 嵌入一个依赖原生库的托管 DLL 时，该 DLL 会被加载到 Default ALC，
> 绕过插件的 PluginLoadContext.LoadUnmanagedDll 回调。
> 解决方案是在触发静态构造函数之前，手动预加载原生库到进程中。
