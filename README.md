# LiveCaptionTranslator / Windows 实时字幕翻译器

[English](README.en.md) | [简体中文](README.zh-CN.md) | 双语（本页含中英完整版）

---

## English

Windows 11 Live Captions do the speech recognition; this app translates stabilized sentences into Simplified Chinese and shows them in a draggable, resizable, borderless dark overlay. The default backend is a free public online translation service (no API key, **subtitle text is sent to a third-party online service**). The gear menu lets you switch to a local Ollama `qwen3:8b` model — no upload, but it uses your GPU.

[简体中文](README.zh-CN.md) | [Bilingual](README.md)

![Borderless overlay (waiting for captions)](docs/v2-overlay.png)

## Features

- **Follows Windows Live Captions**: shows the Chinese overlay whenever system live captions are on; hides and stops translating when they are off, staying in the tray and resuming automatically.
- **Two translation backends**:
  - **Online (default)**: free public online translation endpoint, all four source languages, ~1s latency, no model install.
  - **Local**: Ollama `qwen3:8b`, streaming output with the last 3 source/translation pairs as context. The app starts `ollama.exe serve` in the background automatically, loads the model (~15–20s cold start), and unloads it to free VRAM when switching back online, closing live captions, or exiting.
- **Four source languages → Simplified Chinese**: English (default), Japanese, German, Russian. Switching language cancels in-flight translations and clears history.
- **Interactive frameless overlay**: no title bar, border, or visible resize handles; rounded translucent dark card, draggable body, 8-direction transparent resize, always on top, no focus stealing. **Not click-through** — it blocks clicks inside its rectangle.
- **Multi-line history**: newest line at the bottom; drag an edge taller to see earlier lines. No scrolling or text selection.
- **Gear settings panel**: backend, source language, font size, background opacity, reset geometry, one-click clear. Changes apply immediately and are saved automatically.
- **One-click clear**: clears displayed translations, cancels the in-flight sentence, and marks current live-caption text as processed.
- **Remembers state**: font size, opacity, backend, language, and overlay geometry are persisted.
- **Clean exit**: click X, or right-click tray icon → "退出翻译器" (Exit translator). Waits for translation to stop and unloads the local model.
- **Silent launch, no leftover build processes**: `tools\app.cmd` compiles then launches; MSBuild and Roslyn server processes exit with the build.
- **Login auto-start**: registers itself under the current user's Run key on first launch; single-instance mutex keeps only one copy running.
- **Portable lite release**: `release\` holds only the 4 runtime files plus the launcher (~122 KB) — no `.dotnet-sdk` or `.nuget-packages`.
- **Startup skips old captions**: long text already present at startup is ignored.
- **32 automated tests** covering sentence stabilization, both translation backends, and language catalog.

![Gear settings panel](docs/v2-options.png)

## Requirements and dependencies

| Item | Requirement | Notes |
|---|---|---|
| OS | 64-bit Windows 11 | Must support Live Captions (`Win + Ctrl + L`); install the matching speech recognition language packs for English/Japanese/German/Russian |
| Runtime | Microsoft .NET 8 Desktop Runtime (x64) | Required to run; `dotnet --list-runtimes` should list `Microsoft.WindowsDesktop.App 8.x` |
| Windows components | UI Automation, WPF, WinForms, `wscript.exe`, `user32.dll` | Built into Windows; used for reading captions, overlay, tray, and hidden launch |
| Network (default online mode) | Access to the online translation endpoint | No account or API key; subtitle text is sent to a third-party online service |
| Local model (optional) | Ollama + `qwen3:8b` | ~5.2 GB disk, ~5.3–5.7 GB VRAM measured; auto-starts `ollama.exe serve` from the standard install location |
| Build (source only) | .NET 8 SDK or Visual Studio 2022 | Test project references xunit 2.4.2 (NuGet); the app itself has no third-party runtime dependencies |
| Auto-start | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | No admin rights needed; disable in Task Manager → Startup apps |
| Data location | `%LocalAppData%\LiveCaptionTranslator\` | `settings.json`, `logs\app.log`; no subtitle history is stored |

Known constraint: depends on the accessibility tree of Windows Live Captions (`CaptionsTextBlock`). A major Windows update that changes that structure requires updating the reader.

## How to use

1. Turn on Windows Live Captions: `Win + Ctrl + L`. To change the recognition language, click the gear in the system captions window → "更改语言" (Change language).
2. **Keep both languages in sync**: to translate Japanese, set Windows Live Captions to Japanese *and* the app's gear menu to Japanese. The app does not change the system language.
3. Online mode needs no setup. For local mode, ensure `qwen3:8b` is pulled (`ollama pull qwen3:8b`). No need to start Ollama manually — selecting Local starts its background service and loads the model.
4. **Daily use: double-click `release\启动翻译器.vbs`** (fastest). If you changed code, run `tools\publish-lite.cmd` first to refresh `release\`. To compile and run the dev build: double-click `tools\启动翻译器.vbs` (silent), or run `tools\app.cmd` in a terminal.
5. Play media or speak in the selected language. System captions keep their original transcription; Chinese appears in the overlay.
6. Gear button opens/closes settings; drag the body to move; drag edges/corners to resize; use "一键清屏" to clear; X to exit.
7. Turning off system live captions hides the overlay automatically; turning them back on brings it back.
8. First manual launch (and any launch after moving the folder) updates the login auto-start entry. To disable: Task Manager → Startup apps, or run:
   ```text
   Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name LiveCaptionTranslator
   ```

Online translation failures show a tray balloon; **the app does not fail over to local automatically**. Switch to Local in the gear menu if you want offline translation.

## Build from GitHub

The repository excludes `release\`, `.dotnet-sdk\`, `.nuget-packages\`, and `_build\` (generated or machine-local files, listed in `.gitignore`).

1. Install **.NET 8 SDK** and **.NET 8 Desktop Runtime (x64)**.
2. Run `tools\publish-lite.cmd` in the repository root (builds Release with the system `dotnet` and creates `release\`; a local `.dotnet-sdk` is used if present).
3. Double-click `release\启动翻译器.vbs` to launch; run `tools\test.cmd` to execute the 32 tests.

## Install on another PC

1. 64-bit Windows 11 with working Live Captions (`Win + Ctrl + L`); install language packs for Japanese/German/Russian if needed.
2. Install **Microsoft .NET 8 Desktop Runtime (x64)**; verify with `dotnet --list-runtimes` (`Microsoft.WindowsDesktop.App 8.x`).
3. Online mode needs nothing else — just network access to the translation endpoint, no API key.
4. Only for local mode: install Ollama and run `ollama pull qwen3:8b` (~5.2 GB disk, ~5.3–5.7 GB VRAM).
5. Copy `release\` to the new PC and double-click `启动翻译器.vbs`; first launch registers auto-start. Do not copy `.dotnet-sdk`, `.nuget-packages`, `src`, or `tools`.
6. To carry settings over, copy `%LocalAppData%\LiveCaptionTranslator\settings.json` to the same path on the new PC; otherwise defaults to Online/English.

## Sentence stabilization

Live Captions returns **cumulative text** and revises earlier words/punctuation (e.g. `second` → `1st`; a period may disappear in the next snapshot).

- Anchors on the **last 40 Unicode alphanumeric characters**, aligned per character — works for spaced scripts (English/German/Russian) and unspaced Japanese alike.
- Three wait tiers:

| Condition | Default wait | Notes |
|---|---:|---|
| End of sentence, new words already arriving | 500ms | Normal continuous speech, fast |
| Punctuation at the very end | 1400ms | Guards against temporary punctuation being retracted |
| No punctuation | 5000ms | Fallback on pause; requires at least 20 characters |

## Console probe

For headless inspection without the overlay: `tools\probe.cmd` (English only; language and backend switching are features of the main app).

```text
tools\probe.cmd --translate --seconds 60 --unload-after
```

Translate a single English sentence without Live Captions:

```text
tools\probe.cmd --once "Hello everyone, welcome to the show." --unload-after
```

| Option | Default | Purpose |
|---|---:|---|
| `--seconds` | 0 (Ctrl+C) | Stop after N seconds |
| `--interval-ms` | 120 | Caption polling interval |
| `--translate` | off | Send stable sentences to local Ollama and print Chinese |
| `--once "text"` | none | Translate one sentence only |
| `--model` | `qwen3:8b` | Ollama model |
| `--ollama-url` | `http://127.0.0.1:11434/` | Ollama endpoint |
| `--unload-after` | off | Unload model / free VRAM before exit |
| `--internal-stable-ms` | 500 | Stability when new words follow sentence end |
| `--end-stable-ms` | 1400 | Stability when punctuation is at the end |
| `--pause-stable-ms` | 5000 | Pause fallback with no punctuation |
| `--trace-snapshots` | off | Print raw caption snapshots for debugging |

