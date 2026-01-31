# PKHeX 插件加载问题诊断与修复文档

## 问题描述

编译运行 PKHeX.WinForms 后，插件不显示在工具菜单中，诊断工具摘要显示有 4 个异常事件。

## 问题根源分析

经过诊断，发现以下几个问题：

### 1. 解决方案文件配置问题

**问题**: `PKHeX.slnx` 中缺少两个关键的项目引用：
- `PKHeX.Core.Enhancements`
- `PKHeX.Core.Injection`

这两个项目是 `AutoModPlugins.csproj` 的依赖项，但没有被添加到解决方案中。

**修复**: 在 `PKHeX.slnx` 中添加缺失的项目引用：

```xml
<Folder Name="/Plugins/">
  <Project Path="PKHeX-Plugins\PKHeX-Plugins-santacrab2\PKHeX.Core.AutoMod\PKHeX.Core.AutoMod.csproj" />
  <Project Path="PKHeX-Plugins\PKHeX-Plugins-santacrab2\PKHeX.Core.Enhancements\PKHeX.Core.Enhancements.csproj" />
  <Project Path="PKHeX-Plugins\PKHeX-Plugins-santacrab2\PKHeX.Core.Injection\PKHeX.Core.Injection.csproj" />
  <Project Path="PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\AutoModPlugins.csproj" />
  <!-- ... other plugins ... -->
</Folder>
```

### 2. 项目文件缺少 TargetFramework

**问题**: 以下项目文件缺少 `<TargetFramework>` 定义：
- `PKHeX.Core.AutoMod.csproj`
- `PKHeX.Core.Enhancements.csproj`
- `PKHeX.Core.Injection.csproj`

**错误信息**:
```
NETSDK1013: 未识别 TargetFramework 值""。
```

**修复**: 为每个项目添加正确的 TargetFramework：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <!-- ... -->
</Project>
```

### 3. 过时的 DLL 引用

**问题**: 项目使用了过时的 DLL 引用而不是项目引用：

```xml
<!-- 旧的配置（错误） -->
<Reference Include="PKHeX.Core">
  <HintPath>..\PKHeX.Core.AutoMod\deps\PKHeX.Core.dll</HintPath>
</Reference>
```

**修复**: 改为使用项目引用：

```xml
<!-- 新的配置（正确） -->
<ProjectReference Include="..\..\..\PKHeX.Core\PKHeX.Core.csproj" />
```

### 4. Costura.Fody 与 .NET 10 不兼容

**问题**: `Costura.Fody` 版本 6.0.0 不支持 .NET 10。Costura.Fody 已停止维护，最后版本只支持到 .NET 6。这会导致运行时异常，插件无法正确加载。

**修复**: 从 `AutoModPlugins.csproj` 中移除 Costura.Fody：

```xml
<!-- 移除以下包引用 -->
<PackageReference Include="Costura.Fody" Version="6.0.0" PrivateAssets="all" />
<PackageReference Include="Fody" Version="6.9.3" PrivateAssets="all" />
```

同时删除 `FodyWeavers.xml` 和 `FodyWeavers.xsd` 文件。

### 5. 插件依赖项未复制到插件目录

**问题**: 移除 Costura.Fody 后，插件的依赖项（如 PdfSharpCore、PKHeX.Core.AutoMod 等）没有被复制到插件目录。

**修复**: 更新 `AutoModPlugins.csproj` 中的 `CopyPluginToPKHeX` 目标：

```xml
<Target Name="CopyPluginToPKHeX" AfterTargets="Build">
  <PropertyGroup>
    <PluginOutDir>..\..\..\PKHeX.WinForms\bin\$(Configuration)\net10.0-windows\plugins\santacrab2</PluginOutDir>
  </PropertyGroup>
  <MakeDir Directories="$(PluginOutDir)" />
  <!-- Copy the main plugin DLL -->
  <Copy SourceFiles="$(OutputPath)$(AssemblyName).dll" DestinationFolder="$(PluginOutDir)" />
  <!-- Copy plugin-specific dependencies -->
  <Copy SourceFiles="$(OutputPath)PKHeX.Core.AutoMod.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)PKHeX.Core.AutoMod.dll')" />
  <Copy SourceFiles="$(OutputPath)PKHeX.Core.Enhancements.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)PKHeX.Core.Enhancements.dll')" />
  <Copy SourceFiles="$(OutputPath)PKHeX.Core.Injection.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)PKHeX.Core.Injection.dll')" />
  <Copy SourceFiles="$(OutputPath)PdfSharpCore.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)PdfSharpCore.dll')" />
  <Copy SourceFiles="$(OutputPath)SixLabors.Fonts.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)SixLabors.Fonts.dll')" />
  <Copy SourceFiles="$(OutputPath)SixLabors.ImageSharp.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)SixLabors.ImageSharp.dll')" />
  <Copy SourceFiles="$(OutputPath)ICSharpCode.SharpZipLib.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)ICSharpCode.SharpZipLib.dll')" />
  <Copy SourceFiles="$(OutputPath)LibUsbDotNet.LibUsbDotNet.dll" DestinationFolder="$(PluginOutDir)" Condition="Exists('$(OutputPath)LibUsbDotNet.LibUsbDotNet.dll')" />
