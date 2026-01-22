
Add-Type -AssemblyName System.Drawing

$ValidExtensions = @(".png")
$Directory = "e:\Github\Pokemon\SaveEditor\PKHeX-Plugins-santacrab2\AutoLegalityMod\Resources\img"
$Files = Get-ChildItem -Path $Directory | Where-Object { $_.Extension -in $ValidExtensions -and $_.Name -like "icon_*.png" }

foreach ($File in $Files) {
    $ImagePath = $File.FullName
    Write-Host "Processing $ImagePath..."
    
    $OriginalImage = [System.Drawing.Image]::FromFile($ImagePath)
    
    # Target size 32x32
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
    $ResizedBitmap.Save($ImagePath, [System.Drawing.Imaging.ImageFormat]::Png)
    $ResizedBitmap.Dispose()
    
    $NewSize = (Get-Item $ImagePath).Length
    Write-Host "Resized to 32x32. New size: $NewSize bytes"
}
