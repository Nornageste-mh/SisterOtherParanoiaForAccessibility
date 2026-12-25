# ============================================================================
#  build_stub.ps1 -- 编译「静音语音捕获桩」nvdaControllerClient.dll + 离线单测
#
#  为什么需要：实机 E2E 不能真的出声（不能打扰用户、也不能借用用户正在跑的
#  NVDA）。桩 DLL 顶替 nvdaControllerClient.dll，testIfRunning() 返回 0 让模组
#  选中 NVDA 后端，speakText() 不发声、只把文字写进 UTF-8 日志，
#  于是「游戏念了什么」变成可断言的文本。
#
#  用法：
#    pwsh -NoProfile -File tools\e2e\build_stub.ps1 -OutDir tools\e2e\bin -SelfTest
#    pwsh -NoProfile -File tools\e2e\build_stub.ps1 -OutDir D:\somewhere\bin
#
#  产物（OutDir 里）：
#    nvdaControllerClient.dll   桩，64 位，导出与原 DLL 相同的 7 个函数
#    stub_selftest.exe          离线单测：加载桩 -> 调用 -> 回读日志校验
#
#  编译产物不入库：本仓库 .gitignore 里的 `bin/` 已经覆盖 tools/e2e/bin/。
# ============================================================================

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$GccPath = 'D:\w64devkit\bin\gcc.exe',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'

function Find-Gcc {
    param([string]$Preferred)
    if ($Preferred -and (Test-Path -LiteralPath $Preferred)) { return $Preferred }
    foreach ($c in @('gcc.exe')) {
        $cmd = Get-Command $c -ErrorAction SilentlyContinue
        if ($cmd) { return $cmd.Source }
    }
    foreach ($p in @('D:\w64devkit\bin\gcc.exe', 'C:\msys64\mingw64\bin\gcc.exe',
                     'C:\Program Files\mingw-w64\bin\gcc.exe')) {
        if (Test-Path -LiteralPath $p) { return $p }
    }
    return $null
}

function Find-VcVars64 {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $inst = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath 2>$null
        if (-not $inst) {
            $inst = & $vswhere -latest -products * -property installationPath 2>$null
        }
        if ($inst) {
            $vc = Join-Path ($inst | Select-Object -First 1) 'VC\Auxiliary\Build\vcvars64.bat'
            if (Test-Path -LiteralPath $vc) { return $vc }
        }
    }
    return $null
}

$gcc     = Find-Gcc -Preferred $GccPath
$vcvars  = if (-not $gcc) { Find-VcVars64 } else { $null }
if (-not $gcc -and -not $vcvars) {
    throw "找不到 gcc.exe 或 Visual Studio vcvars64.bat。请用 -GccPath 指定 gcc，或安装 VS C++ 生成工具。"
}
$srcDll  = Join-Path $PSScriptRoot 'nvda_stub.c'
$srcTest = Join-Path $PSScriptRoot 'stub_selftest.c'
foreach ($f in @($srcDll, $srcTest)) {
    if (-not (Test-Path -LiteralPath $f)) { throw "缺少源码：$f" }
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$outDirAbs = (Resolve-Path -LiteralPath $OutDir).Path
$dllPath   = Join-Path $outDirAbs 'nvdaControllerClient.dll'
$exePath   = Join-Path $outDirAbs 'stub_selftest.exe'

if ($gcc) {
    Write-Host "gcc : $gcc"
    & $gcc --version | Select-Object -First 1 | ForEach-Object { Write-Host "     $_" }
    Write-Host "src : $srcDll"

    Write-Host "== 编译桩 DLL =="
    & $gcc -shared -O2 -Wall -Wextra -o $dllPath $srcDll
    if ($LASTEXITCODE -ne 0) { throw "gcc 编译桩 DLL 失败（exit $LASTEXITCODE）" }

    Write-Host "== 编译离线单测 =="
    & $gcc -O2 -Wall -Wextra -municode -o $exePath $srcTest
    if ($LASTEXITCODE -ne 0) { throw "gcc 编译单测失败（exit $LASTEXITCODE）" }
} else {
    Write-Host "msvc: $vcvars"
    Write-Host "src : $srcDll"
    $objDll  = Join-Path $outDirAbs 'nvda_stub.obj'
    $objTest = Join-Path $outDirAbs 'stub_selftest.obj'
    Write-Host "== 编译桩 DLL (MSVC) =="
    & cmd /c "`"$vcvars`" >nul && cl /nologo /LD /O2 /W3 /utf-8 /D_CRT_SECURE_NO_WARNINGS /Fe:`"$dllPath`" /Fo:`"$objDll`" `"$srcDll`""
    if ($LASTEXITCODE -ne 0) { throw "MSVC 编译桩 DLL 失败（exit $LASTEXITCODE）" }

    Write-Host "== 编译离线单测 (MSVC) =="
    & cmd /c "`"$vcvars`" >nul && cl /nologo /O2 /W3 /utf-8 /D_CRT_SECURE_NO_WARNINGS /Fe:`"$exePath`" /Fo:`"$objTest`" `"$srcTest`""
    if ($LASTEXITCODE -ne 0) { throw "MSVC 编译单测失败（exit $LASTEXITCODE）" }
}

foreach ($p in @($dllPath, $exePath)) {
    $fi = Get-Item -LiteralPath $p
    Write-Host ("   产出 {0}  {1} 字节" -f $fi.Name, $fi.Length)
}

if ($SelfTest) {
    Write-Host "== 运行离线单测（不启动游戏、不碰 NVDA）=="
    $logPath = Join-Path $outDirAbs 'selftest-speech.log'
    if (Test-Path -LiteralPath $logPath) { Remove-Item -LiteralPath $logPath -Force }
    & $exePath $dllPath $logPath
    $rc = $LASTEXITCODE
    Write-Host "== 单测日志（前 12 行）=="
    if (Test-Path -LiteralPath $logPath) {
        Get-Content -LiteralPath $logPath -Encoding UTF8 -TotalCount 12 |
            ForEach-Object { Write-Host "    $_" }
    }
    if ($rc -ne 0) { throw "离线单测失败（exit $rc）" }
    Write-Host "== 单测通过 =="
}

[pscustomobject]@{
    Gcc     = $gcc
    Dll     = $dllPath
    TestExe = $exePath
}