</Target>
```

### PKHeX.Core.AutoMod.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\..\PKHeX.Core\PKHeX.Core.csproj" />
  </ItemGroup>
</Project>
```

### PKHeX.Core.Enhancements.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\..\PKHeX.Core\PKHeX.Core.csproj" />
  </ItemGroup>
</Project>
```

### PKHeX.Core.Injection.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="LibUsbDotNet" Version="2.2.29" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\..\PKHeX.Core\PKHeX.Core.csproj" />
  </ItemGroup>
</Project>
```

### AutoModPlugins.csproj (关键部分)

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms>
    <CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
  </PropertyGroup>
  <PropertyGroup>
    <DebugType>portable</DebugType>
    <EmbedAllSources>true</EmbedAllSources>
  </PropertyGroup>
  <ItemGroup>
    <!-- 注意：已移除 Costura.Fody 和 Fody -->
    <PackageReference Include="PdfSharpCore" Version="1.3.67" />
    <ProjectReference Include="..\PKHeX.Core.AutoMod\PKHeX.Core.AutoMod.csproj" />
    <ProjectReference Include="..\PKHeX.Core.Enhancements\PKHeX.Core.Enhancements.csproj" />
    <ProjectReference Include="..\PKHeX.Core.Injection\PKHeX.Core.Injection.csproj" />
  </ItemGroup>
  <!-- ... -->
</Project>
```

## 编译验证

修复后使用以下命令验证编译：

```powershell
cd "D:\WorkSpace\Pokemon\SaveEditor\PKHeX"
dotnet build PKHeX.slnx --configuration Debug
```

预期结果：0 个错误，若干警告（关于 SixLabors.ImageSharp 安全漏洞的警告可以忽略或后续升级版本）。

## 插件目录验证

编译成功后，检查插件目录：

```powershell
Get-ChildItem -Path "PKHeX.WinForms\bin\Debug\net10.0-windows\plugins\santacrab2"
```

应该看到以下文件：
- `AutoModPlugins.dll`
- `PKHeX.Core.AutoMod.dll`
- `PKHeX.Core.Enhancements.dll`
- `PKHeX.Core.Injection.dll`
- `PdfSharpCore.dll`
- `SixLabors.Fonts.dll`
- `SixLabors.ImageSharp.dll`
- `ICSharpCode.SharpZipLib.dll`
- `LibUsbDotNet.LibUsbDotNet.dll`

## 注意事项

1. **解决方案文件**: 使用 `PKHeX.slnx` 而不是 `PKHeX.sln`。`.slnx` 是新的 XML 格式解决方案文件。

2. **Visual Studio 缓存**: 如果 Visual Studio 仍显示错误，请执行以下清理步骤：

   ```powershell
   # 关闭 Visual Studio 后执行
   cd "D:\WorkSpace\Pokemon\SaveEditor\PKHeX"
   
   # 删除 VS 缓存
   Remove-Item -Recurse -Force ".vs" -ErrorAction SilentlyContinue
   
   # 删除所有 bin 和 obj 目录
   Get-ChildItem -Path "." -Include "obj","bin" -Recurse -Directory | Remove-Item -Recurse -Force
   
   # 重新还原和编译
   dotnet restore PKHeX.slnx
   dotnet build PKHeX.slnx --configuration Debug
   ```

3. **安全警告**: PdfSharpCore 依赖的 `SixLabors.ImageSharp` 1.0.4 存在已知安全漏洞。建议在 PdfSharpCore 更新后升级版本。

4. **临时项目文件**: 如果看到错误指向 `C:\Users\...\AppData\Local\Temp\*.csproj`，这是 Visual Studio 的临时文件。清理 `.vs` 目录并重启 VS 可以解决此问题。

## 修改的文件列表

1. `PKHeX.slnx` - 添加缺失的项目引用
2. `PKHeX-Plugins\PKHeX-Plugins-santacrab2\PKHeX.Core.AutoMod\PKHeX.Core.AutoMod.csproj` - 添加 TargetFramework，修复项目引用
3. `PKHeX-Plugins\PKHeX-Plugins-santacrab2\PKHeX.Core.Enhancements\PKHeX.Core.Enhancements.csproj` - 添加 TargetFramework，修复项目引用
4. `PKHeX-Plugins\PKHeX-Plugins-santacrab2\PKHeX.Core.Injection\PKHeX.Core.Injection.csproj` - 添加 TargetFramework，修复项目引用
5. `PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\AutoModPlugins.csproj` - 移除 Costura.Fody，更新复制目标

## 删除的文件

1. `PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\FodyWeavers.xml`
2. `PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\FodyWeavers.xsd`
3. `PKHeX.sln` - 删除旧的解决方案文件，只保留 `PKHeX.slnx`
