#Requires -Version 5.1
<#
    定位《妹妹、他人、妄想症》的游戏安装目录（只读，不启动游戏）。

    为什么单独抽一个脚本：compile_check.ps1 与 probe\run_probe.ps1 都要游戏目录，
    以前两边各自写死了作者本机的 `D:\Steam\steamapps\common\Sister Other Paranoia`。
    别人克隆仓库后路径不同，脚本第一行就炸，而且写死作者路径本身也不该进源码。

    解析顺序（先命中先返回）：
      1. -GameDir 参数
      2. 环境变量 SISTER_OTHER_PARANOIA_GAMEDIR
      3. 环境变量 A11Y_GAMEDIR
      4. Steam 注册表 + libraryfolders.vdf 里的各个库目录

    只把**路径**写到标准输出；找不到时退出码 1，由调用方给出自己的提示。
    这样调用方可以 `$g = & $helper -GameDir $x`，输出里不会混进别的东西。

    注意：本脚本必须保存为 UTF-8 **带 BOM** —— Windows PowerShell 5.1 读无 BOM
    的脚本会按 GBK 解码，中文注释变乱码并直接语法错误。
#>
[CmdletBinding()]
param(
    [string]$GameDir = "",
    # 游戏可执行文件名：用来确认目录真的是游戏根目录，而不是同名空目录
    [string]$ExeName = "SisterOtherParanoia.exe",
    # 游戏在 steamapps\common 下的目录名
    [string]$FolderName = "Sister Other Paranoia"
)

$ErrorActionPreference = "Stop"

function Get-NormalizedPath([string]$p) {
    if ([string]::IsNullOrWhiteSpace($p)) { return $null }
    # 注册表里可能是 d:/steam 这种正斜杠写法，也可能带尾斜杠
    $p = $p.Trim().Trim('"').Replace('/', '\').TrimEnd('\')
    return $p
}

function Test-GameRoot([string]$p) {
    $p = Get-NormalizedPath $p
    if (-not $p) { return $null }
    if (Test-Path -LiteralPath (Join-Path $p $ExeName)) {
        return (Resolve-Path -LiteralPath $p).Path
    }
    return $null
}

# ---- 1) 显式参数 / 环境变量 ----
$candidates = New-Object System.Collections.Generic.List[string]
foreach ($c in @($GameDir, $env:SISTER_OTHER_PARANOIA_GAMEDIR, $env:A11Y_GAMEDIR)) {
    if (-not [string]::IsNullOrWhiteSpace($c)) { $candidates.Add($c) }
}

# ---- 2) Steam：注册表里的安装目录 + 所有库目录 ----
$steamRoots = New-Object System.Collections.Generic.List[string]
foreach ($key in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
    try {
        $props = Get-ItemProperty -LiteralPath $key -ErrorAction Stop
        foreach ($name in @('SteamPath', 'InstallPath')) {
            if ($props.PSObject.Properties[$name] -and $props.$name) {
                $steamRoots.Add((Get-NormalizedPath $props.$name))
            }
        }
    } catch { }
}

# libraryfolders.vdf：Steam 库可能不止一个盘。格式形如
#     "path"        "D:\\Steam"
# 用正则抓 path 字段就够了，不需要完整 VDF 解析器。
foreach ($steamRoot in @($steamRoots)) {
    $vdf = Join-Path $steamRoot 'steamapps\libraryfolders.vdf'
    if (-not (Test-Path -LiteralPath $vdf)) { continue }
    try {
        foreach ($line in (Get-Content -LiteralPath $vdf -Encoding UTF8 -ErrorAction Stop)) {
            $m = [regex]::Match($line, '"path"\s+"([^"]+)"')
            if ($m.Success) {
                $lib = $m.Groups[1].Value.Replace('\\', '\')
                $candidates.Add((Join-Path $lib "steamapps\common\$FolderName"))
            }
        }
    } catch { }
}
foreach ($steamRoot in @($steamRoots)) {
    $candidates.Add((Join-Path $steamRoot "steamapps\common\$FolderName"))
}

# ---- 3) 逐个验证 ----
foreach ($c in @($candidates)) {
    $hit = Test-GameRoot $c
    if ($hit) { Write-Output $hit; exit 0 }
}

exit 1
