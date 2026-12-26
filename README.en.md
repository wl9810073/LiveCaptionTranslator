# LiveCaptionTranslator (v2.7)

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
