# U-Wii-X Fusion

**Wii / NGC · Wii U · Xbox 360 · Emulation Wii 游戏管理工具**

作者：B站 **86年复古游戏厅**

当前正式版本：**v1.0.0.17**

[下载最新版](https://github.com/wei134102/U-Wii-X-Fusion/releases/latest) ｜ [历史版本](https://github.com/wei134102/U-Wii-X-Fusion/releases) ｜ [自动构建状态](https://github.com/wei134102/U-Wii-X-Fusion/actions/workflows/release.yml)

![v1.0.0.17 主界面](docs/ui-v1.0.0.17/wii-compact.png)

## 功能概览

| 模块 | 主要功能 |
| --- | --- |
| Wii / NGC | 目录与双磁盘管理、游戏拷贝、整理命名、数据库查询、封面下载/拷贝、调用 WIT 转换格式 |
| Wii U | 游戏列表、数据库、封面、按本体/DLC/升级档整理到 install |
| Xbox 360 | 游戏目录与 ISO/XEX/GOD 识别、本地数据库查询、拷贝、独立 FTP 窗口 |
| WiiFlow 插件 | 独立的 WiiFlow 插件配置编辑 |
| Emulation Wii | 独立的复古系统 ROM 管理、中文目录读取、封面匹配、GX 转换与预览 |
| 界面、设置与更新 | 六套主题、双语界面、可调节详情栏、小屏幕适配、GitHub Releases 检查更新 |

## 安装与快速开始

1. 从 [Releases](https://github.com/wei134102/U-Wii-X-Fusion/releases/latest) 下载 `U-Wii-X-Fusion-<版本>.zip`（不要误选 GitHub 提供的 Source code 源码包）。
2. 将 ZIP 完整解压到有写入权限的文件夹，运行 `U-Wii-X Fusion.exe`。不要只复制 EXE，程序需要同目录的依赖、图标和 Data 文件。
3. 在 **设置** 中按需要选择游戏目录、数据库、封面目录、外部模拟器路径等，点击保存。
4. 切换到相应平台，在 **添加** 菜单选择游戏文件或目录，使用搜索、筛选、批量操作管理游戏。

运行环境：Windows、.NET Framework 4.8；当前发布为 x86，可在兼容的 64 位 Windows 上运行。外部转换/模拟器功能需要单独配置相应工具。仅管理自己有权使用的游戏及图片资源。

> v1.0.0.17 自动按照显示器工作区和 DPI 限制窗口初始高度。右侧详情支持滚动、列表与详情之间的分隔条可拖动；无需调整 Windows 缩放。

## Emulation Wii 复古系统（ROM 与 GX 封面）

适用于 Emulation Wii 的 SD 卡或电脑端完整 SD 镜像。它是独立模块，**不会混用 WiiFlow 或 USB Loader GX 的插件配置和封面格式**。

### 1. 选择游戏库

在主窗口 **WII → 复古系统**，点击 **选择 SD / SD READY**。

- 直接管理 SD 卡时选择其根目录，例如 `F:\`。
- 在 PC 上整理完整的 SD READY 镜像时选择镜像根目录；生成文件留在该镜像内，不会自动写入真实 SD 卡。
- 也可选择同一根目录下的 `roms` 或 `apps/emulation_wii`，程序会向上定位根目录。不要只选择单个机种子文件夹作为 SD 根。

推荐目录结构（示例）：

```text
SD:/
├── roms/
│   ├── gba/demo_gba.gba
│   ├── pgm/demo.zip
│   └── pgm/variant/demo.zip
└── apps/emulation_wii/
    ├── frontend.dol
    ├── catalog.tsv
    ├── emulators.cfg
    ├── cores/<核心>/boot.dol
    └── covers/
        ├── gba/demo_gba.gba.gx
        └── pgm/
            ├── demo.zip.gx
            └── variant/demo.zip.gx
```

扫描的是实际存在的 ROM；目录数据读取 `catalog.tsv`、`scan-cache.tsv` 与 `arcade-title-audit.tsv`。列表支持按机种、中文标题、别名/已有拼音及 ROM 路径搜索。选中 **仅缺失/异常封面** 可以快速找缺图。

“已收录”只表示前端目录有对应条目，“待 Wii 扫描”表示尚未收录的候选。二者都不代表街机 ROM 的 CRC、驱动或实机运行已经通过测试。

### 2. 匹配现有本地图片

点击 **匹配本地封面**，选择存放原始图片的本地根目录。可选择其他管理器已经下载的图片目录，也可以直接使用按机种整理的封面集合，原图片不会被删除或改写。

支持 `.png`、`.jpg`、`.jpeg`、`.bmp` 以及符合本程序格式的 `.gx`。

| ROM 相对路径 | 可自动匹配的图片相对路径 |
| --- | --- |
| `pgm/demo.zip` | `pgm/demo.zip.png` 或 `pgm/demo.png` |
| `pgm/variant/demo.zip` | `pgm/variant/demo.zip.png` 或 `pgm/variant/demo.png` |
| `gba/demo_gba.gba` | `gba/demo_gba.gba.jpg` 或 `gba/demo_gba.jpg` |

匹配规则：

1. 优先使用完整 ROM 相对路径（也支持去掉 ROM 扩展名后的路径）。
2. 如果找不到完整路径，才尝试全库唯一的 ROM 短名和唯一的图片候选。
3. 同名原版与改版未能通过路径区分、或同一路径找到多张候选时，留给用户手动选择，避免串图。
4. 匹配完成只是建立候选关系，不会立即写入 GX。选中游戏后，右侧显示候选的实际 GX 转换预览。

**匹配速度：** 当前版本会遍历所选图片目录建立文件名索引，不需要逐张解码所有图片，也不会针对每个 ROM 重新遍历图片库。图片非常多时首次索引仍可能较慢，推荐选择与所需机种有关的较小目录；目前没有跨会话持久化图片索引，也没有自动按中文标题、CRC 或联网匹配封面功能。机种筛选只影响列表显示，不限制本次自动匹配或批量转换的范围。

![匹配完成，候选封面出现在右侧，尚未生成 GX](docs/ui-v1.0.0.17/emulation-wii-gx-match.png)

图中 5 个演示 ROM 有 4 个匹配到了本地图片，右侧显示转换预览。此时封面仍为“缺图”。

### 3. 批量转换 GX

**匹配完成后，点击上方的「生成缺失 GX」，在确认窗口检查数量与写入路径，再点击确定。**

- 自动将所有已匹配且缺少 GX 的游戏转换并写入所选根目录下的 `apps/emulation_wii/covers/`。
- 已存在的封面不会被批量覆盖；异常封面也不会自动替换。没有图片候选的游戏会跳过。
- 批量按钮处理整个已经匹配的游戏库，不仅是筛选后可见的行。
- 等待底部显示成功及失败数量，再安全弹出 SD 卡。若出现失败，检查图片、磁盘空间、写入权限及目标目录。
- 如果按钮为灰色，说明目前没有同时满足“已匹配 + 缺图”的项目（或者正在处理任务）。

![生成 GX 后，左侧状态已变为 GX，右侧显示写入结果](docs/ui-v1.0.0.17/emulation-wii-gx-written.png)

此例实际生成了 4 个 GX 文件；仍无候选的一行保持“缺图”。以上两张图片来自 v1.0.0.17 实际 WPF 窗口，使用原创演示封面与合成 ROM 占位文件，不含真实游戏 ROM。

### 4. 手动更换、导出单张封面

- 点击游戏行，使用右侧 **为选中 ROM 选择封面** 手动指定图片，检查 **候选 / 转换预览**。
- 点击 **写入此 GX 封面**，确认后生成；若原 GX 已存在，会保留旧封面备份。异常封面也可用此方式修复。
- 已有 GX 可点击 **将现有 GX 导出 PNG**，将其解码到自己选择的图片保存位置。
- 右侧按钮没有显示完整时，可向下滚动详情区域。

### 5. GX 文件格式与目录

| 项目 | 规范 |
| --- | --- |
| 像素尺寸 | 160 × 208 |
| 纹理格式 | GX RGBA8，4×4 分块，无文件头 |
| 单块布局 | AR 平面、GB 平面 |
| 文件体积 | 133,120 字节（130 KiB） |
| 缩放 | 保持原图宽高比，透明补边 |
| 命名 | ROM 全部相对目录与原扩展名 + `.gx` |

例如同一 ROM ZIP 的原版和改版位于不同目录，分别生成各自的 GX，不会覆盖彼此。格式及路径规则来自配套 Emulation Wii 项目的 `source/main.c` 与 `tools/texture.py`；并非 USB Loader GX 的 PNG 2D/3D 封面格式。

100 张约为 12.7 MiB，1,000 张约为 127 MiB（未计文件系统分配开销）。生成封面不会修改 ROM、TSV、核心 CFG 或存档。仅更新封面后重新进入 Wii 列表即可；若同时添加了 ROM，在 Wii 前端执行 **设置 → 游戏库扫描 → 立即扫描**。

### 6. 导入 ROM 与查看核心

- **导入 ROM**：选择 SD 中已存在的机种/核心子目录，再选本地 ROM 文件。只复制，不覆盖同名文件，不解压或转换街机 ROM，不自动配置 BIOS。支持的机种与格式以实际前端和独立核心为准。
- **核心 / CFG**：只读查看 `emulators.cfg` 与 `cores/*/boot.dol` 的对应关系。
- 新游戏导入完成后在 Wii 前端重新扫描。PC 管理器不会替代前端的兼容性测试。

## Wii / NGC 游戏管理

- **目录 / 磁盘1 / 磁盘2**：分别读取电脑目录和目标盘的 `wbfs`、`games`。
- **添加**：添加文件或递归扫描目录；重复导入按路径去重，统计分卷 WBFS 与 NGC 多碟文件。
- **选择**：全选、反选、清空选择、选择磁盘缺失游戏、导入/导出勾选列表。
- **拷贝**：将勾选游戏放到对应磁盘目录，按已有游戏 ID 跳过；可配置 WIT 进行 Wii ISO/WBFS 转换。转换、拷贝之前核对目标空间和路径。
- **重命名**：按游戏中文名、ID 整理文件夹和文件；删除功能可选择是否删除磁盘原文件，请仔细检查确认框。
- **封面**：下载选中 Wii 游戏封面或将本地封面拷贝到目标磁盘。右侧显示 Disc、3D 封面和简介。
- **数据库查询**：读取 GameTDB/中文名数据，按 ID/名称、地区、类型、人数等查询并预览封面。
- 配置 Dolphin 后可从游戏右键菜单打开模拟器。

![缩小高度后的数据库查询窗口](docs/ui-v1.0.0.17/query-compact.png)

### WiiFlow 插件

从 WII 页面点击 **WiiFlow 插件** 打开原有插件编辑器。与上述 Emulation Wii 管理器分开，不会将 WiiFlow 配置自动转换为 Emulation Wii 配置。

![WiiFlow 插件编辑器](docs/ui-v1.0.0.17/wiiflow-compact.png)

## Wii U 游戏管理

![Wii U 游戏库（v1.0.0.16 界面示例）](docs/ui-v1.0.0.16/wiiu-library.png)

- 添加游戏文件夹，递归识别 Wii U 游戏数据（支持 `.wud`、`.wux`、`.rpx` 及含 `title.tmd` 的目录）。
- 搜索、筛选、批量选择、查看封面与游戏信息。
- 在拷贝时选择目标分区根目录，程序将需要的内容复制到 `install`。同一游戏本体、DLC、升级档可一并整理，已经存在的文件夹跳过，只统计待补齐的内容。
- **数据库查询** 使用 `wiiutdb.xml` 和 `gametitle_wiiu.txt`；优先读取独立 Wii U 封面路径，未设时使用通用路径。
- 右键可打开游戏位置或搜索游戏视频。安装包的实际可安装性由 Wii U 对应安装工具负责验证。

## Xbox 360 游戏管理

![Xbox 360 游戏库（v1.0.0.16 界面示例）](docs/ui-v1.0.0.16/xbox-library.png)

- 扫描本地 ISO、XEX、GOD 游戏目录并去重。
- 搜索、筛选、勾选、复制游戏，预览标题及封面。
- 独立的 Xbox 360 游戏数据库查询与录入，以及 FTP 窗口。FTP 功能目前针对 Xbox 模块，不应视为 Wii Turbo FTP 客户端。
- 本地数据库与 Aurora 等游戏信息可在对应窗口检查；未将真实主机 FTP 传输纳入本轮发布回归。

## 设置与主题

![设置页（v1.0.0.16 界面示例）](docs/ui-v1.0.0.16/settings.png)

可设置自动更新、启动设备检查、日志、各平台游戏/数据库/封面路径、外部模拟器与 WIT 路径、网络代理及封面类型。点击 **保存设置** 生效。

六套内置主题（Default、Blue、Green、Purple、Orange、Cyan），共用原创 XAML 矢量图标。界面支持中英文切换；Emulation Wii 独立管理器目前为中文界面。

![蓝色主题示例](docs/ui-v1.0.0.16/blue-theme.png)

## 发布、更新与开发

- 用户可在标题栏 **检查更新** 或设置 **启用自动更新**，详见 [更新指南](UPDATE_GUIDE.md)。
- 项目以 `Properties/AssemblyInfo.cs` 中一致的 `AssemblyVersion` 与 `AssemblyFileVersion` 为版本来源。
- 向 main 推送后，[Build, test and publish](.github/workflows/release.yml) 自动还原 NuGet、编译 x86 Release、执行回归并生成便携 ZIP 和 SHA-256。
- 仅在源码版本高于当前 Latest Release 且尚未发布时自动创建正式 Release；普通 README 修改不需要提升程序版本，也不会覆盖同版本发布包。PR 只构建和测试。
- 便携包不包含本机 CONFIG、缓存、日志、PDB 或 ROM；既有自动更新流程保留 CONFIG 和 Data。完整发布包已验证可启动；旧客户端原地升级仍需单独验证。

本地构建：使用 Visual Studio Developer PowerShell、.NET Framework 4.8 targeting pack，打开 `U-Wii-X Fusion.sln` 或运行：

```powershell
nuget restore "U-Wii-X Fusion.sln"
msbuild "U-Wii-X Fusion.sln" /t:Build /p:Configuration=Release /p:Platform=x86
```

测试方式及合成测试数据说明见 [tests/README.md](tests/README.md)。v1.0.0.17 已通过 101 项 GUI/扫描检查、23 项 ROM/GX 独立适配检查与 5 项发布校验模拟用例。实际 SD FAT32 写入与 Wii 画面显示仍需实机验证；测试通过不等于全部游戏兼容。

## 目录结构

| 路径 | 作用 |
| --- | --- |
| `MainWindow.xaml(.cs)` | 主界面与多个平台管理入口 |
| `EmulationWiiManagerWindow.xaml(.cs)` | 复古系统独立管理窗口 |
| `Core/EmulationWii/Library.cs` | ROM 扫描、图片索引、GX 编解码和安全写入 |
| `Core/`、`Database/Local/` | 游戏识别、配置、更新、本地数据库 |
| `Data/` | GameTDB、中文名及游戏元数据 |
| `Themes/`、`App.xaml` | 主题和矢量图标 |
| `Patcher/` | 更新辅助程序 |
| `tests/`、`.github/` | 回归测试、自动构建与发布 |
| `docs/` | 界面示例截图 |

## 版本记录

- **v1.0.0.17**：小屏幕/DPI 适配、独立 Emulation Wii ROM/GX 封面管理、自动构建与正式发布。
- **v1.0.0.16**：界面重构、30 个原创矢量图标、6 套主题、折叠筛选、固定保存按钮与可调整详情栏。
- **v1.0.0.15**：后台扫描、重复路径去重、双碟/分卷统计、搜索防抖、WIT 转换输出与取消流程优化。

## 许可证与致谢

- 游戏元数据来源包括 [GameTDB](https://www.gametdb.com/) 与社区维护的中文游戏名。第三方数据、外部工具和依赖遵循各自的许可；本项目不重新授权这些内容。
- Emulation Wii 适配代码根据配套项目的目录与 GX 纹理规范实现，使用已有 WPF / .NET Framework 组件，没有新增第三方图像处理依赖。
- 界面图标为项目内原创 XAML 矢量资源；本页截图为实际程序窗口，封面操作截图使用合成演示数据。
- 本项目仅供学习与个人使用，请勿用于商业或传播未授权游戏内容。

Copyright © 2026 · 86年复古游戏厅
