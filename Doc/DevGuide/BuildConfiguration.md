# Plugin Build configuration

This document explains the custom build configuration added to `AutoModPlugins.csproj` to facilitate development and testing with PKHeX.

## Post-Build Copy Target

We have added a custom MSBuild Target named `CopyPluginToPKHeX` to the project file. This target executes automatically after the project is successfully built.

### Code Snippet

```xml
<Target Name="CopyPluginToPKHeX" AfterTargets="Build">
  <PropertyGroup>
    <PluginOutDir>..\..\..\PKHeX.WinForms\bin\$(Configuration)\net10.0-windows\plugins\santacrab2</PluginOutDir>
  </PropertyGroup>
  <MakeDir Directories="$(PluginOutDir)" />
  <Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(PluginOutDir)" />
</Target>
```

### Explanation

1.  **`<Target Name="CopyPluginToPKHeX" AfterTargets="Build">`**:
    *   Defines a new build target.
    *   `AfterTargets="Build"` ensures this code runs only after the main build process completes successfully.

2.  **`<PropertyGroup>`**:
    *   Defines a variable `PluginOutDir` that holds the destination path.
    *    The path `..\..\..\PKHeX.WinForms\bin\$(Configuration)\net10.0-windows\plugins\santacrab2` is a relative path pointing to the `PKHeX.WinForms` output directory.
    *   `$(Configuration)` is a macro that automatically resolves to `Debug` or `Release` depending on your current build configuration.

3.  **`<MakeDir Directories="$(PluginOutDir)" />`**:
    *   Checks if the destination directory exists.
    *   If it does not exist (e.g., if you haven't built PKHeX yet, or if this is a fresh clone), it automatically creates the directory structure `plugins\santacrab2` at the specified location.

4.  **`<Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(PluginOutDir)" />`**:
    *   Copies the compiled DLL (`AutoModPlugins.dll`) from the project's output folder to the `PluginOutDir`.

## Independent Compilation

**Q: What happens if I compile this plugin independently?**

A: The build will succeed without issues, provided the directory structure maintains the relative relationship between the plugin folder and the PKHeX folder.

*   **If `PKHeX.WinForms` exists:** The plugin DLL will be copied to its `bin` directory. This is the intended behavior for development, allowing you to immediately run PKHeX and see your changes.
*   **If the path does not exist:** The `<MakeDir>` task will create the necessary folders (`PKHeX.WinForms\bin\...`) relative to the plugin project. It acts as a "deploy" step.
*   **Safety:** This operation is safe. It does not delete files (other than overwriting the old plugin DLL if it exists).

This configuration allows for a seamless "Build and Run" workflow where building the plugin automatically updates the version used by the main PKHeX application.

---

# 插件构建配置 (Plugin Build Configuration)

本文档解释了添加到 `AutoModPlugins.csproj` 中的自定义构建配置，旨在简化 PKHeX 的开发和测试流程。

## 编译后复制目标 (Post-Build Copy Target)

我们在项目文件中添加了一个名为 `CopyPluginToPKHeX` 的自定义 MSBuild Target。此目标会在项目成功构建后自动执行。

### 代码片段

```xml
<Target Name="CopyPluginToPKHeX" AfterTargets="Build">
  <PropertyGroup>
    <PluginOutDir>..\..\..\PKHeX.WinForms\bin\$(Configuration)\net10.0-windows\plugins\santacrab2</PluginOutDir>
  </PropertyGroup>
  <MakeDir Directories="$(PluginOutDir)" />
  <Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(PluginOutDir)" />
</Target>
```

### 解释

1.  **`<Target Name="CopyPluginToPKHeX" AfterTargets="Build">`**:
    *   定义一个新的构建目标。
    *   `AfterTargets="Build"` 确保此代码仅在主构建过程成功完成后运行。

2.  **`<PropertyGroup>`**:
    *   定义一个变量 `PluginOutDir` 来保存目标路径。
    *   路径 `..\..\..\PKHeX.WinForms\bin\$(Configuration)\net10.0-windows\plugins\santacrab2` 是一个指向 `PKHeX.WinForms` 输出目录的相对路径。
    *   `$(Configuration)` 是一个宏，根据您当前的构建配置自动解析为 `Debug` 或 `Release`。

3.  **`<MakeDir Directories="$(PluginOutDir)" />`**:
    *   检查目标目录是否存在。
    *   如果不存在（例如，如果您尚未构建 PKHeX，或者这是新克隆的项目），它会自动在指定位置创建 `plugins\santacrab2` 目录结构。

4.  **`<Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(PluginOutDir)" />`**:
    *   将编译后的 DLL (`AutoModPlugins.dll`) 从项目的输出文件夹复制到 `PluginOutDir`。

## 独立编译

**问：如果我独立编译此插件会发生什么？**

答：只要目录结构保持插件文件夹和 PKHeX 文件夹之间的相对关系，构建就会成功而不会出现问题。

*   **如果 `PKHeX.WinForms` 存在：** 插件 DLL 将被复制到其 `bin` 目录中。这是开发的预期行为，允许您立即运行 PKHeX 并查看更改。
*   **如果路径不存在：** `<MakeDir>` 任务将相对于插件项目创建必要的文件夹（`PKHeX.WinForms\bin\...`）。它充当一个“部署”步骤。
*   **安全性：** 此操作是安全的。它不会删除文件（除了覆盖旧的插件 DLL（如果存在））。

此配置允许无缝的“构建并运行”工作流程，构建插件会自动更新主 PKHeX 应用程序使用的版本。
