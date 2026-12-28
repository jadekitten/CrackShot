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
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Threading;

namespace CrackShot
{
    /// <summary>A row in "Your apps".</summary>
    public sealed class AppItem
    {
        public PreferredApp Model { get; }
        public AppItem(PreferredApp m) { Model = m; }
        public string DisplayName => string.IsNullOrWhiteSpace(Model.DisplayName) ? Path.GetFileNameWithoutExtension(Model.ExeName) : Model.DisplayName;
        public string ExeName => Model.ExeName;
        public ImageSource Icon => IconHelper.ForExe(Model.Path);
        public bool Enabled { get => Model.Enabled; set => Model.Enabled = value; }
    }

    public partial class MainWindow : Window
    {
        const int HotkeyId = 0x4301;
        static AppSettings S => App.Settings;
        static readonly (int Value, string Label, string Name)[] SpeedChoices =
        {
            (20, "20%", "a fifth of normal speed"), (30, "30%", "30 percent"), (40, "40%", "40 percent"), (60, "60%", "60 percent"), (80, "80%", "80 percent"),
        };
        static readonly (int Value, string Label, string Name)[] SmoothChoices =
        {
            (0, "Off", "Off"), (20, "Light", "light"), (40, "Medium", "medium"), (80, "Strong", "strong"), (150, "Very strong", "very strong"),
        };

        readonly Aim _aim;
        readonly SwitchLogic _logic = new SwitchLogic();
        readonly ForegroundWatcher _watcher = new ForegroundWatcher();
        readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Queue<Ellipse> _dots = new Queue<Ellipse>();
        RawReader _reader;
        string _readerError;
        HwndSource _src;
        System.Windows.Forms.NotifyIcon _tray;
        System.Windows.Forms.ToolStripMenuItem _trayToggle;
        System.Drawing.Icon _iconOn, _iconOff;
        bool _on, _started, _capturingHotkey, _capturingTrigger, _showing, _shuttingDown;

        public MainWindow()
        {
            InitializeComponent();
            if (App.TestMode)
            {
                // Tests and screenshots: keep the window off the visible desktop, so it never gets in the user's way.
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = -20000; Top = 0;
            }
            _iconOn = IconHelper.MakeIcon(true, 32);
            _iconOff = IconHelper.MakeIcon(false, 32);
            Icon = IconHelper.ToImageSource(IconHelper.MakeIcon(true, 64));
            HeaderIcon.Source = Icon;
            AbleWareLogo.Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{(Theme.IsDark ? "able-ware-logo-dark-128.png" : "able-ware-logo-128.png")}"));

            _aim = new Aim(MouseOutput.Move);
            ApplySettings();
            _aim.PreciseChanged += on => Dispatcher.BeginInvoke(new Action(() =>
            {
                ShowPrecise();
                if (S.Sounds && !App.TestMode && !S.HoldToAim) Chime.Play(on);   // tap mode: a chime says which way it switched
            }));
            _logic.AutoEnabled = S.AutoSwitch;

            MakeSegments(SpeedPanel, SpeedChoices, "Speed while aiming: ", Speed_Checked,
                v => $"While aiming, the mouse moves at {v}% of its normal speed" + (v <= 30 ? ": very slow and exact" : v >= 80 ? ": only a little slower" : ""));
            MakeSegments(SmoothPanel, SmoothChoices, "Smoothing: ", Smooth_Checked, v => v switch
            {
                0 => "No smoothing: the pointer follows your hand exactly",
                20 => "Light smoothing: takes the edge off small shakes, still quick to react",
                40 => "Medium smoothing: steadier, a good start",
                80 => "Strong smoothing: very steady, reacts a little later",
                _ => "Very strong smoothing: steadiest, but feels floaty in fast games"
            });
            Help.AddCardButtons(this, HelpContent.Topics, OpenHelp);
            ShowSettings();
            RefreshApps();
            PreviewMouseDown += Window_PreviewMouseDown;
            TryPad.MouseMove += TryPad_MouseMove;

            if (!App.TestMode)
            {
                _reader = new RawReader { OnEvent = OnRaw, Tick = () => { _aim.Tick((uint)Environment.TickCount); return _aim.Settling; } };
                if (!_reader.Start(out _readerError)) _reader = null;
            }

            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int dark = Theme.IsDark ? 1 : 0;
                Native.DwmSetWindowAttribute(h, 20, ref dark, 4);
                _src = HwndSource.FromHwnd(h);
                _src.AddHook(WndProc);
                RegisterHotkey();
            };
            // The window may start hidden (with Windows): make its handle now so the hotkey works straight away.
            new WindowInteropHelper(this).EnsureHandle();

