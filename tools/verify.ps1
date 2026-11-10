#Requires -Version 5.1
<#
    一键无头验证 —— 不启动游戏、不启动 NVDA、不抢焦点、不发出任何声音。

    默认只跑「无需游戏资产」的三项，任何一个失败都会让整个命令以非 0 退出：
      1. 版本一致性           tools\check_version.ps1
      2. 重读缓冲区唯一出口   tools\lint_repeat.ps1 -Path mod/src
      3. 无头单元测试         tests\SisterOtherParanoiaA11y.Tests（TextProc / Repeat / Hotkey）

    加上 -GameDir 后追加「需要本机安装游戏」的两项：
      4. mod 编译             dotnet build（引用游戏 Managed dll）
      5. L1 平台层自检        tools\compile_check.ps1（验证平台层不依赖任何游戏类型）

    用法：
        pwsh -NoProfile -File tools\verify.ps1
        pwsh -NoProfile -File tools\verify.ps1 -GameDir "D:\Steam\steamapps\common\Sister Other Paranoia"

    实机验收（朗读顺序、数字键是否真的选中……）无法自动化，见 测试问卷.md。
#>
[CmdletBinding()]
param(
    [string]$GameDir = "",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Continue"
$root = Split-Path -Parent $PSScriptRoot
$pwshExe = (Get-Process -Id $PID).Path
$results = New-Object System.Collections.ArrayList

function Invoke-Step {
    param(
        [string]$Name,
        [scriptblock]$Body
    )
    Write-Host ""
    Write-Host "── $Name" -ForegroundColor Cyan
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        & $Body
        $code = $LASTEXITCODE
        if ($null -eq $code) { $code = 0 }
    } catch {
        Write-Host "  异常: $($_.Exception.Message)" -ForegroundColor Red
        $code = 1
    }
    $sw.Stop()
    [void]$results.Add([pscustomobject]@{
        Name = $Name
        Code = $code
        Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    })
    if ($code -ne 0) {
        Write-Host "  FAIL  $Name（$([math]::Round($sw.Elapsed.TotalSeconds,2))s）" -ForegroundColor Red
    } else {
        Write-Host "  PASS  $Name（$([math]::Round($sw.Elapsed.TotalSeconds,2))s）" -ForegroundColor Green
    }
}

Push-Location $root
try {
    Invoke-Step "版本一致性（csproj / BepInPlugin / CHANGELOG 四处）" {
        & $pwshExe -NoProfile -File (Join-Path $root "tools\check_version.ps1")
    }

    Invoke-Step "重读缓冲区唯一出口（逐作层不许直连 Speech.Speak）" {
        & $pwshExe -NoProfile -File (Join-Path $root "tools\lint_repeat.ps1") -Path "mod/src"
    }

    Invoke-Step "无头单元测试（TextProc / Repeat / Hotkey，桩掉 Unity 与语音）" {
        & dotnet run --project (Join-Path $root "tests\SisterOtherParanoiaA11y.Tests\SisterOtherParanoiaA11y.Tests.csproj") -c $Configuration
    }

    if ($GameDir) {
        Invoke-Step "mod 编译（需要 $GameDir 下的 Managed dll）" {
            & dotnet build (Join-Path $root "mod\src\SisterOtherParanoiaA11y\SisterOtherParanoiaA11y.csproj") -c $Configuration -v minimal -nowarn:MSB3277 "-p:SisterOtherParanoiaGameDir=$GameDir"
        }

        $cc = Join-Path $root "tools\compile_check.ps1"
        if (Test-Path -LiteralPath $cc) {
            Invoke-Step "L1 平台层自检（不依赖游戏类型）" {
                & $pwshExe -NoProfile -File $cc -GameDir $GameDir
            }
        }
    } else {
        Write-Host ""
        Write-Host "（未给 -GameDir，跳过 mod 编译与 L1 自检）" -ForegroundColor Yellow
    }
}
finally {
    Pop-Location
}

Write-Host ""
Write-Host "=== 汇总 ===" -ForegroundColor Cyan
$failed = 0
foreach ($r in $results) {
    if ($r.Code -eq 0) {
        Write-Host ("  PASS  {0,-46} {1,6}s" -f $r.Name, $r.Seconds) -ForegroundColor Green
    } else {
        $failed++
        Write-Host ("  FAIL  {0,-46} {1,6}s (exit {2})" -f $r.Name, $r.Seconds, $r.Code) -ForegroundColor Red
    }
}
Write-Host ""
if ($failed -gt 0) {
    Write-Host "$failed 项失败。" -ForegroundColor Red
    exit 1
}
Write-Host "全部通过（版本 $((Select-String -Path (Join-Path $root 'mod\src\SisterOtherParanoiaA11y\SisterOtherParanoiaA11y.csproj') -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value)）。" -ForegroundColor Green
exit 0
