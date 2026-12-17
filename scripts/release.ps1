# Package a release zip for GitHub Releases: build -> stage -> zip -> SHA256SUMS.
# Usage: pwsh ./scripts/release.ps1 -Version 1.0.0
param(
    [string]$Version = '1.0.0'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $root 'bin\LiteDesk.exe'))) { throw 'build failed' }

$dist = Join-Path $root 'dist'
$name = "LiteDesk-v$Version-win-x64"
$stage = Join-Path $dist $name
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

Copy-Item -LiteralPath (Join-Path $root 'bin\LiteDesk.exe') -Destination $stage
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stage
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stage

$guide = @"
LiteDesk 轻桌面整理  v$Version  (Windows 10/11 x64 便携版)
==========================================================

一、开始使用
1. 解压本压缩包到任意目录（不要删掉 LiteDesk.exe）。
2. 双击运行 LiteDesk.exe，不需要安装，也不需要管理员权限。
   用到的 .NET Framework 4.8 是 Windows 10/11 系统自带的。
3. 首次运行只会在桌面出现一个空白的「文件」格子；
   程序常驻后台，只在右下角托盘留一个图标（双击托盘可隐藏/显示全部格子）。
4. 把桌面或资源管理器里的文件/文件夹/快捷方式拖进格子，就会收纳进去；
   框内统一显示为 .lnk 快捷方式：桌面上的实体文件/文件夹会移入收纳目录，桌面不再保留第二份；
   非桌面位置的文件保持原位，格子里只放指向它的快捷方式。

二、常用操作
- 拖动标题栏移动格子；拖边缘/四角改大小；靠近其他格子自动吸附并显示参考线。
- 点右上角大按钮或双击标题：收起 / 展开；收起后显示「已收起 · N 项」。
- 图标多到一屏放不下时出现滚动条：拖滑块、点轨道，或鼠标滚轮丝滑滚动。
- 右键标题：重命名 / 新建 / 解散 / 收起展开 / 清空 / 边角(圆角/直角) /
  图标间距(紧凑/标准/宽松) / 边框颜色(7 推荐色+自定义) / 主题(14 套) /
  一键桌面整理 / 备份布局 / 还原布局 / 更多(托盘菜单)。
- 双击格子里的图标：用系统默认程序打开（文件夹也可以打开）；悬停显示完整文件名。
- 右键格子里的图标：打开 / 从格子移出（桌面来的文件会放回桌面，外部文件只删快捷方式）。
- 图标可拖到同格其他位置排序，拖到别的格子换位置，拖到桌面/资源管理器移出。
- 右键托盘图标：新建格子 / 整理全部 / 主题 / 开机自启 / 退出。

三、数据在哪、怎么卸载
- 布局、快捷方式与备份都在：%APPDATA%\LiteDesk\
  - layout.json：格子布局、主题与收纳记录
  - shortcuts\：格子内显示的 .lnk 快捷方式
  - storage\：从桌面移入的实体文件/文件夹（原位置记录在 layout.json 的 pool 中）
  - memory\：内存长线监测样本（如安装了监测任务）
- 卸载：右键托盘图标 → 退出；删除 LiteDesk.exe；
  如需彻底清理，再删除 %APPDATA%\LiteDesk 文件夹（会连同收纳的文件一起删除，
  请先把格子里的文件移出或手动拷走）。
- 注意：删除 %APPDATA%\LiteDesk 前，请先在格子里右键「移出」或「解散」，让收纳的文件回到桌面。

四、已知限制（v1）
- 尚未接管 Windows 原生桌面图标（P2 计划）；目前是独立的桌面格子窗口。
- 多显示器/多 DPI 逐屏适配尚未完善。
- 配置目前只保存一份主文件 + 手动备份（备份布局/还原布局）。

开源协议：MIT，见 LICENSE。
"@
[IO.File]::WriteAllText((Join-Path $stage '使用说明.txt'), $guide, [Text.UTF8Encoding]::new($true))

$zip = Join-Path $dist "$name.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), "$hash  $name.zip`r`n", [Text.UTF8Encoding]::new($false))
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host "Release package: $zip ($([math]::Round((Get-Item -LiteralPath $zip).Length / 1KB, 1)) KB)"
Write-Host "SHA256: $hash"
