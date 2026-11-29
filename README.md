# 液态玻璃照片卡片

A lightweight liquid-glass photo card for the Windows desktop (WPF / .NET 8).

一个放在 Windows 桌面上的轻盈照片卡片：圆角玻璃边框、柔光高光、极细折射边，照片会按设定间隔自动切换，也可以点一下立刻换图。

项目可以整个放在非系统盘独立运行，不安装服务、不写图片缓存；发布版只有一个约 470 KB 的 `DesktopImageDisplay.exe`。

- 仓库：<https://github.com/aufu-17/liquid-glass-photo-card>
- 下载：<https://github.com/aufu-17/liquid-glass-photo-card/releases/latest>
- 图片和配置始终留在本机，不上传、不联网。

![预览](docs/preview.png)

## 运行环境

- Windows 10 / 11 x64
- 已安装 .NET 8 Desktop Runtime（本机已经具备；无需管理员权限）
- 如换到没有 .NET 8 的电脑，请先安装运行时，或使用 README 末尾的 self-contained 思路重新发布

## 功能

- **液态玻璃外观**：半透明玻璃层、边缘高光、轻微的色散折射、磨砂颗粒、柔和的双层阴影和悬浮操作按钮。
- **换图动画**：双层照片溶解 + 轻微缩放，伴随一道快速的玻璃扫光；悬停时玻璃高光与阴影会柔和变化。
- **桌面层显示**：卡片停留在普通窗口下方，不会浮在浏览器或其它页面上；按 `Win+D` 显示桌面时它会自动出现，回到应用后自动沉底。
- **照片轮播**：默认 30 分钟切换一次；可选关闭 / 5 / 10 / 15 / 30 / 60 / 120 分钟。手动换图后重新计时。
- **单击换图**：单击卡片空白处即可切到下一张；鼠标悬停时右下角也会出现「下一张」按钮。
- **照片铺满卡片**：图片始终按「填满并居中裁切」显示，不留黑边；会尝试自动裁掉图片本身自带的纯色黑边（上下/左右黑边）。
- **自由调整大小和位置**：按住卡片拖动；拖四边或四角缩放。位置、尺寸会自动保存。
- **精确设置**：右键菜单 →「卡片设置…」里可以填写宽度、高度、X/Y 坐标，也可以一键屏幕居中。
- **托盘常驻**：关闭窗口默认隐藏到托盘；托盘图标可显示卡片、换图、打开设置、退出。
- **单实例**：重复双击启动不会开出第二张卡片。
- **附加选项**：随机播放（一轮内不重复）、显示时间与图片信息、点击换图、开机自启（默认开启）。
- **图片兼容**：JPG / JPEG / PNG / WebP / GIF / BMP / TIFF，支持子文件夹；自动读取手机照片的 EXIF 方向。
- **无网络行为**：不联网、不上传、不读取 `pic` 以外的图片。
- **静态图片**：GIF 显示第一帧，不支持视频/动态照片。

## 启动

