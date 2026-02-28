# QuestPDF 原生库初始化失败修复 (Costura.Fody 冲突)

## 问题描述

盒子报告生成器 (Box Report Generator) 对话框中，QuestPDF 引擎选项显示：
```
QuestPDF (不可用: QuestPDF native library initialization failed: The type initi...)
```

QuestPDF 初始化时触发 `TypeInitializationException`，原生库 `QuestPdfSkia.dll` 无法被正确加载。

## 根因分析

### 加载链路

正常情况下的 QuestPDF 原生库加载链路：

```
PKHeX 主程序
  └→ PluginLoadContext.Load("AutoModPlugins")     // 加载插件 DLL
       └→ QuestPDF.Settings 静态构造函数触发
            └→ NativeLibrary.Load("QuestPdfSkia")  // 加载原生库
                 └→ PluginLoadContext.LoadUnmanagedDll("QuestPdfSkia")  ← 关键回调
                      └→ AssemblyDependencyResolver 查找 deps.json
                           └→ 找到 runtimes/win-x64/native/QuestPdfSkia.dll ✅
```

### 问题出在哪里

项目使用 **Costura.Fody** 将所有托管 DLL 嵌入到 `AutoModPlugins.dll` 中。
当 `QuestPDF.dll` 被 Costura 嵌入后，它不再是一个独立的程序集文件，而是作为嵌入资源从内存流中被 Costura 的钩子加载。

这导致：
1. `QuestPDF.dll` 的加载**绕过了** `PluginLoadContext.Load` 回调
2. QuestPDF 被加载到了**错误的 AssemblyLoadContext** 中
3. 当 QuestPDF 内部调用 `NativeLibrary.Load("QuestPdfSkia")` 时
4. .NET 运行时去查找原生库，但**不会触发** `PluginLoadContext.LoadUnmanagedDll` 回调
5. 原生库解析失败 → `TypeInitializationException` ❌

## 修复方案

### 1. FodyWeavers.xml — 排除 QuestPDF

```diff
 <Weavers xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="FodyWeavers.xsd">
-  <Costura />
+  <Costura>
+    <ExcludeAssemblies>
+      QuestPDF
+    </ExcludeAssemblies>
+  </Costura>
 </Weavers>
```

### 2. AutoModPlugins.csproj — 单独部署 QuestPDF.dll

```diff
     <!-- Copy deps.json so AssemblyDependencyResolver can resolve native libraries -->
     <Copy SourceFiles="$(OutputPath)$(AssemblyName).deps.json" ... />
+    <!-- Copy QuestPDF.dll (excluded from Costura embedding, must be deployed separately) -->
+    <Copy SourceFiles="$(OutputPath)QuestPDF.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)QuestPDF.dll')" />
```

### 修复后的加载链路

```
PKHeX 主程序
  └→ PluginLoadContext.Load("AutoModPlugins")     // 加载插件 DLL (Costura 嵌入的其他依赖)
       └→ PluginLoadContext.Load("QuestPDF")       // QuestPDF 作为独立 DLL 被正确加载 ✅
            └→ QuestPDF.Settings 静态构造函数触发
                 └→ NativeLibrary.Load("QuestPdfSkia")
                      └→ PluginLoadContext.LoadUnmanagedDll("QuestPdfSkia")  ← 正确触发 ✅
                           └→ runtimes/win-x64/native/QuestPdfSkia.dll ✅
```

## 关键教训

> **Costura.Fody 与依赖原生库的托管 DLL 不兼容。**
> 如果一个托管 DLL（如 QuestPDF）内部需要通过 `NativeLibrary.Load` 加载原生库，
> 那么这个托管 DLL **不能**被 Costura 嵌入。它必须作为独立文件存在，
> 以确保正确的 `AssemblyLoadContext` 上下文能拦截并处理原生库加载请求。
