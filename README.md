# Textream for Windows · 简体中文版

面向 Windows 10 / 11 x64 的离线语音跟读提词器。把稿子贴进编辑器，选好起点，按自己的语速读。当前词会高亮，读过的文字变灰。

**[下载免安装版](https://github.com/GrugHan/textream-windows/releases/latest)** · [使用说明](使用说明.txt) · [更新记录](CHANGELOG.md)

请下载文件名以 `Textream-Windows-zh-CN` 开头的 ZIP。GitHub 自动生成的 Source code 仅含源码。解压完整文件夹后双击 `Textream.exe`，无需另装 .NET 或下载模型。

![跟读示例，蓝紫色为当前词，灰色为已读内容](docs/reading.png)

![简体编辑器示例](docs/editor.png)

## 开始录制前

1. 直接粘贴稿件，或按 **Ctrl+O** 打开 TXT、Markdown。点击文字指定起点。
2. 在齿轮设置中选「逐字跟读」、识别语言和麦克风。点击右下角播放，等蓝紫色麦克风亮起再开口。
3. 左下方的音波显示输入强弱，着色部分显示阅读进度。点击文字重新定位，滚轮换行。点击麦克风可停止收音，再点从原处恢复。
4. 按 **Esc** 结束并返回编辑器。按 **Ctrl+S** 保存。**F2** 只改当前显示名。

| 模式 | 适用场景 |
| --- | --- |
| 逐字跟读 | 按实际朗读内容定位，支持中文稿夹杂英文和纯英文稿 |
| 定速滚动 | 不使用麦克风，按设定速度滚动 |
| 说话时滚动 | 检测到说话时按设定速度前进 |

支持顶部胶囊、可拖动悬浮窗和全屏。**Ctrl+Alt+L** 开始或暂停，**Ctrl+Alt+↑ / ↓** 跳句。录屏隐藏效果取决于 Windows 和录制软件，请先试录。

![简体中文设置页](docs/settings.png)

## 隐私和更新

语音识别在本机执行。程序会访问本仓库的 GitHub Releases 检查更新，不会将语音或稿件发送给 GitHub。设置中会记录上次打开的路径。更新前先保存稿件并关闭旧版。社区版未签名，请使用发布页的 SHA-256 核对下载文件。

## 从源码构建

在 Windows x64 上安装 .NET 10 SDK 和 Python 3，进入仓库根目录执行以下命令。

```powershell
python scripts/fetch_models.py A
dotnet test TextreamWindows.slnx -c Release
python scripts/publish.py
```

便携包生成在 `publish/`。模型 A 使用 FP32，默认保存在 `%LOCALAPPDATA%/Textream/models`，可用 `TEXTREAM_MODELS_DIR` 指定其他目录。部分录音回归测试需要额外的私有样本。自行编译时保留授权文件。

## 来源与许可

这是 GrugHan 维护的非官方简体中文分支，基于 [瓦基的 Windows 移植版 v0.11.0](https://github.com/wakichuang/textream-windows/tree/v0.11.0)。原始设计、算法和图标来自 [Fatih Kadir Akin 的 Textream](https://github.com/f/textream)。感谢 [GravityPoet/textream-zh](https://github.com/GravityPoet/textream-zh) 提供的重复文案处理思路。本版沿用 Windows 匹配器。

代码采用 [MIT 许可](LICENSE)，语音模型及依赖的许可见 [第三方声明](THIRD_PARTY_NOTICES.md)。
