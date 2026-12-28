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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrackShot
{
    /// <summary>
    /// Decides whether CrackShot is on. Two things can switch it on:
    /// • the big switch / hotkey ("on everywhere"), and
    /// • one of your apps being in front ("on by itself").
    /// Pressing the hotkey (or the switch) while an app of yours switched it on pauses it for that app, until you
    /// press it again or the app closes. No Windows calls here, so it can be tested on its own.
    /// </summary>
    public sealed class SwitchLogic
    {
        public bool ManualOn { get; private set; }
        public bool AutoEnabled { get; set; } = true;
        public Foreground Front { get; private set; } = Foreground.None;
        public bool FrontIsPreferred { get; private set; }
        /// <summary>The app the arrows are paused for (its process id), or 0.</summary>
        public int PausedPid { get; private set; }
        public string PausedName { get; private set; }

        bool AutoWants => AutoEnabled && FrontIsPreferred;
        bool PausedHere => PausedPid != 0 && PausedPid == Front.Pid;

        public bool On => ManualOn || (AutoWants && !PausedHere);

        public void SetForeground(Foreground front, bool preferred)
        {
            Front = front ?? Foreground.None;
            FrontIsPreferred = preferred;
        }

        /// <summary>Call when processes may have closed: a pause ends when its app closes.</summary>
        public void ForgetPauseIfClosed(Func<int, bool> isRunning)
        {
            if (PausedPid != 0 && !isRunning(PausedPid)) { PausedPid = 0; PausedName = null; }
        }

        public void Toggle()
        {
            if (On)
            {
                ManualOn = false;
                if (AutoWants) { PausedPid = Front.Pid; PausedName = Front.Name; }
            }
            else if (AutoWants && PausedHere)
            {
                PausedPid = 0; PausedName = null;
            }
            else
            {
                ManualOn = true;
            }
        }

        public void Set(bool on) { if (on != On) Toggle(); }

        /// <summary>A plain sentence for the status line.</summary>
        public string Describe(string hotkey)
        {
            string name = Front.Name;
            if (ManualOn) return "On everywhere: precise aim and smoothing work in every app.";
            if (On) return $"On by itself, because {name} is in front.";
            if (AutoWants && PausedHere) return $"Paused for {name}. {(hotkey == null ? "Use" : $"Press {hotkey} or")} the switch to turn CrackShot back on.";
            if (PausedPid != 0) return $"Off: the mouse works as normal. (Still paused for {PausedName} until it closes or you switch CrackShot on there.)";
            return AutoEnabled ? "Off: the mouse works as normal. CrackShot switches on by itself when one of your games is in front."
                               : "Off: the mouse works as normal.";
        }
    }

    /// <summary>The app in front: its process, program file and whether CrackShot may be unable to see its keys.</summary>
    public sealed class Foreground
    {
        public static readonly Foreground None = new Foreground(0, null, null);

        public int Pid { get; }
        public string ExePath { get; }
        public string Title { get; }
        /// <summary>The app runs with more rights than CrackShot (as administrator), so Windows hides its keys from CrackShot.</summary>
        public bool AboveUs { get; init; }

        public Foreground(int pid, string exePath, string title) { Pid = pid; ExePath = exePath; Title = title; }

        public string ExeName => ExePath == null ? null : Path.GetFileName(ExePath);
        public string Name => AppMatch.Friendly(ExePath, Title);
    }

    public static class AppMatch
    {
        /// <summary>Apps match by program file name (for example "celeste.exe"), so they still match if they're moved or updated.</summary>
        public static bool Matches(PreferredApp app, string exePath)
        {
            if (app == null || !app.Enabled || string.IsNullOrEmpty(exePath) || string.IsNullOrEmpty(app.ExeName)) return false;
            return string.Equals(app.ExeName, Path.GetFileName(exePath), StringComparison.OrdinalIgnoreCase);
        }

        public static PreferredApp Find(IEnumerable<PreferredApp> apps, string exePath) => apps?.FirstOrDefault(a => Matches(a, exePath));

        public static string Friendly(string exePath, string fallback = null)
        {
            if (string.IsNullOrEmpty(exePath)) return string.IsNullOrEmpty(fallback) ? "this app" : fallback;
            try
            {
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath);
                string d = info.FileDescription?.Trim();
                if (!string.IsNullOrEmpty(d) && d.Length <= 60) return d;
            }
            catch { }
            return Path.GetFileNameWithoutExtension(exePath);
        }
    }

    /// <summary>Asks Windows which app is in front, and which apps have windows open.</summary>
    internal static class Processes
    {
        public static Foreground Front()
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return Foreground.None;
            Native.GetWindowThreadProcessId(hwnd, out int pid);
            if (pid == 0) return Foreground.None;
            var sb = new StringBuilder(256);
            Native.GetWindowText(hwnd, sb, sb.Capacity);
            string path = ExePath(pid, out bool above);
            return new Foreground(pid, path, sb.ToString()) { AboveUs = above };
        }

        /// <summary>Program file of a process. <paramref name="aboveUs"/>: the process has more rights than CrackShot.</summary>
        public static string ExePath(int pid, out bool aboveUs)
        {
            aboveUs = false;
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) { aboveUs = !Environment.IsPrivilegedProcess; return null; }
            try
            {
                var sb = new StringBuilder(1024);
                uint size = (uint)sb.Capacity;
                string path = Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
                if (!Environment.IsPrivilegedProcess)
                {
                    // Reading the rights of an administrator's process is refused to a normal one: that refusal is the sign.
                    if (Native.OpenProcessToken(h, Native.TOKEN_QUERY, out IntPtr token))
                    {
                        if (Native.GetTokenInformation(token, 20 /* TokenElevation */, out int elevated, 4, out _)) aboveUs = elevated != 0;
                        Native.CloseHandle(token);
                    }
                    else aboveUs = true;
                }
                return path;
            }
            finally { Native.CloseHandle(h); }
        }

        public static bool IsRunning(int pid)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            try { return Native.GetExitCodeProcess(h, out uint code) && code == 259; /* STILL_ACTIVE */ }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>Apps with a visible main window, one entry per program file, for the "add a running app" list.</summary>
        public static List<(string Path, string Title)> WithWindows()
        {
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int me = Environment.ProcessId;
            Native.EnumWindows((hwnd, lp) =>
            {
                if (!Native.IsWindowVisible(hwnd) || Native.GetWindow(hwnd, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                if ((Native.GetWindowLong(hwnd, -20 /* GWL_EXSTYLE */) & 0x80 /* WS_EX_TOOLWINDOW */) != 0) return true;
                if (Native.DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, out int cloaked, 4) == 0 && cloaked != 0) return true;
                var sb = new StringBuilder(256);
                if (Native.GetWindowText(hwnd, sb, sb.Capacity) == 0) return true;
                Native.GetWindowThreadProcessId(hwnd, out int pid);
                if (pid == me) return true;
                string path = ExePath(pid, out _);
                if (path != null && !seen.ContainsKey(path)) seen[path] = sb.ToString();
                return true;
            }, IntPtr.Zero);
            return seen.Select(kv => (kv.Key, kv.Value)).ToList();
        }
    }

    /// <summary>Watches which app is in front: told at once by Windows, and checked twice a second in case a message is missed.</summary>
    internal sealed class ForegroundWatcher : IDisposable
    {
        readonly Native.WinEventProc _proc;
        readonly System.Windows.Threading.DispatcherTimer _timer;
        IntPtr _hook;
        IntPtr _lastHwnd;
        public event Action<Foreground> Changed;
        public Foreground Current { get; private set; } = Foreground.None;

        public ForegroundWatcher()
        {
            _proc = (h, ev, hwnd, o, c, t, time) => Check();
            _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _timer.Tick += (_, __) => Check();
        }

        public void Start()
        {
            _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            _timer.Start();
            Check(force: true);
        }

        public void Check(bool force = false)
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (!force && hwnd == _lastHwnd) return;
            _lastHwnd = hwnd;
            var f = Processes.Front();
            if (f.Pid == 0 && !force) return;   // nothing in front for a moment (while switching): keep the last app
            bool same = f.Pid == Current.Pid && f.ExePath == Current.ExePath;
            Current = f;
            if (!same || force) Changed?.Invoke(f);
        }

        public void Dispose()
        {
            _timer.Stop();
            if (_hook != IntPtr.Zero) Native.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
