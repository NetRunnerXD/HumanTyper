# HumanTyper — floating auto-typer for Windows (plan)

A small always-on-top window. You paste text into it, put the cursor in any other
app, press a hotkey, and it **types** the text key by key, at a human-like pace,
instead of pasting it.

---

## 1. Tech stack

| Choice | Why |
|---|---|
| **C# / .NET 8 + WPF** | .NET 8 SDK is already installed (8.0.405). Native Win32 interop is easy, the UI is quick to build. |
| **Win32 `SendInput`** (P/Invoke) | The standard way to make real keyboard events. Apps see them like keys from a physical keyboard. |
| **Single-file publish** | `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true` gives one `HumanTyper.exe` that needs no install. |

Other options: Python + `pynput` + PyInstaller (bigger exe, slower to start, more antivirus false alarms), or Rust (smaller exe, more work). C# is the best fit here.

---

## 2. How it works for the user

1. Open `HumanTyper.exe`. A small window (about 320×260) floats above every other window.
2. Paste or type text into its text box.
3. Click into the place you want the text (Notepad, a browser field, Word…).
4. Press **Ctrl+Alt+T** (global hotkey) → a short countdown (default 2 s) → typing starts in the window that has focus.
5. **Ctrl+Alt+P** pauses or resumes, and **Esc** or **Ctrl+Alt+S** stops right away.
6. A progress bar shows characters typed, estimated time left, and the current WPM.

**Focus trick:** the floating window uses `WS_EX_NOACTIVATE`. Clicking its Start button
then does **not** take focus away from the target app, so the mouse works as well as the hotkey.

---

## 3. Floating window (UI)

- `Topmost = true`, no border, rounded corners, can be dragged by its title strip.
- **Collapse to pill:** a small round bubble that shows progress while typing and grows back to full size on click.
- Window opacity can be changed (for example 85%). Position and size are remembered.
- Controls:
  - Text box (multi-line, with character and word count)
  - ▶ Start / ⏸ Pause / ⏹ Stop
  - Speed slider (20–150 WPM), plus a "Humanize" level slider (0 = robotic, 100 = very human)
  - ⚙ Settings panel (see §5)
- Tray icon with Show / Hide / Exit.

---

## 4. Typing engine (the core)

### 4.1 Sending keys
- **Unicode mode (default):** `SendInput` with `KEYEVENTF_UNICODE` for each character.
  It works with any keyboard layout, emoji, and accented letters.
- **Special keys:** `\n` → `VK_RETURN`, `\t` → `VK_TAB`, Backspace → `VK_BACK` (for typos).
- **Virtual-key mode (fallback):** `VkKeyScanEx`, then real Shift/scan-code presses. Some apps
  ignore Unicode events (some games, Remote Desktop, VMs), so this mode is for those.
- Each character is a separate *key down → short hold (30–90 ms) → key up*, so it looks like a real key press.

### 4.2 Human-like timing (the "humanizer")
Base delay per character = `60 000 / (WPM × 5)` ms. On top of that:

| Behavior | How |
|---|---|
| Natural variation | The delay is drawn from a **log-normal** distribution around the base (not a fixed number). |
| Fast common pairs | Common letter pairs (`th`, `er`, `in`, `an`…) are about 30% faster. |
| Pauses between words | +50–200 ms after a space. |
| Pauses after punctuation | +200–600 ms after `. , ; : ? !`. |
| New paragraphs | +500–1500 ms after a newline. |
| "Thinking" pauses | Now and then (about 2% per word), a 1–3 s pause. |
| Speed drift | WPM slowly goes up and down during a long text (a sine wave plus noise, ±15%). |
| Hard characters | Digits, symbols, and Shift+key characters are a little slower. |

### 4.3 Typos and corrections (optional, on by default at a low rate)
- About 1–3% chance per character to hit a **neighboring QWERTY key**, a doubled letter, or two swapped letters.
- The typo is noticed after 0–3 more characters, then fixed with Backspace(s) at a faster
  "correction" pace, and the right text is typed again.
