# CrackShot

**Steadier, slower aiming.** CrackShot slows the mouse down while you aim, so small corrections are easier, and can smooth out shaky movement.

Aiming asks for small, exact hand movements. With a tremor, weak or tired hands, or limited control, the crosshair can overshoot, wobble or jump. CrackShot makes the mouse slower while you hold your aim button (the right mouse button unless you choose another), and its smoothing averages out jitter so the crosshair moves steadily.

CrackShot is a free [Able-Ware](https://able-ware.com) app for Windows 10 and 11.

![CrackShot's main window](docs/crackshot-main.png)

## How to use it

1. Download `CrackShot.exe` from [Releases](https://github.com/jadekitten/CrackShot/releases) and run it. It needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows offers to install it if it's missing).
2. Add your game under **Your games**, so CrackShot switches on by itself while it's in front. Or switch it on yourself with the big switch, or press **Ctrl+Alt+C** in any app.
3. In the game, hold the right mouse button to aim: the mouse moves slower (40% speed unless you change it). Let go and it's back to normal. Your right-click still reaches the game as normal.

Try it first in the window's **Try it here** area.

**Help is built in:** click **Help** at the bottom of the window, press **F1** for help about whatever you're on, or click the **?** on any part of the window. Every button and switch also explains itself when you hover over it. The same help is in the [user guide](docs/HELP.md).

## Settings

| Setting | Choices |
|---|---|
| **Aim button** | The right, middle or a side mouse button, or any key (not the left button or Esc) |
| **How** | **Hold to aim** (slower while held), or **Tap to switch** (tap for slower, tap again for normal, with a chime each time) |
| **Speed while aiming** | 20%, 30%, 40%, 60% or 80% of normal |
| **Smoothing** | Off, Light, Medium, Strong or Very strong. Stronger feels steadier, but reacts a little later. It never loses movement: when you stop, the crosshair lands exactly where your hand went |

Smoothing works all the time while CrackShot is on, not only while aiming.

## How it works

CrackShot never blocks your mouse. It reads your real movement with Windows' Raw Input, which can only listen. Straight after each movement it adds a small move of its own that corrects it: you move 10, CrackShot adds -6, and the game sees 4. Games that read the mouse directly, which is most shooters, see the slower, smoother movement too.

The only thing CrackShot ever sends is those small mouse moves, never a click or a key. It doesn't read the screen, connect to the internet or collect anything.

## Honest limits (sorry!)

- **Online games with anti-cheat** may not like programs that move the mouse, even like this. Please check a game's rules first, and if you're unsure, use it in single-player games.
- **On the Windows desktop it's most exact with "Enhance pointer precision" switched off** (Settings → Mouse → Additional mouse settings → Pointer Options). With it on, the slow-down is a little uneven. Games that read the mouse directly aren't affected by that setting.
- **Games run as administrator** need CrackShot run as administrator too. CrackShot warns you and offers to restart that way.
- **Pen tablets, touch screens, remote desktop and controllers aren't changed**, only an ordinary mouse or touchpad.
- Because the correction comes a moment after your movement, a very fast flick can show a tiny jitter before it settles. Most people won't notice it.
- CrackShot is new and has been tested on Windows 10 by automated tests. If a game doesn't work, please tell me (see below).

## Help and feedback

Email [support@able-ware.com](mailto:support@able-ware.com?subject=CrackShot) with the game's name and what happened, or [open an issue](https://github.com/jadekitten/CrackShot/issues).

CrackShot is free. If it helps you, you can [say thanks on Ko-fi](https://ko-fi.com/saradrew847), but you never have to.

## Building it yourself

You need the .NET 8 SDK.

```
dotnet build -c Release
dotnet run -c Release --project tests\CrackShot.Tests
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

The tests never move your mouse or send a key. The aim maths is tested on its own, including 200 runs of random movement that must always end exactly where the scaled movement says. The window is tested off-screen through UI Automation.

## Licence

CrackShot © 2026 Sara Drew (jadekitten). Free software under the [GNU General Public License, version 3](LICENSE) or later. It comes with absolutely no warranty.
