<#
    打发布 zip。

    用法：
        cd <本文件所在的 mod 目录>
        .\release.ps1
        .\release.ps1 -GameDir "D:\...\Sister Other Paranoia"

    产物：
        .\dist\SisterOtherParanoiaA11y-<版本>.zip     ← 上传到 GitHub Releases

    发布包 = mod\package\ 的全部内容（BepInEx 5.4.23.5 运行时 + 插件 +
    nvdaControllerClient.dll + 用户文档 + LICENSE / NOTICE.md / 更新日志.md + licenses\）。

    本脚本做三件守卫：
      1) 版本号三处一致：DLL FileVersion == csproj <Version> == Plugin.cs BepInPlugin 版本；
      2) 发布红线自检：禁止开发文件（.pdb/.cs/.log/.cfg 等）、禁止 BepInEx\config、
         禁止 interop/unity-libs 等游戏本体 dll 混进包（BepInEx core dll 必须保留）；
      3) zip 结构自检：条目分隔符必须是 '/'，且关键条目（LICENSE/NOTICE.md/更新日志.md 等）齐全。

    另外：dist\ 里如果还留着旧版本的 zip，会打印醒目警告（上传时容易传错文件）。
    默认**不删**旧包；确认不要了再加 -PurgeOld 让脚本清掉其他版本。

    安装包里**不含安装程序**：补丁是 BepInEx 运行时挂载的，不修改游戏文件，
    安装就是「把 package\ 里的东西拷进游戏根目录」，手写说明足够。

    发布包不进版本库（见 .gitignore）：每次发版都会往历史里塞一个几十 MB
    的二进制，而 git 对 zip 没法做增量，重打包一次就多存一整份。
#>
[CmdletBinding()]
param(
    # 留空则用 tools\find_gamedir.ps1 解析（-GameDir > SISTER_OTHER_PARANOIA_GAMEDIR
    # > A11Y_GAMEDIR > Steam 库），不把作者本机路径写死在源码里。
    [string]$GameDir = "",
    # 打完后删掉 dist\ 里其他版本的 zip。默认不删：旧包可能还要重发或留档，
    # 脚本不该替人决定。审计提示过「dist 里躺着 0.1.0.0/0.1.0.1，上传时可能传错」，
    # 所以平时只警告，明确要清理时才传这个开关。
    [switch]$PurgeOld
)

$ErrorActionPreference = "Stop"
$mod  = $PSScriptRoot
$repo = Split-Path -Parent $mod
$pkg  = Join-Path $mod "package"
$out  = Join-Path $mod "dist"

function Step($msg) { Write-Host "`n>>> $msg" -ForegroundColor Cyan }
function Ok($msg)   { Write-Host "    $msg" -ForegroundColor Green }
function Fail($msg) {
    Write-Host ""
    Write-Host "FAIL  $msg" -ForegroundColor Red
    exit 1
}

# ------------------------------------------------------------
# 解析游戏目录（release 需要先跑 build.ps1，而 build 要确认游戏真的装着）
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $finder = Join-Path $repo "tools\find_gamedir.ps1"
    if (Test-Path -LiteralPath $finder) {
        $found = & $finder
        if ($LASTEXITCODE -eq 0 -and $found) { $GameDir = ($found | Select-Object -Last 1) }
    }
}
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    Fail "找不到游戏目录：用 -GameDir 指定，或设置环境变量 SISTER_OTHER_PARANOIA_GAMEDIR / A11Y_GAMEDIR"
}

# ------------------------------------------------------------
Step "1/5  编译并组包（build.ps1 内含 lint_repeat + compile_check 守卫）"
& (Join-Path $mod "build.ps1") -GameDir $GameDir
if ($LASTEXITCODE -ne 0) { Fail "build.ps1 失败" }

$dll = Join-Path $mod "src\SisterOtherParanoiaA11y\bin\Release\SisterOtherParanoiaA11y.dll"
if (-not (Test-Path -LiteralPath $dll)) { Fail "找不到 $dll" }
$verDll = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileVersion
Ok "SisterOtherParanoiaA11y.dll FileVersion = $verDll"

# ------------------------------------------------------------
Step "2/5  版本号三处一致：DLL FileVersion / csproj / BepInPlugin"
$csprojPath = Join-Path $mod "src\SisterOtherParanoiaA11y\SisterOtherParanoiaA11y.csproj"
$pluginCs   = Join-Path $mod "src\SisterOtherParanoiaA11y\Plugin.cs"
if (-not (Test-Path -LiteralPath $csprojPath)) { Fail "找不到 $csprojPath" }
if (-not (Test-Path -LiteralPath $pluginCs))   { Fail "找不到 $pluginCs" }