            MakeTray();
            _watcher.Changed += _ => Update();
            _watcher.Start();
            if (S.RememberOn && S.WasOn && !_logic.On) _logic.Toggle();
            if (App.ScreenshotPath != null && !_logic.On) _logic.Toggle();
            _timer.Tick += (_, __) => { _logic.ForgetPauseIfClosed(Processes.IsRunning); Update(); };
            _timer.Start();
            Update();
            ShowPrecise();
            _started = true;

            if (App.ScreenshotPath != null) Loaded += async (_, __) => await TakeScreenshot();
        }

        /// <summary>Called by the raw input reader (on its own thread) for every real move, button and key.</summary>
        void OnRaw(RawEvent ev)
        {
            if (ev.Kind == 0) _aim.OnMove(ev.Dx, ev.Dy, (uint)Environment.TickCount);
            else _aim.OnButton(ev.Id, ev.Down);
        }

        void ApplySettings()
        {
            _aim.PreciseSpeed = S.PreciseSpeed / 100.0;
            _aim.HoldToAim = S.HoldToAim;
            _aim.TriggerId = S.TriggerId;
            _aim.SmoothMs = S.SmoothMs;
            _reader?.Nudge();
        }

        void MakeSegments(Panel panel, (int Value, string Label, string Name)[] choices, string prefix, RoutedEventHandler onChecked, Func<int, string> tip)
        {
            foreach (var (ms, label, name) in choices)
            {
                var b = new ToggleButton { Content = label, Tag = ms, Style = (Style)FindResource("Segment"), ToolTip = tip(ms) };
                AutomationProperties.SetName(b, prefix + name);
                b.Checked += onChecked;
                b.Unchecked += Segment_Unchecked;
                panel.Children.Add(b);
            }
        }

        // ---------------- On / off ----------------

        string HotkeyText => KeyNames.Combo(S.HotkeyVk, S.HotkeyMods);
        /// <summary>The hotkey for a sentence that says to press it, or null if there is none.</summary>
        string HotkeyOrNull => S.HotkeyVk == 0 ? null : HotkeyText;

        /// <summary>The aim button's name for use in a sentence: "the right mouse button", "Left Shift".</summary>
        static string TriggerName => S.TriggerId switch
        {
            MouseIds.VK_RBUTTON => "the right mouse button",
            MouseIds.VK_MBUTTON => "the middle mouse button",
            MouseIds.VK_XBUTTON1 => "the back side button",
            MouseIds.VK_XBUTTON2 => "the forward side button",
            _ => KeyNames.Key(S.TriggerId)
        };

        /// <summary>Works out whether CrackShot should be on now, and shows it everywhere.</summary>
        void Update()
        {
            var front = _watcher.Current;
            bool isMe = front.Pid == Environment.ProcessId;
            _logic.SetForeground(front, !isMe && AppMatch.Find(S.Apps, front.ExePath) != null);
            bool on = _logic.On;

            _aim.SetActive(on && _reader != null);

            if (on != _on)
            {
                _on = on;
                if (_started) ShowPrecise();
                if (_started && S.Sounds && !App.TestMode && App.ScreenshotPath == null) Chime.Play(on);
            }

            _showing = true;
            BigSwitch.IsChecked = on;
            _showing = false;
            BigIcon.Source = IconHelper.ToImageSource(on ? _iconOn : _iconOff);
            BigTitle.Text = on ? "CrackShot is on" : "CrackShot is off";
            string what = !on ? "The mouse works as normal. "
                        : $"Hold {TriggerName} to aim precisely{(S.SmoothMs > 0 ? ", with smoothing" : "")}. ";
            if (on && !S.HoldToAim) what = $"Tap {TriggerName} to switch precise aim on and off{(S.SmoothMs > 0 ? ", with smoothing" : "")}. ";
            BigHint.Text = what + $"Click here{(S.HotkeyVk == 0 ? "" : $", or press {HotkeyText} in any app,")} to switch {(on ? "off" : "on")}.";
            AutomationProperties.SetHelpText(BigSwitch, BigHint.Text);

            string status = _reader == null && !App.TestMode
                ? "CrackShot can't read the mouse: " + (_readerError ?? "the raw input reader isn't running.") + " Please try restarting CrackShot."
                : _logic.Describe(HotkeyOrNull);
            if (StatusText.Text != status) StatusText.Text = status;
            StatusPill.Background = (Brush)FindResource(_reader == null && !App.TestMode ? "DangerSoft" : on ? "SuccessSoft" : "Surface2");

            // An app run as administrator hides its keys from a normal CrackShot.
            bool warn = front.AboveUs && !isMe && (_logic.FrontIsPreferred || on);
            AdminPill.Visibility = warn ? Visibility.Visible : Visibility.Collapsed;
            if (warn)
                AdminText.Text = $"{front.Name} is running as administrator, so Windows won't let CrackShot change its mouse movement. " +
                                 "Restart CrackShot as administrator to use it there.";

            if (_tray != null)
            {
                _tray.Icon = on ? _iconOn : _iconOff;
                _tray.Text = on ? "CrackShot: on" : "CrackShot: off";
                _trayToggle.Checked = on;
            }
        }

