<div align="center">

<img src="docs/images/icon.png" width="88" alt="">

# Replay Clipper

Windows 平台的游戏回放录制工具

[![Release](https://img.shields.io/github/v/release/Lunafreya123/ReplayClipper?color=4cc2ff)](https://github.com/Lunafreya123/ReplayClipper/releases/latest)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
[![License](https://img.shields.io/github/license/Lunafreya123/ReplayClipper)](LICENSE)

[下载](https://github.com/Lunafreya123/ReplayClipper/releases/latest) · [问题反馈](https://github.com/Lunafreya123/ReplayClipper/issues) · [English](README.en.md)

</div>

Replay Clipper 在后台持续录制屏幕，需要时把最近一段时间的画面保存为视频文件，功能与游戏主机上的“保存最近的游戏画面”类似。可以用全局快捷键保存，也可以在游戏中用手柄打开保存菜单。录制基于 OBS Studio 的核心库，保存时直接拼接已录制的内容，不重新编码。

<p align="center"><img src="docs/images/home-zh.webp" alt="Replay Clipper 主界面：保存时长与按日期分组的片段"></p>

## 特性

- **后台持续录制**：录制所选显示器的画面与系统声音，可选同时录制麦克风。回放时长可设为 15 分钟至 12 小时，超出部分自动删除。缓存存放在磁盘上，剩余空间低于 1 GB 时自动停止录制。
- **快捷键保存**：最多 6 个保存时长（默认 3、5、15、30 分钟），每个时长可单独绑定全局快捷键，在游戏中可直接使用。
- **手柄保存**：在游戏中按下手柄的创建键，屏幕底部出现保存菜单，可选择完整视频或任一保存时长；双击则直接保存。按键可以自定义，也可以是组合键。支持 DualSense 与 Xbox 等 XInput 手柄。
- **游戏内回看**：保存后屏幕左侧出现“最近创建”卡片，可以直接在游戏画面上播放、拖动进度、收藏或删除片段。保存菜单和卡片都不会被录进片段。
- **手柄页**：实时显示按键、摇杆、扳机与触摸板的输入；呼出按键、双击保存的时长、是否暂停游戏和 DualSense 灯带颜色都在这一页设置，手柄电量也显示在这里。
- **无损、快速保存**：直接拼接磁盘缓存中的分段，不重新编码，画质与录制时一致。保存 30 分钟的片段约需 1 秒（见[性能](#性能)）。
- **硬件编码**：支持 NVIDIA NVENC、AMD AMF 与 Intel Quick Sync，输出 H.265 或 H.264；没有可用的硬件编码器时回退至软件编码。分辨率可选 1080p、1440p 或原始分辨率，帧率可选 60 或 30 fps。
- **片段管理**：片段按日期分组，可以收藏；内置播放器支持 0.5×–4× 变速，剪辑可精确到帧，导出时不重新编码。
- **独立运行**：录制组件随安装包提供，无需安装 OBS；安装无需管理员权限。支持托盘运行与开机自启，界面提供简体中文与 English。

## 预览

### 用手柄保存

<p align="center"><img src="docs/images/menu-zh.webp" alt="游戏中按创建键打开保存菜单，选择“最后3分钟”后保存，左侧卡片显示保存进度"></p>

按下创建键后游戏暂停，屏幕底部出现保存菜单。选中时长后按 `✕`，左侧卡片显示保存进度，完成后自动播放新片段；按 `○` 关闭，游戏继续运行。

### 在游戏中回看

<p align="center"><img src="docs/images/viewer-zh.webp" alt="从保存菜单的封面打开“最近创建”卡片，放大播放，调出进度条并收藏"></p>

选中菜单左侧的封面打开“最近创建”卡片，在视频上按 `✕` 放大播放。方向键下调出进度条，推动左摇杆拖动进度，再往下可以收藏或删除。

### 手柄页

<p align="center"><img src="docs/images/controller-zh.webp" alt="手柄页：手柄图实时显示按键、摇杆、扳机与触摸板，拖动色带时图上的灯带跟着变色"></p>

手柄图实时显示按下的按键、扳机力度、摇杆位置和触摸板上的手指。左侧标签设置保存菜单，右侧标签选择灯带颜色。

### 主窗口

<table>
<tr>
<td width="50%"><img src="docs/images/slots-zh.webp" alt="时长与快捷键"><p align="center">时长与快捷键</p></td>
<td width="50%"><img src="docs/images/settings-zh.webp" alt="录制设置"><p align="center">录制设置</p></td>
</tr>
</table>

<p align="center"><img src="docs/images/trim-zh.webp" alt="播放与剪辑"><br>播放与剪辑</p>

## 安装

从 [Releases](https://github.com/Lunafreya123/ReplayClipper/releases/latest) 页面下载 `ReplayClipper-Setup-x.y.z.exe` 并运行。默认安装到 `%LOCALAPPDATA%\Programs\ReplayClipper`，可在安装时更改为其他空文件夹。

> [!NOTE]
> 安装程序未进行代码签名。如果 Windows SmartScreen 显示“Windows 已保护你的电脑”，请选择“更多信息”→“仍要运行”。

**系统要求**

- Windows 10 或 Windows 11（64 位）
- WebView2 运行时（Windows 11 已内置；Windows 10 通常随 Microsoft Edge 安装）
- 推荐使用支持硬件编码的 NVIDIA、AMD 或 Intel 显卡

## 使用

1. 首次启动时会打开“录制设置”。选择要录制的显示器并确认各项设置，然后选择“开始录制”。
2. 程序随后在后台持续录制。需要保存时，按下对应的快捷键、在主界面点击保存时长，或在游戏中按手柄的创建键打开保存菜单。
3. 保存的片段按日期显示在主界面，可以播放、剪辑、收藏，或在文件夹中打开。

### 快捷键

| 操作 | 默认快捷键 |
| --- | --- |
| 保存最近 3 分钟 | `Alt` + `F7` |
| 保存最近 5 分钟 | `Alt` + `F8` |
| 保存最近 15 分钟 | `Alt` + `F9` |
| 保存最近 30 分钟 | `Alt` + `F10` |

在主界面选择“编辑时长”可以修改时长与快捷键。功能键可单独使用，其他按键需与 `Ctrl` 或 `Alt` 组合。

### 手柄

#### 保存菜单

连接手柄后按下创建键（Xbox 手柄为视图键），正在录制的显示器底部会出现保存菜单，可以保存完整视频或任一时长的片段。片段截止于按下按键的时刻，菜单本身不会被录入。

| 按键 | 作用 |
| --- | --- |
| 方向键左 / 右、左摇杆 | 选择，按住可连续移动 |
| `✕` | 保存所选时长 |
| `○` | 关闭菜单 |
| 双击创建键 | 不打开菜单，直接保存 |

- 双击保存的时长在“手柄”页的“双击快速保存”中选择，默认是最短的一档。打开菜单的按键是组合键时，按住前面的键，双击最后一个键。
- 菜单最左边是最新片段的封面，选中后按 `✕` 打开“最近创建”卡片，只回看、不保存。
- 菜单也可以用鼠标和键盘操作。
- 游戏在后台同样能读到手柄，在菜单里按下的键游戏也会响应，因此菜单打开期间游戏进程会被暂停，关闭后继续运行。联机游戏无法真正暂停，请在“手柄”页关闭“呼出菜单时暂停游戏”。

#### “最近创建”卡片与回看

保存完成后，屏幕左侧出现“最近创建”卡片并静音播放新片段。在视频上按 `✕`，视频放大成回看窗口并带声音播放。

| 按键 | 卡片 | 回看窗口 |
| --- | --- | --- |
| `L1` / `R1` | 切换片段 | 切换片段 |
| 方向键 | 在视频、收藏、删除和“前往软件查看”之间移动 | 上 / 下：显示进度条，从进度条往下到收藏、删除<br>左 / 右：后退 / 前进 5 秒 |
| 左摇杆 | 同方向键 | 上 / 下同方向键，左右连续拖动进度 |
| `✕` | 放大播放，或执行选中的操作 | 暂停 / 继续，或执行选中的操作 |
| `○` | 回到保存菜单或游戏 | 收起进度条；进度条已收起时回到卡片 |

在进度条上按上、在下面一排按下，或几秒不操作，进度条都会收起；下次显示时停在收起前选中的那一项。删除片段前会再确认一次。卡片和回看窗口也可以用鼠标、键盘操作，同样不会被录进片段。收藏的片段在主界面带有心形标记。

#### 手柄页

侧边栏的“手柄”页显示正在使用的手柄，可以用来检查按键和摇杆，手柄相关的设置也都在这里：

- **保存菜单**：开关手柄保存；更换打开菜单的按键（点“更改”后在手柄上按下新的按键或组合键，最多 3 个键，也可以直接点手柄图上的键）；选择双击保存的时长；设置打开菜单时是否暂停游戏。
- **灯带**（DualSense）：选择预设颜色或关灯，也可以拖动色带自定义颜色。手柄每次连接后都会换成这个颜色。默认不修改灯带。
- **电量**：DualSense 以 10% 为单位显示，充电时电池图标中有闪电；Xbox 手柄只报告四档电量，有线连接或手柄不报告电量时不显示。

#### 支持的手柄

| 手柄 | 说明 |
| --- | --- |
| DualSense、DualSense Edge | USB 或无线连接。Edge 的 Fn 键和背键不读取 |
| Xbox Series X\|S、Xbox One、Xbox 360 及其他 XInput 手柄 | 有线、蓝牙或无线适配器。按位置对应：`A` 确认、`B` 返回、`LB` / `RB` 切换片段、视图键打开菜单。Series 手柄的分享键读不到；Xbox 键可以绑定，但它默认会打开 Xbox Game Bar，需要先在 Windows 设置中关闭 |

同时连接多只手柄时（包括两只 DualSense），只有一只能操控，即最先连接的那只。它断开、关机或 5 秒没有操作后，按下另一只手柄的按键即可切换过去。Steam、DS4Windows 等软件会把 DualSense 再模拟成一只 Xbox 手柄；为避免同一次按键被算两次，DualSense 连接时不使用这类模拟手柄，使用 Xbox 360 设备 ID 的部分第三方手柄也会因此被忽略。

### 播放与剪辑快捷键

| 按键 | 作用 |
| --- | --- |
| `Space` | 播放 / 暂停 |
| `←` / `→` | 后退 / 前进 5 秒；裁剪时为 1 帧（按住 `Shift` 为 1 秒） |
| 按住 `→` / 按住 `←` | 4 倍速播放 / 连续快退，松开恢复 |
| `↑` / `↓` | 音量增加 / 减少 10% |
| `M` | 静音 |
| 鼠标滚轮 | 裁剪时以指针位置为中心缩放时间轴；在音量按钮上调节音量 |
| `Shift` + 鼠标滚轮 | 裁剪时平移时间轴 |
| `I` / `O` | 将当前位置设为起点 / 终点 |

### 文件位置

| 内容 | 默认位置 |
| --- | --- |
| 保存的片段 | `视频\Replay Clipper`，可在“录制设置”中更改 |
| 回放缓存 | 程序目录下的 `data\buffer`，可在“录制设置”中更改 |
| 设置、收藏记录与日志 | 程序目录下的 `data` |

## 性能

保存片段时，Replay Clipper 直接读取缓存中的 MPEG-TS 分段并写出 MP4 文件，耗时主要取决于磁盘读写速度。下表为不同长度片段的保存耗时，并与使用 ffmpeg 拼接相同内容进行对比：

| 片段长度 | Replay Clipper | ffmpeg 拼接 |
| --- | ---: | ---: |
| 5 分钟 | 约 0.2 秒 | 约 1 秒 |
| 30 分钟 | 约 0.9 秒 | 约 5 秒 |
| 60 分钟 | 约 2 秒 | 约 10 秒 |

测试环境：Windows 11，AMD 显卡（AMF H.265），NVMe SSD，1080p 60 fps，码率约 16 Mbps。录制期间，录制组件约占用单个 CPU 核心的 7%。

## 架构

```mermaid
flowchart LR
    A["显示器<br>系统声音 / 麦克风"] --> B["录制组件<br>libobs + 硬件编码"]
    B --> C[("磁盘环形缓存<br>2 秒 MPEG-TS 分段")]
    C --> D["MP4 写入<br>不重新编码"]
    K["快捷键<br>手柄保存菜单"] -- "保存" --> D
    D --> E["片段库<br>播放 / 剪辑"]
```

| 组件 | 路径 | 说明 |
| --- | --- | --- |
| 应用程序 | `src/` | C#（.NET Framework 4.x）。负责窗口、全局快捷键、托盘图标、本地 HTTP 接口与 MP4 写入 |
| 用户界面 | `ui/index.html` | 单文件 Web 界面，通过 WebView2 显示 |
| 手柄输入 | `src/Gamepad.cs` | 通过 Raw Input 读取 DualSense，通过 XInput 读取 Xbox 等手柄，无需安装驱动；写入 DualSense 灯带颜色 |
| 游戏内界面 | `src/CaptureMenu.cs`、`src/Overlay.cs`、`ui/overlay.html` | 保存菜单（分层窗口）与“最近创建”卡片、回看窗口（WebView2）。这些窗口不会被屏幕捕获；菜单打开期间挂起游戏进程 |
| 录制组件 | `src/engine/` | 无界面的辅助进程，调用 OBS Studio 33.0.1 的 libobs 进行采集与编码，写入磁盘环形缓存。与应用程序通过命名管道通信（[协议](src/engine/PROTOCOL.md)），异常退出后由应用程序自动重启 |
| ffmpeg | `ffmpeg/` | 精简构建的 FFmpeg 9.0.2，用于保存校验、回退拼接、剪辑导出、读取视频信息与生成缩略图 |
| 安装程序 | `installer/` | Inno Setup 6 |

每次保存时，ffmpeg 会同时转换片段的第一个分段作为参照，应用程序写出的结果必须与之逐字节一致才会采用；不一致时改为由 ffmpeg 拼接整个片段。

## 已知问题

- 目前仅在 Windows 11 与 AMD 显卡上完成完整测试。NVIDIA 与 Intel 编码器的参数参照 OBS 的推荐设置，尚未在实际硬件上验证。
- 尚未测试独占全屏模式的游戏。
- 显示器开启 HDR 时，画面按 Windows 的“SDR 内容亮度”转换为 SDR 录制，超出该亮度的 HDR 高光会被截断；暂不支持录制 HDR 视频。
- 暂不支持 AV1 编码。
- 打开保存菜单时暂停游戏的方式是挂起游戏进程：画面会定住，恢复后游戏按实际经过的时间继续，与游戏自身的暂停不同。
- DualSense 通过蓝牙直连电脑的情况尚未在实际硬件上测试（USB 与无线接收器已测试）。
- Xbox 手柄部分只用第三方 XInput 手柄和模拟输入测试过，尚未在微软原装手柄上验证；Xbox 手柄的电量显示只用模拟数据测试过。

## 从源码构建

项目使用 Windows 自带的 C# 编译器（.NET Framework 4.x），不需要 Visual Studio。录制组件、ffmpeg 与 WebView2 等二进制依赖不包含在仓库中，获取方式见 [Building](README.en.md#building)。

```bat
build.cmd                       :: 编译 ReplayClipper.exe、Uninstall.exe 与录制组件
installer\build-installer.cmd   :: 生成 dist\ReplayClipper-Setup-<version>.exe（需要 Inno Setup 6）
```

隔离测试副本、测试接口与手柄部分代码结构的说明见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)（英文）。

## 参与贡献

欢迎通过 [Issues](https://github.com/Lunafreya123/ReplayClipper/issues) 报告问题或提出建议，也欢迎提交 Pull Request。报告录制相关的问题时，请注明 Windows 版本与显卡型号，并附上 `data\engine\logs\engine.log`；手柄相关的问题请注明手柄型号与连接方式，并附上 `data\log.txt`。

## 许可证

本项目基于 [GPL-3.0](LICENSE) 许可证发布；录制组件（`src/engine/`）基于 GPL-2.0-or-later。

第三方组件的版本、许可证与源代码位置见 [`engine/licenses/THIRD-PARTY-NOTICES.txt`](engine/licenses/THIRD-PARTY-NOTICES.txt) 与 [`ffmpeg/README.txt`](ffmpeg/README.txt)。

## 致谢

- [OBS Studio](https://obsproject.com/)：录制组件所使用的 libobs 及插件
- [FFmpeg](https://ffmpeg.org/)：保存校验、剪辑与缩略图
- [Microsoft WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)：用户界面
- [Inno Setup](https://jrsoftware.org/isinfo.php)：安装程序
- [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack)（AL2009man，MIT 许可证）：“手柄”页的 DualSense 和 Xbox 手柄图（`ui/dualsense.svg`、`ui/xbox.svg`，许可证全文见文件开头）
- [Kenney Input Prompts](https://kenney.nl/assets/input-prompts)（Kenney，CC0）：“手柄”页的按键图标（`ui/pad-buttons.svg`）

“OBS”与“OBS Studio”是其各自所有者的商标。本项目与 OBS 项目无关联，亦未获得其认可。
