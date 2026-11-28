param(
    [ValidateSet('Fast', 'Long', 'All')]
    [string]$Suite = 'Fast',
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'AutoModTests\AutoModTests.csproj'

function Invoke-TestSuite([string]$name, [string]$filter) {
    Write-Host "Running $name tests..." -ForegroundColor Cyan
    $arguments = @('test', $project, '-c', 'Release')
    if ($NoRestore) {
        $arguments += '--no-restore'
    }
    $arguments += @('--filter', $filter)
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$name tests failed with exit code $LASTEXITCODE."
    }
}

function Invoke-LongSuites {
    $longTestClasses = @(
        'EggTests',
        'FeatureMonitor',
        'LivingDexEmeraldRegressionTests',
        'LivingDexEmeraldSaveFileTests',
        'LivingDexExternalSaveDiagnosticTests',
        'LivingDexFullSeriesTests',
        'LivingDexPerformanceRegressionTests',
        'LivingDexPerformanceTests',
        'LivingDexRecommendedBuildTests',
        'LivingDexShinyTests',
        'LivingDexTests',
        'PerformanceSimulation',
        'RibbonBatchExternalSaveDiagnosticTests',
        'ShinyEggDexTests',
        'TeamTests',
        'TransferDexTests',
        'WebSetFetch'
    )

    $failedSuites = [System.Collections.Generic.List[string]]::new()
    $skippedSuites = [System.Collections.Generic.List[string]]::new()
    $externalRibbonSave = Join-Path $PSScriptRoot 'logs\main'
    foreach ($className in $longTestClasses) {
        if ($className -eq 'RibbonBatchExternalSaveDiagnosticTests' -and -not (Test-Path -LiteralPath $externalRibbonSave -PathType Leaf)) {
            $skippedSuites.Add("$className requires external Sword/Shield save at logs/main")
            Write-Warning "Skipping ${className}: external save logs/main is not present."
            continue
        }
        try {
            Invoke-TestSuite "long-running $className" "Category=LongRunning&FullyQualifiedName~$className"
        }
        catch {
            $failedSuites.Add($className)
            Write-Warning "Continuing after long-running $className failed."
        }
    }

    if ($skippedSuites.Count -gt 0) {
        Write-Host "Skipped long-running suites: $($skippedSuites -join ', ')" -ForegroundColor Yellow
    }
    if ($failedSuites.Count -gt 0) {
        throw "Long-running suites failed: $($failedSuites -join ', ')"
    }
}

switch ($Suite) {
    'Fast' {
        # Keep network, external-save, matrix, performance, and full living-dex checks out of the quick feedback loop.
        Invoke-TestSuite 'fast' 'Category!=LongRunning'
    }
    'Long' {
        Invoke-LongSuites
    }
    'All' {
        Invoke-TestSuite 'fast' 'Category!=LongRunning'
        Invoke-LongSuites
    }
}