$verCsproj = $null
try {
    $verCsproj = ([xml](Get-Content -LiteralPath $csprojPath -Raw)).Project.PropertyGroup.Version
} catch { Fail "读取 csproj 版本号失败：$($_.Exception.Message)" }
$verCsproj = if ($verCsproj) { $verCsproj.Trim() } else { "" }

$m = Select-String -LiteralPath $pluginCs -Pattern 'BepInPlugin\([^)]*"([^"]+)"\s*\)' | Select-Object -First 1
if (-not $m) { Fail "在 Plugin.cs 里找不到 BepInPlugin 特性" }
$verPlugin = $m.Matches[0].Groups[1].Value.Trim()

Ok "csproj <Version> = $verCsproj"
Ok "Plugin.cs BepInPlugin = $verPlugin"
Ok "DLL FileVersion = $verDll"
if ($verDll -ne $verCsproj -or $verPlugin -ne $verCsproj) {
    Fail "版本号不一致：DLL=$verDll  csproj=$verCsproj  BepInPlugin=$verPlugin —— 三处必须完全一致（本项目冻结 0.1.0.2）"
}
$ver = $verCsproj

# ------------------------------------------------------------
Step "3/5  校验安装包内容（必需文件 + 发布红线自检）"
$need = @(
    "winhttp.dll",
    "doorstop_config.ini",
    ".doorstop_version",
    "BepInEx\core\BepInEx.dll",
    "BepInEx\core\0Harmony.dll",
    "BepInEx\plugins\SisterOtherParanoiaA11y.dll",
    "BepInEx\plugins\nvdaControllerClient.dll",
    "nvdaControllerClient.dll",
    "licenses\THIRD-PARTY-NOTICES.txt",
    "LICENSE",
    "NOTICE.md",
    "更新日志.md"
)
$ok = $true
foreach ($n in $need) {
    $p = Join-Path $pkg $n
    if (Test-Path -LiteralPath $p) { Ok "[ok]   $n" }
    else { Write-Host "    [MISS] $n" -ForegroundColor Red; $ok = $false }
}

# 用户文档：按扩展名收集，避免在这个脚本里写死中文文件名
$docs = @(Get-ChildItem $pkg -Filter "*.md" -File)
if ($docs.Count -lt 2) { Write-Host "    [MISS] package\ 里的用户文档不足两份" -ForegroundColor Red; $ok = $false }
foreach ($d in $docs) { Ok "[ok]   $($d.Name)" }

# ---- 发布红线：开发文件 / BepInEx 配置 / 游戏本体 dll 不许混进包 ----
# 为什么用「dll 白名单」而不是黑名单：游戏本体 dll 的名字会变（interop、
# unity-libs、Assembly-CSharp、UnityEngine.* 等），黑名单永远漏。白名单只放行
# 明确要随包分发的 BepInEx core 与补丁自身，多出来任何 dll 都直接失败。
$devExt = @(".pdb", ".cs", ".log", ".cfg", ".user", ".suo", ".zip", ".mdb",
            ".exp", ".lib", ".ilk", ".nupkg", ".cache", ".orig", ".rej")
$allowedDll = @(
    "BepInEx\core\0Harmony.dll",
    "BepInEx\core\0Harmony20.dll",
    "BepInEx\core\BepInEx.dll",
    "BepInEx\core\BepInEx.Harmony.dll",
    "BepInEx\core\BepInEx.Preloader.dll",
    "BepInEx\core\HarmonyXInterop.dll",
    "BepInEx\core\Mono.Cecil.dll",
    "BepInEx\core\Mono.Cecil.Mdb.dll",
    "BepInEx\core\Mono.Cecil.Pdb.dll",
    "BepInEx\core\Mono.Cecil.Rocks.dll",
    "BepInEx\core\MonoMod.RuntimeDetour.dll",
    "BepInEx\core\MonoMod.Utils.dll",
    "BepInEx\plugins\SisterOtherParanoiaA11y.dll",
    "BepInEx\plugins\nvdaControllerClient.dll",
    "nvdaControllerClient.dll",
    "winhttp.dll"
)
# 禁止出现的目录：BepInEx 运行期配置、IL2CPP interop、unity-libs 等游戏本体产物
$badDirRe = '(?i)(^|\\)(BepInEx\\config|BepInEx\\interop|BepInEx\\cache|interop|unity-libs)(\\|$)'

