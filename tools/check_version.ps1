#Requires -Version 5.1
<#
    版本一致性自检 —— 无头、不启动游戏、不需要游戏 dll。

    本仓版本号必须四处一致，且**冻结在当前版本**（发版才升号）：
      1. mod\src\SisterOtherParanoiaA11y\SisterOtherParanoiaA11y.csproj 的 <Version>
      2. mod\src\SisterOtherParanoiaA11y\Plugin.cs 的 [BepInPlugin] 版本号
      3. CHANGELOG.md「版本清单」表格里的最后一行
      4. CHANGELOG.md 顶部「## x.y.z（开发中）」小节标题
    （构建产物 DLL 的 FileVersion 若存在也顺带核对。）

    为什么机械检查：BepInEx 对含字母的版本号会**静默跳过整个插件**，
    csproj 与 BepInPlugin 不一致又会让包名/日志互相矛盾 —— 这两种错
    在实机上表现为「插件没加载」，排查成本极高。

    用法：
        pwsh -NoProfile -File tools\check_version.ps1
        pwsh -NoProfile -File tools\check_version.ps1 -Expected 0.1.0.2
#>
[CmdletBinding()]
param(
    # 期望版本；留空则从 csproj 读取后校验其它三处一致（推荐）。
    [string]$Expected = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $root "mod\src\SisterOtherParanoiaA11y\SisterOtherParanoiaA11y.csproj"
$plugin = Join-Path $root "mod\src\SisterOtherParanoiaA11y\Plugin.cs"
$changelog = Join-Path $root "CHANGELOG.md"
$dll = Join-Path $root "mod\src\SisterOtherParanoiaA11y\bin\Release\SisterOtherParanoiaA11y.dll"

function Fail($msg) { Write-Host ""; Write-Host "FAIL  $msg" -ForegroundColor Red; exit 1 }
function Ok($msg) { Write-Host "  ok  $msg" -ForegroundColor Green }

function Read-Utf8($path) {
    return [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
}

Write-Host ""
Write-Host "=== 版本一致性自检（当前仓：$root） ===" -ForegroundColor Cyan

foreach ($p in @($csproj, $plugin, $changelog)) {
    if (-not (Test-Path -LiteralPath $p)) { Fail "缺少文件: $p" }
}

$csprojText = Read-Utf8 $csproj
$m = [regex]::Match($csprojText, '<Version>\s*([^<\s]+)\s*</Version>')
if (-not $m.Success) { Fail "csproj 里找不到 <Version> 节点" }
$vCsproj = $m.Groups[1].Value
if ($vCsproj -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    Fail "csproj 版本 '$vCsproj' 不是四段纯数字 —— BepInEx 会静默跳过含字母的版本"
}
Ok "csproj <Version> = $vCsproj"

$pluginText = Read-Utf8 $plugin
$m = [regex]::Match($pluginText, '\[BepInPlugin\([^\]]*?"(\d+\.\d+\.\d+\.\d+)"')
if (-not $m.Success) { Fail "Plugin.cs 里找不到 [BepInPlugin(..., ""x.y.z.w"")]" }
$vPlugin = $m.Groups[1].Value
if ($vPlugin -ne $vCsproj) { Fail "BepInPlugin 版本 $vPlugin ≠ csproj 版本 $vCsproj" }
Ok "BepInPlugin 版本 = $vPlugin（与 csproj 一致）"

$clText = Read-Utf8 $changelog
$m = [regex]::Match($clText, '(?m)^\| (\d+\.\d+\.\d+\.\d+) \|')
if (-not $m.Success) { Fail "CHANGELOG.md 里找不到「版本清单」表格行（| x.y.z.w | …）" }
# 表格按时间顺序排列，取最后一个出现的版本号
$versions = [regex]::Matches($clText, '(?m)^\| (\d+\.\d+\.\d+\.\d+) \|') | ForEach-Object { $_.Groups[1].Value }
$vTable = $versions[-1]
if ($vTable -ne $vCsproj) { Fail "CHANGELOG 版本清单最后一行 $vTable ≠ csproj 版本 $vCsproj（版本冻结时两处必须一起改）" }
Ok "CHANGELOG 版本清单最后一行 = $vTable"

$m = [regex]::Match($clText, '(?m)^## (\d+\.\d+\.\d+\.\d+)')
if (-not $m.Success) { Fail "CHANGELOG.md 里找不到「## x.y.z.w」版本小节" }
$vSection = $m.Groups[1].Value
if ($vSection -ne $vCsproj) { Fail "CHANGELOG 顶部小节标题版本 $vSection ≠ csproj 版本 $vCsproj" }
Ok "CHANGELOG 顶部小节 = $vSection"

if ($Expected -and $Expected -ne $vCsproj) {
    Fail "期望版本 $Expected ≠ 当前版本 $vCsproj"
}

if (Test-Path -LiteralPath $dll) {
    $fv = (Get-Item -LiteralPath $dll).VersionInfo.FileVersion
    if ($fv -and ($fv -notlike "$vCsproj*")) {
        Fail "构建产物 FileVersion=$fv 与版本 $vCsproj 不一致（需重新构建）"
    }
    Ok "构建产物 FileVersion = $fv"
} else {
    Write-Host "  （未找到构建产物，跳过 FileVersion 核对）" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "PASS  版本一致：$vCsproj（四处 + 构建产物）" -ForegroundColor Green
Write-Host ""
exit 0
