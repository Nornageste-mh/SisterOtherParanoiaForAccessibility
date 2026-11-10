param(
    # 游戏根目录。留空则用环境变量 SISTER_OTHER_PARANOIA_GAMEDIR / A11Y_GAMEDIR，
    # 再不行就用 tools\find_gamedir.ps1 探测 Steam 库 —— 不把作者本机路径写死。
    [string]$GameDir = $env:SISTER_OTHER_PARANOIA_GAMEDIR
)
$ErrorActionPreference = 'Continue'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class WinB {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
"@

# 解析游戏目录：-GameDir 参数 > 环境变量 > Steam 库（tools\find_gamedir.ps1）。
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $finder = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\find_gamedir.ps1'
    if (Test-Path -LiteralPath $finder) {
        $found = & $finder
        if ($LASTEXITCODE -eq 0 -and $found) { $GameDir = ($found | Select-Object -Last 1) }
    }
}
if ([string]::IsNullOrWhiteSpace($GameDir) -or -not (Test-Path -LiteralPath (Join-Path $GameDir 'SisterOtherParanoia.exe'))) {
    Write-Output "找不到游戏目录：用 -GameDir 指定，或设置环境变量 SISTER_OTHER_PARANOIA_GAMEDIR / A11Y_GAMEDIR。"
    exit 1
}
$G = $GameDir.TrimEnd('\')
# $P = 本脚本所在目录（展开骨架后就是新作的 probe\）
$P = $PSScriptRoot

# 探针插件没编译过就先编译（它要引用本机游戏 Managed dll，只有本机才能编）。
$probeDll = "$P\plugin\bin\Release\SisterOtherParanoiaA11yProbe.dll"
if (-not (Test-Path -LiteralPath $probeDll)) {
  Write-Output "=== 编译探针插件（需要游戏 Managed dll）==="
  & dotnet build "$P\plugin\SisterOtherParanoiaA11yProbe.csproj" -c Release -v minimal -p:SisterOtherParanoiaGameDir="$G"
  if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $probeDll)) {
    Write-Output "探针插件编译失败，中止"
    exit 1
  }
}

$log = "$G\BepInEx\probe_SisterOtherParanoia.log"
$beplog = "$G\BepInEx\LogOutput.log"
$VK_RETURN = 0x0D; $VK_SPACE = 0x20; $VK_ESC = 0x1B

function Key([byte]$vk, [int]$times, [int]$gapMs) {
  for ($i = 0; $i -lt $times; $i++) {
    [WinB]::keybd_event($vk, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 60
    [WinB]::keybd_event($vk, 0, 2, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds $gapMs
  }
}

Write-Output "=== 部署探针插件 ==="
New-Item -ItemType Directory -Force -Path "$G\BepInEx\plugins" | Out-Null
Copy-Item $probeDll "$G\BepInEx\plugins\" -Force
Remove-Item $log -ErrorAction SilentlyContinue
Remove-Item $beplog -ErrorAction SilentlyContinue
Write-Output "已放入 BepInEx\plugins\"

Write-Output "=== 启动游戏 ==="
# 直接启动游戏自己的可执行文件；若游戏必须经 Steam 启动（有 DRM 校验），
# 把下面这行换成： Start-Process "steam://rungameid/<换成该游戏的 Steam AppID>"
Start-Process (Join-Path $G 'SisterOtherParanoia.exe') -WorkingDirectory $G

$proc = $null
for ($i = 0; $i -lt 40; $i++) {
  Start-Sleep -Seconds 3
  $proc = Get-Process -Name 'SisterOtherParanoia' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($proc -and $proc.MainWindowHandle -ne 0) { break }
}
if (-not $proc) { Write-Output "进程未启动，中止"; return }
Write-Output ("进程 PID={0} 窗口句柄={1}" -f $proc.Id, $proc.MainWindowHandle)

Start-Sleep -Seconds 40
Write-Output "=== 聚焦窗口并发送按键 ==="
[WinB]::ShowWindow($proc.MainWindowHandle, 9) | Out-Null
[WinB]::SetForegroundWindow($proc.MainWindowHandle) | Out-Null
Start-Sleep -Seconds 2
Write-Output "--- 回车 x2 ---"
Key $VK_RETURN 2 2500
Start-Sleep -Seconds 8
Write-Output "--- 空格 x20（推进剧情）---"
Key $VK_SPACE 20 1400
Start-Sleep -Seconds 5

Write-Output ""
Write-Output "=== BepInEx LogOutput.log 前 60 行 ==="
Get-Content $beplog -ErrorAction SilentlyContinue -TotalCount 60

Write-Output ""
Write-Output "=== $log 行数: $((Get-Content $log -ErrorAction SilentlyContinue | Measure-Object).Count) ==="
Get-Content $log -ErrorAction SilentlyContinue -TotalCount 80

Write-Output ""
Write-Output "=== 截图 ==="
& "$P\screenshot.ps1" -Out "$P\shot_probe.png"
