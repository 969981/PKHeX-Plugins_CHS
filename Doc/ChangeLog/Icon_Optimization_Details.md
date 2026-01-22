# Icon Optimization Script Details / 图标优化脚本详情

This document details the PowerShell script used to resize and optimize the icon files.
本文档详细介绍了用于调整大小和优化图标文件的 PowerShell 脚本。

## Implementation Logic / 实现逻辑

The optimization is achieved using **PowerShell** to call the **.NET System.Drawing** library.
优化是通过 **PowerShell** 调用 **.NET System.Drawing** 库来实现的。

1.  **High-Quality Resampling (高质量重采样)**:
    -   Uses `HighQualityBicubic` interpolation mode to ensure the resized images remain sharp and clear.
    -   使用 `HighQualityBicubic` 插值模式，确保调整大小后的图像保持清晰锐利。

2.  **Size Reduction (尺寸缩减)**:
    -   Resizes images from their original resolution (often very large) to a standard **32x32 pixels**.
    -   This drastically reduces the pixel count and file size (e.g., from ~500KB to ~2KB).
    -   将图像从原始分辨率（通常很大）调整为标准的 **32x32 像素**。这大大减少了像素数量和文件大小（例如，从约 500KB 减少到约 2KB）。

## PowerShell Script / PowerShell 脚本

```powershell
# Load System.Drawing assembly
# 加载 System.Drawing 程序集
Add-Type -AssemblyName System.Drawing

# Define target extensions and directory
# 定义目标扩展名和目录
$ValidExtensions = @(".png")
$Directory = "e:\Github\Pokemon\SaveEditor\PKHeX-Plugins-santacrab2\AutoLegalityMod\Resources\img"

# Find all "icon_*.png" files
# 查找所有 "icon_*.png" 文件
$Files = Get-ChildItem -Path $Directory | Where-Object { $_.Extension -in $ValidExtensions -and $_.Name -like "icon_*.png" }

foreach ($File in $Files) {
    $ImagePath = $File.FullName
    Write-Host "Processing $ImagePath..."
    
    # Load original image
    # 加载原始图像
    $OriginalImage = [System.Drawing.Image]::FromFile($ImagePath)
    
    # Target dimensions (32x32 is standard for menus)
    # 目标尺寸 (32x32 是菜单的标准尺寸)
    $Width = 32
    $Height = 32
    
    # Create new empty bitmap
    # 创建新的空白位图
    $ResizedBitmap = New-Object System.Drawing.Bitmap($Width, $Height)
    $Graphics = [System.Drawing.Graphics]::FromImage($ResizedBitmap)
    
    # Set High Quality settings
    # 设置高质量参数
    $Graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $Graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $Graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $Graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    
    # Draw original image onto new small canvas
    # 将原始图像绘制到新的小画布上
    $Graphics.DrawImage($OriginalImage, 0, 0, $Width, $Height)
    
    # Clean up resources
    # 清理资源
    $OriginalImage.Dispose()
    $Graphics.Dispose()
    
    # Save optimized image (overwriting original)
    # 保存优化后的图像 (覆盖原图)
    $ResizedBitmap.Save($ImagePath, [System.Drawing.Imaging.ImageFormat]::Png)
    $ResizedBitmap.Dispose()
    
    $NewSize = (Get-Item $ImagePath).Length
    Write-Host "Resized to 32x32. New size: $NewSize bytes"
}
```
