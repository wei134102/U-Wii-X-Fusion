# U-Wii-X Fusion

多合一游戏管理工具，支持 **Wii / NGC** 与 **Wii U** 游戏列表管理、拷贝、数据库查询及封面预览。

![截图](https://github.com/wei134102/U-Wii-X-Fusion/blob/main/%E6%8D%95%E8%8E%B7.PNG)

**作者**: B站 86年复古游戏厅

---

## 功能概览

| 模块 | 功能 |
|------|------|
| **设置** | 通用设置、路径（游戏/数据库/封面/Wii U 封面）、网络（API 密钥、代理） |
| **Wii / NGC** | 目录/磁盘双盘列表、添加/选择/拷贝/重命名、游戏数据库查询、封面预览 |
| **Wii U** | 目录列表、添加/选择/拷贝到 install（本体+DLC+升级档）、游戏数据库查询、封面预览 |
| **更新** | 基于 GitHub Releases 的检查更新与自动更新 |

---

## 设置

- **通用设置**：启用自动更新、日志记录、启动时检查设备。
- **路径设置**：游戏存储路径、数据库路径、封面存储路径、Wii U 封面路径（不填则使用通用封面路径）。
- **网络设置**：元数据 API 密钥、启用代理。
- 点击 **保存设置** 写入配置。

---

## Wii / NGC 游戏管理

### 列表来源

- **目录**：从本地目录扫描游戏（支持添加多个目录）。
- **磁盘1 / 磁盘2**：从已选盘符的 `wbfs` / `games` 扫描，可切换两套列表分别管理。

### 添加与列表

- **添加** → 添加文件（.iso / .wbfs 等）或 **添加目录**（递归扫描）。
- **列表** → **清空列表**：清空当前列表；**刷新列表**：刷新显示与统计。

### 选择与批量操作

- **选择** 菜单：
  - 全选 / 反选 / 取消选择
  - **磁盘1中没有的项** / **磁盘2中没有的项**：勾选“目标盘没有”的游戏，便于补拷
  - **导出列表** / **导入列表**：保存或恢复勾选列表（文本）
- **删除选中游戏**：从列表中移除勾选项（可选同时删除磁盘上的文件）。
- **拷贝** 菜单：
  - **拷贝到磁盘1** / **拷贝到磁盘2**：将勾选游戏拷贝到对应盘的 `wbfs`（Wii）或 `games`（NGC），已存在同 ID 则跳过；使用 **Windows 自带拷贝进度窗口**。
  - 转换为 WBFS / 转换为 ISO（仅 Wii，功能占位）。
- **游戏重命名**：将选中游戏按「中文名 [ID]\ID.扩展名」规则重命名并整理到文件夹。

### 游戏数据库查询

- 点击 **Wii游戏数据库查询** 打开查询窗口：
  - 数据来源：`Data/wiitdb.xml`、`Data/gametitle.txt`
  - 支持按 ID/名称搜索，按类型、平台、人数、控制器、区域筛选
  - 列表 + 封面预览（2D/3D/disc/full）+ 游戏详情
  - 封面路径使用设置中的「封面存储路径」

### 右侧信息

- 选中游戏后显示 **Disc 封面**、**3D 封面** 及游戏简介/信息（来自数据库）。

---

## Wii U 游戏管理

### 添加与列表

- **添加** → 添加文件（.wud / .wux / .rpx）或 **添加目录**（递归扫描含 `title.tmd` 的文件夹）。
- **列表** → **清空列表** / **刷新列表**：同 Wii。

### 选择与拷贝

- **选择**：全选 / 反选 / 取消选择。
- **删除选中**：从列表中移除勾选项。
- **拷贝**：
  - 选择目标分区根目录，程序会拷贝到该分区下的 **install** 文件夹。
  - **完整游戏数据**：同一游戏若包含 **本体 + DLC + 升级档**（同父目录下多个 title 文件夹），会一并拷贝；已存在于 install 的文件夹会**自动跳过**，只拷贝缺失部分（补全）。
  - **需占用空间**：仅统计本次将要拷贝的部分（已存在的不会重复计入）。
  - 使用 **Windows 自带拷贝进度窗口** 显示进度。

### 游戏数据库查询

- 点击 **Wii U 游戏数据库** 打开查询窗口：
  - 数据来源：`Data/wiiutdb.xml`、`Data/gametitle_wiiu.txt`
  - 功能与 Wii 查询窗口一致：搜索、筛选、列表、封面（2D/3D/disc/full，支持 png 与 jpg）、游戏详情。
  - 封面路径优先使用设置中的「Wii U 封面路径」，未设置则使用通用封面路径。

### 右键菜单与右侧信息

- 列表右键：**搜索游戏视频**（跳转 YouTube）、**打开游戏位置**。
- 选中游戏后显示 Disc 封面、3D 封面及游戏简介。

---

## 数据文件说明（Data 目录）

程序依赖以下数据文件（随项目或发布包提供，部分需自行更新）：

| 文件 | 用途 |
|------|------|
| `wiitdb.xml` | Wii/NGC 游戏数据库（GameTDB） |
| `gametitle.txt` | Wii/NGC 中文名 |
| `wiiutdb.xml` | Wii U 游戏数据库（GameTDB） |
| `gametitle_wiiu.txt` | Wii U 中文名 |
| `wiiu_titles.json` | Wii U TitleId → 游戏 ID / 中英文名 |
| `wiiu_games.json` | Wii U TitleId → ProductCode 等 |

---

## 检查更新

- 标题栏 **检查更新**：手动检查 GitHub Releases 是否有新版本。
- 设置中勾选 **启用自动更新** 后，启动约 3 秒会自动检查。
- 详细说明见 [UPDATE_GUIDE.md](UPDATE_GUIDE.md)。

---

## 运行要求

- Windows，.NET Framework 4.8
- 拷贝到磁盘或 install 时需目标盘可写；大量拷贝建议使用外置硬盘或 NAS 挂载盘

---

## 项目结构（简要）

- `MainWindow.xaml(.cs)`：主界面（设置 / Wii / Wii U / Xbox 标签页）。
- `WiiGameQueryWindow` / `WiiUGameQueryWindow`：Wii / Wii U 游戏数据库查询窗口。
- `Core/`：游戏识别（Wii/NGC/WiiU 等）、设置、更新服务。
- `Database/Local/`：本地数据库（WiiGameDatabase、WiiUGameDatabase 等）。
- `Data/`：wiitdb、wiiutdb、gametitle 等数据文件。

---

## 许可证与致谢

- 游戏数据来源于 [GameTDB](https://www.gametdb.com/) 及社区整理的中文名等。
- 本项目仅供学习与个人使用，请勿用于商业或传播未授权游戏内容。

Copyright © 2026


## 1.0.0.15 performance and stability update

- Wii/NGC, Wii U and Xbox 360 directory scans run on a background worker. A staged list is merged on the UI thread after success. Other operations are temporarily disabled during a scan to avoid concurrent list changes.
- File paths are de-duplicated, including repeated imports. NGC multi-disc accounting is performed only on newly scanned data. Existing selection states are retained on additive scans.
- Search is debounced by 180 ms, filter inputs are captured once per refresh, and DataGrid rows are recycled. The Wii/NGC count now reflects the visible filtered list.
- WIT conversion drains both output pipes, prevents identical input/output paths, and waits for cancellation before closing the progress window. No automatic deletion of games or saves.
- Windows x86 Release, .NET Framework 4.8. The existing Visual Studio solution remains the normal build entry point. Test code is in `tests/ScanSmokeTest.cs`; `tests/create_scan_fixtures.py` generates original synthetic images and TMD headers in a fresh test output directory. No ROMs are included in the regression fixtures.
- Validated 15 checks through the real WPF MainWindow and dialog: scan counts, split WBFS and NGC sizes, Wii U content grouping, Xbox scanning, repeat imports, live search, dispatcher responsiveness and cancellation lifecycle. Physical console FTP/copy and actual WIT conversion still need separate tests.


## 1.0.0.16 interface redesign

- Redesigned Wii/NGC, Wii U and Xbox 360 library layouts. Search is always visible, advanced filters fold away, and the tool strip uses the full available width.
- The right panel groups cover previews, game details and synopsis. Drag the splitter to adjust the panel width. Settings has a persistent Save button.
- 30 original scalable vector icons, coordinated with all six built-in color themes. Delete is distinct from Add/Copy; the active data source is highlighted. Long table fields use ellipsis and tooltips.
- The actual WPF window was validated at 1280x880 and 1100x700, with all six themes. Existing scan regression and new layout checks passed using synthetic fixtures. No ROM data or console connection was used.

![Wii/NGC library](docs/ui-v1.0.0.16/wii-library.png)
![Wii U library](docs/ui-v1.0.0.16/wiiu-library.png)
![Xbox 360 library](docs/ui-v1.0.0.16/xbox-library.png)
![Settings](docs/ui-v1.0.0.16/settings.png)

The icon geometry is original XAML source in App.xaml; no external icon font or image pack is required.


## 1.0.0.17 小屏幕与 Emulation Wii 独立管理器

主窗口、原有插件编辑器默认高度 680 DIP，Wii/Wii U/Xbox 数据库查询为 630 DIP，Aurora 数据库预览为 600 DIP。打开时按当前显示器的可用工作区、DPI 自动限制初始尺寸和位置；列表、详情仍可滚动，设置的保存按钮固定于底部。不改变 Windows 显示缩放。

![紧凑主界面](docs/ui-v1.0.0.17/wii-compact.png)
![原插件编辑器](docs/ui-v1.0.0.17/wiiflow-compact.png)

### Emulation Wii 独立插件

在 Wii / NGC 页点击 **复古系统**，与原 **WiiFlow 插件** 及 USB Loader GX 的游戏/封面目录独立，不混用配置。选择 SD 卡根目录（例如 F:\）、完整 SD READY 镜像根目录、其 roms 或 apps/emulation_wii 目录。

- **ROM 管理**：按实际文件扫描，机种筛选，中文标题/别名/拼音和路径搜索。读取前端 catalog.tsv、scan-cache.tsv 及 arcade-title-audit.tsv；未被前端收录的候选仍标为待 Wii 扫描，不能据此判定街机兼容性。
- **导入 ROM**：选择现有机种/核心子目录，复制选定的本地 ROM；不覆盖同名文件，不自动转换街机 ROM、BIOS 或核心。
- **核心 / CFG**：只读显示 emulators.cfg 和 cores/*/boot.dol，便于检查目录设置。
- **匹配本地封面**：选取图片根目录，按完整相对路径优先匹配 PNG/JPEG/BMP/GX；只有无歧义时才使用短名匹配；也可为某个 ROM 手动选择。
- **生成缺失 GX**：确认后仅写不存在的封面，原封面保留；单张替换须确认，并备份原文件。支持现有 GX 预览及 PNG 导出。
- **前端格式**：160×208 无头 GX RGBA8，4×4 分块，每块 AR 平面、GB 平面，133120 字节（130 KiB）。等比缩放、透明补边。路径保留 ROM 的机种、所有子目录和扩展名：roms/pgm/改版/kov.zip → apps/emulation_wii/covers/pgm/改版/kov.zip.gx。规则核对自同一 Emulation Wii 项目的 source/main.c 和 tools/texture.py。
- 生成后在 Wii 前端执行“设置 → 游戏库扫描 → 立即扫描”（如果只改封面，重新进入列表即可），PC 管理器不会直接重写 TSV、核心 CFG 或存档。

![独立 GX 封面管理（合成测试数据）](docs/ui-v1.0.0.17/emulation-wii.png)

代码：EmulationWiiManagerWindow.xaml/.cs 与 Core/EmulationWii/Library.cs。使用 WPF 和 .NET Framework 4.8 已有组件，无新增第三方依赖。101 项 GUI/扫描测试和 23 项独立适配测试全部通过；实机 FAT32 写入与 Wii 画面显示尚待验证。使用说明见 tests/README.md。
