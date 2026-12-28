// CrackShot - steadier, slower aiming: slows the mouse while you aim, and smooths out shaky movement.
// Copyright (C) 2026 Sara Drew (jadekitten)
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without
// even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License (LICENSE file) for more details, or <https://www.gnu.org/licenses/>.

namespace CrackShot
{
    /// <summary>CrackShot's help: shown in the Help window, and written out as docs/HELP.md.</summary>
    public static class HelpContent
    {
        public const string App = "CrackShot";
        public const string GuideUrl = "https://github.com/jadekitten/CrackShot/blob/main/docs/HELP.md";
        public const string Intro = "CrackShot makes aiming steadier and easier: the mouse moves slower while you hold your aim button, and smoothing can even out shaky movement.";

        public static readonly HelpTopic[] Topics =
        {
            new HelpTopic("start", "Getting started",
                "CrackShot slows the mouse down while you aim, so small corrections are easier, and can smooth out shaky movement so the crosshair moves steadily.",
                "1. Switch CrackShot on with the big switch at the top, or press Ctrl+Alt+C in any app.",
                "2. Move the pointer over the Try it here area and hold the right mouse button while you move. The pointer slows down. Let go and it's back to normal.",
                "3. Add your game under Your games, so CrackShot switches on by itself while you play, and off again when you leave the game.",
                "4. In the game, hold the right mouse button to aim. Your right-click still reaches the game as normal: CrackShot only changes how fast the mouse moves.",
                "Every setting is saved as soon as you change it."),
            new HelpTopic("switch", "Switching CrackShot on and off",
                "There are four ways to switch CrackShot on or off:",
                "• The big switch at the top of the window.",
                "• The hotkey, Ctrl+Alt+C unless you change or remove it. It works from inside games.",
                "• The tray icon by the clock: right-click it and choose CrackShot on.",
                "• Your games: CrackShot switches on by itself while one of them is in front.",
                "The line under the switch always says what CrackShot is doing and why, for example \"On by itself, because doom is in front\". While CrackShot is on, it also says whether precise aim is on right now.",
                "Pausing in one game: press the hotkey while one of your games is in front and CrackShot pauses just for that game. It stays paused until you press the hotkey again there, or close the game.",
                "When CrackShot is off, it doesn't change your mouse at all."),
            new HelpTopic("precise", "Precise aim",
                "While precise aim is on, the mouse moves slower, so small corrections are easier.",
                "Q: Aim button",
                "The button or key that switches on precise aim. It's the right mouse button unless you change it, because most games aim with it. Click the Aim button setting, then click the mouse button (right, middle or a side button) or press the key you want. Esc cancels. The left mouse button and Esc can't be used, because you need them for shooting, clicking and menus.",
                "Your aim button still does its normal job in the game: CrackShot only listens to it.",
                "Q: How",
                "• Hold to aim: precise aim while you hold the button, like aiming in most games.",
                "• Tap to switch: tap once for precise aim, tap again for normal speed. A chime tells you which (if sounds are on). Handy if holding a button is hard, or for sniping.",
                "Q: Speed while aiming",
                "How fast the mouse moves during precise aim, compared with normal: 20% is very slow and exact, 80% is only a little slower. 40% is a good start."),
            new HelpTopic("smooth", "Smoothing",
                "Smoothing evens out shaky movement. The pointer follows your hand a moment behind, like a camera on a steady rig, so tremor and jitter are averaged away.",
                "Nothing is lost: when you stop, the pointer catches up and lands exactly where your hand went.",
                "• Off: no smoothing.",
                "• Light and Medium: steadier, and still quick to react. A good start.",
                "• Strong and Very strong: very steady, but the pointer reacts noticeably later, which can feel floaty in fast games.",
                "Smoothing works all the time while CrackShot is on, not only while aiming. Precise aim and smoothing work together."),
            new HelpTopic("try", "Try it here",
                "The Try it here area lets you feel CrackShot before using it in a game.",
                "Switch CrackShot on, move the pointer over the area, and hold your aim button while you move. A trail of dots shows where the pointer went: blue while precise aim is on, grey at normal speed. The middle of the area says which speed you're at.",
                "Try different speeds and smoothing strengths until it feels right."),
            new HelpTopic("games", "Your games",
                "While one of the games in this list is in front, CrackShot switches on by itself. When you switch to something else, the mouse goes back to normal.",
                "• Add a running app: pick from the programs that have a window open right now. Start your game first.",
                "• Choose a program file: pick the game's .exe file yourself.",
                "• The switch on each row keeps the game in the list but stops CrackShot switching on for it.",
                "• The bin button removes the game from the list.",
                "• The switch at the top right of this section turns the whole list on or off.",
                "Games are matched by their program file name (for example doom.exe), wherever they're installed."),
            new HelpTopic("startup", "Hotkey, sound and start-up",
                "Q: On/off hotkey",
                "Click it, then press the keys you want, for example Ctrl+Alt+C or F8. Press Backspace or Delete instead for no hotkey at all: the switch at the top still works. Esc cancels. A key on its own (like F8) only works if it's one games rarely use: an F key, Pause, Insert or Scroll Lock. If another program already uses the keys, CrackShot says so.",
                "Q: Sounds",
                "A rising chime when CrackShot switches on, a falling one when it switches off. In Tap to switch mode, the same chimes tell you when precise aim goes on or off.",
                "Q: Start with Windows",
                "CrackShot starts quietly in the tray by the clock when you sign in, ready for your games.",
                "Q: Remember if CrackShot was on everywhere",
                "If you'd switched CrackShot on yourself when it closed, it switches on again next time.",
                "Q: The close button keeps CrackShot running in the tray",
                "Closing the window then hides it, so your games still switch CrackShot on. Click the crosshair icon by the clock to open the window again, or right-click it and choose Quit CrackShot. The Quit button at the bottom of the window always closes CrackShot completely."),
            new HelpTopic("admin", "Games run as administrator",
                "Windows keeps programs run as administrator apart from normal programs. If a game runs as administrator, CrackShot can't change its mouse movement unless CrackShot runs as administrator too.",
                "CrackShot warns you with a yellow message when it sees this. Click Restart as administrator and say Yes to Windows' question.",
                "Start with Windows can't start CrackShot as administrator, sorry: use the button when you need it."),
            new HelpTopic("how", "How CrackShot works",
                "CrackShot never blocks your mouse. It reads your real movement with Windows' Raw Input, which can only listen. Straight after each movement, it adds a small move of its own that corrects it: you move 10, CrackShot adds -6, and the game sees 4.",
                "That's why games that read the mouse directly (most shooters) see the slower, smoother movement too.",
                "The only thing CrackShot ever sends is those small mouse moves: never a click or a key. Moves sent by other programs, and CrackShot's own, are left alone.",
                "On the Windows desktop, the slow-down is most exact with Enhance pointer precision switched off (Settings, Mouse, Additional mouse settings, Pointer Options). Games that read the mouse directly aren't affected by that setting."),
            new HelpTopic("trouble", "Troubleshooting",
                "Q: The mouse doesn't slow down in my game.",
                "• Check the line under the big switch says CrackShot is on while the game is in front.",
                "• If a yellow message says the game runs as administrator, click Restart as administrator.",
                "• Check the Aim button setting is the button you're holding.",
                "• A few games, mostly with anti-cheat, ignore moves sent by programs. Sorry: CrackShot can't help with those.",
                "Q: The pointer feels floaty or late.",
                "Lower the smoothing, or switch it off.",
                "Q: The slow-down feels uneven on the desktop.",
                "Switch off Enhance pointer precision (see How CrackShot works).",
                "Q: I see a tiny jitter on very fast flicks.",
                "Because the correction comes a moment after your movement, a very fast flick can wobble slightly before it settles. A lower speed difference (for example 60% instead of 20%) makes it smaller.",
                "Q: Is it allowed in online games?",
                "Some online games with anti-cheat don't like any program that moves the mouse. Please check a game's rules first, and if you're unsure, use CrackShot in single-player games.",
                "Q: Pen tablets, touch screens, remote desktop, controllers?",
                "These aren't changed: only an ordinary mouse or touchpad."),
            new HelpTopic("support", "Getting help, and privacy",
                "Questions, problems or ideas? Email support@able-ware.com. Say which game, what you expected and what happened. You can also open an issue at github.com/jadekitten/CrackShot.",
                "CrackShot doesn't read your screen, connect to the internet or collect anything. Its settings are kept in %AppData%\\CrackShot\\settings.json.",
                "CrackShot is free and open source under the GNU GPL, version 3 or later, and comes with no warranty. If it helps you, you can say thanks on Ko-fi, but you never have to."),
        };
    }
}