## Code layout

| File | Role |
|---|---|
| `src/LiveCaptionTranslator.Core/LiveCaptionsReader.cs` | Finds the captions window, reads text, distinguishes "open but empty" from "no window" |
| `src/LiveCaptionTranslator.Core/CaptionStabilizer.cs` | Character-level anchor alignment and stable sentence splitting |
| `src/LiveCaptionTranslator.Core/SourceLanguage.cs` | Four source languages and display names |
| `src/LiveCaptionTranslator.Core/OnlineTranslator.cs` | Online translation client (default endpoint overridable via `LCT_ONLINE_ENDPOINT`) |
| `src/LiveCaptionTranslator.Core/OllamaTranslator.cs` | Local streaming translation, auto-start of Ollama service, model load/unload |
| `src/LiveCaptionTranslator.Core/ITranslator.cs` | Minimal shared translator interface |
| `src/LiveCaptionTranslator.App/OverlayWindow.xaml(.cs)` | Overlay, drag, 8-way resize, history, gear panel |
| `src/LiveCaptionTranslator.App/TranslationController.cs` | Live Captions state sync, backend/language switching, preload, translation queue |
| `src/LiveCaptionTranslator.App/AppSettings.cs` | Settings model, legacy migration, geometry validation |
| `src/LiveCaptionTranslator.App/App.xaml.cs` | Tray lifecycle and event wiring |
| `src/LiveCaptionTranslator.Probe/` | Console probe |
| `tests/LiveCaptionTranslator.Tests/` | 32 automated tests |

