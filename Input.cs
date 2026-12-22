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
using System.Runtime.InteropServices;
using System.Threading;

namespace CrackShot
{
    /// <summary>The only thing CrackShot ever sends: a small relative mouse move that corrects yours.</summary>
    public static class MouseOutput
    {
        /// <summary>Stamped on everything CrackShot sends ("CRAK").</summary>
        public static readonly IntPtr Signature = (IntPtr)0x4352414B;
        const uint MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_MOVE_NOCOALESCE = 0x2000;

        internal static Native.INPUT Build(int dx, int dy)
        {
            var input = new Native.INPUT { type = 0 };   // INPUT_MOUSE
            input.u.mi = new Native.MOUSEINPUT { dx = dx, dy = dy, dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_MOVE_NOCOALESCE, dwExtraInfo = Signature };
            return input;
        }

        public static void Move(int dx, int dy)
        {
            Native.SendInput(1, new[] { Build(dx, dy) }, Marshal.SizeOf<Native.INPUT>());
        }
    }

    /// <summary>One thing the raw input reader saw. Kind: 0 move, 1 button or key.</summary>
    public readonly struct RawEvent
    {
        public readonly int Kind, Dx, Dy, Id; public readonly bool Down;
        public RawEvent(int kind, int dx, int dy, int id, bool down) { Kind = kind; Dx = dx; Dy = dy; Id = id; Down = down; }
        public static RawEvent Move(int dx, int dy) => new RawEvent(0, dx, dy, 0, false);
        public static RawEvent Button(int id, bool down) => new RawEvent(1, 0, 0, id, down);
    }