        /// <summary>Shows whether precise aim is on right now.</summary>
        void ShowPrecise()
        {
            bool p = _aim.Precise, on = _logic.On;
            string text = !on ? "" : p ? $"Precise aim: on ({S.PreciseSpeed}% speed)" : "Precise aim: off (normal speed)";
            if (PreciseText.Text != text) PreciseText.Text = text;
            PreciseText.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
            TryState.Text = !on ? "Switch CrackShot on first." : p ? $"Precise aim · {S.PreciseSpeed}% speed" : "Normal speed";
            TryPad.BorderBrush = (Brush)FindResource(p ? "Accent" : "Border");
        }

        void TryPad_MouseMove(object sender, MouseEventArgs e)
        {
            var pt = e.GetPosition(TryDots);
            var dot = new Ellipse { Width = 4, Height = 4, Fill = (Brush)FindResource(_aim.Precise ? "Accent" : "SubText") };
            Canvas.SetLeft(dot, pt.X - 2); Canvas.SetTop(dot, pt.Y - 2);
            TryDots.Children.Add(dot);
            _dots.Enqueue(dot);
            while (_dots.Count > 120) TryDots.Children.Remove(_dots.Dequeue());
        }

        public void ToggleOn()
        {
            _logic.Toggle();
            Update();
        }

        // Checked/Unchecked (not Click), so screen readers and other UI Automation tools can switch it too.
        void BigSwitch_Changed(object sender, RoutedEventArgs e)
        {
            if (_showing) return;
            _logic.Set(BigSwitch.IsChecked == true);
            Update();
        }

        /// <summary>Stops changing the mouse (on quitting, or after an error).</summary>
        public void ReleaseKeys() { try { _aim?.SetActive(false); } catch { } }

        // ---------------- Your apps ----------------

        void RefreshApps(PreferredApp select = null)
        {
            var items = S.Apps.OrderBy(a => a.DisplayName ?? a.ExeName, StringComparer.CurrentCultureIgnoreCase).Select(a => new AppItem(a)).ToList();
            AppList.ItemsSource = items;
            NoApps.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (select != null)
            {
                AppList.SelectedItem = items.FirstOrDefault(i => i.Model == select);
                if (AppList.SelectedItem != null) AppList.ScrollIntoView(AppList.SelectedItem);
            }
        }

        /// <summary>Adds an app by its program file. Returns false if it was already in the list.</summary>
        public bool AddApp(string exePath)
        {
            string exe = Path.GetFileName(exePath);
            var existing = S.Apps.FirstOrDefault(a => string.Equals(a.ExeName, exe, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Enabled = true;
                RefreshApps(existing);
                Save();
                Update();
                return false;
            }
            var app = new PreferredApp { ExeName = exe, Path = exePath, DisplayName = AppMatch.Friendly(exePath) };
            S.Apps.Add(app);
            Save();
            RefreshApps(app);
            Update();
            return true;
        }

        void AddRunning_Click(object sender, RoutedEventArgs e)
        {
            var picker = new PickerWindow { Owner = this };
            if (picker.ShowDialog() == true && picker.ChosenPath != null) AddApp(picker.ChosenPath);
        }

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose a game or app", Filter = "Programs (*.exe)|*.exe" };
            if (dlg.ShowDialog(this) == true) AddApp(dlg.FileName);
        }