- Typos happen only on letters, never inside numbers, URLs, or code-looking tokens, so the final text is always exact.

### 4.4 Runs on a background thread
- The engine runs on a `Task` with a `CancellationToken`. Pause uses a `ManualResetEventSlim`.
- Delays use a high-resolution timer (`timeBeginPeriod(1)` + `Stopwatch` spin-wait for the
  last few ms), because `Thread.Sleep` alone is only accurate to about 15 ms.
- The plan (characters, delays, typos) is built ahead of time, which makes progress and time left exact.

---

## 5. Settings (saved to `%APPDATA%\HumanTyper\settings.json`)

- WPM, humanize level, typo rate, and on/off for thinking pauses
- Countdown length
- Hotkeys (can be changed; registered with `RegisterHotKey`)
- Input mode: Unicode / Virtual-key
- **Newline mode:** Enter / Shift+Enter (for chat apps where Enter sends the message) / skip
- **Remove leading indentation** after a newline (for code editors that indent by themselves)
- **Safety stop:** pause if the focused window changes while typing (default ON), so text never goes into the wrong app
- Always on top, opacity, start minimized to tray

---

## 6. Known limits to plan for

| Problem | What to do |
|---|---|
| Windows blocks keys sent to **apps running as administrator** (UIPI) | Show a warning. Add an optional "Run as admin" relaunch. |
| Editors **add brackets and indentation by themselves** (VS Code, IDEs) | "Remove leading indentation" option plus a note in the help text. |
| Games or anti-cheat that ignore `SendInput` | Virtual-key/scan-code mode. Outside that, not supported. |
| Antivirus may flag tools that send keys | Sign the exe if possible. Don't use packers or obfuscation. |
| Very long texts | Set no limit, but show the time left before starting. |

---

## 7. Project layout

```
HumanTyper/
  HumanTyper.csproj
  App.xaml(.cs)
  Views/
    MainWindow.xaml(.cs)       floating window, pill mode, drag
    SettingsWindow.xaml(.cs)
  Core/
    NativeMethods.cs           SendInput, RegisterHotKey, SetWindowLong, GetForegroundWindow
    KeySender.cs               Unicode + virtual-key sending
    TypingPlanner.cs           text → list of (action, delay), typos included
    Humanizer.cs               timing model (log-normal, pairs, pauses, drift)
    KeyboardLayout.cs          QWERTY neighbor map for typos
    TypingSession.cs           runs the plan, pause/resume/cancel, progress events
    HotkeyManager.cs
  Services/
    SettingsService.cs         JSON load/save
  Tests/
    HumanTyper.Tests/          planner tests (the final text always matches the input, WPM stays in range)
```

---

## 8. Milestones

1. **Core typing:** P/Invoke `SendInput` (Unicode). A console test types a fixed string into Notepad.
2. **Humanizer and planner:** timing model, typos with corrections, plus unit tests showing that
   running the plan always gives exactly the input text.
3. **Floating UI:** topmost, no focus stealing, draggable window with text box, Start/Pause/Stop, progress.
4. **Global hotkeys, countdown, safety stop** when the focused window changes.
5. **Settings panel and saving**, tray icon, pill mode.
6. **Edge cases:** newline modes, removing indentation, virtual-key mode, admin warning.
7. **Packaging:** single-file self-contained `HumanTyper.exe` (~70 MB self-contained, or ~1 MB
   if it uses the installed .NET 8 runtime), plus an app icon.

Build command:
```
dotnet publish HumanTyper -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

---

## 9. Testing checklist

- Notepad, Word, Chrome text field, VS Code, Discord/Slack (Shift+Enter mode)
- Emoji / accented letters / non-English text in Unicode mode
- Pause/resume and stop in the middle of a word or a typo fix
- Switching windows while typing → typing stops
- Slow (20 WPM) and fast (150 WPM) speeds; measured WPM within ±10% of the setting
