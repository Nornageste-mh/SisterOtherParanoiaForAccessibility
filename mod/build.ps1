#Requires -Version 5.1
<#
    可复现构建：下载依赖 → 编译插件 → 出口守卫 → 组装安装包

    用法：
        cd <本文件所在的 mod 目录>
        .\build.ps1

    产物：
        .\package\    ← 直接拷进游戏根目录即可用

    安装包不含安装程序：补丁是 BepInEx 运行时挂载的，不修改游戏文件，
    安装就是「把 package\ 里的东西拷进有 SisterOtherParanoia.exe 的那一层」。
    手写说明见 package\安装说明.md。

    安装包里带了第三方二进制（BepInEx、UnityDoorstop、HarmonyX、Mono.Cecil、
    MonoMod、NVDA Controller Client），它们的许可证与来源说明放在 licenses\，
    由本脚本从 .\licenses\ 复制进去（LGPL-2.1 要求随二进制分发附上许可证文本）。

    注意：本脚本必须保存为 UTF-8 带 BOM —— Windows PowerShell 5.1 读无 BOM 的
    脚本会按 GBK 解码，中文注释变乱码并直接语法错误。
#>
[CmdletBinding()]
param(
    # 留空则用 tools\find_gamedir.ps1 解析（-GameDir > SISTER_OTHER_PARANOIA_GAMEDIR
    # > A11Y_GAMEDIR > Steam 库），不把作者本机路径写死在源码里。
    [string]$GameDir = "",
    # 依赖版本（如需升级改这里）
    [string]$BepInExVersion = "5.4.23.5",
    [string]$NvdaClientUrl  = "https://download.nvaccess.org/releases/2026.2/nvda_2026.2_controllerClient.zip",
    # 复用已有的下载缓存（可选）：设 A11Y_CACHE=某个 mod 目录即可，没有就自己下
    [string]$CacheDir = "$env:A11Y_CACHE"
)

$ErrorActionPreference = "Stop"
$mod  = $PSScriptRoot
$repo = Split-Path -Parent $mod
$dl   = Join-Path $mod "dl"
New-Item -ItemType Directory -Force -Path $dl | Out-Null

# 游戏目录：参数 > 环境变量 > Steam 库（tools\find_gamedir.ps1）。
# 以前这里写死了作者本机的 D:\Steam\...，别人克隆后第一行就炸。
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $finder = Join-Path $repo "tools\find_gamedir.ps1"
    if (Test-Path -LiteralPath $finder) {
        $found = & $finder
        if ($LASTEXITCODE -eq 0 -and $found) { $GameDir = ($found | Select-Object -Last 1) }
    }
}

function Step($msg) { Write-Host "`n>>> $msg" -ForegroundColor Cyan }
function Ok($msg)   { Write-Host "    $msg" -ForegroundColor Green }

# ------------------------------------------------------------
Step "1/6  检查游戏目录"
if (-not (Test-Path -LiteralPath (Join-Path $GameDir "SisterOtherParanoia.exe"))) {
    Write-Host "    找不到游戏：$GameDir" -ForegroundColor Red
    Write-Host "    用 -GameDir 参数指定游戏根目录。"
    exit 1
}
Ok $GameDir

# ------------------------------------------------------------
Step "2/6  获取 BepInEx $BepInExVersion (win x64)"
$bepZip = Join-Path $dl "BepInEx_win_x64_$BepInExVersion.zip"
$bepDir = Join-Path $mod "bep_dl"
if (Test-Path -LiteralPath (Join-Path $bepDir "BepInEx\core\BepInEx.dll")) {
    Ok "已存在，跳过下载"
} else {
    if (-not (Test-Path -LiteralPath $bepZip)) {
        $cacheZip = if ($CacheDir) { Join-Path $CacheDir "dl\BepInEx_win_x64_$BepInExVersion.zip" } else { "" }
        if ($cacheZip -and (Test-Path -LiteralPath $cacheZip)) {
            Copy-Item $cacheZip $bepZip -Force
            Ok "复用缓存 $cacheZip"
        } else {
            $url = "https://github.com/BepInEx/BepInEx/releases/download/v$BepInExVersion/BepInEx_win_x64_$BepInExVersion.zip"
            Invoke-WebRequest -Uri $url -OutFile $bepZip -UseBasicParsing -TimeoutSec 180
        }
    }
    if (Test-Path -LiteralPath $bepDir) { Remove-Item $bepDir -Recurse -Force }
    Expand-Archive -LiteralPath $bepZip -DestinationPath $bepDir -Force
    Ok "已解压到 bep_dl\"
}