        void RemoveApp_Click(object sender, RoutedEventArgs e)
        {
            if (!(((FrameworkElement)sender).DataContext is AppItem item)) return;
            S.Apps.Remove(item.Model);
            Save();
            RefreshApps();
            Update();
        }

        void AppEnabled_Changed(object sender, RoutedEventArgs e) { Save(); Update(); }

        void AutoSwitch_Changed(object sender, RoutedEventArgs e)
        {
            if (_showing) return;
            S.AutoSwitch = _logic.AutoEnabled = AutoSwitch.IsChecked == true;
            Save();
            Update();
        }

        // ---------------- Settings ----------------

        void ShowSettings()
        {
            _showing = true;
            HotkeyButton.Content = _capturingHotkey ? "Press the keys…" : HotkeyText;
            TriggerButton.Content = _capturingTrigger ? "Press a key or click a mouse button…" : KeyNames.Key(S.TriggerId);
            ModeHold.IsChecked = S.HoldToAim;
            ModeTap.IsChecked = !S.HoldToAim;
            foreach (ToggleButton b in SpeedPanel.Children) b.IsChecked = (int)b.Tag == S.PreciseSpeed;
            foreach (ToggleButton b in SmoothPanel.Children) b.IsChecked = (int)b.Tag == S.SmoothMs;
            TryHelp.Text = S.HoldToAim
                ? $"Switch CrackShot on, move the pointer over this area, then hold {TriggerName} while you move: the pointer slows down."
                : $"Switch CrackShot on, move the pointer over this area, then tap {TriggerName} and move: the pointer slows down until you tap it again.";
            SoundSwitch.IsChecked = S.Sounds;
            AutoSwitch.IsChecked = S.AutoSwitch;
            TraySwitch.IsChecked = S.CloseToTray;
            RememberSwitch.IsChecked = S.RememberOn;
            StartupSwitch.IsChecked = Autostart.IsEnabled;
            _showing = false;
        }

        void Changed()
        {
            ApplySettings();
            Save();
            ShowSettings();
            Update();
            ShowPrecise();
        }

        void Speed_Checked(object sender, RoutedEventArgs e) { if (_showing) return; S.PreciseSpeed = (int)((FrameworkElement)sender).Tag; Changed(); }
        void Smooth_Checked(object sender, RoutedEventArgs e) { if (_showing) return; S.SmoothMs = (int)((FrameworkElement)sender).Tag; Changed(); }
        void Mode_Checked(object sender, RoutedEventArgs e) { if (_showing) return; S.HoldToAim = (string)((FrameworkElement)sender).Tag == "hold"; Changed(); }

        /// <summary>Segments act like radio buttons: the chosen one can't be switched off directly.</summary>
        void Segment_Unchecked(object sender, RoutedEventArgs e) { if (!_showing) ShowSettings(); }

        // ---------------- The aim button ----------------

        void Trigger_Click(object sender, RoutedEventArgs e)
        {
            if (_capturingTrigger) { _capturingTrigger = false; TriggerNote.Text = "Cancelled."; ShowSettings(); return; }
            _capturingTrigger = true;
            TriggerNote.Text = "Esc cancels.";
            ShowSettings();
        }

        /// <summary>Sets the aim button. Returns false if it can't be used.</summary>
        public bool SetTrigger(int id)
        {
            _capturingTrigger = false;
            if (!KeyNames.CanTrigger(id))
            {
                TriggerNote.Text = id == MouseIds.VK_LBUTTON ? "The left mouse button can't be the aim button: it's for shooting and clicking. Use right, middle or a side button."
                                 : $"{KeyNames.Key(id)} can't be the aim button, sorry. Please pick another.";
                ShowSettings();
                return false;
            }
            S.TriggerId = id;
            TriggerNote.Text = "";
            Changed();
            return true;
        }

