# HumanTyper

A small always-on-top window for Windows. You paste text into it, and it **types** that text
into any app one key press at a time, at a human-like pace, instead of pasting it.

## Use it

1. Run `HumanTyper.exe`.
2. Paste your text into the box.
3. Click where the text should go (Notepad, a browser field, Word…).
4. Press **Ctrl+Alt+T**, or click **Start**. After a short countdown, typing begins.

| Key | Action |
|---|---|
| Ctrl+Alt+T | Start typing into the focused window |
| Ctrl+Alt+↑ / ↓ | Type **faster / slower** (works while typing) |
| Ctrl+Alt+P | Pause / resume |
| Esc or Ctrl+Alt+S | Stop |

The **Speed** row in the window has a slider plus **−** and **+** buttons. Every change applies
immediately, even partway through typing. The ⚙ settings button sets how much one − / + step changes the speed.

The slider covers 10–250 WPM. For a faster speed, click the number next to the slider, type any value up to
1500 and press Enter (↑/↓ in the box also step it). The slider stretches to fit the new speed.

If you switch to another window while it types, it pauses so text never lands in the wrong place.
Click back where the cursor was and press Ctrl+Alt+P to continue.
**Don't type on your keyboard while it runs**: your own key presses go into the same text box.

## Settings (⚙)

- **Humanize**: 0% = evenly spaced keys; higher = natural rhythm, faster common letter pairs,
  pauses after words, punctuation and new lines.
- **Speed variation**: how much the speed drifts faster and slower on its own (±0–50%).
- **Typos**: chance of a mistake per letter (wrong neighboring key, doubled or swapped letters).
  Each mistake is noticed, erased and retyped, so the final text always matches what you pasted.
  Typos never go into numbers, links or code.
- **Thinking pauses**: an occasional 1–3 second stop between words.
- **Key mode**: Unicode (any language and emoji) or Virtual keys (for games or Remote Desktop).
- **New line key**: Enter, or Shift+Enter for chat apps where Enter sends the message.
- **Remove indentation**: for code editors that indent new lines by themselves.

Settings are saved to `%APPDATA%\HumanTyper\settings.json`.

## Limits

- Windows blocks key presses sent to apps running **as administrator**. Use
  ⚙ → *Restart as administrator* for those.
- Some games with anti-cheat ignore simulated keys.

## Build

Requires the .NET 8 SDK.

```
dotnet test
dotnet publish src/HumanTyper -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

`publish/HumanTyper.exe` is a single file that runs without installing .NET.
