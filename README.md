# HumanTyper

Paste text into HumanTyper and it **types** that text into any app one key press at a time, at a
human-like pace, instead of pasting it. On Windows it's a small always-on-top window. On Android it's a keyboard.

## Use it on Windows

1. Run `HumanTyper.exe`.
2. Paste your text into the box.
3. Click where the text should go (Notepad, a browser field, Word…).
4. Press **Ctrl+Alt+T**, or click **Start typing**. After a short countdown, typing begins.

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

The dark strip under the text shows every planned key press: gaps are pauses, red marks are typos being
fixed. It reacts as you change settings, and scrolls along while typing.

If you switch to another window while it types, it pauses so text never lands in the wrong place.
Click back where the cursor was and press Ctrl+Alt+P to continue.
**Don't type on your keyboard while it runs**: your own key presses go into the same text box.

## Use it on Android

1. Install `HumanTyper.apk` (Android 8 or newer). Android asks you to allow installs from your browser or file app.
2. Open HumanTyper, tap **Turn on the keyboard** and switch it on.
3. Paste your text in the app.
4. Tap a text box in any app, switch to the HumanTyper keyboard and press **Start typing**.

The keyboard has the same speed control, Pause and Stop. Hold − or + to change the speed quickly, or tap the
number in the app to enter any speed up to 1500. If the text box changes, typing pauses. New lines are inserted
as text, so they don't press Send. **Other keyboard** switches back to your usual one.

It asks for no permissions and has no internet access. Your text stays on the phone.

## Settings (⚙)

- **Unevenness**: 0% = evenly spaced keys; higher = natural rhythm, faster common letter pairs,
  pauses after words, punctuation and new lines.
- **Speed drift**: how much the speed drifts faster and slower on its own (±0–50%).
- **Typos**: chance of a mistake per letter (wrong neighboring key, doubled or swapped letters).
  Each mistake is noticed, erased and retyped, so the final text always matches what you pasted.
  Typos never go into numbers, links or code.
- **Stop to think now and then**: an occasional 1–3 second stop between words.
- **Keys sent as** (Windows): Characters (any language and emoji) or Key presses (for games or Remote Desktop).
- **New line** (Windows): Enter, or Shift+Enter for chat apps where Enter sends the message.
- **Leave out indentation** (Windows): for code editors that indent new lines by themselves.

On Windows, settings are saved to `%APPDATA%\HumanTyper\settings.json`.

## Limits

- Windows blocks key presses sent to apps running **as administrator**. Use
  ⚙ → *Restart as administrator* for those.
- Some games with anti-cheat ignore simulated keys.

## Build

Windows, with the .NET 8 SDK:

```
dotnet test
dotnet publish src/HumanTyper -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

`publish/HumanTyper.exe` is a single file that runs without installing .NET.

Android, with JDK 17 or newer and the Android SDK (platform 36):

```
cd android
./gradlew testReleaseUnitTest assembleRelease
```

The APK lands in `android/app/build/outputs/apk/release/`. To sign it, put your own `keystore.properties`
(`storeFile`, `storePassword`, `keyAlias`) in `android/`; without it the release APK is unsigned.