        void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_capturingTrigger) return;
            int id = e.ChangedButton switch
            {
                MouseButton.Right => MouseIds.VK_RBUTTON,
                MouseButton.Middle => MouseIds.VK_MBUTTON,
                MouseButton.XButton1 => MouseIds.VK_XBUTTON1,
                MouseButton.XButton2 => MouseIds.VK_XBUTTON2,
                _ => 0
            };
            if (id == 0) return;   // a left click: let it work (it may be the button again, to cancel)
            e.Handled = true;
            SetTrigger(id);
        }

        void Sound_Changed(object sender, RoutedEventArgs e) { if (_showing) return; S.Sounds = SoundSwitch.IsChecked == true; Save(); }

        void Hotkey_Click(object sender, RoutedEventArgs e)
        {
            _capturingHotkey = true;
            if (_src != null) Native.UnregisterHotKey(_src.Handle, HotkeyId);
            HotkeyNote.Text = "Press the keys you want. Backspace removes the hotkey, Esc cancels.";
            ShowSettings();
        }

        // ---------------- Help ----------------

        void OpenHelp(string topic) => HelpWindow.Open(this, HelpContent.App, HelpContent.Topics, topic, HelpContent.GuideUrl);
        void Help_Click(object sender, RoutedEventArgs e) => OpenHelp("start");

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F1 && !_capturingHotkey && !_capturingTrigger)
            {
                e.Handled = true;
                OpenHelp(Help.ForFocus(this) ?? "start");
                return;
            }
            if (_capturingTrigger)
            {
                e.Handled = true;
                if (key == Key.Escape) { _capturingTrigger = false; TriggerNote.Text = "Cancelled."; ShowSettings(); return; }
                SetTrigger(KeyInterop.VirtualKeyFromKey(key));
                return;
            }
            if (!_capturingHotkey) return;
            e.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            _capturingHotkey = false;
            if (key == Key.Escape) { HotkeyNote.Text = ""; RegisterHotkey(); ShowSettings(); return; }
            if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
            {
                S.HotkeyVk = 0; S.HotkeyMods = 0;
                Save(); RegisterHotkey(); ShowSettings(); Update(); return;
            }
            int vk = KeyInterop.VirtualKeyFromKey(key);
            int mods = 0;
            var m = Keyboard.Modifiers;
            if (m.HasFlag(ModifierKeys.Control)) mods |= (int)Native.MOD_CONTROL;
            if (m.HasFlag(ModifierKeys.Alt)) mods |= (int)Native.MOD_ALT;
            if (m.HasFlag(ModifierKeys.Shift)) mods |= (int)Native.MOD_SHIFT;
            if (m.HasFlag(ModifierKeys.Windows)) mods |= (int)Native.MOD_WIN;
            if (mods == 0 && !KeyNames.SafeAlone(vk))
            {
                HotkeyNote.Text = $"{KeyNames.Key(vk)} on its own would be taken from your games and typing. Add Ctrl or Alt, or use an F key, Pause, Insert or Scroll Lock.";
                RegisterHotkey(); ShowSettings(); return;
            }
            S.HotkeyVk = vk; S.HotkeyMods = mods;
            Save();
            RegisterHotkey();
            ShowSettings();
            Update();
        }

        void RegisterHotkey()
        {
            if (S.HotkeyVk == 0) { if (_src != null) Native.UnregisterHotKey(_src.Handle, HotkeyId); HotkeyNote.Text = "No hotkey. The switch at the top still works."; return; }
            if (_src == null || App.TestMode) { HotkeyNote.Text = App.TestMode && App.ScreenshotPath == null ? "(Test mode: hotkey not registered.)" : ""; return; }
            Native.UnregisterHotKey(_src.Handle, HotkeyId);
            HotkeyNote.Text = Native.RegisterHotKey(_src.Handle, HotkeyId, (uint)S.HotkeyMods | Native.MOD_NOREPEAT, (uint)S.HotkeyVk)
                ? "Works from inside your games."
                : "Another program already uses this shortcut. Please pick another.";
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && w.ToInt32() == HotkeyId)
            {
                ToggleOn();
                handled = true;
            }
            return IntPtr.Zero;
        }

        // ---------------- Start-up and closing ----------------

        void Startup_Changed(object sender, RoutedEventArgs e)
        {
            if (_showing) return;
            try { Autostart.Set(StartupSwitch.IsChecked == true); }
            catch (Exception ex) { MessageBox.Show(this, "Sorry, CrackShot couldn't change this: " + ex.Message, "CrackShot"); }
            ShowSettings();
        }

        void Tray_Changed(object sender, RoutedEventArgs e) { if (_showing) return; S.CloseToTray = TraySwitch.IsChecked == true; Save(); }
        void Remember_Changed(object sender, RoutedEventArgs e) { if (_showing) return; S.RememberOn = RememberSwitch.IsChecked == true; Save(); }

        void Admin_Click(object sender, RoutedEventArgs e)
        {
            if (App.RestartAsAdmin()) App.Quit();
            else StatusText.Text = "CrackShot is still running as before (Windows' question was answered No, or it couldn't ask).";
        }

        void Save() => Store.Save(S);

        void MakeTray()
        {
            // No tray icon in test or screenshot mode: a test run must never leave an icon behind.
            if (App.ScreenshotPath != null || App.TestMode) return;
            var menu = new System.Windows.Forms.ContextMenuStrip();
            _trayToggle = new System.Windows.Forms.ToolStripMenuItem("CrackShot on", null, (_, __) => ToggleOn());
            menu.Items.Add(_trayToggle);
            menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Open CrackShot", null, (_, __) => ShowFromTray()));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Quit CrackShot", null, (_, __) => App.Quit()));
            _tray = new System.Windows.Forms.NotifyIcon { Icon = _iconOff, Text = "CrackShot", ContextMenuStrip = menu, Visible = true };
            _tray.MouseClick += (_, ev) => { if (ev.Button == System.Windows.Forms.MouseButtons.Left) ShowFromTray(); };
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_shuttingDown && S.CloseToTray && _tray != null)
            {
                e.Cancel = true;
                Hide();
                if (!S.SeenTrayTip)
                {
                    S.SeenTrayTip = true;
                    Save();
                    _tray.ShowBalloonTip(6000, "CrackShot is still running",
                        "Your apps still switch it on. Click the CrackShot icon by the clock to open it, or right-click it to quit.",
                        System.Windows.Forms.ToolTipIcon.Info);
                }
                return;
            }
            base.OnClosing(e);
            if (!_shuttingDown)
            {
                Cleanup();
                Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
            }
        }

        /// <summary>Stops everything (hooks, hotkey, tray icon) and closes the window.</summary>
        public void Shutdown()
        {
            if (_shuttingDown) return;
            Cleanup();
            Close();
        }

        void Cleanup()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            S.WasOn = _logic.ManualOn;
            ReleaseKeys();
            _timer.Stop();
            _watcher.Dispose();
            _reader?.Dispose();
            if (_src != null) Native.UnregisterHotKey(_src.Handle, HotkeyId);
            RemoveTray();
            if (!App.TestMode) Save();
        }

        /// <summary>
        /// Takes the icon out of the tray. Windows leaves an icon behind (until the mouse passes over it) if the app
        /// that made it ends without doing this, so it's also called when Windows signs out or shuts down, and on a crash.
        /// </summary>
        public void RemoveTray()
        {
            var t = _tray;
            _tray = null;
            if (t == null) return;
            try { t.Visible = false; t.Dispose(); } catch { }
        }

        void Quit_Click(object sender, RoutedEventArgs e) => App.Quit();

        // ---------------- Screenshot for the README ----------------

        /// <summary>Renders this window (only: never the screen) to a PNG.</summary>
        async Task TakeScreenshot()
        {
            Height = Math.Min(1700, SystemParameters.VirtualScreenHeight * 2);
            await Task.Delay(800);
            var root = (FrameworkElement)Content;
            if (App.HelpShotTopic != null)
            {
                OpenHelp(App.HelpShotTopic);
                await Task.Delay(800);
                root = (FrameworkElement)HelpWindow.Current.Content;
            }
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var bmp = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle((Brush)FindResource("Bg"), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(App.ScreenshotPath)) enc.Save(f);
            App.Quit();
        }

        // ---------------- Footer ----------------

        void Website_Click(object sender, RoutedEventArgs e) => Links.Open(Links.Website);
        void Donate_Click(object sender, RoutedEventArgs e) => Links.Open(Links.Donate);

        void Licence_Click(object sender, RoutedEventArgs e)
        {
            string text;
            using (var s = typeof(MainWindow).Assembly.GetManifestResourceStream("CrackShot.LICENSE"))
            using (var r = new StreamReader(s)) text = r.ReadToEnd();
            var box = new TextBox
            {
                Text = "CrackShot © 2026 Sara Drew (jadekitten). Free software under the GNU GPL, version 3 or later.\n" +
                       "It comes with ABSOLUTELY NO WARRANTY.\n\n" + text,
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Style = (Style)FindResource("MonoBox"), Margin = new Thickness(12)
            };
            new Window
            {
                Title = "CrackShot licence", Owner = this, Width = 720, Height = 640, Content = box,
                Background = (Brush)FindResource("Bg"), WindowStartupLocation = WindowStartupLocation.CenterOwner
            }.ShowDialog();
        }
    }
}
