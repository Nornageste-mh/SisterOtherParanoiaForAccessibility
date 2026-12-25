# ============================================================================
#  run_e2e.ps1 -- 《妹妹、他人、妄想症》无障碍模组 实机自动化 E2E（零焦点版）
#
#  设计原则（用户要求）：
#    · 不抢用户的焦点、不注入系统输入 —— 本脚本里没有
#      SetForegroundWindow / SendInput / keybd_event / PostMessage / AttachThreadInput；
#    · 不真的发声 —— nvdaControllerClient.dll 换成「静音语音捕获桩」，
#      模组以为 NVDA 在跑，念出来的文字只写日志；
#    · 全流程由游戏进程内的测试插件 tools/e2e/driver 驱动：
#      它在进程内伪造 UnityEngine.Input 的读取、用 Naninovel 的
#      IInputSampler("Continue").Activate() 推进剧情，因此不需要激活窗口。
#
#  一条命令跑完：
#    备份 -> 编译桩与插件 -> 部署 -> SW_SHOWNOACTIVATE 启动 -> 等驱动自行跑完并退出
#    -> 收集证据 -> 按 SHA256 还原 -> 写 summary.md
#
#  用法：
#    pwsh -NoProfile -File tools\e2e\run_e2e.ps1
#    pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -NoMute
#    pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -TestBackend   # 额外测 F9（会把语音后端切到其它读屏，默认不测）
#    pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -Mode restore -RunDir <上次目录>
#
#  产物全部写进 -RunDir（默认 D:\DSHWorkSpace\work\e2e-runs\<时间戳>），
#  台词属于 IP 红线，绝不放进仓库。
# ============================================================================

[CmdletBinding()]
param(
    [string]$GameDir = '',
    [string]$SaveDir = '',
    [string]$RunRoot = 'D:\DSHWorkSpace\work\e2e-runs',
    [string]$RunDir = '',
    [int]$TimeLimitSeconds = 900,
    [int]$StorySeconds = 420,
    [string]$GccPath = 'D:\w64devkit\bin\gcc.exe',
    [string]$QuitName = 'ExitButton',
    [string]$StartName = 'NewGameButton',
    [ValidateSet('prepare', 'full', 'restore')][string]$Mode = 'full',
    [ValidateSet('smoke', 'playthrough')][string]$Scenario = 'smoke',
    [switch]$NoMute,
    [switch]$TestBackend
)

$ErrorActionPreference = 'Stop'
$script:E2E = $PSScriptRoot
$script:Repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path

# ============================================================================
#  0. 路径
# ============================================================================

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $finder = Join-Path $script:Repo 'tools\find_gamedir.ps1'
    if (Test-Path -LiteralPath $finder) {
        $found = & $finder
        if ($LASTEXITCODE -eq 0 -and $found) { $GameDir = ($found | Select-Object -Last 1) }
    }
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$ExePath = Join-Path $GameDir 'SisterOtherParanoia.exe'
$PluginDir = Join-Path $GameDir 'BepInEx\plugins'
$CfgPath = Join-Path $GameDir 'BepInEx\config\sop.a11y.reader.cfg'
$LogOutPath = Join-Path $GameDir 'BepInEx\LogOutput.log'
$DllRoot = Join-Path $GameDir 'nvdaControllerClient.dll'
$DllPlug = Join-Path $PluginDir 'nvdaControllerClient.dll'
$ModDllDst = Join-Path $PluginDir 'SisterOtherParanoiaA11y.dll'
$DriverDllDst = Join-Path $PluginDir 'SopA11yE2E.dll'
$LegacyModDll = Join-Path $PluginDir 'SopAccess.dll'

if (-not $SaveDir) {
    $SaveDir = Join-Path $env:USERPROFILE 'AppData\LocalLow\HazeDenki\SisterOtherParanoia'
}
foreach ($p in @($ExePath, $PluginDir)) {
    if (-not (Test-Path -LiteralPath $p)) { throw "找不到必要路径：$p" }
}

if (-not $RunDir) { $RunDir = Join-Path $RunRoot (Get-Date -Format 'yyyyMMdd-HHmmss') }
New-Item -ItemType Directory -Force -Path $RunDir | Out-Null
$RunDir = (Resolve-Path -LiteralPath $RunDir).Path
$BackupDir = Join-Path $RunDir 'backup'
$ArtDir = Join-Path $RunDir 'artifacts'
$BinDir = Join-Path $RunDir 'bin'
New-Item -ItemType Directory -Force -Path $BackupDir, $ArtDir, $BinDir | Out-Null

