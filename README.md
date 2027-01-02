<p align="center">
  <img src="docs/logo.png" width="128" height="128" alt="Textream 原版图标">
</p>

<h1 align="center">Textream-Windows · 电脑版（简体中文）</h1>

<p align="center"><strong>跟着你的声音走的 Windows 提词器。</strong><br>
按自己的语速读，当前词亮黄，读过的字变灰。停下来想一想，稿子也会等你。</p>

<p align="center">
  <a href="https://github.com/GrugHan/textream-windows/releases/latest">下载 Windows 免安装版</a> ·
  <a href="#快速上手">快速上手</a> ·
  <a href="#离线语音识别">离线语音识别</a> ·
  <a href="CHANGELOG.md">更新记录</a>
</p>

<p align="center">
  <img src="docs/demo.gif" width="760" alt="逐字跟读演示。亮黄色标出当前短语，停顿后从原处继续。">
</p>
<p align="center"><a href="https://github.com/GrugHan/textream-windows/releases/download/v0.12.1/Textream-v0.12.1-demo.mp4">下载 12 秒演示视频（MP4）</a> · 实际浮窗渲染，模拟朗读进度和音量，无声</p>

## 下载与安装

适用于 **Windows 10 / 11 x64**。免安装包约 378 MiB，解压后约 497 MiB，已包含 .NET 运行时和中英双语识别模型。

1. 打开[最新正式版](https://github.com/GrugHan/textream-windows/releases/latest)，在 Assets 中下载以 `Textream-Windows-zh-CN` 开头、以 `win-x64.zip` 结尾的文件。Source code 只含源码。
2. 本版未签名。可在 PowerShell 里运行 `Get-FileHash .\Textream-Windows-zh-CN-*.zip`，将对应文件的 SHA-256 与发布页核对。
3. 完整解压，保留 `models` 和 `Textream.exe` 在同一目录。双击程序即可启动。首次使用逐字跟读时，请允许 Windows 桌面应用访问麦克风。

## 快速上手

### 写稿和选起点

粘贴稿件，或按 **Ctrl+O** 打开 TXT、Markdown。点击要开始的那句话。左上角的「重命名」或 **F2** 可以修改显示名，按回车确认。磁盘文件名保持原样。按 **Ctrl+S** 保存，**Ctrl+Shift+S** 另存为。

![深色编辑器，左上角是稿件名，右上角是设置，右下角是播放](docs/editor.png)

### 选择跟读模式

点右上角齿轮。首次使用默认「逐字跟读」和「悬浮窗口」。中文稿选「简体中文」，选好麦克风后点「完成」。升级时会保留之前选过的显示方式。

| 模式 | 稿件怎样前进 | 适合 |
| --- | --- | --- |
| 逐字跟读 | 识别你读出的内容，在原稿里定位并高亮 | 口播、演讲、重录某一句 |
| 说话时滚动 | 有声音时按设定速度滚动，安静时暂停 | 经常临场发挥的讲解 |
| 定速滚动 | 按固定速度前进，无需麦克风 | 预演、默读 |

![深色设置页，可选择跟读模式、识别语言、浮窗、字号和录屏选项](docs/settings.png)

### 开始朗读

点右下角播放，等麦克风图标亮起后开口。**黄色是当前位置，灰色是已经读过的部分，白色是后文。** 左下角音波的高度反映输入音量，蓝紫色部分表示进度。

![跟读浮窗，示例稿读到「再讲一个」](docs/reading.png)

- 默认悬浮窗口可以拖动，拖动边缘可调大小。顶部胶囊固定在主屏上沿中央，适合靠近笔记本摄像头。选「全屏」才会占满指定显示器。
- 想重读时，点击浮窗里的文字重新定位，或滚动鼠标滚轮换行。点击麦克风停止收音，再点一次从原处继续。
- **Ctrl+Alt+L** 开始或暂停，**Ctrl+Alt+↑ / ↓** 跳到上一句或下一句，**Esc** 结束提词。
- 录屏或共享前先试录几秒。隐藏浮窗的效果取决于 Windows 版本和录制软件。

## 离线语音识别

Windows 版用 **C#、.NET 10 和 WPF** 构建。逐字跟读时，NAudio 通过 Windows WASAPI 采集声音，转换为 16 kHz 单声道音频。**sherpa-onnx** 通过 ONNX Runtime 在本机运行流式识别模型，一边听一边输出文字。程序再根据文字和中文拼音匹配稿件，更新高亮和滚动位置。

随包的「语音包」是一个约 357 MB 的 [中英双语流式 Zipformer 模型](https://huggingface.co/csukuangfj/sherpa-onnx-streaming-zipformer-bilingual-zh-en-2023-02-20)（模型 A，FP32），包含编码器、解码器、连接器和词表。它负责把声音识别成文字。中文稿夹英文选「简体中文」，纯英文稿选 English，两种模式共用同一套文件，无需单独下载。

语音和稿件在本机处理，断网也能跟读。设置会记录上次打开的稿件路径。程序启动时和点击「检查更新」时会联网查询 GitHub，不会把稿件或声音发给 GitHub。

## 更新

在 **设置 → 通用 → 检查更新** 查看本仓库的最新正式版。发现新版后点「前往下载」，浏览器会打开对应发布页。保存稿件、退出旧版，将新包完整解压到原目录并替换同名程序文件，原有快捷方式就能继续使用。个人稿件请单独保管。

## 开发背景与致谢

**特别感谢 [Fatih Kadir Akin](https://github.com/f) 开发并开源了 [Textream for macOS](https://github.com/f/textream)。** 让提词浮窗靠近镜头、让高亮跟随说话位置，这些设计来自 Mac 原版。Windows 移植沿用了原作的稿件对齐和语音活动检测思路。页面顶部展示的是原版 Logo，Windows 图标缩小了透明边距。

感谢[瓦基的 Windows 繁体中文版](https://github.com/wakichuang/textream-windows/tree/v0.11.0)完成 Windows 移植和离线语音识别接入。这个由 [GrugHan](https://github.com/GrugHan) 维护的简体中文社区分支基于其 v0.11.0，调整了编辑器、设置、浮窗和长稿跟读体验，独立发布更新。

感谢 [GravityPoet 的中文增强版](https://github.com/GravityPoet/textream-zh)提供重复段落防误跳的思路。本版沿用 Windows 匹配器，并加入重复文案回归测试。

## 从源码构建

在 Windows x64 安装 .NET 10 SDK 和 Python 3，在仓库根目录执行以下命令。

```powershell
python scripts/fetch_models.py A
dotnet test TextreamWindows.slnx -c Release
python scripts/publish.py
```

打包结果位于 `publish/`。可用 `TEXTREAM_MODELS_DIR` 指定模型根目录。部分回放测试需要额外录音样本。

代码使用 [MIT 许可](LICENSE)。原作、模型和依赖的版权及许可见[第三方声明](THIRD_PARTY_NOTICES.md)。
