# LiteDesk 轻桌面

> 一个单进程、低内存的 Windows 桌面收纳工具：把桌面文件收进半透明磨砂玻璃格子，支持拖拽、快捷方式统一管理、14 套主题、平滑滚动与布局备份。纯 C# WinForms（.NET Framework 4.8），无任何第三方依赖，**不联网、无账号、无云服务**。

![界面展示（HTML 模拟图）](docs/showcase/hero.png)

> 📌 说明：本 README 中所有界面图都是 **HTML 模拟图**（[`mockup/showcase.html`](mockup/showcase.html) 渲染），使用虚构的示例图标与程序生成的背景，不是真实桌面截图。用浏览器打开该文件即可交互体验主题、右键菜单和对齐参考线效果。

## 特性

**格子与交互**
- 桌面固定格子：半透明磨砂玻璃底（真实壁纸模糊取样）+ 圆角 24 DIP / 直角可切 + 1.5px 描边 + 上缘高光
- 拖动标题移动、8 向缩放（最小 170×90 DIP）；拖动/缩放时与其他格子左中右、上中下自动吸附（7px 阈值）并显示亮青参考线与尺寸提示
- 双击标题或点右上角 26×26 按钮收起 / 展开；收起后显示「已收起 · N 项」
- 选中格子（单击标题）后底部浮出工具条：重命名 / 边框 / 收起 / 更多
- **图标多到一屏放不下时自动出现滚动条**：可拖滑块、点轨道翻页；鼠标滚轮按 220ms easeOutCubic 缓动**丝滑滚动**（一格滚轮 = 2 行，连续滚动会累加，不再一格格跳）