$pkgFull = (Resolve-Path -LiteralPath $pkg).Path
foreach ($f in @(Get-ChildItem -LiteralPath $pkg -Recurse -File -Force)) {
    $rel = $f.FullName.Substring($pkgFull.Length).TrimStart('\')
    $ext = [System.IO.Path]::GetExtension($rel).ToLowerInvariant()

    if ($devExt -contains $ext) {
        Write-Host "    [红线] 开发文件混进包：$rel" -ForegroundColor Red
        $ok = $false
    }
    if ($rel -match $badDirRe) {
        Write-Host "    [红线] 不该随包的目录：$rel" -ForegroundColor Red
        $ok = $false
    }
    if ($ext -eq ".dll" -and -not ($allowedDll -contains $rel)) {
        Write-Host "    [红线] 非白名单 dll（疑似游戏本体/interop）：$rel" -ForegroundColor Red
        $ok = $false
    }
    # licenses\ 只放许可原文（.txt），别把 dll/开发文件塞进去绕过检查
    if ($rel -match '(?i)^licenses\\' -and $ext -ne ".txt") {
        Write-Host "    [红线] licenses\ 里出现非 .txt 文件：$rel" -ForegroundColor Red
        $ok = $false
    }
}
Ok "发布红线通过：无开发文件、无 BepInEx\config、无游戏本体 dll；BepInEx core dll 与 licenses\*.txt 保留"

if (-not $ok) { Fail "安装包校验未通过" }

# ------------------------------------------------------------
Step "4/5  打 zip 并校验条目结构"
New-Item -ItemType Directory -Force -Path $out | Out-Null
$zip = Join-Path $out "SisterOtherParanoiaA11y-$ver.zip"

# 不要用 Compress-Archive：Windows PowerShell 5.1 下它生成的条目名用反斜杠，
# Linux/macOS 解压会得到一坨名字里带反斜杠的平铺文件。
# tools\makezip.ps1 手工建条目，分隔符固定为 '/'。
& (Join-Path $mod "tools\makezip.ps1") -Source $pkg -Zip $zip
if (-not (Test-Path -LiteralPath $zip)) { Fail "zip 没生成" }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$za = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    $names = @($za.Entries | ForEach-Object { $_.FullName })
    $total = $names.Count
} finally { $za.Dispose() }

$badN = @($names | Where-Object { $_ -like '*\*' }).Count
if ($badN -gt 0) { Fail "$badN 个 zip 条目用了反斜杠分隔符" }

$zipNeed = @(
    "LICENSE",
    "NOTICE.md",
    "更新日志.md",
    "licenses/THIRD-PARTY-NOTICES.txt",
    "BepInEx/core/BepInEx.dll",
    "BepInEx/plugins/SisterOtherParanoiaA11y.dll"
)
foreach ($n in $zipNeed) {
    if ($names -contains $n) { Ok "[zip ok] $n" }
    else { Fail "zip 里缺关键条目：$n" }
}

Ok $zip
Ok ("{0} MB, {1} 个条目" -f [Math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1), $total)

# ---- dist\ 旧包卫生：别让上传 Release 的人抓错文件 ----
# 旧版本 zip 不随版本库走，但会一直躺在 dist\ 里。审计时 dist\ 同时有
# 0.1.0.0 / 0.1.0.1 / 0.1.0.2 三个包，肉眼很容易传错。
$zipItem = Get-Item -LiteralPath $zip
$stale = @(Get-ChildItem -LiteralPath $out -Filter "*.zip" -File |
           Where-Object { $_.FullName -ne $zipItem.FullName })
if ($stale.Count -gt 0) {
    Write-Host "    警告：dist\ 里还有 $($stale.Count) 个旧包，上传 Release 时确认别传错：" -ForegroundColor Yellow
    foreach ($s in $stale) {
        Write-Host ("      - {0}（{1:yyyy-MM-dd HH:mm}，{2:N2} MB）" -f
                    $s.Name, $s.LastWriteTime, ($s.Length / 1MB)) -ForegroundColor Yellow
    }
    if ($PurgeOld) {
        foreach ($s in $stale) {
            Remove-Item -LiteralPath $s.FullName -Force
            Write-Host ("      已删除 " + $s.Name) -ForegroundColor Yellow
        }
    } else {
        Write-Host "      （确实不要旧包了，加 -PurgeOld 重跑可清掉）" -ForegroundColor Yellow
    }
}

# ------------------------------------------------------------
Step "5/5  完成"
Write-Host @"

发布：把 $zip 上传到 GitHub Releases（tag 用 v$ver）。
用户拿到后解压，把里面的东西整体拷进游戏根目录即可。

"@ -ForegroundColor Cyan