## Development notes

- Stack: C#, .NET 8, WPF, Windows UI Automation; online translation uses built-in `HttpClient` and `System.Text.Json` — no third-party runtime packages.
- **Start via `tools\app.cmd` or `tools\启动翻译器.vbs`** (which calls the system `dotnet` runtime through `tools\launch-hidden.vbs` with console hidden). The local SDK's WindowsDesktop 8.0.34 has a compatibility issue enumerating Live Captions XAML children, so double-clicking the compiled `LiveCaptionTranslator.exe` directly may fail to read captions; the launch scripts work around this.
- The local SDK lives in `.dotnet-sdk` (not on PATH); `tools\build.cmd` uses it. It sets `MSBUILDDISABLENODEREUSE=1` and `UseSharedCompilation=false` so no MSBuild/VBCSCompiler processes linger.
- `tools\publish-lite.cmd` produces `release\` (Release build + launcher). `release\` is gitignored.
- Auto-start is written by `AutoStart.cs` to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\LiveCaptionTranslator`, pointing at the current hidden launcher.
- Tests use xunit `[Fact]` assertions with a small in-process runner (VSTest host cannot open the parent process handle on this machine): `tools\test.cmd`.
- Settings: `%LocalAppData%\LiveCaptionTranslator\settings.json`; logs: `%LocalAppData%\LiveCaptionTranslator\logs\app.log`. Keys: `TranslationBackend` (`Online`/`Local`), `SourceLanguage` (`English`/`Japanese`/`German`/`Russian`), `TranslationFontSize`, `BackgroundOpacity`, `OverlayLeft`, `OverlayTop`, `OverlayWidth`, `OverlayHeight`. Legacy `Placement` is ignored.
- Validation notes: [docs/v2-validation.md](docs/v2-validation.md) and the Chinese README's verification section.

## Known limitations

- Japanese/German/Russian sentence splitting and translation endpoints were verified with fixed snapshots/sentences; **end-to-end recognition with real Windows Live Captions** for those three languages requires the corresponding language packs and has not been tested on-device.
- The online endpoint is a free public service with no availability guarantee; it may change address or rate-limit, and returns whole sentences only (no streaming).
- Subtitle text is sent to a third-party online service in Online mode; switch to Local if that is a concern. No subtitle history is stored by the app.
- The overlay blocks clicks in its rectangle; history scrolling and text selection are not supported (resize taller to see more).
- Depends on the accessibility structure of Live Captions (`CaptionsTextBlock`); a major Windows update may break reading.
- Only bottom-right and top-left resize handles were drag-tested; the rest share the same Thumb logic. Rotation, snapping, and multi-monitor negative coordinates were not specifically tested.
- The lite release is framework-dependent — install .NET 8 Desktop Runtime first; no self-contained single-file build and no second-PC dependency install test.
- Auto-start was simulated via the Run key command, not verified by an actual OS reboot; security software may block it, and moving the folder requires one manual launch to update the path.
- Auto-starting Ollama assumes the standard install path (`%LocalAppData%\Programs\Ollama` or `Program Files\Ollama`); missing Ollama/model or a busy port produces a tray balloon, not a crash. Switching back online unloads the model but keeps the shared Ollama service running.

## License

MIT — see [LICENSE](LICENSE).


---

## 简体中文

