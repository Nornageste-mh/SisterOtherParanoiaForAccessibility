# ============================================================================
#  build_driver.ps1 -- 编译「进程内 E2E 驱动插件」（仅测试用，不进发布包）
#
#  这个插件和模组一起加载进游戏进程，在进程内伪造输入、推进剧情，
#  不调用任何 Win32 输入 API，因此不需要激活游戏窗口。
#
#  用法：
#    pwsh -NoProfile -File tools\e2e\build_driver.ps1
#    pwsh -NoProfile -File tools\e2e\build_driver.ps1 -GameDir "D:\Steam\..."
#  产物：tools\e2e\driver\bin\Release\SopA11yE2E.dll
# ============================================================================

[CmdletBinding()]
param(
    [string]$GameDir = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $GameDir) {
    $find = Join-Path $here '..\find_gamedir.ps1'
    if (Test-Path -LiteralPath $find) { $GameDir = & $find }
    if (-not $GameDir) { throw '找不到游戏目录；请用 -GameDir 指定' }
}
if (-not (Test-Path -LiteralPath $GameDir)) { throw "游戏目录不存在：$GameDir" }

$proj = Join-Path $here 'driver\SopA11yE2E.csproj'
Write-Host "编译 $proj"
& dotnet build $proj -c $Configuration -v minimal "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) { throw "驱动插件编译失败（exit $LASTEXITCODE）" }

$dll = Join-Path $here "driver\bin\$Configuration\SopA11yE2E.dll"
if (-not (Test-Path -LiteralPath $dll)) { throw "编译成功但没有找到 $dll" }
Write-Host "产物：$dll"
