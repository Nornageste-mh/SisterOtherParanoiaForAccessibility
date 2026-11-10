#Requires -Version 5.1
<#
    平台层（L1）自检 —— 证明本仓的 L1 代码**没有任何游戏类型依赖**。

    为什么这个脚本要重写：它原来是从上游 A11yFramework 仓库照抄的，找的是
    platform\ 与 contract\ 两个目录；本仓把 L1（平台层）和 L3（逐作层）放在
    同一个目录 mod\src\SisterOtherParanoiaA11y\ 下，namespace 都是
    SisterOtherParanoiaA11y，所以照抄版必然 FAIL，等于没有守卫。

    本仓的 L1 文件清单（8 个）：
        Speech.cs  Nvda.cs  Zdsr.cs  Sapi.cs  Hotkey.cs  UiNav.cs  KeyEdge.cs  Repeat.cs
    契约文件（L2）：A11yHost.cs —— L1 只能通过它拿逐作配置，不许直接碰 Plugin.*。

    做法：
      1) 静态断言：清单齐、namespace 对、注释外无 Plugin.、UiNav 仍是 partial、
         Speech/Zdsr/Hotkey 的关键能力还在、重读缓冲区仍只有一个出口（lint_repeat）。
      2) 编译证明：把 8 个 L1 文件 + A11yHost.cs + 一份最小 UiNav.Game 占位拷进
         .compilecheck\ 临时工程，引用 BepInEx core + UnityEngine 系 + Unity.TextMeshPro，
         **故意不引用 Assembly-CSharp / 任何 Naninovel 程序集**，dotnet build 必须成功。

         编得过  ⇒ L1 确实只依赖引擎与 BepInEx，没有偷偷引用游戏类型。

    用法：
        pwsh -NoProfile -File tools\compile_check.ps1
        pwsh -NoProfile -File tools\compile_check.ps1 -GameDir "D:\...\Sister Other Paranoia"
        pwsh -NoProfile -File tools\compile_check.ps1 -BepInExCore "D:\...\BepInEx\core"
        pwsh -NoProfile -File tools\compile_check.ps1 -Keep     # 保留 .compilecheck\ 供排查

    注意：本脚本必须保存为 UTF-8 **带 BOM** —— Windows PowerShell 5.1
    读无 BOM 的脚本会按 GBK 解码，中文注释变乱码并直接语法错误（流水线 G5）。
#>
[CmdletBinding()]
param(
    # 借一个已安装的本作来取 UnityEngine / TMPro 的引用（L1 不引用任何游戏类型，
    # 但 UnityEngine 程序集在游戏 Managed 目录里）。留空则用 tools\find_gamedir.ps1
    # 解析：-GameDir 参数 > SISTER_OTHER_PARANOIA_GAMEDIR > A11Y_GAMEDIR > Steam 库。
    [string]$GameDir = "",
    # BepInEx core 目录。默认优先用仓库自带的 mod\bep_dl\BepInEx\core（被 gitignore，
    # 由 build.ps1 自动下载），没有则退回游戏目录的 BepInEx\core。
    [string]$BepInExCore = "",
    [switch]$Keep
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$l1 = Join-Path $root "mod\src\SisterOtherParanoiaA11y"
$work = Join-Path $root ".compilecheck"
$src = Join-Path $work "src"
$NL = [Environment]::NewLine
$script:workReady = $false

$L1Files = @("Speech.cs", "Nvda.cs", "Zdsr.cs", "Sapi.cs", "Hotkey.cs",
             "UiNav.cs", "KeyEdge.cs", "Repeat.cs")

function Fail($msg) {
    Write-Host ""
    Write-Host "FAIL  $msg" -ForegroundColor Red
    if ($script:workReady -and -not $Keep) {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    exit 1
}
function Ok($msg) { Write-Host "  ok  $msg" -ForegroundColor Green }

# 把 C# 源码里的注释剥掉，只留代码。
# 源文件里保留了「原来引用的是 Plugin.*」这类说明性注释，人眼看是正常的，
# 不该被机械检查判成违规；反过来，注释里的 Plugin. 也不能拿来给真引用打掩护。
function Get-CodeOnly([string]$path) {
    $lines = [System.IO.File]::ReadAllLines($path)
    $out = New-Object System.Collections.Generic.List[string]
    $inBlock = $false
    foreach ($line in $lines) {
        $sb = New-Object System.Text.StringBuilder
        $i = 0
        while ($i -lt $line.Length) {
            if ($inBlock) {
                $end = $line.IndexOf('*/', $i)
                if ($end -lt 0) { $i = $line.Length }
                else { $inBlock = $false; $i = $end + 2 }
                continue
            }
            $slash = $line.IndexOf('/', $i)
            if ($slash -lt 0) { [void]$sb.Append($line.Substring($i)); break }
            # 行注释
            if ($slash + 1 -lt $line.Length -and $line[$slash + 1] -eq '/') {
                [void]$sb.Append($line.Substring($i, $slash - $i))
                break
            }
            # 块注释开始
            if ($slash + 1 -lt $line.Length -and $line[$slash + 1] -eq '*') {
                [void]$sb.Append($line.Substring($i, $slash - $i))
                $inBlock = $true
                $i = $slash + 2
                continue
            }
            [void]$sb.Append($line.Substring($i, $slash - $i + 1))
            $i = $slash + 1
        }
        $out.Add($sb.ToString())
    }
    return $out
}

Write-Host ""
Write-Host "=== SisterOtherParanoiaA11y 平台层（L1）自检 ===" -ForegroundColor Cyan

# ---------------------------------------------------------------- 1/5 静态断言
Write-Host ""
Write-Host "[1/5] 静态断言：L1 清单 / namespace / 注释外无 Plugin. / partial / 关键能力" -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $l1)) {
    Fail "找不到 L1 目录: $l1（请在仓库根目录下运行本脚本）"
}

