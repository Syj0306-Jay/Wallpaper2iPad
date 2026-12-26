# Wallpaper2iPad · 壁纸取图

把电脑上的 Wallpaper Engine 场景壁纸转换为适合 iPad 的静态图片。支持拖动取景、等比缩放和横竖屏构图预览。所有图片都在本机处理。

**[下载 Windows x64 版](https://github.com/Syj0306-Jay/Wallpaper2iPad/releases/latest/download/Wallpaper2iPad.exe)**　·　[版本记录](https://github.com/Syj0306-Jay/Wallpaper2iPad/releases)　·　[反馈问题](https://github.com/Syj0306-Jay/Wallpaper2iPad/issues)

![壁纸取图的导入界面，右侧可选 iPad 方向、图片尺寸、适配方式和导出格式](docs/interface.png)

## 快速使用

1. 在 64 位 Windows 上运行 `Wallpaper2iPad.exe`。程序使用 .NET Framework 4.8，无需单独安装本工具。
2. 在 Wallpaper Engine 的「已安装」中右键一张壁纸，选择「在资源管理器中打开」。将该壁纸文件夹或其中的 `scene.pkg` 拖到窗口。也可以按 `Ctrl + O` 选择文件。
3. 选择预设或输入目标像素尺寸。用鼠标拖动画面，滚轮缩放，双击恢复居中。想保留整张图时，选择白边或黑边。
4. 选择 PNG 或 JPG，按 `Ctrl + S` 选择保存位置，再将导出的图片传到 iPad。

也可打开 `project.json`。它通常只记录配置信息，需要同目录的场景包或关联素材。普通 PNG、JPG 图片可以直接拖入。

## 如何选尺寸

内置预设按 [2025 款 11 英寸 iPad Pro 的屏幕尺寸](https://support.apple.com/zh-cn/125406) 设计。

| 预设 | 导出尺寸 | 适合的情况 |
| --- | --- | --- |
| 横屏 | 2420 × 1668 | 经常横放，适合风景照片 |
| 竖屏 | 1668 × 2420 | 经常竖放，适合纵向构图 |
| 横竖通用 | 2420 × 2420 | 经常旋转设备，尽量把主体放在中间虚线框内 |

通用模式按居中裁剪估算两种方向的共同可见区域。虚线仅用于预览，实际显示范围还会受到设备上壁纸缩放和位置设置的影响。

- **PNG** 使用无损编码。缩放和裁剪仍会改变原图的像素。
- **JPG** 使用 96 的质量设置，适合希望减小文件体积的照片。
- **原尺寸** 使用选中图层的像素尺寸。如需保留原始取景，请保持缩放为 100%。

## 支持范围

工具可以读取常见 PKG 场景中的静态纹理，并尝试合成简单图层。多张图片可用时，可以在「图片来源」中切换。视频、网页、粒子、脚本和动态效果无法完整还原。仅打开来源可信的文件。

## 从源码构建

在 64 位 Windows、.NET Framework 4.8 和 PowerShell 环境下，进入项目根目录运行以下命令。

```powershell
.\build.ps1
```

生成文件为 `bin\Wallpaper2iPad.exe`。运行 `.\build.ps1 -Test` 可以同时执行测试。测试会临时创建 2 × 2 像素的合成素材，验证场景包读取、纹理解码、尺寸预设和 PNG/JPG 保存，不需要 Steam 或创意工坊文件。

| 文件 | 用途 |
| --- | --- |
| `src/Main.xaml`、`src/Main.cs` | WPF 界面与交互 |
| `src/Project.cs` | 本地文件、场景索引、图层选择和合成 |
| `src/Codec.cs` | TEX、LZ4、RGBA 和 DXT 解码 |
| `src/Export.cs` | 裁剪、缩放与图片编码 |
| `tests/Tests.cs` | 离线测试 |

## 使用许可与参考资料

本项目是独立的非官方工具，与 Wallpaper Engine、Valve 和 Apple 无隶属关系。代码按 [MIT 许可证](LICENSE) 发布。壁纸和相关素材的权利归各自权利人所有，请仅处理你有权使用的内容。公开分享转换结果前，请确认已取得相应授权。

- [Wallpaper Engine 官方帮助 · 编辑下载的壁纸](https://help.wallpaperengine.io/zh/functionality/editingwallpapers.html)
- [Wallpaper Engine 创意工坊补充协议](https://store.steampowered.com/eula/431960_eula_0)
- [LiveWallpaper 的场景文件与纹理格式记录](https://github.com/manndevani/LiveWallpaper/blob/main/docs/FINDINGS.md)
- [WallpaperExtractor 的纹理格式说明](https://github.com/trinityhades/WallpaperExtractor)
