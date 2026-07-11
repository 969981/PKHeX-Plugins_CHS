param(
    [Parameter(Mandatory = $true)]
    [string]$ReportDirectory,
    [string]$LibreOfficePath
)

$ErrorActionPreference = 'Stop'
$resolvedDirectory = (Resolve-Path -LiteralPath $ReportDirectory).Path

if ([string]::IsNullOrWhiteSpace($LibreOfficePath)) {
    $command = Get-Command soffice, libreoffice -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $command) {
        throw 'LibreOffice was not found. Install LibreOffice or pass -LibreOfficePath explicitly.'
    }
    $LibreOfficePath = $command.Source
}

$files = @(Get-ChildItem -LiteralPath $resolvedDirectory -File |
    Where-Object { $_.Extension -in '.docx', '.xlsx' })
if ($files.Count -eq 0) {
    throw "No DOCX or XLSX files found in $resolvedDirectory."
}

$validationDirectory = Join-Path $resolvedDirectory '.office-validation'
New-Item -ItemType Directory -Path $validationDirectory -Force | Out-Null
try {
    foreach ($file in $files) {
        Write-Host "Opening $($file.Name) with LibreOffice..."
        & $LibreOfficePath --headless --convert-to pdf --outdir $validationDirectory $file.FullName
        if ($LASTEXITCODE -ne 0) {
            throw "LibreOffice failed to open $($file.Name) with exit code $LASTEXITCODE."
        }

        $pdfName = [IO.Path]::ChangeExtension($file.Name, '.pdf')
        $pdfPath = Join-Path $validationDirectory $pdfName
        if (-not (Test-Path -LiteralPath $pdfPath)) {
            throw "LibreOffice did not produce $pdfName for $($file.Name)."
        }
    }

    Write-Host "LibreOffice validation passed for $($files.Count) file(s)." -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $validationDirectory) {
        Remove-Item -LiteralPath $validationDirectory -Recurse -Force
    }
}
