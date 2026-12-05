# QuickScreenshot

QuickScreenshot 是一个常驻 Windows 系统托盘的截图工具，支持区域截图、画笔标注、复制到剪贴板、保存为 PNG，以及把图片置顶贴在桌面上。

## 下载与运行

在 [最新发布](https://github.com/sWind888/QuickScreenshot/releases/latest) 的 **Assets** 中下载 `QuickScreenshot.exe`，双击运行。程序使用 Windows 上的 .NET Framework。

## 使用

1. 按 `Ctrl+Alt+A` 或双击托盘图标开始截图，再拖动鼠标选择区域。
2. 在选区内按住鼠标左键即可画线标注。用选区工具栏复制、保存或贴图。
3. 在托盘右键菜单的 **设置** 中更改截图快捷键和保存目录，也可以直接选择 **从剪贴板贴图**。

| 截图时的快捷键 | 操作 |
| --- | --- |
| `Enter` | 复制选区 |
| `Ctrl+S` | 保存为 PNG |
| `Ctrl+P` | 把选区置顶贴在桌面 |
| `Ctrl+Z` | 撤销上一笔 |
| `Esc` | 取消截图 |

## 从源码构建

在 Windows 上打开仓库目录，运行 `.\build.bat`。脚本使用 .NET Framework 自带的 `csc.exe`，生成根目录下的 `QuickScreenshot.exe`。运行脚本时，它会关闭已有的 QuickScreenshot 进程，并在构建成功后启动新程序。

## 反馈与贡献

欢迎提交 [Issue](https://github.com/sWind888/QuickScreenshot/issues) 或 [Pull Request](https://github.com/sWind888/QuickScreenshot/pulls)。报告问题时，请附上 Windows 版本、QuickScreenshot 版本和复现步骤。