foreach ($need in $L1Files) {
    $p = Join-Path $l1 $need
    if (-not (Test-Path -LiteralPath $p)) {
        Fail ("L1 文件清单缺 {0} —— 平台层被删过，或只认旧清单的脚本重建过（流水线 §1.3 平台层单向退化）" -f $need)
    }
}
Ok ("L1 文件清单齐全（{0} 个）" -f $L1Files.Count)

$contract = Join-Path $l1 "A11yHost.cs"
if (-not (Test-Path -LiteralPath $contract)) {
    Fail "找不到契约文件 A11yHost.cs —— L1 与逐作层的唯一接口没了"
}
Ok "契约文件 A11yHost.cs 在"

foreach ($need in $L1Files) {
    $p = Join-Path $l1 $need
    if (-not (Select-String -LiteralPath $p -Pattern 'namespace\s+SisterOtherParanoiaA11y' -Quiet)) {
        Fail ("{0} 的 namespace 不是 SisterOtherParanoiaA11y —— L1 被改过或从别的仓库拷来" -f $need)
    }
}
Ok "L1 文件的 namespace 都是 SisterOtherParanoiaA11y"

# L1 只允许通过 A11yHost 契约拿逐作配置，不许直接引用 Plugin.*。
# 直接引用的话，逐作拷贝时要么编译失败，要么悄悄绑到逐作自己的 Plugin 上。
$bad = @()
foreach ($need in $L1Files) {
    $p = Join-Path $l1 $need
    $n = 0
    foreach ($line in (Get-CodeOnly $p)) {
        if ($line -match 'Plugin\.') { $n++ }
    }
    if ($n -gt 0) { $bad += ("{0} 里 {1} 处" -f $need, $n) }
}
if ($bad.Count -gt 0) {
    Fail ("L1 代码（注释外）还有 Plugin. 引用: " + ($bad -join "; ") + " —— L1 只允许引用 A11yHost.*")
}
Ok "L1 代码（注释外）无 Plugin. 引用，只走 A11yHost 契约"

if (-not (Select-String -LiteralPath (Join-Path $l1 "UiNav.cs") -Pattern 'internal\s+static\s+partial\s+class\s+UiNav' -Quiet)) {
    Fail "UiNav.cs 不是 internal static partial class UiNav —— 逐作区（UiNav.Game.cs）挂不上去"
}
Ok "UiNav 仍是 internal static partial class（引擎 + 逐作区）"