**收纳与快捷方式**
- 把文件、文件夹、快捷方式、`.url`、`.exe`、`.bat` 或桌面左侧的系统图标（此电脑、回收站等）直接拖进格子即可收纳
- **框内条目统一为 `.lnk` 快捷方式**（`%APPDATA%\LiteDesk\shortcuts\` 下清一色 `.lnk`），不再出现多格式混放
  - 桌面上的**实体文件/文件夹**：移进 `%APPDATA%\LiteDesk\storage\`，`shortcuts\` 里放指向它的 `.lnk` —— 桌面原图标消失，图标唯一
  - **非桌面位置**（如 D 盘、云盘目录）：原文件不动，`shortcuts\` 里生成指向原位的 `.lnk`
  - 桌面原有的 `.lnk` 快捷方式：原样移入 `shortcuts\` 并记录原位置
  - 各种兜底：公用桌面 / 被占用 / 无权限移动 → 复制副本继续；移动失败 → 实体留在原位、框内建指向它的 `.lnk`；虚拟 shell 项（`::{GUID}`、CIDA 拖放流）用 `IShellLink.SetIDList` 生成 IDList 型 `.lnk`；重复拖入按目标去重
- 双击图标用默认程序打开（含文件夹），悬停显示完整文件名；右键图标 →「打开 / 从格子移出」
- 把图标拖到同格其他位置可排序，拖到别的格子换位置（悬停高亮 + 落位提示，落入带回弹动画），拖到桌面/资源管理器可移出
- 移出、清空格子、解散格子时：桌面来的实体**放回桌面原位置**；外部文件只删快捷方式不动原文件

**外观**
- 14 套预设主题（见下），格子右键「主题」或托盘「主题」即时切换
- 边框颜色：7 个推荐色（冷白 / 琥珀 / 青蓝 / 薄雾紫 / 樱花粉 / 薄荷 / 玫红）+ 跟随主题 + 自定义取色
- 圆角 / 直角、图标间距 紧凑 / 标准 / 宽松 可按格设置
- 右键菜单与托盘菜单自动跟随系统浅色 / 深色，带彩色小图标与说明气泡

**系统集成**
- 托盘常驻：双击托盘图标显示/隐藏全部格子；右键托盘打开菜单
- 首次运行只在桌面放 **1 个空白格子**，不创建桌面图标
- 一键桌面整理（按格内网格排布）、布局备份 / 还原
- 开机自启（可选）、单实例、多 DPI 自适应
- 贴在桌面图标之上、普通窗口之下（Win+D 显示桌面时可见）

## 主题一览（14 套）

![14 套主题（HTML 模拟图）](docs/showcase/themes.png)

| 分组 | 名称 | id | 特点 |
|---|---|---|---|
| 经典 | 通透深色 | `clear-dark` | 默认深色玻璃 |
| 经典 | 磨砂白 | `frost` | 浅色系统默认主题 |
| 经典 | 磨砂黑 | `frost-black` | 更重的模糊 + 深色玻璃 |
| 经典 | 夜间黑 | `night` | 最深、最稳 |
| 经典 | 琥珀描边 | `amber` | 琥珀色边框 |
| 新增 | 清透镜 | `crystal` | 几乎全透，靠亮边与高光定轮廓 |
| 新增 | 极简幽灵 | `ghost` | 5% 底，最淡的一档 |
| 新增 | 晨雾白 | `mist` | 冷白雾面，更亮更薄 |
| 新增 | 樱花透粉 | `sakura` | 浅粉玻璃 + 玫粉描边 |
| 新增 | 薄荷撞橘 | `mint-coral` | 青绿底 + 薄荷绿边 + 珊瑚橘强调 |
| 新增 | 紫青霓虹 | `violet-cyan` | 薄雾紫底 + 紫边 + 电光青强调 |
| 新增 | 琥珀透光 | `amber-glass` | 更透更亮的琥珀 |
| 新增 | 极光青金 | `aurora-gold` | 青绿底 + 青色边 + 金色强调 |
| 新增 | 深海暮蓝 | `ocean-dusk` | 深海蓝底 + 蓝边 + 暖橙强调 |

> 撞色只用于折叠箭头、滚动条、占位图标与拖放高亮边框，标题保持白/极浅色 + 阴影，保证可读性。

## 更多界面（HTML 模拟图）

| 选中 + 对齐参考线 + 收起态 | 右键菜单（边角子菜单） |
|---|---|
| ![选中与对齐](docs/showcase/select.png) | ![右键菜单](docs/showcase/menu-radius.png) |

## 下载与安装

1. 打开 [Releases](../../releases) 页面，下载最新 `LiteDesk-v<版本号>-win-x64.zip`
2. 解压到任意位置（例如 `D:\Tools\LiteDesk\`）
3. 双击 `LiteDesk.exe` 运行

**首次运行会发生什么**
- 右下角出现托盘图标（`LiteDesk 轻桌面`），**不创建任何桌面图标**
- 桌面上出现 **1 个空白格子「文件」**，把它拖到顺手的位置，再把文件/快捷方式拖进去即可
- 所有布局、主题、格子内图标存在 `%APPDATA%\LiteDesk\`（`layout.json` 原子写入，带时间戳备份）；删除它即可恢复初始状态
- 程序无数字签名，首次运行 Windows SmartScreen 可能提示「未知发布者」，点「更多信息 → 仍要运行」即可（源码全部公开，可自行用 `build.ps1` 编译）

**卸载**：退出托盘程序，删除解压目录，再删除 `%APPDATA%\LiteDesk\` 即可；格子收纳过的实体文件位于 `%APPDATA%\LiteDesk\storage\`，建议先通过各格右键「清空格内文件」或「解散该格子」放回桌面，再删除目录。

## 使用指南

- **右键格子标题**：重命名 / 新建格子 / 解散该格子 / 收起·展开该格子 / 清空格内文件 / 边角（圆角·直角）/ 边框颜色（推荐色 + 自定义）/ 「图标间距」（紧凑 86×68 · 标准 96×80 · 宽松 108×92 DIP）/ 主题（14 套）/ 一键桌面整理 / 备份布局 / 还原布局 / 更多（托盘菜单）
- **拖入**：从桌面或资源管理器拖文件/文件夹/快捷方式进格子；也能直接拖 Windows 桌面左侧的「此电脑」「回收站」等系统图标
- **拖出**：把图标从格子拖到桌面空白处 → 实体放回桌面原位置；拖到另一个格子 → 移动过去
- **双击图标**：用系统默认程序打开
- **滚轮**：图标超过一屏时上下滚动（缓动丝滑）；右侧滚动条可拖滑块 / 点轨道
- **托盘图标**：左键双击显示/隐藏全部格子；右键：显示/隐藏全部格子 · 新建格子 · 一键桌面整理 · 主题 ▸ · 图标间距 ▸ · 备份布局 · 还原布局 · 开机自启 · 退出

## 收纳与文件安全说明

- 程序**只处理你显式拖进格子的项**，不会自动扫描或移动桌面上的其他文件
- 收起 / 展开只隐藏对应区域，不会隐藏真实桌面图标，也不会修改系统桌面设置
- 所有格子条目都是 `shortcuts\` 下的 `.lnk`；桌面来的实体文件在 `storage\` 里，文件名、内容不变
- 移出 / 清空 / 解散时：桌面来的实体自动放回桌面（重名时自动加后缀避免覆盖）；外部文件仅删除 `.lnk`，原文件不动；桌面原有 `.lnk` 按记录的 origin 移回原目录
- 拖动标题移动格子时仅改变 `layout.json` 中的位置；「还原布局」从最近备份恢复

## 构建

要求：Windows 10/11 x64，系统自带 .NET Framework 4.8（`csc.exe`）+ PowerShell 5.1 / 7。零第三方依赖。

```powershell
# 在仓库根目录
powershell -ExecutionPolicy Bypass -File build.ps1
# 产物：bin\LiteDesk.exe
```

`build.ps1` 会用 `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 编译 `src\*.cs`（C# 5 / .NET 4 语法），可用 `-Clean` 清理 `bin\`。如果 LiteDesk 正在运行，请先从托盘退出再构建（运行中的 exe 会锁住 `bin\LiteDesk.exe`）。