Windows 11 的实时辅助字幕负责听写，本程序把稳定句翻译成简体中文，显示在一个可拖动、可缩放的深色浮窗里。默认使用免费公开的在线翻译接口（无需密钥，**字幕会发送给第三方在线服务**）；在浮窗齿轮里可以切到本机 Ollama 的 `qwen3:8b`，本地不上传，但会用显卡。

![无边框浮窗（等待字幕）](docs/v2-overlay.png)

## 现在能做什么

- **跟随系统实时字幕**：Windows 实时字幕开着就显示中文浮窗（暂时没说话时显示“等待字幕…”）；系统实时字幕关掉就自动隐藏并停止翻译，程序留在托盘，重新打开系统实时字幕会自动恢复。
- **翻译模型二选一**：
  - **在线（默认）**：免费公开在线翻译接口，四种源语言都能用，一般 1 秒左右出结果，不用装模型。
  - **本地**：本机 Ollama `qwen3:8b`，流式出中文，带最近 3 组原文/译文作为上下文。切到本地、启动时已选本地或打开实时字幕时，会自动在后台启动 Ollama 服务（只启动 `ollama.exe serve`，不弹 Ollama 聊天窗口）、等接口就绪后加载模型；加载期间浮窗显示“正在加载本地模型…”，完成后回到“等待字幕…”。第一次冷启动约 15–20 秒，之后短句通常一两秒内出中文。切回在线、关掉实时字幕或退出时卸载并释放显存，Ollama 服务本身保持运行。