# ------------------------------------------------------------
Step "3/6  获取 NVDA Controller Client (x64)"
$nvdaZip = Join-Path $dl "nvda_controllerClient.zip"
$nvdaDir = Join-Path $mod "nvda_dl"
$nvdaDll = $null
if (Test-Path -LiteralPath $nvdaDir) {
    $nvdaDll = Get-ChildItem $nvdaDir -Recurse -File -Filter "nvdaControllerClient.dll" |
               Where-Object { $_.DirectoryName -like "*x64*" } | Select-Object -First 1
}
if ($nvdaDll) {
    Ok "已存在，跳过下载"
} else {
    $cacheNvda = if ($CacheDir) { Join-Path $CacheDir "nvda_dl" } else { "" }
    if ($cacheNvda -and (Test-Path -LiteralPath $cacheNvda)) {
        New-Item -ItemType Directory -Force -Path $nvdaDir | Out-Null
        Copy-Item (Join-Path $cacheNvda "*") $nvdaDir -Recurse -Force
        Ok "复用缓存 $cacheNvda"
    } else {
        if (-not (Test-Path -LiteralPath $nvdaZip)) {
            Invoke-WebRequest -Uri $NvdaClientUrl -OutFile $nvdaZip -UseBasicParsing -TimeoutSec 300
        }
        Expand-Archive -LiteralPath $nvdaZip -DestinationPath $nvdaDir -Force
    }
    $nvdaDll = Get-ChildItem $nvdaDir -Recurse -File -Filter "nvdaControllerClient.dll" |
               Where-Object { $_.DirectoryName -like "*x64*" } | Select-Object -First 1
    if (-not $nvdaDll) { Write-Host "    找不到 x64\nvdaControllerClient.dll" -ForegroundColor Red; exit 1 }
    Ok $nvdaDll.FullName
}

# ------------------------------------------------------------
Step "4/6  编译插件"