if (-not (Select-String -LiteralPath (Join-Path $l1 "Speech.cs") -Pattern 'CycleAvailable' -Quiet)) {
    Fail "Speech.cs 里没有 CycleAvailable —— 运行中切换后端的能力被删掉了"
}
if (-not (Select-String -LiteralPath (Join-Path $l1 "Zdsr.cs") -Pattern 'GetSpeakState' -Quiet)) {
    Fail "Zdsr.cs 里没有 GetSpeakState —— 争渡后端的可用性判据被改掉了（判据必须是 3/4）"
}
if (-not (Select-String -LiteralPath (Join-Path $l1 "Hotkey.cs") -Pattern 'IsAllDigits' -Quiet)) {
    Fail "Hotkey.cs 里没有纯数字防护 IsAllDigits（流水线 G3：TryParse(""0"") 会成功但得到 KeyCode.None）"
}
Ok "争渡后端 / 切换后端 / 按键解析三个能力都在"

# ---------------------------------------------------------------- 2/5 重读出口
Write-Host ""
Write-Host "[2/5] 重读缓冲区唯一出口：lint_repeat.ps1 -Path <L1 目录>" -ForegroundColor Cyan
$lint = Join-Path $PSScriptRoot "lint_repeat.ps1"
if (-not (Test-Path -LiteralPath $lint)) {
    Fail "找不到 tools\lint_repeat.ps1 —— 重读出口的机械守卫缺失"
}
& $lint -Path $l1
if ($LASTEXITCODE -ne 0) {
    Fail "L1 目录里有绕过重读缓冲区的播报 —— 逐作层将听不到它（lint_repeat 返回 $LASTEXITCODE）"
}

# ---------------------------------------------------------------- 3/5 找引用
Write-Host ""
Write-Host "[3/5] 解析引用（只引用引擎与 BepInEx，**不引用 Assembly-CSharp**）" -ForegroundColor Cyan

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $finder = Join-Path $PSScriptRoot "find_gamedir.ps1"
    if (Test-Path -LiteralPath $finder) {
        $found = & $finder
        if ($LASTEXITCODE -eq 0 -and $found) { $GameDir = ($found | Select-Object -Last 1) }
    }
}
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    Fail "找不到游戏目录：请用 -GameDir 指定，或设置环境变量 SISTER_OTHER_PARANOIA_GAMEDIR / A11Y_GAMEDIR"
}
if (-not (Test-Path -LiteralPath $GameDir)) {
    Fail "游戏目录不存在: $GameDir（用 -GameDir 指定）"
}
Ok "GameDir: $GameDir"

$managed = Get-ChildItem -LiteralPath $GameDir -Directory -Filter "*_Data" |
           ForEach-Object { Join-Path $_.FullName "Managed" } |
           Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $managed) { Fail "在 $GameDir 下找不到 *_Data\Managed" }
Ok "Managed: $managed"

if ([string]::IsNullOrWhiteSpace($BepInExCore)) {
    # 优先仓库自带副本（build.ps1 自动下载到 mod\bep_dl），其次游戏目录
    $repoCore = Join-Path $root "mod\bep_dl\BepInEx\core"
    if (Test-Path -LiteralPath (Join-Path $repoCore "BepInEx.dll")) { $BepInExCore = $repoCore }
    else { $BepInExCore = Join-Path $GameDir "BepInEx\core" }
}
if (-not (Test-Path -LiteralPath (Join-Path $BepInExCore "BepInEx.dll"))) {
    Fail "找不到 $BepInExCore\BepInEx.dll（用 -BepInExCore 指定；或先跑 mod\build.ps1 下载 bep_dl）"
}
Ok "BepInEx core: $BepInExCore"

$refs = @()
foreach ($n in @("BepInEx.dll", "0Harmony.dll")) {
    $p = Join-Path $BepInExCore $n
    if (Test-Path -LiteralPath $p) { $refs += $p } else { Fail "缺少 $p" }
}
foreach ($n in @("UnityEngine.dll", "UnityEngine.CoreModule.dll", "UnityEngine.UIModule.dll",
                 "UnityEngine.UI.dll", "UnityEngine.InputLegacyModule.dll",
                 "UnityEngine.TextRenderingModule.dll", "UnityEngine.IMGUIModule.dll",
                 "Unity.TextMeshPro.dll")) {
    $p = Join-Path $managed $n
    if (Test-Path -LiteralPath $p) { $refs += $p } else { Fail "缺少 $p" }
}
Ok ("引用 {0} 个程序集，不含 Assembly-CSharp / Naninovel / UniTask" -f $refs.Count)