- **四种源语言 → 简体中文**：英语（默认）、日语、德语、俄语。目标固定是简体中文。切语言会取消正在进行的翻译、清空旧历史和上下文。
- **可交互的无痕浮窗**：无系统标题栏、无可见描边、无可见缩放手柄；只保留圆角半透明深色卡片，四边四角仍可透明拖动缩放。置顶、不抢焦点，**不再鼠标穿透**，会挡住它矩形范围内的点击。按住正文可以拖动；宽度变窄时文字自动换行。
- **多行历史**：最新一句永远在最下面，拉高窗口能多露出前几句。没有滚轮滚动和文字选择：拖正文是移动窗口，想看更早的就拉高。
- **齿轮选项面板**：再点一次齿轮就关闭；里面有翻译模型、字幕语言、字号、背景不透明度、恢复默认位置和大小、一键清屏。改动立即生效并自动保存。
- **一键清屏**：清掉浮窗里已经显示的译文，取消正在翻译的那一句，并把实时字幕里当前已有的内容标记为已处理；浮窗回到“等待字幕…”，不会把旧句立刻翻回来，之后继续说新话会正常翻译。只清本程序浮窗，不动 Windows 自带的实时字幕。
- **记住状态**：字号、不透明度、模型、源语言、浮窗位置和大小都会保存；从旧版升级会保留原来的字号和不透明度，旧的“位置”选项不再使用，首次启动默认在屏幕底部居中。
- **干净退出**：点右上角 X，或浮窗隐藏时右键托盘图标 →“退出翻译器”。会等翻译停止、卸载本地模型并释放显存。
- **后台启动、不留编译后台**：`tools\app.cmd` 先编译再启动；编译用的 MSBuild 工作进程和 Roslyn 编译服务器会在构建结束后一起退出，不会常驻内存。`dotnet` 通过隐藏窗口运行，不再出现“dotnet”命令行窗口；退出翻译器后不会留下 dotnet 进程。
- **登录自启动**：启动一次后会登记到当前用户的登录启动项；以后重启登录，程序自动在后台待命，打开系统实时字幕就会显示浮窗。再次手动启动会直接安静退出，不弹“已经在运行”的对话框。移动文件夹后，从新位置手动启动一次即可更新自启动路径。
- **可带走的精简运行版**：`release\` 只有实际运行需要的 4 个程序文件和启动器，整个夹子约 **122 KB**；复制到别的电脑时不用带 `.dotnet-sdk`（714 MB）和 `.nuget-packages`（363 MB）这些开发工具。
- **启动不刷屏**：如果实时字幕里已经有很长的旧文本，启动时跳过旧句子，只处理还没说完的尾巴。
- **32 个自动化测试**：19 个字幕切句/对齐测试（含日语、德语、俄语和清屏跳过旧句），8 个本地翻译客户端测试，4 个在线翻译客户端测试，1 个语言目录测试。

旧的单独设置窗口、位置下拉、全局热键和游戏模式都已删除；所有选项都在浮窗的齿轮里。

![齿轮选项面板](docs/v2-options.png)

## 运行环境与依赖

| 项 | 要求 | 说明 |
|---|---|---|
| 操作系统 | 64 位 Windows 11 | 必须支持系统实时字幕（`Win + Ctrl + L`）；英/日/德/俄需安装对应识别语言包 |
| 运行时 | Microsoft .NET 8 Desktop Runtime（x64） | 运行必需；`dotnet --list-runtimes` 应含 `Microsoft.WindowsDesktop.App 8.x` |
| 系统组件 | UI Automation、WPF、WinForms、`wscript.exe`、`user32.dll` | Windows 自带；用于读实时字幕、浮窗、托盘与隐藏启动 |
| 网络（默认在线模式） | 可访问在线翻译接口 | 无需账号/密钥；字幕会发送给第三方在线服务 |
| 本地模型（可选） | Ollama + `qwen3:8b` | 约 5.2 GB 磁盘，实测显存约 5.3–5.7 GB；程序按标准安装位置自动启动 `ollama.exe serve` |
| 编译（仅从源码构建） | .NET 8 SDK 或 Visual Studio 2022 | 测试项目引用 xunit 2.4.2（NuGet 拉取）；程序本身无第三方运行时依赖 |
| 自启动 | 当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | 无需管理员权限；可在任务管理器「启动应用」禁用 |
| 数据位置 | `%LocalAppData%\LiveCaptionTranslator\` | `settings.json`、`logs\app.log`；不保存字幕记录 |

已知限制：依赖 Windows 实时字幕的无障碍结构（`CaptionsTextBlock`），系统大版本更新若改变该结构需同步更新读取逻辑。

## 怎么用

1. 确认 Windows 实时字幕开着：按 `Win + Ctrl + L`。需要改识别语言时，点系统实时字幕窗口里的齿轮 →“更改语言”，选好后继续。
2. **字幕语言必须两边一致**：比如想翻译日语，Windows 实时字幕里要切到日语，本程序齿轮里的“字幕语言”也要选“日语”。本程序不会自动改系统语言。
3. 在线模式不用额外准备。用本地模式的话，确认本机有 `qwen3:8b`；需要重装时运行 `ollama pull qwen3:8b`。不用手动先打开 Ollama：选“本地模型”时会自动启动它的后台服务并加载模型。
4. **日常推荐双击 `release\启动翻译器.vbs`**（精简运行版，启动最快）。如果刚改过代码，先用 `tools\publish-lite.cmd` 更新 `release`。要直接编译并运行开发版，可以双击 `tools\启动翻译器.vbs`（全静默），或在命令行运行：

   ```text
   tools\app.cmd
   ```

   `app.cmd` 会先编译再启动，编译时会有短暂终端窗口；构建用的后台进程会随编译结束退出。启动后没有可见的 dotnet 窗口。不会再弹设置窗口；如果实时字幕开着，屏幕底部会直接出现浮窗，右下角托盘里也有图标。
5. 播放对应语言的视频或语音。系统实时字幕保留原来的听写，中文显示在浮窗里。
6. 要调设置就点浮窗右上角齿轮（按第一下打开，再按一下关闭）；要移动就拖正文；要改大小就拖边或角；想清空当前显示就用齿轮里的“一键清屏”；要退出就点 X。
7. 关掉系统实时字幕（`Win + Ctrl + L`）时浮窗自动消失；再打开会自动出现。
8. 第一次手动启动（以及以后移动文件夹后）会顺便登记/更新登录自启动。以后重启登录不用再双击，打开系统实时字幕直接就能用。要取消自启动：任务管理器 →“启动应用”里禁用 `LiveCaptionTranslator`，或运行：

   ```text
   Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name LiveCaptionTranslator
   ```

在线翻译失败时会通过托盘气泡提示，**不会自动切到本地**。要离线就自己到齿轮里选“本地模型”。

## 从 GitHub 克隆后构建

仓库不含 `release\`、`.dotnet-sdk\`、`.nuget-packages\`、`_build\`（生成物或本机工具，已在 `.gitignore` 排除）。

1. 安装 **.NET 8 SDK** 与 **.NET 8 Desktop Runtime（x64）**。
2. 在项目根目录运行 `tools\publish-lite.cmd`（用系统 `dotnet` 编译 Release 并生成 `release\`；本机若存在 `.dotnet-sdk` 会优先使用它）。
3. 双击 `release\启动翻译器.vbs` 启动；运行 `tools\test.cmd` 可执行 32 个测试。

## 装到另一台电脑

1. 目标电脑是 64 位 Windows 11，先用 `Win + Ctrl + L` 确认系统实时字幕能打开；需要日语、德语、俄语就装对应语言包。
2. 安装 **Microsoft .NET 8 Desktop Runtime（x64）**。装完在命令行运行 `dotnet --list-runtimes`，应能看到 `Microsoft.WindowsDesktop.App 8.x`。
3. 在线模式不用再装别的，只要能联网访问在线翻译接口；不需要密钥。
4. 只有用本地模型才装 Ollama，然后运行 `ollama pull qwen3:8b`（约 5.2 GB，实测显存占用约 5.3–5.7 GB）。
5. 把这台电脑的 `release\` 文件夹复制过去，双击里面的 `启动翻译器.vbs` 即可；第一次启动会登记那台电脑的登录自启动。不需要复制 `.dotnet-sdk`、`.nuget-packages`、`src` 或 `tools`。
6. 想沿用设置，复制 `%LocalAppData%\LiveCaptionTranslator\settings.json` 到新电脑同一位置即可；不拷就是默认在线/英语。

## 切句怎么判断

- 实时字幕给的是**累计整段文本**，而且会回头改写旧词和标点，例如 `second` 后来变成 `1st`，刚出现的句号也可能在下一批文字里消失。
- 现在用“最近 40 个 Unicode 字母/数字字符”做锚点，按字符对齐，所以英语、德语、俄语这种带空格的文本和没有空格的日语都能用；旧的英文单词锚点会把日语、俄语漏掉。
- 等待时间分三档：

| 情况 | 默认等待 | 说明 |
| --- | ---: | --- |
| 句末但后面已经有新词 | 500ms | 连续说话时的正常路径，快 |
| 句号/问号/感叹号在最后面 | 1400ms | 防止临时句号被撤回后切错 |
| 一直没有标点 | 5000ms | 作为停顿兜底，且至少 20 个字符才提交 |

## 调试探针

不开浮窗、只要控制台检查时用 `tools\probe.cmd`（这个探针仍按英语处理，源语言和在线/本地切换是正式程序的功能）：

```text
tools\probe.cmd --translate --seconds 60 --unload-after
```

只测一句英文，不依赖实时字幕：

```text
tools\probe.cmd --once "Hello everyone, welcome to the show." --unload-after
```

常用参数：

| 参数 | 默认值 | 作用 |
| --- | ---: | --- |
| `--seconds` | 0（直到按 Ctrl+C） | 运行多少秒后自动结束 |
| `--interval-ms` | 120 | 多久读一次字幕 |
| `--translate` | 关闭 | 把稳定句发给本机 Ollama 并显示中文 |
| `--once "英文句子"` | 无 | 只翻译这一句 |
| `--model` | `qwen3:8b` | 使用的 Ollama 模型 |
| `--ollama-url` | `http://127.0.0.1:11434/` | 本机 Ollama 地址 |
| `--unload-after` | 关闭 | 退出前卸载模型、释放显存 |
| `--internal-stable-ms` | 500 | 句末后面已有新词时的稳定时间 |
| `--end-stable-ms` | 1400 | 句末在最末尾时的稳定时间 |
| `--pause-stable-ms` | 5000 | 没有标点时的停顿兜底 |
| `--trace-snapshots` | 关闭 | 打印每次字幕原始快照，排查切句用 |