# 发布前守卫：BepInPlugin 的版本号必须能被解析成版本号。
# 它不是给人看的显示名 —— 填 "0.5.8a" 这类带字母的写法，BepInEx 会判定
# 「version is invalid」并**静默跳过整个插件**：日志里只有一行 Warning，
# 表现是模组完全没加载、游戏里一片安静，极难排查（上一作 v0.5.8a 踩过）。
# 想表达 0.5.8a 这种「第五版修订」，用第四位数字：0.5.8.1。
$srcDir  = Join-Path $mod "src\SisterOtherParanoiaA11y"
$pluginCs = Join-Path $srcDir "Plugin.cs"
$m = Select-String -LiteralPath $pluginCs -Pattern 'BepInPlugin\([^)]*"([^"]+)"\s*\)' | Select-Object -First 1
if (-not $m) { Write-Host "    在 Plugin.cs 里找不到 BepInPlugin 特性" -ForegroundColor Red; exit 1 }
$pluginVer = $m.Matches[0].Groups[1].Value
$parsed = $null
if (-not [System.Version]::TryParse($pluginVer, [ref]$parsed)) {
    Write-Host "    BepInPlugin 版本号 `"$pluginVer`" 不是合法版本号。" -ForegroundColor Red
    Write-Host "    BepInEx 会因此跳过整个插件（日志：version is invalid）。"
    Write-Host "    请改成纯数字形式，例如 0.1.0.1"
    exit 1
}
try {
    $asmVer = ([xml](Get-Content -LiteralPath (Join-Path $srcDir "SisterOtherParanoiaA11y.csproj") -Raw)).Project.PropertyGroup.Version
    if ($asmVer -and $asmVer.Trim() -ne $pluginVer) {
        Write-Host "    版本号不一致：csproj=$asmVer  BepInPlugin=$pluginVer" -ForegroundColor Red
        Write-Host "    两处必须一致，否则插件版本与程序集版本会对不上。"
        exit 1
    }
} catch { Write-Host "    （csproj 版本号读取失败，已跳过一致性检查）" -ForegroundColor Yellow }
Ok "版本号 $pluginVer（合法，且与 csproj 一致）"

Push-Location $srcDir
try {
    dotnet build -c Release -v minimal -nowarn:MSB3277 -p:SisterOtherParanoiaGameDir="$GameDir"
    if ($LASTEXITCODE -ne 0) { throw "编译失败" }
} finally { Pop-Location }
$pluginDll = Join-Path $srcDir "bin\Release\SisterOtherParanoiaA11y.dll"
if (-not (Test-Path -LiteralPath $pluginDll)) { Write-Host "    找不到编译产物" -ForegroundColor Red; exit 1 }
Ok $pluginDll

# ------------------------------------------------------------
Step "5/6  出口守卫：重读唯一出口 + 平台层无游戏类型依赖"
# 两道守卫都做成硬失败：出口检查不过就不许出包。
#   lint_repeat  ：逐作层不许绕过重读缓冲区直接 Speech.Speak（踩过两次的坑）
#   compile_check：L1 平台层只许依赖引擎与 BepInEx，且静态断言（清单/契约/能力）全过
$lint = Join-Path $repo "tools\lint_repeat.ps1"
if (-not (Test-Path -LiteralPath $lint)) {
    Write-Host "    找不到 $lint" -ForegroundColor Red
    exit 1
}
& $lint -Path $srcDir
if ($LASTEXITCODE -ne 0) {
    Write-Host "    lint_repeat 失败：逐作层有绕过重读缓冲区的播报，终止构建。" -ForegroundColor Red
    exit 1
}
Ok "重读缓冲区是唯一出口"

$compileCheck = Join-Path $repo "tools\compile_check.ps1"
if (-not (Test-Path -LiteralPath $compileCheck)) {
    Write-Host "    找不到 $compileCheck" -ForegroundColor Red
    exit 1
}
& $compileCheck -GameDir $GameDir -BepInExCore (Join-Path $bepDir "BepInEx\core")
if ($LASTEXITCODE -ne 0) {
    Write-Host "    compile_check 失败：L1 有游戏类型依赖或静态断言不过，终止构建。" -ForegroundColor Red
    exit 1
}
Ok "L1 无游戏类型依赖（compile_check）"

# ------------------------------------------------------------
Step "6/6  组装安装包"
$pkg = Join-Path $mod "package"
# 保留自产的说明文件，其余重建
$keep = @("安装说明.md", "常见问题.md")
$saved = @{}
foreach ($k in $keep) {
    $p = Join-Path $pkg $k
    if (Test-Path -LiteralPath $p) { $saved[$k] = Get-Content -LiteralPath $p -Raw -Encoding UTF8 }
}
if (Test-Path -LiteralPath $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null
foreach ($k in $saved.Keys) {
    [System.IO.File]::WriteAllText((Join-Path $pkg $k), $saved[$k], (New-Object System.Text.UTF8Encoding $true))
}

Copy-Item (Join-Path $bepDir "*") -Destination $pkg -Recurse -Force
$plugDir = Join-Path $pkg "BepInEx\plugins"
New-Item -ItemType Directory -Force -Path $plugDir | Out-Null
Copy-Item $pluginDll -Destination $plugDir -Force
Copy-Item $nvdaDll.FullName -Destination $plugDir -Force
# 同时放一份到包根：Mono 的 DllImport 会先查应用目录
Copy-Item $nvdaDll.FullName -Destination (Join-Path $pkg "nvdaControllerClient.dll") -Force

# 第三方许可证与来源说明（随二进制分发的合规要求）
$licDir = Join-Path $mod "licenses"
if (Test-Path -LiteralPath $licDir) {
    Copy-Item $licDir -Destination $pkg -Recurse -Force
    Ok "已附上第三方许可证：licenses\（$((Get-ChildItem $licDir -Recurse -File).Count) 个文件）"
} else {
    Write-Host "    警告：找不到 licenses\，安装包将缺少第三方许可证" -ForegroundColor Yellow
}

# 仓库根目录的许可与更新日志：随包分发，安装包自证来源。
# 更新日志直接取仓库 CHANGELOG.md（单一事实来源），不另写一份。
$pkgDocs = @(
    @{ Src = "LICENSE";      Dst = "LICENSE" },
    @{ Src = "NOTICE.md";    Dst = "NOTICE.md" },
    @{ Src = "CHANGELOG.md"; Dst = "更新日志.md" }
)
foreach ($d in $pkgDocs) {
    $s = Join-Path $repo $d.Src
    if (-not (Test-Path -LiteralPath $s)) {
        Write-Host "    找不到 $s —— 安装包缺少 $($d.Dst)" -ForegroundColor Red
        exit 1
    }
    Copy-Item -LiteralPath $s -Destination (Join-Path $pkg $d.Dst) -Force

    # NOTICE.md 里的第三方许可清单在仓库内是 mod\licenses\，随包后变成包根
    # 下的 licenses\。原样复制会让包内那份的 Markdown 链接指向不存在的
    # mod/licenses/...（审计实测：解压后 Test-Path 为 False）。这里只改写给
    # 安装包看的那一份，仓库里的原文件保持 GitHub 上可见的路径。
    if ($d.Dst -eq "NOTICE.md") {
        $dstPath = Join-Path $pkg $d.Dst
        $txt = [System.IO.File]::ReadAllText($dstPath, [System.Text.Encoding]::UTF8)
        $txt = $txt.Replace('](mod/licenses/', '](licenses/')
        # 链接的显示文字也带着 mod/ 前缀，包内读者会照着去找不存在的目录
        $txt = $txt.Replace('[`mod/licenses/THIRD-PARTY-NOTICES.txt`]',
                            '[`licenses/THIRD-PARTY-NOTICES.txt`]')
        [System.IO.File]::WriteAllText($dstPath, $txt, (New-Object System.Text.UTF8Encoding($false)))
        Ok "包内 NOTICE.md 的许可链接已改写为 licenses/（包根相对路径）"
    }
}
Ok "已附上 LICENSE / NOTICE.md / 更新日志.md（取自仓库根目录）"

$n = (Get-ChildItem $pkg -Recurse -File -Force).Count
Ok "安装包就绪：$pkg（$n 个文件）"

Write-Host "`n构建完成。安装：把 $pkg 里的东西全部拷进游戏根目录（有 SisterOtherParanoia.exe 的那一层）。`n" -ForegroundColor Cyan
