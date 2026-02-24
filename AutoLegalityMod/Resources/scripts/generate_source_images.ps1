
Add-Type -AssemblyName System.Drawing

$SourceDir = "d:\WorkSpace\Pokemon\SaveEditor\PKHeX\PKHeX-Plugins\PKHeX-Plugins-santacrab2\AutoLegalityMod\Resources\img_source"

if (-not (Test-Path $SourceDir)) {
    New-Item -ItemType Directory -Path $SourceDir
}

function Create-Image {
    param ($Name, $Color, $Text)
    $Path = Join-Path $SourceDir $Name
    $Bitmap = New-Object System.Drawing.Bitmap(512, 512)
    $Graphics = [System.Drawing.Graphics]::FromImage($Bitmap)
    $Brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromName($Color))
    $Graphics.FillRectangle($Brush, 0, 0, 512, 512)
    
    $Font = New-Object System.Drawing.Font("Arial", 80, [System.Drawing.FontStyle]::Bold)
    $TextBrush = [System.Drawing.Brushes]::White
    $StringFormat = New-Object System.Drawing.StringFormat
    $StringFormat.Alignment = [System.Drawing.StringAlignment]::Center
    $StringFormat.LineAlignment = [System.Drawing.StringAlignment]::Center
    
    $Graphics.DrawString($Text, $Font, $TextBrush, 256, 256, $StringFormat)
    
    $Bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $Graphics.Dispose()
    $Bitmap.Dispose()
    Write-Host "Created $Path"
}

Create-Image "exportactive.png" "Orange" "Active"
Create-Image "trainertemplates.png" "Blue" "Trainer"