## 测试

- `tests/SelfTest.cs` —— 收纳模型自测 19 项：快捷方式创建/解析、桌面实体移动与归位、外部引用、去重、解散、动画中解散、JSON 读写
- `tests/ConvScrollTest.cs` —— 统一 `.lnk` 兜底与平滑滚动 14 项：公用桌面/被锁 `.lnk` 复制、被锁文件指向原位、`.url`、外部引用、`::{GUID}` 与 CIDA 回收站 IDList `.lnk`、缓动多帧非整数步进与连滚累加
- `tests/MenuClickTest.cs` —— 真鼠标回归：右键菜单项首击不生效问题（`MenuTracker` 误关菜单）修复验证
- `tests/MemStress.cs` —— 连续 120 轮操作压测，校验私有内存/句柄无泄漏
- `tools/MemMonitor.cs` —— 可选的长线内存采样监控（配合 `scripts/install-monitor.ps1` / `mem-report.ps1`）

编译并运行自测（临时数据目录，不碰真实布局）：

```powershell
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$base = @('/nologo','/optimize+','/codepage:65001','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Core.dll','/r:System.Runtime.Serialization.dll','/r:bin\LiteDesk.exe')
# SelfTest
& $csc @base /target:exe '/out:bin\SelfTest.exe' tests\SelfTest.cs
$env:LITEDESK_DATA_DIR = Join-Path $env:TEMP 'litedesk-selftest'
& .\bin\SelfTest.exe
```

## 发布流程

- 仓库带 GitHub Actions 工作流 [`.github/workflows/release.yml`](.github/workflows/release.yml)：推送 `v*` 标签时自动在 Windows runner 上构建、跑自测、打 zip 并创建 GitHub Release
- 本地打包脚本 `scripts/release.ps1`：构建 + 自测 + 生成 `dist\LiteDesk-v<版本>-win-x64.zip` 与校验文件

```powershell
powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Version 1.0.0
git tag v1.0.0; git push origin v1.0.0
```

## 目录结构

```
LiteDesk/
├─ src/                  主程序源码（C# WinForms）
│  ├─ Program.cs         入口（单实例、DPI、异常日志）
│  ├─ Native.cs          Win32 P/Invoke（分层窗口 UpdateLayeredWindow、鼠标跟踪等）
│  ├─ FenceWindow.cs     格子窗口：绘制、命中测试、拖动/缩放/吸附、图标网格与平滑滚动、菜单
│  ├─ FenceManager.cs    格子增删改、收纳/快捷方式、布局持久化、一键整理
│  ├─ LayoutStore.cs     layout.json 读写、版本迁移、备份/还原
│  ├─ Shortcut.cs        .lnk 创建/解析、IDList 虚拟 shell 快捷方式
│  ├─ Backdrop.cs        壁纸磨砂模糊（6 档）
│  ├─ Theme.cs           14 套主题 + 边框色板
│  ├─ DarkMenu.cs        浅/深色跟随系统的右键菜单样式与关闭跟踪
│  ├─ MenuIcons.cs / ShellIcons.cs / Gfx.cs / SnapEngine.cs / Overlay.cs / InputDialog.cs / Ui.cs / TrayAppContext.cs
├─ tests/                自测与压测
├─ tools/                内存监控（可选）
├─ scripts/              本地打包、内存报告、监控安装脚本
├─ mockup/               HTML 界面模拟（README 展示图来源）
├─ docs/                 需求、技术方案、进度记录与展示图
├─ build.ps1             编译脚本
└─ LICENSE               MIT
```

## 隐私

- **完全离线**：程序不发起任何网络请求，不包含统计、遥测、更新检查、账号或云服务
- **本机数据**：仅读写 `%APPDATA%\LiteDesk\`（`layout.json`、`storage\`、`shortcuts\`、`backup\`、`shortcuts\` 索引与可选 `error.log`）
- **读取范围**：每次启动读取一次当前系统壁纸（`TranscodedWallpaper`）用于生成磨砂模糊底图；读取你拖入的图标以显示文件名与图标；不扫描其它文件
- **截图**：仓库内不包含任何真实桌面截图或个人信息，README 展示图全部由 `mockup/showcase.html` 用虚构图标生成

## 已知限制 / 路线图

- 格子是桌面上的独立分层窗口，不接管 Windows 原生桌面图标网格；「一键桌面整理」目前按格内网格排列，P2 计划接入真实桌面图标位置/名称
- 仅支持 Windows 10/11 x64，使用系统 .NET Framework 4.8 运行时
- 多显示器/混合 DPI 逐屏适配待完善

## License

[MIT](LICENSE)