从 [Releases](https://github.com/aufu-17/liquid-glass-photo-card/releases/latest) 下载 `DesktopImageDisplay.exe` 放入项目目录，或按下方说明从源码构建，然后双击：

- `DesktopImageDisplay.exe`，或
- `启动照片卡片.vbs`（无控制台窗口，更适合固定到任务栏/开始菜单）。

第一次启动会在右侧的桌面层放置卡片，并短暂显示操作提示。如果此时浏览器/聊天窗口是打开的，卡片会在这些窗口后面；最小化窗口或按 `Win+D` 就能看到它。

登录 Windows 后，卡片会通过当前用户的启动项自动启动（见下方「开机自动启动」）。之后：

| 操作 | 效果 |
| --- | --- |
| 拖动卡片 | 移动位置 |
| 拖四边 / 四角 | 改变卡片大小 |
| 单击卡片 | 换下一张（可在设置中关闭） |
| 右键卡片 | 打开菜单 |
| 鼠标悬停 | 显示菜单按钮、下一张和四角缩放提示 |
| `→` / `↓` / `PageDown` / `Space` | 下一张 |
| `Ctrl` + `,` | 打开卡片设置 |
| `Ctrl` + `O` | 打开图片文件夹 |
| `Esc` | 隐藏到托盘 |
| 双击托盘图标 | 重新显示卡片 |

> 快捷键需要卡片获得焦点后才会生效。卡片只在桌面层显示，不会置顶；想调整时右键卡片（或托盘菜单 →「卡片设置…」）。

## 开机自动启动

开机自启默认开启。它会在：

```text
HKCU\Software\Microsoft\Windows\CurrentVersion\Run
```

写一条名为 `LiquidGlassPhotoCard` 的启动项，不会向 C 盘复制文件。

- 登录后如果浏览器等窗口立刻占满屏幕，卡片仍然会启动在桌面层；托盘会弹出一次「已随 Windows 启动，按 Win+D 查看桌面」的提示。
- 右键卡片 →「开机自动启动」可以随时开关，带勾选状态。
- 设置窗口中也有「开机时自动启动」选项。
- 如果关闭过 Windows 的「设置 → 应用 → 启动」里的开关，重新在上面的菜单里开关一次即可重新启用。
- 启动项只对当前 Windows 用户有效。

## 放图片

把图片放进项目根目录的 **`pic`** 文件夹即可，会递归读取子文件夹。

```text
pic/
  日常/            ← 你自己的照片，随便放
  旅行/
    01.jpg
    02.png
```

新增或删除图片后：

- 下一次换图时会自动重新扫描；或
- 右键卡片 →「刷新图片列表」。

`pic` 为空时，卡片会显示「把喜欢的照片放进 pic 文件夹」的空状态，并每 8 秒自动重试扫描。

### 内置示例

`samples` 文件夹里放了 8 张风景示例图，**不会自动进入轮播**。想先试试效果，可以把它们复制到 `pic`；不需要时直接删掉 `samples` 即可。

示例图片来自 [Unsplash](https://unsplash.com)，遵循 Unsplash License：

- [山间晨雾](https://images.unsplash.com/photo-1470770841072-f978cf4d019e)
- [雪山星夜](https://images.unsplash.com/photo-1519681393784-d120267933ba)
- [湖光山色](https://images.unsplash.com/photo-1501785888041-af3ef285b470)
- [绿色山丘](https://images.unsplash.com/photo-1472214103451-9374bd1c798e)
- [海岸微光](https://images.unsplash.com/photo-1507525428034-b723cf961d3e)
- [海浪](https://images.unsplash.com/photo-1518837695005-2083093ee35b)
- [林间阳光](https://images.unsplash.com/photo-1441974231531-c6227db76b6e)
- [花朵](https://images.unsplash.com/photo-1490750967868-88aa4486c946)

## 设置

右键卡片 →「卡片设置…」：

- **自动切换**：关闭 / 5 / 10 / 15 / 30 / 60 / 120 分钟。
- **尺寸与位置**：宽度、高度、X、Y 坐标（WPF 逻辑像素），以及「屏幕居中」。
- **行为**：显示时间与图片信息、随机播放、单击换图、开机启动（默认开启）。卡片固定显示在桌面层，没有「总在最前」选项。
- **图片文件夹**：显示当前 `pic` 的完整路径，可直接打开。

也可以通过 `DesktopImageDisplay.exe --settings` 直接打开设置。

## 数据和配置

所有文件都在项目目录内：

| 路径 | 内容 |
| --- | --- |
| `data/config.json` | 尺寸、位置、间隔、行为偏好 |
| `data/photo-card.log` | 运行日志（超过约 768 KB 自动轮换） |
| `pic/` | 你的照片 |
| `samples/` | 内置示例（可删除） |

## 关于「不占 C 盘」

- 程序、配置、日志、图片、示例都可以放在**项目目录**内（本机放在 E 盘），不向系统盘安装任何东西。
- 单文件发布，不会把运行时解压到 `%TEMP%`；不生成缩略图缓存。
- 依赖本机已安装的 **.NET 8 Desktop Runtime**（这台机器已有）。如果换一台没有 .NET 8 的电脑，需要先安装运行时，或改成 self-contained 发布。
- 唯一可选的 C 盘痕迹是「开机启动」：仅在注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 写一条启动项，**当前默认开启**，可随时在卡片菜单或设置里关闭。

## 实现说明

- .NET 8 + WPF，单文件框架依赖发布。
- 无第三方 NuGet 包。
- 无边框透明窗口 + 自绘圆角裁剪；外部透明阴影区域通过 `WS_EX_TRANSPARENT` 做点击穿透，不挡桌面操作。
- 卡片平时置于普通窗口的 Z 序底部；一个轻量前台检测器只在「显示桌面」时把它临时置顶，其它应用回到前台后立即取消置顶并沉底。
- 背景解码、EXIF 方向、自动裁黑边、缩放和缓存策略见 `Services/PhotoLibrary.cs`。
- 界面和交互逻辑在 `MainWindow.xaml(.cs)`，设置窗口在 `SettingsWindow.xaml(.cs)`。
- 配置读写和启动项管理在 `Services/`。

### 从源码构建

需要 .NET 8 SDK：

```powershell
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
  -o publish
```

将 `publish/DesktopImageDisplay.exe` 放到项目根目录即可。

如果希望完全不依赖系统里的 .NET 8，可以改成 self-contained（文件会大很多，约 150 MB，但同样可以只放在 E 盘）：

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
  -o publish
```

构建缓存、NuGet 缓存都可以放在 E 盘：

```powershell
$env:DOTNET_CLI_HOME = "$PWD\.dotnet"
$env:NUGET_PACKAGES  = "$PWD\.nuget"
$env:TEMP            = "$PWD\.tmp"
$env:TMP             = $env:TEMP
```

## 调研记录：为什么不直接用 GitHub 项目？

动手前看过一些现成项目，但没有一个同时满足「液态玻璃 + Windows 桌面照片卡片 + 轻量、不装 Python/Electron + 数据留在 E 盘」：

- [Hirtou/liquid-desktop](https://github.com/Hirtou/liquid-desktop)：Windows 液态玻璃小组件，效果很漂亮，但基于 Python + PySide6，尚在 alpha，且不是照片卡片。
- [designswithharshit/Custom-Windows-Widget](https://github.com/designswithharshit/Custom-Windows-Widget)：Python 图片小组件，功能较基础，需要 Python 环境。
- [Fan4Metal/qslides](https://github.com/Fan4Metal/qslides)：Rust 桌面相框，照片轮播做得不错，但没有液态玻璃效果，需要 Rust 工具链。
- [Ryan-A-V/SunWidget](https://github.com/Ryan-A-V/SunWidget)：PyQt 图片轮播，安装逻辑默认写 `%APPDATA%`，不符合尽量不占 C 盘。

以上项目**仅用于调研和比较**：本项目不是它们的 fork，也没有复制或修改它们的源代码、图片或其它素材。这里用 WPF 从零实现，零第三方依赖，只保留照片卡片真正需要的部分。

## 卸载

1. 右键卡片（或托盘图标）→「退出」。
2. 如果开过「开机启动」，先在设置里关闭。
3. 删除整个项目文件夹即可。

没有服务、驱动、计划任务或用户目录残留（可在设置中检查启动项状态）。

## 来源与致谢

- **代码来源**：本项目是为这个桌面卡片需求从零编写的 WPF 实现，**不是任何现有项目的 fork，也没有复制或修改其它项目的源代码**。上方列出的是调研对象，仅用于比较。
- **框架**：.NET 8 / WPF（Microsoft，MIT License），未引入第三方 NuGet 包。
- **示例图片**：来自 Unsplash，遵循 [Unsplash License](https://unsplash.com/license)，来源链接见上方；独立说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
- **图标**：`Assets/app.ico` 为本项目自行生成。

## License

代码采用 [MIT License](LICENSE)，示例图片遵循 Unsplash License。