## 代码位置

| 文件 | 作用 |
| --- | --- |
| `src/LiveCaptionTranslator.Core/LiveCaptionsReader.cs` | 找实时字幕窗口、读文本；区分“窗口开着但暂时没文字”和“窗口不存在” |
| `src/LiveCaptionTranslator.Core/CaptionStabilizer.cs` | 字符级锚点对齐、稳定句切分 |
| `src/LiveCaptionTranslator.Core/SourceLanguage.cs` | 四种源语言目录和显示名 |
| `src/LiveCaptionTranslator.Core/OnlineTranslator.cs` | 在线翻译客户端（默认端点可用 `LCT_ONLINE_ENDPOINT` 覆盖） |
| `src/LiveCaptionTranslator.Core/OllamaTranslator.cs` | 本机 Ollama 流式翻译、自动启动后台服务、加载/卸载模型 |
| `src/LiveCaptionTranslator.Core/ITranslator.cs` | 在线/本地共用的最小翻译接口 |
| `src/LiveCaptionTranslator.App/OverlayWindow.xaml(.cs)` | 浮窗、拖动、八向缩放、历史、齿轮选项面板 |
| `src/LiveCaptionTranslator.App/TranslationController.cs` | 实时字幕开关联动、在线/本地和语言切换、本地模型预加载、翻译队列 |
| `src/LiveCaptionTranslator.App/AppSettings.cs` | 设置模型、旧设置读取、几何位置校验 |
| `src/LiveCaptionTranslator.App/App.xaml.cs` | 托盘生命周期和事件接线 |
| `src/LiveCaptionTranslator.Probe/` | 控制台探针（见上） |
| `tests/LiveCaptionTranslator.Tests/` | 32 个自动化测试 |

