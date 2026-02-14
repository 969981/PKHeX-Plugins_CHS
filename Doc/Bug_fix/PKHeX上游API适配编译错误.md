# PKHeX 上游 API 适配编译错误 (Upstream API Breaking Changes)

## 问题描述

升级 PKHeX 上游代码后，两个插件项目出现编译错误，共 6 个错误：

**TeraFinder.Plugins** (`ImagesUtil.cs`) — 5 个错误：
- `CS7036`: `ImageUtil.ToGrayscale(Bitmap, float)` 缺少必需参数 `intensity`（2 处）
- `CS1503`: 无法从 `System.Drawing.Image` 转换为 `System.Drawing.Bitmap`（3 处）

**AutoModPlugins** (`LiveHexUI.cs`) — 1 个错误：
- `CS0535`: `LiveHeXUI` 未实现接口成员 `ISlotViewer<PictureBox>.ApplyNewFilter`

## 根本原因

### 1. ImageUtil API 重构（影响 TeraFinder.Plugins）

PKHeX 上游将 `ImageUtil` 中的多个静态方法重构为 C# `extension` 方法（扩展方法块），作用于 `Bitmap` 实例：

```csharp
// 旧 API（静态方法，接受 Image 参数）
public static Bitmap ToGrayscale(Image img) { ... }
public static void BlendTransparentTo(Image img, Color c, byte trans, int start) { ... }

// 新 API（Bitmap 扩展方法，ToGrayscale 增加 intensity 参数）
extension(Bitmap bmp)
{
    public void ToGrayscale(float intensity) { ... }
    public void BlendTransparentTo(Color c, byte trans, int start = 0, int end = -1) { ... }
}
```

主要变化：
1. `ToGrayscale` 从静态方法变为 `Bitmap` 扩展方法，新增必需参数 `float intensity`，返回类型从 `Bitmap` 变为 `void`（就地修改）
2. `BlendTransparentTo` 从静态方法变为 `Bitmap` 扩展方法
3. `LayerImage` 第一个参数类型从 `Image` 收紧为 `Bitmap`

### 2. ISlotViewer 接口扩展（影响 AutoModPlugins）

`ISlotViewer<T>` 接口新增了方法：

```csharp
void ApplyNewFilter(Func<PKM, bool>? filter, bool reload = true);
```

## 解决方案

### TeraFinder.Plugins / ImagesUtil.cs

#### [ImagesUtil.cs](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/Tera-Finder/TeraFinder.Plugins/Utils/ImagesUtil.cs)

**ToGrayscale 调用**（第 43、64 行）— 改为通过模式匹配转换为 `Bitmap` 后调用扩展方法：

```diff
-if (!active && sprite is not null) sprite = ImageUtil.ToGrayscale(sprite);
+if (!active && sprite is Bitmap bmpGray) bmpGray.ToGrayscale(1.0f);
```

**BlendTransparentTo 调用**（第 45-46 行）— 同样使用模式匹配：

```diff
-if(sprite is not null)
-    ImageUtil.BlendTransparentTo(sprite, TypeColor.GetTypeSpriteColor(pkm.TeraType), 0xAF, 0x3740);
+if(sprite is Bitmap bmpBlend)
+    bmpBlend.BlendTransparentTo(TypeColor.GetTypeSpriteColor(pkm.TeraType), 0xAF, 0x3740);
```

**LayerImage 调用**（第 84、99 行）— 添加 `(Bitmap)` 显式转换：

```diff
-return ImageUtil.LayerImage(image, icon, x, y);
+return ImageUtil.LayerImage((Bitmap)image, icon, x, y);
```

---

### AutoModPlugins / LiveHexUI.cs

#### [LiveHexUI.cs](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins-santacrab2/AutoLegalityMod/GUI/LiveHexUI.cs#L93-L95)

添加空实现，因为 LiveHeXUI 不需要管理槽位显示过滤：

```diff
 public int GetViewIndex(ISlotInfo slot) => -1;

+public void ApplyNewFilter(Func<PKM, bool>? filter, bool reload = true) { }
+
 public void NotifySlotOld(ISlotInfo previous) { }
```

## 附带问题：NuGet 缓存过期 (NU1007)

### 症状

修复代码错误后，构建仍然失败：

```
TeraFinder.RemoteExecutor.csproj: Error NU1007 : The runtime.json specified in the project
'C:\Program Files\dotnet\sdk\10.0.102/PortableRuntimeIdentifierGraph.json' could not be found.
```

### 原因

SDK 从 `10.0.102` 升级到 `10.0.103` 后，多个项目的 `obj` 文件夹中的 NuGet 缓存文件（`project.assets.json`、`dgspec.json` 等）仍然引用旧 SDK 路径。旧 SDK 已被卸载，导致找不到文件。

### 解决方案

对整个解决方案执行强制恢复：

```bash
dotnet restore PKHeX.slnx --force
```

> [!TIP]
> 升级 .NET SDK 后，如果出现 NU1007 错误，通常只需要执行 `dotnet restore --force` 即可清除旧缓存。如仍未解决，可以手动删除相关项目的 `obj` 文件夹。

## 相关文件

- [ImagesUtil.cs](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/Tera-Finder/TeraFinder.Plugins/Utils/ImagesUtil.cs) — TeraFinder 图像工具适配
- [LiveHexUI.cs](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX-Plugins/PKHeX-Plugins-santacrab2/AutoLegalityMod/GUI/LiveHexUI.cs) — LiveHeX 接口适配
- [ImageUtil.cs](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX.Drawing/ImageUtil.cs) — PKHeX 上游 API（变更源）
- [ISlotViewer.cs](file:///d:/WorkSpace/Pokemon/SaveEditor/PKHeX/PKHeX.Core/Editing/Saves/Slots/ISlotViewer.cs) — PKHeX 上游接口（变更源）
