
Add-Type -AssemblyName System.Drawing

$ValidExtensions = @(".png")
# Update to use the user's workspace path
$SourceDirectory = "d:\WorkSpace\Pokemon\SaveEditor\PKHeX\PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\Resources\img_source"
$DestDirectory = "d:\WorkSpace\Pokemon\SaveEditor\PKHeX\PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\Resources\img"

if (-not (Test-Path $SourceDirectory)) {
    Write-Error "Source directory not found: $SourceDirectory"
    exit
}

if (-not (Test-Path $DestDirectory)) {
    New-Item -ItemType Directory -Path $DestDirectory
}

# Process all PNGs in img_source, or specific ones. 
# Since the goal is to resize icons from source to destination, we should look at source files.
# The original script looked at img folder only. This version processes from source to dest.
$Files = Get-ChildItem -Path $SourceDirectory | Where-Object { $_.Extension -in $ValidExtensions }

foreach ($File in $Files) {
    $SourcePath = $File.FullName
    $DestPath = Join-Path $DestDirectory $File.Name
    
    # Only process if destination doesn't exist or source is newer, or if we want to force update
    # For this task, we process all to be sure.
    
    Write-Host "Processing $SourcePath -> $DestPath..."
    
    $OriginalImage = [System.Drawing.Image]::FromFile($SourcePath)
    
    # Target size 32x32 (standard for menu icons)
    $Width = 32
    $Height = 32
    
    $ResizedBitmap = New-Object System.Drawing.Bitmap($Width, $Height)
    $Graphics = [System.Drawing.Graphics]::FromImage($ResizedBitmap)
    
    # High quality resizing
    $Graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $Graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $Graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $Graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    
    $Graphics.DrawImage($OriginalImage, 0, 0, $Width, $Height)
    
    $OriginalImage.Dispose()
    $Graphics.Dispose()
    
    # Save optimized image
    $ResizedBitmap.Save($DestPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $ResizedBitmap.Dispose()
    
    $NewSize = (Get-Item $DestPath).Length
    Write-Host "Resized to 32x32. New size: $NewSize bytes"
}
