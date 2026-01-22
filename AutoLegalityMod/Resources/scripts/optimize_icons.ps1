
Add-Type -AssemblyName System.Drawing

$SourceDir = "$PSScriptRoot\AutoLegalityMod\Resources\img_source"
$TargetDir = "$PSScriptRoot\AutoLegalityMod\Resources\img"

Write-Host "Source: $SourceDir"
Write-Host "Target: $TargetDir"

if (-not (Test-Path $SourceDir)) {
    Write-Error "Source directory not found!"
    exit
}

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null
}

$Files = Get-ChildItem -Path $SourceDir -Filter "icon_*.png"

foreach ($File in $Files) {
    try {
        $SourcePath = $File.FullName
        $TargetName = $File.Name
        $TargetPath = Join-Path $TargetDir $TargetName
        
        Write-Host "Optimizing $TargetName..."
        
        $OriginalImage = [System.Drawing.Image]::FromFile($SourcePath)
        
        # Target size 32x32
        $Width = 32
        $Height = 32
        
        $ResizedBitmap = New-Object System.Drawing.Bitmap($Width, $Height)
        $Graphics = [System.Drawing.Graphics]::FromImage($ResizedBitmap)
        
        # High Quality settings
        $Graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $Graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $Graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $Graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        
        $Graphics.DrawImage($OriginalImage, 0, 0, $Width, $Height)
        
        $OriginalImage.Dispose()
        $Graphics.Dispose()
        
        $ResizedBitmap.Save($TargetPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $ResizedBitmap.Dispose()
        
        Write-Host "Saved to $TargetPath"
    }
    catch {
        Write-Error "Failed to process $($File.Name): $_"
    }
}

Write-Host "Done! Optimized icons are in Resources\img"