# ---------------------------------------------------------------- 4/5 造临时工程
Write-Host ""
Write-Host "[4/5] 生成临时工程 .compilecheck\" -ForegroundColor Cyan
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
New-Item -ItemType Directory -Force -Path $src | Out-Null
$script:workReady = $true

foreach ($need in $L1Files) {
    Copy-Item -LiteralPath (Join-Path $l1 $need) -Destination $src
}
Copy-Item -LiteralPath $contract -Destination $src

# UiNav 的逐作区（L3）在这里给一份**最小占位**：只补 UiNav.cs 真正用到的两个成员。
# 真东西是 mod\src\SisterOtherParanoiaA11y\UiNav.Game.cs；本自检故意不拷它，
# 因为 L1 必须能独立编译 —— 拷了逐作实现就证明不了「无游戏类型依赖」。
$stub = @'
// 自检用的最小占位（不是逐作实现）。真实逐作区见 UiNav.Game.cs。
// 只补 UiNav.cs 用到的两个 L3 成员：NameAlias、InputFieldRoleName。
using System;
using System.Collections.Generic;
using TMPro;

namespace SisterOtherParanoiaA11y
{
    internal static partial class UiNav
    {
        private static readonly Dictionary<string, string> NameAlias =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Placeholder", "占位" },
        };

        private static string InputFieldRoleName(TMP_InputField inf) { return ""; }
    }
}
'@
[System.IO.File]::WriteAllText((Join-Path $src "UiNav.Game.cs"), $stub, (New-Object System.Text.UTF8Encoding $false))

$items = ""
foreach ($r in $refs) {
    $items += '    <Reference Include="' + [System.IO.Path]::GetFileNameWithoutExtension($r) + '">' + $NL
    $items += '      <HintPath>' + $r + '</HintPath>' + $NL
    $items += '      <Private>false</Private>' + $NL
    $items += '    </Reference>' + $NL
}
$csproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <AssemblyName>SisterOtherParanoiaA11yCompileCheck</AssemblyName>
    <LangVersion>9.0</LangVersion>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <EnableDefaultCompileItems>true</EnableDefaultCompileItems>
    <NoWarn>CS0169;CS0414;CS0649;MSB3277</NoWarn>
    <Deterministic>true</Deterministic>
  </PropertyGroup>
  <ItemGroup>
$items  </ItemGroup>
</Project>
"@
[System.IO.File]::WriteAllText((Join-Path $work "CompileCheck.csproj"), $csproj, (New-Object System.Text.UTF8Encoding $false))
Ok "临时工程已生成（8 个 L1 文件 + A11yHost.cs + 最小 UiNav.Game 占位）"

# ---------------------------------------------------------------- 5/5 编译
Write-Host ""
Write-Host "[5/5] dotnet build（不引用 Assembly-CSharp）" -ForegroundColor Cyan
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail "找不到 dotnet（需要 .NET SDK；本机验证用 8.0.404）"
}
Push-Location $work
try {
    & dotnet build -c Release -v minimal --nologo 2>&1 | ForEach-Object { Write-Host "      $_" }
    $code = $LASTEXITCODE
} finally { Pop-Location }

if ($code -ne 0) {
    Fail "编译失败 —— L1 引用了不该引用的东西（常见原因：引用了 Assembly-CSharp / Naninovel 里的游戏类型）。重跑加 -Keep 可保留 .compilecheck\ 供排查。"
}

Write-Host ""
Write-Host "PASS  L1 只依赖 UnityEngine / TMPro / BepInEx，**没有游戏类型依赖**。" -ForegroundColor Green
Write-Host "      注意：这证明的是「编得过」，不是「跑得对」——" -ForegroundColor Yellow
Write-Host "      行为正确性要靠实机跑 docs\无障碍补丁流水线.md 里的测试问卷。" -ForegroundColor Yellow
Write-Host ""

if (-not $Keep) {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
} else {
    Write-Host "  （-Keep：临时工程保留在 $work）" -ForegroundColor Yellow
}
exit 0
