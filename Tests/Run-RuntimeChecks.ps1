param(
    [ValidateRange(800, 7680)][int]$Width = 1280,
    [ValidateRange(600, 4320)][int]$Height = 720
)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
$project = Join-Path $PSScriptRoot '..'
$isolation = Join-Path $game 'Plugin Development\QuitToMainMenu\Tests\Isolation'
$builds = @(
    (Join-Path $project 'QOLCharSelector.csproj')
    (Join-Path $PSScriptRoot 'RuntimeChecks.csproj')
    (Join-Path $isolation 'Isolation.csproj')
)
foreach ($file in $builds) {
    dotnet build $file -c Release -p:NuGetAudit=false
    if ($LASTEXITCODE) { throw "Build failed for $file" }
}

$artifacts = Join-Path $game 'artifacts'
$results = Join-Path $artifacts ('QOLCharSelector-' + [guid]::NewGuid().ToString('N'))
$root = Join-Path $results 'Game'
$marker = Join-Path $root 'quit-to-menu-test.instance'
$label = 'Isolated QOLCharSelector regression checks'
New-Item -ItemType Directory -Path $root | Out-Null
New-Item -ItemType File -Path $marker -Value $label | Out-Null
Write-Output "Saving test results in $results"
try {
    foreach ($directory in 'Silverpine_Data\StreamingAssets', 'BepInEx\plugins', 'BepInEx\patchers') {
        New-Item -ItemType Directory -Path (Join-Path $root $directory) | Out-Null
    }
    foreach ($file in 'Silverpine.exe', 'UnityPlayer.dll', 'UnityCrashHandler64.exe', 'winhttp.dll', 'doorstop_config.ini', 'MonoBleedingEdge') {
        Copy-Item -LiteralPath (Join-Path $game $file) -Destination $root -Recurse
    }
    Get-ChildItem -LiteralPath (Join-Path $game 'Silverpine_Data') |
        Where-Object Name -ne 'StreamingAssets' |
        Copy-Item -Destination (Join-Path $root 'Silverpine_Data') -Recurse
    Copy-Item -LiteralPath (Join-Path $game 'Silverpine_Data\StreamingAssets\PlayerCharacter_Example Custom Character.silc') -Destination (Join-Path $root 'Silverpine_Data\StreamingAssets')
    Copy-Item -LiteralPath (Join-Path $game 'BepInEx\core') -Destination (Join-Path $root 'BepInEx') -Recurse
    Copy-Item -LiteralPath (Join-Path $isolation 'bin\Release\netstandard2.1\QuitToMenuTestIsolation.dll') -Destination (Join-Path $root 'BepInEx\patchers')
    $plugins = @(
        (Join-Path $game 'BepInEx\plugins\ModdingTools\ModdingTools.dll')
        (Join-Path $game 'BepInEx\plugins\ModdingTools\Newtonsoft.Json.dll')
        (Join-Path $project 'bin\Release\QOLCharSelector.dll')
        (Join-Path $PSScriptRoot 'bin\Release\netstandard2.1\QOLCharSelector.RuntimeChecks.dll')
    )
    Copy-Item -LiteralPath $plugins -Destination (Join-Path $root 'BepInEx\plugins')
    $arguments = "-screen-fullscreen 0 -screen-width $Width -screen-height $Height -logFile runtime-player.log"
    $process = Start-Process -FilePath (Join-Path $root 'Silverpine.exe') -WorkingDirectory $root -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (!$process.WaitForExit(180000)) {
        $process.Kill()
        $process.WaitForExit()
        throw 'The isolated game timed out.'
    }
    $report = Join-Path $root 'runtime-report.txt'
    Get-Content -LiteralPath $report
    if ($process.ExitCode -ne 0 -or (Get-Content -LiteralPath $report -Tail 1) -ne 'ALL CHECKS PASSED') {
        throw "Runtime checks failed. See $results"
    }
    if (Select-String -LiteralPath (Join-Path $root 'runtime-player.log') -Pattern 'Exception|\[Error|Assertion failed' -Quiet) {
        throw "Errors in the Unity log. See $results"
    }
}
finally {
    foreach ($file in 'isolation.txt', 'runtime-report.txt', 'runtime-player.log', 'BepInEx\LogOutput.log') {
        $path = Join-Path $root $file
        if (Test-Path -LiteralPath $path) {
            Copy-Item -LiteralPath $path -Destination $results
        }
    }
    # Only the marked game copy created in this run can be removed.
    foreach ($path in $artifacts, $results, $root, $marker) {
        if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing to clean a linked path $path"
        }
    }
    if ((Resolve-Path -LiteralPath $root).Path -ne $root -or
        [IO.Path]::GetDirectoryName($root) -ne $results -or
        [IO.Path]::GetDirectoryName($results) -ne $artifacts -or
        (Get-Content -LiteralPath $marker -Raw).Trim() -ne $label) {
        throw "Unexpected test path or marker in $root"
    }
    Remove-Item -LiteralPath $root -Recurse -Force
}
