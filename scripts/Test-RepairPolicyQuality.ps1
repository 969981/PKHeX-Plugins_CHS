param([Parameter(Mandatory=$true)][string]$ReportDirectory)
$ErrorActionPreference = 'Stop'
$expectedGames = @('RD','GD','E','Pt','B','X','US','GP','SW','BD','PLA','SL','ZA')
$policies = @('ExistingFallback','LocalOnly','PreferIdentity')
$files = @(Get-ChildItem (Join-Path $ReportDirectory 'policy-comparison') -Filter '*.json')
$errors = [System.Collections.Generic.List[string]]::new()
$rows = @()
foreach ($game in $expectedGames) {
    $file = @($files | Where-Object BaseName -ceq $game)
    if ($file.Count -ne 1) { $errors.Add("Missing/duplicate fixture: $game"); continue }
    $data = @(Get-Content $file[0].FullName -Raw | ConvertFrom-Json)
    if (@($data | Where-Object { $_.Game -cne $game }).Count) { $errors.Add("Fixture game mismatch: $game") }
    $rows += $data
}
if ($files.Count -ne 13) { $errors.Add("Expected 13 files, got $($files.Count)") }
foreach ($g in ($rows | Group-Object Game,Fault)) {
    $pair = @($g.Group)
    if ($pair.Count -ne 3 -or @($pair.Policy | Sort-Object -Unique).Count -ne 3 -or
        @($pair | Where-Object { $_.Policy -notin $policies }).Count -or
        @($pair.InputValid | Sort-Object -Unique).Count -ne 1) {
        $errors.Add("Unpaired input: $($g.Name)")
    }
}
$summary = @()
foreach ($policy in $policies) {
    $all = @($rows | Where-Object Policy -eq $policy)
    $invalid = @($all | Where-Object { -not $_.InputValid })
    $repaired = @($invalid | Where-Object Repaired)
    $local = @($repaired | Where-Object { -not $_.Regenerated })
    $regen = @($invalid | Where-Object Regenerated)
    $exact = @($repaired | Where-Object ExactOriginal)
    $pending = @($invalid | Where-Object AwaitingChoice)
    $collateral = @($repaired | Where-Object { $_.NonTargetIdentityFields.Count -gt 0 })
    $oracle = @($pending | Where-Object { $_.OracleChoiceExact -eq $true })
    $other = @($invalid | Where-Object { -not ($_.Repaired -or $_.AwaitingChoice) })
    if ($invalid.Count -ne 105) { $errors.Add("$policy invalid coverage $($invalid.Count)/105") }
    foreach ($row in $all) {
        if (-not $row.SourceUnchanged -or ($row.Repaired -ne (-not $row.InputValid -and $row.OutputValid)) -or
            ($row.InputValid -and (-not $row.OutputValid -or $row.ExactInput -ne $true)) -or
            (-not $row.OutputValid -and $row.ExactInput -ne $true) -or
            ($row.AwaitingChoice -and ($row.Repaired -or $row.Regenerated -or $row.OutputValid))) {
            $errors.Add("Inconsistent or unsafe row: $policy/$($row.Game)/$($row.Fault)")
        }
    }
    if ($policy -ne 'ExistingFallback') {
        if ($local.Count -lt 87) { $errors.Add("$policy local repair floor: $($local.Count)/87") }
        if ($exact.Count -lt 64) { $errors.Add("$policy exact repair floor: $($exact.Count)/64") }
        foreach ($row in $collateral) { $errors.Add("Non-target identity: $policy/$($row.Game)/$($row.Fault): $($row.NonTargetIdentityFields -join ',')") }
    }
    if ($policy -eq 'LocalOnly' -and $regen.Count -ne 0) { $errors.Add('LocalOnly regenerated') }
    if ($policy -eq 'PreferIdentity') {
        if ($regen.Count -gt 2) { $errors.Add("PreferIdentity regeneration ceiling: $($regen.Count)/2") }
        if ($other.Count -gt 0) { $errors.Add("PreferIdentity unresolved without choice: $($other.Count)") }
    }
    $summary += [pscustomobject]@{ Policy=$policy; Invalid=$invalid.Count; Local=$local.Count; Regenerated=$regen.Count;
        Exact=$exact.Count; AwaitingChoice=$pending.Count; OracleChoiceExact=$oracle.Count;
        NonTargetIdentity=$collateral.Count; UnresolvedWithoutChoice=$other.Count }
}
$result = [pscustomobject]@{ SchemaVersion=2; BaselineCommit='79d084ffc782de39a674244744b99c11a1d24b4a';
    Passed=($errors.Count -eq 0); FixtureFiles=$files.Count; Rows=$rows.Count; Policies=$summary; Violations=@($errors.ToArray()) }
$result | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $ReportDirectory 'policy-quality-gate.json')
$summary | Format-Table -AutoSize
if ($errors.Count) { foreach ($e in $errors) { Write-Host "GATE FAIL: $e" }; throw "Repair policy quality gate failed: $($errors.Count) violation(s)" }
Write-Host 'REPAIR_POLICY_GATE PASS'
