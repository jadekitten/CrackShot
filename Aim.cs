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

namespace CrackShot
{
    /// <summary>
    /// The heart of CrackShot. It has no Windows calls of its own (the raw input reader feeds it, and it moves the
    /// mouse through the callback it's given), so it can be tested without touching the real mouse.
    ///
    /// CrackShot never blocks your mouse. Your real movement still happens; straight after each one, CrackShot adds
    /// a small move of its own that corrects it. Games and the pointer see the two together:
    /// • Precise aim: while the trigger is held (or switched on), your movement is scaled down, for example to 40%.
    ///   You move 10, CrackShot adds -6, the game sees 4.
    /// • Smoothing: the total the game sees follows your movement a little behind, like a camera on a steady rig,
    ///   so tremor jitter is averaged out. Nothing is lost: once you stop, it catches up exactly.
    ///
    /// The maths keeps two running totals per axis: Target (your movement, scaled) and Sent (what the game has seen:
    /// your real movement plus every correction). Output follows Target with exponential smoothing, and each
    /// correction is whatever whole number of counts brings Sent to Output.
    ///
    /// Thread rules: OnMove, Tick and the trigger calls all come from the raw input thread. Settings may come from
    /// the window's thread; a lock keeps the state safe, and nothing is sent while holding it.
    /// </summary>
    public sealed class Aim
    {
        readonly object _lock = new object();
        readonly Action<int, int> _move;
        double _targetX, _targetY, _outX, _outY;
        long _sentX, _sentY;
        uint _lastTime;
        bool _hasTime, _active, _triggerDown, _toggled;

        /// <param name="move">Sends a relative mouse move of its own (counts): dx, dy.</param>
        public Aim(Action<int, int> move)
        {
            _move = move ?? throw new ArgumentNullException(nameof(move));
        }

        /// <summary>Speed while aiming precisely, 0.1 to 1 (0.4 = 40%).</summary>
        public double PreciseSpeed { get; set; } = 0.4;
        /// <summary>Hold the trigger for precise aim (true), or tap it to switch precise aim on and off (false).</summary>
        public bool HoldToAim { get; set; } = true;
        /// <summary>How far behind the smoothed movement follows, in ms. 0 = no smoothing.</summary>
        public int SmoothMs { get; set; }
        /// <summary>The trigger: a virtual-key code, or a mouse button (2 right, 4 middle, 5 and 6 side). 0 = none.</summary>
        public int TriggerId { get; set; } = 2;

        /// <summary>Raised (outside the lock) when precise aim switches on or off. Comes from the raw input thread.</summary>
        public event Action<bool> PreciseChanged;

        public bool Active { get { lock (_lock) return _active; } }

        /// <summary>Precise aim is on right now (the trigger is held, or switched on).</summary>
        public bool Precise { get { lock (_lock) return _active && (HoldToAim ? _triggerDown : _toggled); } }

        /// <summary>Smoothing still has movement to hand out, so Tick should be called every few ms.</summary>
        public bool Settling
        {
            get
            {
                lock (_lock)
                    return _active && SmoothMs > 0 && (Math.Abs(_targetX - _sentX) >= 0.5 || Math.Abs(_targetY - _sentY) >= 0.5);
            }
        }

        /// <summary>
        /// Switches CrackShot on or off. Switching off hands out any movement smoothing was still holding, so the
        /// pointer ends up exactly where your hand put it (scaled), and forgets precise aim.
        /// </summary>
        public void SetActive(bool on)
        {
            int dx = 0, dy = 0;
            bool wasPrecise, isPrecise;
            lock (_lock)
            {
                wasPrecise = _active && (HoldToAim ? _triggerDown : _toggled);
                if (_active && !on)
                {
                    dx = (int)(Math.Round(_targetX) - _sentX);
                    dy = (int)(Math.Round(_targetY) - _sentY);
                }
                _active = on;
                Reset();
                if (!on) _toggled = false;
                isPrecise = _active && (HoldToAim ? _triggerDown : _toggled);
            }
            if (dx != 0 || dy != 0) _move(dx, dy);
            if (wasPrecise != isPrecise) RaisePrecise(isPrecise);
        }

        void Reset()
        {
            _targetX = _targetY = _outX = _outY = 0;
            _sentX = _sentY = 0;
            _hasTime = false;
        }

        /// <summary>A key or mouse button went down or up (from the raw input reader). Only the trigger matters.</summary>
        public void OnButton(int id, bool down)
        {
            bool wasPrecise, isPrecise;
            lock (_lock)
            {
                if (id == 0 || id != TriggerId) return;
                wasPrecise = _active && (HoldToAim ? _triggerDown : _toggled);
                if (down && !_triggerDown && !HoldToAim && _active) _toggled = !_toggled;   // a tap (not a repeat) flips it
                _triggerDown = down;
                isPrecise = _active && (HoldToAim ? _triggerDown : _toggled);
            }
            if (wasPrecise != isPrecise) RaisePrecise(isPrecise);
        }

        /// <summary>Your real mouse moved (raw counts). Sends the correction straight away.</summary>
        public void OnMove(int dx, int dy, uint time)
        {
            int cx, cy;
            lock (_lock)
            {
                if (!_active) return;
                double scale = (HoldToAim ? _triggerDown : _toggled) ? Math.Clamp(PreciseSpeed, 0.05, 1) : 1.0;
                Step(time);                                 // first catch up to now with what came before …
                _sentX += dx; _sentY += dy;                 // the game has seen your real movement already
                _targetX += dx * scale; _targetY += dy * scale;
                if (SmoothMs <= 0) { _outX = _targetX; _outY = _targetY; }   // … then this move: straight away, or smoothed by later ticks
                cx = Correction(ref _sentX, _outX); cy = Correction(ref _sentY, _outY);
            }
            if (cx != 0 || cy != 0) _move(cx, cy);
        }

        /// <summary>Time passes (every few ms while Settling): hands out more of the smoothed movement.</summary>
        public void Tick(uint time)
        {
            int cx, cy;
            lock (_lock)
            {
                if (!_active) return;
                Step(time);
                cx = Correction(ref _sentX, _outX); cy = Correction(ref _sentY, _outY);
            }
            if (cx != 0 || cy != 0) _move(cx, cy);
        }

        void Step(uint time)
        {
            if (SmoothMs <= 0) { _outX = _targetX; _outY = _targetY; _lastTime = time; _hasTime = true; return; }
            double dt = _hasTime ? unchecked(time - _lastTime) : 0;
            if (dt > 1000) dt = 1000;
            _lastTime = time; _hasTime = true;
            double k = 1 - Math.Exp(-dt / SmoothMs);
            _outX += (_targetX - _outX) * k;
            _outY += (_targetY - _outY) * k;
            // Close enough: land exactly, so nothing is ever left over.
            if (Math.Abs(_targetX - _outX) < 0.5) _outX = _targetX;
            if (Math.Abs(_targetY - _outY) < 0.5) _outY = _targetY;
        }

        static int Correction(ref long sent, double output)
        {
            long want = (long)Math.Round(output, MidpointRounding.AwayFromZero);
            int c = (int)Math.Clamp(want - sent, int.MinValue, int.MaxValue);
            sent += c;
            return c;
        }

        void RaisePrecise(bool on) { try { PreciseChanged?.Invoke(on); } catch { } }
    }
}