$script:LogPath = Join-Path $RunDir 'drive.log'
$script:SpeechLogPath = Join-Path $ArtDir 'speech.log'
$script:Manifest = [ordered]@{}
$script:GamePid = 0
$script:LaunchPid = 0
$script:GameHwnd = [IntPtr]::Zero
$script:OrigForeground = [IntPtr]::Zero
$script:Muted = $false
$script:DesktopHandle = [IntPtr]::Zero
$script:DesktopName = ''
$script:Result = $null
$script:Deployed = New-Object System.Collections.ArrayList

function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }

function Log {
    param([string]$Message)
    $line = "$(Now-Str) $Message"
    Write-Host $line
    Add-Content -LiteralPath $script:LogPath -Value $line -Encoding utf8
}

function Get-Sha256 {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

# ============================================================================
#  1. Win32：只保留「启动进程 + 找窗口 + 移窗口」。
#     刻意不声明任何输入注入 / 置前 API。
# ============================================================================

$csWin = @'
using System;
using System.Text;
using System.Runtime.InteropServices;

public static class SopWin32
{
    public const int SW_SHOWNOACTIVATE = 4;
    public const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateDesktopW(string name, IntPtr dev, IntPtr dm, int flags, uint access, IntPtr sa);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool CloseDesktop(IntPtr hDesk);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool CreateProcessW(string app, StringBuilder cmdLine, IntPtr pa, IntPtr ta,
        bool inherit, uint flags, IntPtr env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct STARTUPINFO
    {
        public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow; public short cbReserved2; public IntPtr lpReserved2;
        public IntPtr hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public uint dwProcessId, dwThreadId; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    public static IntPtr FindUnityWindow(uint pid)
    {
        IntPtr best = IntPtr.Zero; int bestArea = 0;
        EnumWindows(delegate (IntPtr h, IntPtr l)
        {
            uint wpid; GetWindowThreadProcessId(h, out wpid);
            if (wpid != pid) return true;
            if (!IsWindowVisible(h)) return true;
            var cls = new StringBuilder(256); GetClassNameW(h, cls, 256);
            if (cls.ToString() != "UnityWndClass") return true;
            RECT r; if (!GetWindowRect(h, out r)) return true;
            int area = (r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea) { bestArea = area; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    public static string DescribeWindow(IntPtr h)
    {
        if (h == IntPtr.Zero) return "(none)";
        var t = new StringBuilder(512); GetWindowTextW(h, t, 512);
        var c = new StringBuilder(256); GetClassNameW(h, c, 256);
        uint pid; GetWindowThreadProcessId(h, out pid);
        return string.Format("hwnd=0x{0:X} pid={1} class={2} title={3}", h.ToInt64(), pid, c, t);
    }

    public static void MoveOffscreen(IntPtr h)
    {
        // 只是把窗口挪到屏幕外，不激活、不改 z 序：用户桌面不会被游戏挡住。
        SetWindowPos(h, IntPtr.Zero, -32000, -32000, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }
}
'@
if (-not ('SopWin32' -as [type])) { Add-Type -TypeDefinition $csWin -Language CSharp }

$csMute = Join-Path $script:E2E 'AudioMute.cs'
if (Test-Path -LiteralPath $csMute) {
    if (-not ('SopE2E.AudioMute' -as [type])) { Add-Type -Path $csMute }
}

# ============================================================================
#  2. 备份 / 还原
# ============================================================================

function Backup-Item {
    param([string]$Path, [string]$Slot, [string]$Rel = '')
    if (-not (Test-Path -LiteralPath $Path)) { return }
    if (-not $Rel) { $Rel = Split-Path $Path -Leaf }
    $dest = Join-Path (Join-Path $BackupDir $Slot) $Rel
    $destDir = Split-Path -Parent $dest
    if ($destDir) { New-Item -ItemType Directory -Force -Path $destDir | Out-Null }
    $key = "$Slot/$($Rel -replace '\\', '/')"
    Copy-Item -LiteralPath $Path -Destination $dest -Force
    $script:Manifest[$key] = [ordered]@{
        path   = $Path
        sha256 = (Get-Sha256 $dest)
        length = (Get-Item -LiteralPath $dest).Length
        backup = $dest
    }
}

function Backup-SaveDir {
    if (-not (Test-Path -LiteralPath $SaveDir)) { Log "[backup] 存档目录不存在，跳过：$SaveDir"; return }
    $base = (Resolve-Path -LiteralPath $SaveDir).Path
    Get-ChildItem -LiteralPath $base -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($base.Length).TrimStart('\')
        Backup-Item -Path $_.FullName -Slot 'savedir' -Rel $rel
    }
}

function Save-Manifest {
    $p = Join-Path $BackupDir 'script-manifest.json'
    ($script:Manifest | ConvertTo-Json -Depth 6) | Set-Content -LiteralPath $p -Encoding utf8
}

function Restore-All {
    Log "== 还原开始 =="
    $p = Join-Path $BackupDir 'script-manifest.json'
    if ((Test-Path -LiteralPath $p) -and (-not $script:Manifest -or $script:Manifest.Keys.Count -eq 0)) {
        $obj = Get-Content -LiteralPath $p -Raw | ConvertFrom-Json
        foreach ($prop in $obj.PSObject.Properties) {
            $v = $prop.Value
            $script:Manifest[$prop.Name] = [ordered]@{ path = $v.path; sha256 = $v.sha256; length = $v.length; backup = $v.backup }
        }
    }
    if (-not $script:Manifest -or $script:Manifest.Keys.Count -eq 0) { Log "[restore] 没有清单，无法还原"; return $false }

    $fail = 0
    $saved = @{}
    foreach ($key in $script:Manifest.Keys) {
        $e = $script:Manifest[$key]
        if ($key.StartsWith('savedir/')) { $saved[$key.Substring(8)] = $true; continue }
        if (-not (Test-Path -LiteralPath $e.backup)) { Log "[restore] 备份缺失：$key"; $fail++; continue }
        $dir = Split-Path -Parent $e.path
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        $copied = $false
        for ($try = 0; $try -lt 5 -and -not $copied; $try++) {
            try {
                Copy-Item -LiteralPath $e.backup -Destination $e.path -Force
                $copied = $true
            } catch {
                Start-Sleep -Milliseconds 400
            }
        }
        if (-not $copied) { Log "[restore] 复制失败（文件被占用）：$key"; $fail++; continue }
        if ((Get-Sha256 $e.path) -ne $e.sha256) { Log "[restore] SHA256 不符：$key"; $fail++ }
    }

    if (Test-Path -LiteralPath $SaveDir) {
        $base = (Resolve-Path -LiteralPath $SaveDir).Path
        Get-ChildItem -LiteralPath $base -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($base.Length).TrimStart('\') -replace '\\', '/'
            if (-not $saved.ContainsKey($rel)) { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue }
        }
    }

    # 本次部署、但原来不存在的文件：还原时没有备份可回写，直接删掉
    foreach ($path in $script:Deployed) {
        $rel = $path.Substring($GameDir.Length).TrimStart('\') -replace '\\\\', '/'
        $leaf = Split-Path $path -Leaf
        if ($script:Manifest.Contains('plugins/' + $leaf) -or $script:Manifest.Contains('root/' + $leaf) -or $script:Manifest.Contains('config/' + $leaf)) { continue }
        if (Test-Path -LiteralPath $path) { Log "[restore] 删除本次部署且原本不存在的文件：$rel"; Remove-Item -LiteralPath $path -Force }
    }

    if ($fail -eq 0) { Log "== 还原校验通过：$($script:Manifest.Keys.Count) 个文件 SHA256 全部一致 =="; return $true }
    Log "== 还原失败项：$fail =="
    return $false
}

# ============================================================================
#  3. 准备：备份 -> 编译桩/模组/驱动 -> 部署 -> 改配置
# ============================================================================

function Invoke-Prepare {
    Log "== 准备阶段 =="
    Log "游戏目录 $GameDir"
    Log "存档目录 $SaveDir"
    $script:OrigForeground = [SopWin32]::GetForegroundWindow()
    Log "[focus] 启动前前台：$([SopWin32]::DescribeWindow($script:OrigForeground))"

    Backup-Item -Path $DllRoot -Slot 'root'
    Backup-Item -Path $DllPlug -Slot 'plugins'
    Backup-Item -Path $ModDllDst -Slot 'plugins'
    Backup-Item -Path $DriverDllDst -Slot 'plugins'
    Backup-Item -Path $LegacyModDll -Slot 'plugins'
    Backup-Item -Path $CfgPath -Slot 'config'
    Backup-Item -Path $LogOutPath -Slot 'logs'
    foreach ($f in @('Player.log', 'Player-prev.log', 'Settings.json')) {
        $p = Join-Path $SaveDir $f
        if (Test-Path -LiteralPath $p) { Backup-Item -Path $p -Slot 'logs' -Rel $f }
    }
    Backup-SaveDir
    Save-Manifest
    Log "[backup] 已记录 $($script:Manifest.Keys.Count) 个文件"

    if (Test-Path -LiteralPath $LegacyModDll) {
        Remove-Item -LiteralPath $LegacyModDll -Force
        Log "[deploy] 临时移出旧模组 SopAccess.dll（测试后按 SHA256 还原）"
    }

    # 1) 语音桩
    & (Join-Path $script:E2E 'build_stub.ps1') -OutDir $BinDir -GccPath $GccPath | Out-Null
    $stub = Join-Path $BinDir 'nvdaControllerClient.dll'
    if (-not (Test-Path -LiteralPath $stub)) { throw "桩 DLL 编译失败" }
    $selfLog = Join-Path $ArtDir 'stub-selftest.log'
    & (Join-Path $BinDir 'stub_selftest.exe') $stub $selfLog 2>&1 | Set-Content -LiteralPath (Join-Path $ArtDir 'stub-selftest.txt') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "桩离线单测失败（exit $LASTEXITCODE）" }
    Log "[stub] 编译并自测通过：sha256 $(Get-Sha256 $stub)"

    # 2) 模组（全新编译，带调试符号只留在 run 目录）
    $modProj = Join-Path $script:Repo 'mod\src\SisterOtherParanoiaA11y\SisterOtherParanoiaA11y.csproj'
    Log "[build] 模组：$modProj"
    & dotnet build $modProj -c Release -v minimal "-p:SisterOtherParanoiaGameDir=$GameDir" 2>&1 |
        Set-Content -LiteralPath (Join-Path $ArtDir 'build-mod.txt') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "模组编译失败，见 artifacts\build-mod.txt" }
    $modDll = Join-Path $script:Repo 'mod\src\SisterOtherParanoiaA11y\bin\Release\SisterOtherParanoiaA11y.dll'
    if (-not (Test-Path -LiteralPath $modDll)) { throw "找不到模组 DLL：$modDll" }

    # 3) 驱动插件
    $drvProj = Join-Path $script:E2E 'driver\SopA11yE2E.csproj'
    & dotnet build $drvProj -c Release -v minimal "-p:GameDir=$GameDir" 2>&1 |
        Set-Content -LiteralPath (Join-Path $ArtDir 'build-driver.txt') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "驱动插件编译失败，见 artifacts\build-driver.txt" }
    $drvDll = Join-Path $script:E2E 'driver\bin\Release\SopA11yE2E.dll'
    if (-not (Test-Path -LiteralPath $drvDll)) { throw "找不到驱动 DLL：$drvDll" }

    # 4) 部署
    Copy-Item -LiteralPath $stub -Destination $DllRoot -Force
    Copy-Item -LiteralPath $stub -Destination $DllPlug -Force
    Copy-Item -LiteralPath $modDll -Destination $ModDllDst -Force
    Copy-Item -LiteralPath $drvDll -Destination $DriverDllDst -Force
    foreach ($d in @($DllRoot, $DllPlug, $ModDllDst, $DriverDllDst)) { [void]$script:Deployed.Add($d) }
    Log "[deploy] 桩 / 模组 $(Get-Sha256 $modDll) / 驱动 $(Get-Sha256 $drvDll)"

    # 5) 配置：语音后端钉死 NVDA；退出确认对象名 = Exit（模组默认空 = 不生效）
    $cfgDir = Split-Path -Parent $CfgPath
    if (-not (Test-Path -LiteralPath $cfgDir)) { New-Item -ItemType Directory -Force -Path $cfgDir | Out-Null }
    if (-not (Test-Path -LiteralPath $CfgPath)) {
        $defaultCfg = "[朗读]`r`n语音后端 = NVDA`r`n`r`n[界面导航]`r`n退出确认对象名 = $QuitName`r`n"
        [System.IO.File]::WriteAllText($CfgPath, $defaultCfg, (New-Object System.Text.UTF8Encoding($false)))
        [void]$script:Deployed.Add($CfgPath)
    }
    $bytes = [System.IO.File]::ReadAllBytes($CfgPath)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $enc = New-Object System.Text.UTF8Encoding($false)
    $text = $enc.GetString($bytes, ($(if ($hasBom) { 3 } else { 0 })), ($bytes.Length - $(if ($hasBom) { 3 } else { 0 })))
    $text = [regex]::Replace($text, '(?m)^(语音后端)[ \t]*=[ \t]*.*$', '${1} = NVDA')
    $text = [regex]::Replace($text, '(?m)^(退出确认对象名)[ \t]*=[ \t]*.*$', ('${1} = ' + $QuitName))
    $outBytes = $enc.GetBytes($text)
    if ($hasBom) { $outBytes = [byte[]](0xEF, 0xBB, 0xBF) + $outBytes }
    [System.IO.File]::WriteAllBytes($CfgPath, $outBytes)
    $check = Get-Content -LiteralPath $CfgPath -Encoding UTF8 -Raw
    if ($check -notmatch '(?m)^语音后端[ \t]*=[ \t]*NVDA[ \t]*$') { throw "配置改写失败：语音后端" }
    if ($check -notmatch ('(?m)^退出确认对象名[ \t]*=[ \t]*' + [regex]::Escape($QuitName) + '[ \t]*$')) { throw '配置改写失败：退出确认对象名' }
    Copy-Item -LiteralPath $CfgPath -Destination (Join-Path $ArtDir 'prepared-cfg.cfg') -Force
    Log "[cfg] 语音后端=NVDA；退出确认对象名=$QuitName"

    if (Test-Path -LiteralPath $LogOutPath) { [System.IO.File]::WriteAllText($LogOutPath, '') }
    if (Test-Path -LiteralPath $script:SpeechLogPath) { Remove-Item -LiteralPath $script:SpeechLogPath -Force }
    Log "== 准备完成 =="
}

# ============================================================================
#  4. 启动（不抢焦点）与等待退出
# ============================================================================

function Start-Game {
    $running = @(Get-Process -Name 'SisterOtherParanoia' -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) { throw "启动前检测到已有 SisterOtherParanoia 进程（pid=$($running[0].Id)），请先手动关闭" }

    $env:SteamAppId = '4240150'
    $env:SteamGameId = '4240150'
    $env:SOP_E2E_OUT = $RunDir
    $env:SOP_E2E_SPEECH_LOG = $script:SpeechLogPath
    $env:SOP_E2E_TIME_LIMIT = "$TimeLimitSeconds"
    $env:SOP_E2E_STORY_SECONDS = "$StorySeconds"
    $env:SOP_E2E_QUIT_NAME = $QuitName
    $env:SOP_E2E_START_NAME = $StartName
    $env:SOP_E2E_TEST_F9 = $(if ($TestBackend) { '1' } else { '0' })
    $env:SOP_E2E_SCENARIO = $Scenario
    # 旁路文件：万一游戏被 Steam 重新拉起（环境变量丢失），插件仍能找回输出目录
    $sideOut = Join-Path $env:TEMP 'sop_e2e_out_path.txt'
    [System.IO.File]::WriteAllText($sideOut, $RunDir, (New-Object System.Text.UnicodeEncoding($false, $true)))
    $sideSpeech = Join-Path $env:TEMP 'sop_e2e_speech_path.txt'
    [System.IO.File]::WriteAllText($sideSpeech, $script:SpeechLogPath, (New-Object System.Text.UnicodeEncoding($false, $true)))

    $script:DesktopName = 'SOP_E2E_' + (Get-Date -Format 'HHmmss')
    $script:DesktopHandle = [SopWin32]::CreateDesktopW($script:DesktopName, [IntPtr]::Zero, [IntPtr]::Zero, 0, 0x10000000, [IntPtr]::Zero)
    if ($script:DesktopHandle -eq [IntPtr]::Zero) {
        $e2 = [System.ComponentModel.Win32Exception]::new([System.Runtime.InteropServices.Marshal]::GetLastWin32Error())
        throw "CreateDesktop 失败：$($e2.Message)"
    }
    Log "[desktop] 已创建独立桌面 $($script:DesktopName)：游戏窗口只出现在这个桌面上，用户桌面看不到、也不会被抢焦点"

    $si = New-Object 'SopWin32+STARTUPINFO'
    $si.cb = [System.Runtime.InteropServices.Marshal]::SizeOf($si)
    $si.dwFlags = 1
    $si.wShowWindow = 4               # SW_SHOWNOACTIVATE
    $si.lpDesktop = $script:DesktopName
    $pi = New-Object 'SopWin32+PROCESS_INFORMATION'
    $cmd = New-Object System.Text.StringBuilder ('"' + $ExePath + '" -screen-fullscreen 0 -screen-width 1280 -screen-height 720')
    Log "[launch] $($cmd.ToString())"
    $ok = [SopWin32]::CreateProcessW($ExePath, $cmd, [IntPtr]::Zero, [IntPtr]::Zero, $false, 0, [IntPtr]::Zero, $GameDir, [ref]$si, [ref]$pi)
    if (-not $ok) {
        $err = [System.ComponentModel.Win32Exception]::new([System.Runtime.InteropServices.Marshal]::GetLastWin32Error()).Message
        throw "CreateProcess 失败：$err"
    }
    [void][SopWin32]::CloseHandle($pi.hThread)
    [void][SopWin32]::CloseHandle($pi.hProcess)
    $script:GamePid = [int]$pi.dwProcessId
    $script:LaunchPid = $script:GamePid
    Log "[launch] pid=$($script:GamePid)（SW_SHOWNOACTIVATE；未调用任何输入注入）"

    # 窗口在独立桌面上：EnumWindows 只枚举当前桌面，所以这里不做任何窗口操作
    Log "[window] 游戏运行在独立桌面，跳过窗口检索与移动（用户桌面看不到窗口）"

    $fg = [SopWin32]::GetForegroundWindow()
    if ($fg -ne $script:OrigForeground) {
        Log "[focus] 警告：前台窗口变了：$([SopWin32]::DescribeWindow($fg))"
    } else {
        Log "[focus] 启动前后前台窗口未变（未抢焦点）"
    }
}

function Wait-Game {
    $deadline = (Get-Date).AddSeconds($TimeLimitSeconds + 120)
    $nextMute = Get-Date
    while ((Get-Date) -lt $deadline) {
        $p = Get-Process -Id $script:GamePid -ErrorAction SilentlyContinue
        if (-not $p) { Log "[wait] 游戏进程已退出"; return $true }

        if (-not $NoMute -and -not $script:Muted -and (Get-Date) -ge $nextMute) {
            try {
                if ('SopE2E.AudioMute' -as [type]) {
                    if ([SopE2E.AudioMute]::SetMute($script:GamePid, $true) -gt 0) {
                        $script:Muted = $true
                        Log "[mute] 已静音游戏音频会话（不影响系统其它声音）"
                    }
                }
            } catch { }
            $nextMute = (Get-Date).AddSeconds(2)
        }
        Start-Sleep -Milliseconds 500
    }
    Log "[wait] 超时（$($TimeLimitSeconds + 120) 秒），游戏仍在运行"
    return $false
}

# ============================================================================
#  5. 收集证据 / 汇总
# ============================================================================

function Copy-LogTail {
    param([string]$Path, [string]$Name, [int]$Lines = 400)
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read,
        ([System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete))
    try {
        $sr = New-Object System.IO.StreamReader($fs, (New-Object System.Text.UTF8Encoding($false)))
        $all = $sr.ReadToEnd()
        $sr.Dispose()
    } finally { $fs.Dispose() }
    $arr = $all -split "`r?`n"
    $tail = $arr[([Math]::Max(0, $arr.Count - $Lines))..($arr.Count - 1)]
    Set-Content -LiteralPath (Join-Path $ArtDir $Name) -Value $tail -Encoding utf8
}

function Invoke-Collect {
    Log "== 收集证据 =="
    Copy-LogTail -Path $LogOutPath -Name 'LogOutput.log'
    Copy-LogTail -Path (Join-Path $SaveDir 'Player.log') -Name 'Player.log'
    Copy-LogTail -Path (Join-Path $SaveDir 'Player-prev.log') -Name 'Player-prev.log'

    $resultPath = Join-Path $RunDir 'result.json'
    if (Test-Path -LiteralPath $resultPath) {
        try { $script:Result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json } catch { Log "[collect] result.json 解析失败：$($_.Exception.Message)" }
    } else {
        Log "[collect] 没有 result.json（驱动可能没加载或被提前终止）"
    }

    $speechCount = 0
    if (Test-Path -LiteralPath $script:SpeechLogPath) {
        $speechCount = (Get-Content -LiteralPath $script:SpeechLogPath -Encoding UTF8 | Measure-Object).Count
    }

    $ok = $false
    $err = '没有驱动结果'
    if ($script:Result) { $ok = [bool]$script:Result.ok; $err = [string]$script:Result.error }
    Log "[collect] result.ok=$ok error=$err 语音行=$speechCount"

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('# 实机 E2E 结果（零焦点模式）')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine("- 运行目录：``$RunDir``")
    [void]$sb.AppendLine("- 开始时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
    [void]$sb.AppendLine("- 结论：**$(if ($ok) { '通过' } else { '未通过' })**$(if ($err) { "（$err）" })")
    [void]$sb.AppendLine("- 语音行数：$speechCount")
    [void]$sb.AppendLine("- 驱动报告：见 ``result.json`` / ``artifacts\speech.log`` / ``artifacts\LogOutput.log``")
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('## 焦点与输入方式')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('- 启动前后前台窗口：' + $(if ([SopWin32]::GetForegroundWindow() -eq $script:OrigForeground) { '未变' } else { '变了（需人工确认）' }))
    [void]$sb.AppendLine('- 系统输入注入：**无**（脚本不含 SetForegroundWindow / SendInput / keybd_event / PostMessage）')
    [void]$sb.AppendLine('- 真实发声：**无**（nvdaControllerClient.dll 为静音日志桩）')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('## 里程碑（来自驱动 result.json）')
    [void]$sb.AppendLine('')
    if ($script:Result -and $script:Result.milestones) {
        foreach ($p in $script:Result.milestones.PSObject.Properties) {
            [void]$sb.AppendLine(('- {0}：{1}' -f $p.Name, $(if ($p.Value) { '✅' } else { '❌' })))
        }
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine(('- 台词句数：{0}；选项出现次数：{1}；继续点击次数：{2}；用时：{3}s' -f `
            $script:Result.dialogueLines, $script:Result.choicesSeen, $script:Result.continueClicks, $script:Result.elapsedSeconds))
        if ($script:Result.navItems) {
            [void]$sb.AppendLine(('- 导航项：{0}' -f (($script:Result.navItems) -join ' / ')))
        }
    } else {
        [void]$sb.AppendLine('- （无）')
    }
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('## 还原')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('- 见 ``drive.log`` 末尾的还原校验行（逐文件 SHA256）。')
    Set-Content -LiteralPath (Join-Path $RunDir 'summary.md') -Value $sb.ToString() -Encoding utf8

    return $ok
}

# ============================================================================
#  6. 主流程
# ============================================================================

if ($Mode -eq 'restore') {
    $null = Restore-All
    exit 0
}

$ok = $false
try {
    Invoke-Prepare
    if ($Mode -eq 'prepare') {
        Log "（-Mode prepare：已完成准备，不启动游戏。记得用 -Mode restore 还原）"
        exit 0
    }

    Start-Game
    $exited = Wait-Game
    Start-Sleep -Milliseconds 500
    $ok = Invoke-Collect
    if (-not $exited) { $ok = $false }
}
catch {
    Log "[fatal] $($_.Exception.Message)"
    Log $_.ScriptStackTrace
}
finally {
    try {
        if ($script:Muted -and ('SopE2E.AudioMute' -as [type])) { [void][SopE2E.AudioMute]::SetMute($script:GamePid, $false) }
    } catch { }
    try {
        if ($script:DesktopHandle -ne [IntPtr]::Zero) { [void][SopWin32]::CloseDesktop($script:DesktopHandle); $script:DesktopHandle = [IntPtr]::Zero }
    } catch { }
    $restored = Restore-All
    if (-not $restored) { $ok = $false }
    Set-Content -LiteralPath (Join-Path $RunDir 'exit.json') -Encoding utf8 -Value (@{
        ok = $ok; restored = $restored; runDir = $RunDir
    } | ConvertTo-Json)
    Log "== 结束：ok=$ok restored=$restored 目录=$RunDir =="
}

if ($ok) { exit 0 } else { exit 1 }