## 开发说明

- 技术栈：C#、.NET 8、WPF、Windows UI Automation；在线翻译用内置的 `HttpClient` 和 `System.Text.Json`，没有新增第三方依赖。
- **用 `tools\app.cmd` 或 `tools\启动翻译器.vbs` 启动程序**，它们通过 `tools\launch-hidden.vbs` 调用系统的 `dotnet` 运行时并隐藏控制台窗口。本机本地 SDK 自带的 WindowsDesktop 8.0.34 在枚举实时字幕的 XAML 子节点时有兼容问题，直接双击编译输出目录里的 `LiveCaptionTranslator.exe` 可能读不到字幕；启动脚本已经绕开这个问题。
- 本地 SDK 在 `.dotnet-sdk`，没有加入系统 PATH。`tools\build.cmd` 会用它编译。
- `tools\build.cmd` 设置了 `MSBUILDDISABLENODEREUSE=1` 和 `UseSharedCompilation=false`，所以不会留下 MSBuild 节点或 VBCSCompiler 进程。
- 要更新精简运行版，运行 `tools\publish-lite.cmd`（会做 Release 构建并把启动器一起放进 `release\`）。`release\` 是生成物，已加进 `.gitignore`。日常运行 `release\启动翻译器.vbs`；开发调试时用 `tools\启动翻译器.vbs` 编译运行 Debug 版。
- 登录自启动由 `AutoStart.cs` 在拿到单实例锁后写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `LiveCaptionTranslator` 值，指向当前的隐藏启动器；值不变时不会重复写。
- 测试用 `xunit` 的断言和 `[Fact]`，由一个小型进程内运行器执行（这台机器上的 VSTest 测试宿主打不开父进程句柄）。运行：

  ```text
  tools\test.cmd
  ```

- 设置保存在 `%LocalAppData%\LiveCaptionTranslator\settings.json`。程序不保存字幕记录。错误日志在 `%LocalAppData%\LiveCaptionTranslator\logs\app.log`。
- 设置字段：`TranslationBackend`（`Online`/`Local`）、`SourceLanguage`（`English`/`Japanese`/`German`/`Russian`）、`TranslationFontSize`、`BackgroundOpacity`、`OverlayLeft`、`OverlayTop`、`OverlayWidth`、`OverlayHeight`。旧版的 `Placement` 会被忽略。
- 实现前后的实际验证记录见 [docs/v2-validation.md](docs/v2-validation.md)（实现前的可行性实验）和本文件的验收说明。

## 已实际验证（2026-12-22 晚）

- 英文 TTS → Windows 实时字幕 → 本程序：默认在线的结果正确显示为两行中文；多句连续说话时历史按时间往下排，拉高到 850×260 后能看到 6 行。
- 齿轮切到本地后，`qwen3:8b` 被加载并输出中文；切回在线后 `/api/ps` 显示模型已卸载，显存下降。字体滑杆改 22→26 生效并保存；语言切到日语立即清空历史并保存，再切回英语；恢复默认几何按钮把窗口放回 1000×160、底部居中。
- 用真实鼠标拖动：窗口从 (780,1152) 移到 (860,1032)；拖右下角把 1000×160 变成 850×260；拖左上角把位置和大小一起改正确。位置和大小写进设置，重启后恢复。
- 系统实时字幕关掉：浮窗自动隐藏、程序仍在运行；本地模型加载时关掉系统实时字幕，模型也自动卸载。重新打开系统实时字幕，浮窗自动出现并显示“等待字幕…”。
- 点 X 能干净退出；旧的 `TranslationFontSize: 22`、`BackgroundOpacity: 0.46` 被保留，新设置已迁移为 v2 字段。
- v2.1 用真实鼠标连点齿轮三下，弹出面板依次是开、关、开；浮窗去掉白色外框和缩放手柄后只剩圆角深色卡片；点“一键清屏”立即回到“等待字幕…”，等了几秒旧译文也没回来，再说新的英文句子又能正常翻译显示。
- v2.2：`tools\test.cmd` 构建结束并跑完 32 个测试后没有 dotnet 残留；`tools\app.cmd` 启动后只剩翻译器自己的 1 个 dotnet，构建后台不再常驻。实时字幕开着并选本地时，还没说话就已经加载了 `qwen3:8b`；切回在线会卸载，关掉实时字幕会隐藏浮窗并卸载，重新打开实时字幕又在等待字幕阶段自动加载；本地模型加载时点 X，退出后进程消失、没有 dotnet 残留、模型也已卸载。
- v2.3：`app.cmd` 和 `启动翻译器.vbs` 启动后只保留 1 个后台 dotnet，没有可见的 dotnet 命令行窗口，也没有 Windows Terminal；退出后 dotnet 数为 0。重新逐个检查了齿轮开关、在线/本地（含预加载与卸载）、四种语言下拉、字号、透明度、恢复默认几何、一键清屏和 X：状态和设置都正确；测试后已把窗口位置大小、字号、透明度、语言和在线模式还原。
- v2.4：`tools\publish-lite.cmd` 生成的 `release\` 共 121.8 KB（6 个文件，含说明）；关掉开发版后从 `release\启动翻译器.vbs` 启动成功，只有一个后台 dotnet，命令行指向 `release\LiveCaptionTranslator.dll`，没有终端窗口，浮窗和设置正常。
- v2.5：实际读出登录启动项指向 `release\启动翻译器.vbs`；关掉翻译器和系统实时字幕，模拟登录启动后翻译器只有 1 个隐藏 dotnet、没有可见浮窗，再打开系统实时字幕，浮窗自动出现并显示“等待字幕…”。翻译器已运行时再手动启动，不会出现对话框，仍然只有 1 个后台进程。32 个测试通过。
- v2.6：先彻底停掉 Ollama，再在在线模式启动翻译器（此时无 Ollama、无模型）；点“本地模型”后自动出现唯一的 `ollama.exe serve` 后台进程（没有 Ollama 窗口），API 7.4 秒就绪、`qwen3:8b` 15.7 秒加载完成。切回在线模型立即卸载，再切本地 3.5 秒重新加载。以本地模式重启翻译器 5.3 秒预加载；关掉实时字幕模型卸载，重新打开实时字幕浮窗出现并重新加载模型。32 个测试通过。
- v2.7：停掉 Ollama、保持本地模式冷启动，浮窗在加载阶段自动显示“正在加载本地模型…”，模型加载完成后自动改回“等待字幕…”（实测约 2.2 秒出现加载提示，11.8 秒加载完成时提示切回等待）。32 个测试通过。

## 还没验证 / 已知限制

- 日语、德语、俄语只用固定快照验证了切句去重，用固定句子验证了在线和本地翻译接口；**真实 Windows 实时字幕的日语/德语/俄语识别**还需要对应语言包，尚未端到端实测。日语长句的改词重复已用字符级锚点修好，但真机识别标点仍可能有差异。
- 在线接口是免费公开服务，没有可用性保证，也可能改地址或限流；只支持一次整句返回，不做流式。中文质量以实际接口为准。
- 日语/德语/俄语的真实字幕需要 Windows 语言包和对应识别语言；本程序不会自动改 Windows 实时字幕语言。
- 浮窗覆盖的矩形范围会挡住鼠标点击（这是“不再穿透”的预期）；不支持滚轮滚动历史和选择文字，想看更多把窗口拉高。
- 依赖实时字幕窗口的无障碍结构；系统大版本更新后如果 `CaptionsTextBlock` 结构变了，可能只能在窗口开着时显示等待，需要更新读取逻辑。
- 八向缩放的代码都在，实际鼠标只测了右下角和左上角；其他方向是同一套 Thumb 逻辑，未逐个实拖。旋转、吸附、多屏负坐标摆放也未专门测。
- 在线模式下字幕文字会发送给第三方在线服务；介意就用齿轮切本地。程序本身不保存字幕记录。
- 清屏取消“正在翻译的那一句”的时机逻辑已写在后台，但没有用慢模型刻意卡在半句翻译时点它来实测；清屏不修改 Windows 实时字幕窗口，那份系统听写仍会保留。
- 精简运行版是框架依赖发行，目标电脑必须先装 .NET 8 Desktop Runtime；没有做自包含单文件发行（会把上百 MB 的运行时也包进来），也没在第二台真机上测试过依赖安装。
- 自启动是靠当前用户的 Windows 登录启动项实现的，**没有实际重启这台电脑验证**（用启动项里的命令、在实时字幕关闭的状态下模拟了登录启动）。如果安全软件禁用了启动项，需要在启动项管理里允许；移动文件夹后要手动启动一次才会更新指向。
- 自动启动 Ollama 依赖本机标准安装位置（`%LocalAppData%\Programs\Ollama` 或 Program Files\Ollama）；没装 Ollama、缺 `qwen3:8b` 或端口被别的程序占用时，只会在托盘气泡报加载失败，不会崩。切回在线只卸载模型，不会结束共享的 Ollama 服务进程。