    /// <summary>
    /// Reads the mouse and keyboard with Windows' Raw Input, on its own thread with a hidden message-only window.
    /// Raw Input only listens: it can't block anything, so CrackShot can never make your mouse or keys stop working.
    /// It sees real movement before the pointer's speed and acceleration are applied, the same numbers games read.
    /// Input sent by programs (including CrackShot's own corrections) has no device, and is ignored.
    /// </summary>
    public sealed class RawReader : IDisposable
    {
        const int WM_INPUT = 0x00FF, WM_TIMER = 0x0113, WM_CLOSE = 0x0010, WM_USER_TICKCHECK = 0x0401;
        const uint RID_INPUT = 0x10000003, RIM_TYPEMOUSE = 0, RIM_TYPEKEYBOARD = 1, RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x1;
        static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public uint cbSize, style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }
        delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr hRaw, uint command, IntPtr data, ref uint size, uint headerSize);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr hwnd, UIntPtr id);

        readonly WndProc _proc;
        Thread _thread;
        IntPtr _hwnd;
        IntPtr _buffer = Marshal.AllocHGlobal(256);
        bool _timerOn;

        public RawReader() { _proc = Proc; }

        /// <summary>Called on the reader's thread for every real move, button and key.</summary>
        public Action<RawEvent> OnEvent { get; set; }
        /// <summary>Called on the reader's thread every 8 ms while it returns true (for smoothing).</summary>
        public Func<bool> Tick { get; set; }

        public bool IsRunning => _hwnd != IntPtr.Zero;

        public bool Start(out string error)
        {
            error = null;
            if (_thread != null) return IsRunning;
            int lastError = 0;
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                var wc = new WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = _proc,
                    hInstance = Native.GetModuleHandle(null), lpszClassName = "CrackShotRawInput" + Environment.ProcessId + "_" + GetHashCode()
                };
                RegisterClassEx(ref wc);
                _hwnd = CreateWindowEx(0, wc.lpszClassName, "CrackShot raw input", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
                if (_hwnd != IntPtr.Zero)
                {
                    var devices = new[]
                    {
                        new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = RIDEV_INPUTSINK, Target = _hwnd },   // mouse
                        new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_INPUTSINK, Target = _hwnd },   // keyboard
                    };
                    if (!RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
                    {
                        lastError = Marshal.GetLastWin32Error();
                        DestroyWindow(_hwnd);
                        _hwnd = IntPtr.Zero;
                    }
                }
                else lastError = Marshal.GetLastWin32Error();
                ready.Set();
                if (_hwnd != IntPtr.Zero)
                    while (Native.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                _hwnd = IntPtr.Zero;
            }) { IsBackground = true, Name = "CrackShot raw input", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
            ready.Wait(5000);
            if (!IsRunning)
            {
                error = $"Windows wouldn't let CrackShot read the mouse (error {lastError}).";
                Dispose();
                return false;
            }
            return true;
        }

        /// <summary>Asks the reader to check whether smoothing needs its timer (safe from any thread).</summary>
        public void Nudge() { if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, WM_USER_TICKCHECK, IntPtr.Zero, IntPtr.Zero); }

        public void Dispose()
        {
            if (_thread != null)
            {
                if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                _thread.Join(2000);
                _thread = null;
            }
            if (_buffer != IntPtr.Zero) { Marshal.FreeHGlobal(_buffer); _buffer = IntPtr.Zero; }
        }

        void CheckTimer()
        {
            bool want = false;
            try { want = Tick != null && Tick(); } catch { }
            if (want && !_timerOn) { SetTimer(_hwnd, (UIntPtr)1, 8, IntPtr.Zero); _timerOn = true; }
            else if (!want && _timerOn) { KillTimer(_hwnd, (UIntPtr)1); _timerOn = false; }
        }

        IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
        {
            switch (msg)
            {
                case WM_INPUT:
                    try { Read(l); } catch { }   // never let a bad packet stop the reader
                    CheckTimer();
                    break;                       // (DefWindowProc must still see WM_INPUT, to clean up)
                case WM_TIMER:
                case WM_USER_TICKCHECK:
                    CheckTimer();
                    return IntPtr.Zero;
                case WM_CLOSE:
                    var remove = new[]
                    {
                        new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = RIDEV_REMOVE },
                        new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_REMOVE },
                    };
                    RegisterRawInputDevices(remove, 2, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
                    if (_timerOn) KillTimer(hwnd, (UIntPtr)1);
                    DestroyWindow(hwnd);
                    Native.PostThreadMessage(Native.GetCurrentThreadId(), Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                    return IntPtr.Zero;
            }
            return DefWindowProc(hwnd, msg, w, l);
        }

        void Read(IntPtr hRaw)
        {
            int header = IntPtr.Size == 8 ? 24 : 16;
            uint size = 256;
            if (GetRawInputData(hRaw, RID_INPUT, _buffer, ref size, (uint)header) == unchecked((uint)-1)) return;
            uint type = (uint)Marshal.ReadInt32(_buffer, 0);
            IntPtr device = Marshal.ReadIntPtr(_buffer, 8);
            if (device == IntPtr.Zero) return;           // sent by a program (maybe CrackShot itself): leave it alone
            var on = OnEvent;
            if (on == null) return;
            if (type == RIM_TYPEMOUSE)
            {
                ushort flags = (ushort)Marshal.ReadInt16(_buffer, header + 0);
                ushort buttons = (ushort)Marshal.ReadInt16(_buffer, header + 4);
                int dx = Marshal.ReadInt32(_buffer, header + 12), dy = Marshal.ReadInt32(_buffer, header + 16);
                if ((flags & 0x01) == 0 && (dx != 0 || dy != 0)) on(RawEvent.Move(dx, dy));   // relative moves only (not pens or remote desktop)
                void B(ushort down, ushort up, int id)
                {
                    if ((buttons & down) != 0) on(RawEvent.Button(id, true));
                    if ((buttons & up) != 0) on(RawEvent.Button(id, false));
                }
                B(0x0001, 0x0002, 0x01); B(0x0004, 0x0008, 0x02); B(0x0010, 0x0020, 0x04); B(0x0040, 0x0080, 0x05); B(0x0100, 0x0200, 0x06);
            }
            else if (type == RIM_TYPEKEYBOARD)
            {
                ushort make = (ushort)Marshal.ReadInt16(_buffer, header + 0);
                ushort kflags = (ushort)Marshal.ReadInt16(_buffer, header + 2);
                int vk = (ushort)Marshal.ReadInt16(_buffer, header + 6);
                if (vk == 0 || vk == 0xFF) return;
                bool e0 = (kflags & 0x02) != 0;
                vk = vk switch
                {
                    0x10 => make == 0x36 ? 0xA1 : 0xA0,   // Shift → left or right
                    0x11 => e0 ? 0xA3 : 0xA2,             // Ctrl
                    0x12 => e0 ? 0xA5 : 0xA4,             // Alt
                    _ => vk
                };
                on(RawEvent.Button(vk, (kflags & 0x01) == 0));
            }
        }
    }
}
