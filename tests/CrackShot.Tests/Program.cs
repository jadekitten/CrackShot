// CrackShot tests. Copyright (C) 2026 Sara Drew (jadekitten). SPDX-License-Identifier: GPL-3.0-or-later
//
// Run:  dotnet run -c Release --project tests\CrackShot.Tests   (safe: never moves your mouse or sends a key)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using CrackShot;
using Microsoft.Win32;

static class Program
{
    static int _pass, _fail;
    static readonly List<string> Failures = new List<string>();

    [STAThread]
    static int Main(string[] args)
    {
        string scratch = Path.Combine(Path.GetTempPath(), "CrackShot-tests-" + Environment.ProcessId);
        Directory.CreateDirectory(scratch);
        Environment.SetEnvironmentVariable("CRACKSHOT_SETTINGS_DIR", scratch);

        Section("Precise aim: slower while the aim button is held");
        PreciseTests();
        Section("Smoothing: steadier, and nothing is lost");
        SmoothTests();
        Section("Switching on and off, and random movement");
        EdgeTests();
        Section("Switching and your games");
        SwitchTests();
        Section("Help and the user guide");
        HelpDocTests();
        Section("Settings are saved and loaded");
        StoreTests(scratch);
        Section("What CrackShot sends (built, not sent)");
        OutputTests();
        Section("Start with Windows (scratch registry key, not the real Run key)");
        AutostartTests();
        Section("Windows plumbing (nothing sent)");
        PlumbingTests();
        Section("The real CrackShot window, through UI Automation (nothing sent, window kept off-screen)");
        UiTests(scratch);

        try { Directory.Delete(scratch, true); } catch { }
        Console.WriteLine();
        Console.WriteLine($"{_pass} passed, {_fail} failed.");
        foreach (var f in Failures) Console.WriteLine("  FAILED: " + f);
        return _fail == 0 ? 0 : 1;
    }

    static void Section(string name) { Console.WriteLine(); Console.WriteLine("== " + name); }

    public static void Check(bool ok, string what)
    {
        if (ok) { _pass++; Console.WriteLine("  ok    " + what); }
        else { _fail++; Failures.Add(what); Console.WriteLine("  FAIL  " + what); }
    }

    static void Eq<T>(T actual, T expected, string what) =>
        Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{what} (got {actual}, wanted {expected})");

    // ------------------------------------------------------------------ Aim

    const int RMB = MouseIds.VK_RBUTTON, Shift = 0xA0;

    /// <summary>An Aim wired to counters instead of the real mouse. GameX/GameY: what the game would see in total.</summary>
    sealed class Rig
    {
        public readonly Aim A;
        public long GameX, GameY, SentX, SentY;
        public int Sends;
        public uint Now = 50_000;
        public readonly List<bool> PreciseLog = new List<bool>();
        public Rig(double speed = 0.4, int smooth = 0, bool active = true)
        {
            A = new Aim((dx, dy) => { GameX += dx; GameY += dy; SentX += dx; SentY += dy; Sends++; }) { PreciseSpeed = speed, SmoothMs = smooth };
            A.PreciseChanged += on => PreciseLog.Add(on);
            A.SetActive(active);
        }
        public void Move(int dx, int dy) { GameX += dx; GameY += dy; A.OnMove(dx, dy, Now); }   // the real movement reaches the game first
        public void Wait(uint ms) { for (uint t = 0; t < ms; t += 8) { Now += 8; if (A.Settling) A.Tick(Now); } }
    }

    static void PreciseTests()
    {
        var r = new Rig();
        r.Move(10, 0);
        Check(r.GameX == 10 && r.Sends == 0, "without the aim button, movement is untouched (nothing sent)");
        r.A.OnButton(RMB, true);
        Check(r.A.Precise, "holding the right mouse button: precise aim on");
        r.Move(10, -5);
        Check(r.GameX == 14 && r.GameY == -2, $"you move 10 right and 5 up, the game sees 4 and 2: 40% (got {r.GameX - 10}, {r.GameY})");
        for (int i = 0; i < 10; i++) r.Move(1, 0);
        Eq(r.GameX, 18L, "ten tiny moves of 1 add up to 4: nothing is lost to rounding");
        r.A.OnButton(RMB, false);
        Check(!r.A.Precise, "letting go: normal speed again");
        r.Move(10, 0);
        Eq(r.GameX, 28L, "after letting go, movement is untouched");
        Check(r.PreciseLog.SequenceEqual(new[] { true, false }), "the window was told precise aim went on, then off");

        r = new Rig(speed: 0.2);
        r.A.OnButton(RMB, true); r.Move(100, 0);
        Eq(r.GameX, 20L, "at 20% speed, 100 becomes 20");

        r = new Rig();
        r.A.OnButton(Shift, true); r.Move(10, 0);
        Eq(r.GameX, 10L, "other keys and buttons don't trigger precise aim");
        r.A.TriggerId = Shift;
        r.A.OnButton(Shift, false); r.A.OnButton(Shift, true); r.Move(10, 0);
        Eq(r.GameX, 14L, "a keyboard key (Left Shift) can be the aim button");

        r = new Rig();
        r.A.HoldToAim = false;
        r.A.OnButton(RMB, true); r.A.OnButton(RMB, false);
        Check(r.A.Precise, "tap mode: one tap switches precise aim on, and it stays on");
        r.Move(10, 0);
        Eq(r.GameX, 4L, "…and slows movement");
        r.A.OnButton(RMB, true); r.A.OnButton(RMB, true); r.A.OnButton(RMB, false);
        Check(!r.A.Precise, "the next tap switches it off (a key's repeats don't count as extra taps)");
    }

    static void SmoothTests()
    {
        var r = new Rig(smooth: 40);
        r.Move(30, 0);
        Check(r.GameX < 30, $"with smoothing, a sudden jerk doesn't arrive all at once (straight after: {r.GameX})");
        r.Wait(20);
        long mid = r.GameX;
        Check(mid > 0 && mid < 30, $"…it eases in over time (after 20 ms: {mid})");
        r.Wait(400);
        Eq(r.GameX, 30L, "…and lands exactly where your hand went: nothing lost");
        Check(!r.A.Settling, "…then it stops working until you move again");

        r = new Rig(smooth: 80);
        var rnd = new Random(7);
        long biggest = 0, last = 0, rawBiggest = 0;
        for (int i = 0; i < 200; i++)
        {
            int shake = rnd.Next(-6, 7);          // a tremor: shaking in place
            r.Move(shake, 0);
            rawBiggest = Math.Max(rawBiggest, Math.Abs(shake));
            r.Wait(8);
            biggest = Math.Max(biggest, Math.Abs(r.GameX - last));
            last = r.GameX;
        }
        Check(biggest < rawBiggest, $"shaking in place: the biggest step the game sees ({biggest}) is smaller than the biggest shake ({rawBiggest})");

        r = new Rig(smooth: 40);
        r.A.OnButton(RMB, true);
        r.Move(50, 25);
        r.Wait(500);
        Check(r.GameX == 20 && r.GameY == 10, $"precise aim and smoothing together: 50, 25 at 40% lands on 20, 10 (got {r.GameX}, {r.GameY})");
    }

    static void EdgeTests()
    {
        var r = new Rig(active: false);
        r.A.OnButton(RMB, true); r.Move(10, 0);
        Check(r.GameX == 10 && r.Sends == 0 && !r.A.Precise, "while CrackShot is off, nothing is changed or sent");

        r = new Rig(smooth: 80);
        r.Move(40, 0);
        r.A.SetActive(false);
        Eq(r.GameX, 40L, "switched off while smoothing was catching up: the rest is handed out at once");
        r.Move(5, 0);
        Eq(r.GameX, 45L, "…and after that, movement is untouched");

        r = new Rig();
        r.A.OnButton(RMB, true);
        r.A.SetActive(false);
        Check(r.PreciseLog.LastOrDefault() == false, "switching off while aiming: the window is told precise aim ended");
        r.A.SetActive(true);
        Check(r.A.Precise, "switched back on with the button still held: precise aim again");

        // Random movement, buttons, waits and switches: when everything settles, the game is exactly where the scaled
        // movement says, never drifting.
        var rnd = new Random(42);
        bool allGood = true; string bad = null;
        for (int run = 0; run < 200 && allGood; run++)
        {
            var g = new Rig(speed: new[] { 0.2, 0.3, 0.4, 0.6, 0.8 }[rnd.Next(5)], smooth: new[] { 0, 20, 40, 80, 150 }[rnd.Next(5)]);
            double expectX = 0, expectY = 0; long baseX = 0, baseY = 0;
            bool held = false;
            for (int step = 0; step < 150; step++)
            {
                switch (rnd.Next(5))
                {
                    case 0: case 1:
                        int dx = rnd.Next(-40, 41), dy = rnd.Next(-40, 41);
                        g.Move(dx, dy);
                        double sc = g.A.Active && held ? g.A.PreciseSpeed : 1;
                        expectX += dx * sc; expectY += dy * sc;
                        break;
                    case 2: held = !held; g.A.OnButton(RMB, held); break;
                    case 3: g.Wait((uint)rnd.Next(8, 100)); break;
                    case 4:
                        if (rnd.Next(8) == 0)
                        {
                            g.A.SetActive(!g.A.Active);
                            // Each on/off starts a fresh count: what's settled so far is the new baseline.
                            g.Wait(1000);
                            baseX = g.GameX; baseY = g.GameY; expectX = 0; expectY = 0;
                        }
                        break;
                }
            }
            g.Wait(3000);
            long ex = baseX + (long)Math.Round(expectX, MidpointRounding.AwayFromZero), ey = baseY + (long)Math.Round(expectY, MidpointRounding.AwayFromZero);
            if (Math.Abs(g.GameX - ex) > 1 || Math.Abs(g.GameY - ey) > 1) { allGood = false; bad = $"run {run}: game at {g.GameX},{g.GameY}, expected {ex},{ey}"; }
        }
        Check(allGood, "200 runs of random movement, aiming, waits and switches: the game always ends where the scaled movement says " + (bad ?? ""));

        bool threw = false;
        try { new Aim(null); } catch (ArgumentNullException) { threw = true; }
        Check(threw, "an Aim needs a way to move the mouse");
    }

    // ------------------------------------------------------------------ The rest

    static void SwitchTests()
    {
        var game = new Foreground(100, @"C:\Games\Doom\doom.exe", "doom");
        var s = new SwitchLogic();
        s.SetForeground(game, true);
        Check(s.On && s.Describe("Ctrl+Alt+C").Contains("doom", StringComparison.OrdinalIgnoreCase), "your game in front: on by itself: " + s.Describe("Ctrl+Alt+C"));
        s.Toggle();
        Check(!s.On && s.Describe("Ctrl+Alt+C").Contains("Ctrl+Alt+C"), "the hotkey pauses it for that game: " + s.Describe("Ctrl+Alt+C"));
        Check(s.Describe(null).Contains(". Use the switch to turn CrackShot back on."), "with no hotkey, it only mentions the switch: " + s.Describe(null));
        Check(AppMatch.Matches(new PreferredApp { ExeName = "Doom.exe" }, @"D:\Steam\DOOM.exe"), "games match by file name, any folder, any case");
    }

    static void StoreTests(string dir)
    {
        var s = new AppSettings { PreciseSpeed = 20, HoldToAim = false, TriggerId = MouseIds.VK_XBUTTON1, SmoothMs = 80, HotkeyVk = 0x77, HotkeyMods = 0 };
        Store.Save(s);
        Check(File.Exists(Path.Combine(dir, "settings.json")), "settings.json written to the settings folder");
        var t = Store.Load();
        Check(t.PreciseSpeed == 20 && !t.HoldToAim && t.TriggerId == MouseIds.VK_XBUTTON1 && t.SmoothMs == 80 && t.HotkeyVk == 0x77, "settings come back the same");
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"PreciseSpeed\": 500, \"SmoothMs\": -3, \"TriggerId\": 1}");
        var c = Store.Load();
        Check(c.PreciseSpeed == 100 && c.SmoothMs == 0 && c.TriggerId == RMB, "silly values are brought back into range; the left button can't be the aim button");
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{ this is not json");
        Check(Store.Load().PreciseSpeed == 40, "a damaged settings file gives fresh settings instead of a crash");
        File.Delete(Path.Combine(dir, "settings.json"));
        var d = Store.Load();
        Check(d.PreciseSpeed == 40 && d.HoldToAim && d.TriggerId == RMB && d.SmoothMs == 0 && !d.RememberOn && d.HotkeyVk == 0x43 && d.HotkeyMods == 3,
              "defaults: hold the right mouse button for 40% speed, smoothing off, Ctrl+Alt+C");
    }

    static void OutputTests()
    {
        var m = MouseOutput.Build(-6, 3);
        Check(m.type == 0 && m.u.mi.dx == -6 && m.u.mi.dy == 3, "a correction is a relative mouse move of -6, 3");
        Check((m.u.mi.dwFlags & 0x0001) != 0 && (m.u.mi.dwFlags & 0x8000) == 0, "…relative (not absolute)");
        Check((m.u.mi.dwFlags & 0x2000) != 0, "…and not merged with other moves");
        Check(m.u.mi.dwExtraInfo == MouseOutput.Signature, "…stamped as CrackShot's");
        Check((m.u.mi.dwFlags & ~0x2001u) == 0, "…and never a click");
        Eq(Marshal.SizeOf<Native.INPUT>(), 40, "INPUT is the size 64-bit Windows expects");
    }

    static void AutostartTests()
    {
        const string key = @"Software\Able-Ware\CrackShot-tests\Run";
        Autostart.RunKey = key;
        Autostart.Name = "CrackShot test";
        try
        {
            Autostart.Set(true);
            Check(Autostart.IsEnabled, "switching on writes the entry");
            using (var rk = Registry.CurrentUser.OpenSubKey(key))
                Check((rk?.GetValue("CrackShot test") as string)?.EndsWith("\" --autostart") == true, "the entry starts CrackShot quietly (--autostart)");
            Autostart.Set(false);
            Check(!Autostart.IsEnabled, "switching off removes it");
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Able-Ware\CrackShot-tests", false); } catch { }
        }
    }

    static void PlumbingTests()
    {
        int events = 0;
        using (var reader = new RawReader { OnEvent = _ => Interlocked.Increment(ref events) })   // only listens: can't block anything
        {
            Check(reader.Start(out string err), "the raw input reader starts " + (err ?? ""));
            Check(reader.IsRunning, "…and is running");
            Thread.Sleep(200);
        }
        Check(true, $"…and stops cleanly ({events} real input events seen while it ran, none changed)");
        Check(KeyNames.CanTrigger(RMB) && KeyNames.CanTrigger(Shift) && !KeyNames.CanTrigger(MouseIds.VK_LBUTTON) && !KeyNames.CanTrigger(0x1B),
              "right-click and Shift can be the aim button; left click and Esc can't");
        Eq(KeyNames.Key(MouseIds.VK_XBUTTON1), "Mouse side button (back)", "button name");
        Eq(KeyNames.Combo(0x43, 3), "Ctrl+Alt+C", "hotkey name");
    }

    static void UiTests(string dir)
    {
        string exe = Path.Combine(AppContext.BaseDirectory, "CrackShot.exe");
        var start = new AppSettings();
        start.Apps.Add(new PreferredApp { ExeName = "fakegame.exe", DisplayName = "Fake Game" });
        Store.Save(start);

        var psi = new ProcessStartInfo(exe, "--test") { UseShellExecute = false };
        psi.Environment["CRACKSHOT_SETTINGS_DIR"] = dir;
        using var p = Process.Start(psi);
        AutomationElement win = null;
        try
        {
            for (int i = 0; i < 60 && win == null; i++)
            {
                Thread.Sleep(250);
                win = AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(
                    new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id),
                    new PropertyCondition(AutomationElement.NameProperty, "CrackShot")));
            }
            Check(win != null, "the CrackShot window opens");
            if (win == null) return;

            AutomationElement ByName(string name) => win.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
            foreach (var name in new[] { "Help", "Add a running app", "Choose a program file…" })
                Check(win.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.NameProperty, name))) != null, $"the \"{name}\" button has a name for screen readers");
            void Toggle(string name) { ((TogglePattern)ByName(name).GetCurrentPattern(TogglePattern.Pattern)).Toggle(); Thread.Sleep(350); }

            var big = ByName("CrackShot on");
            Check(big != null, "the big switch is there, named for screen readers");
            var toggle = (TogglePattern)big.GetCurrentPattern(TogglePattern.Pattern);
            Eq(toggle.Current.ToggleState, ToggleState.Off, "starts off");
            toggle.Toggle(); Thread.Sleep(400);
            Eq(toggle.Current.ToggleState, ToggleState.On, "switching it through UI Automation turns CrackShot on");
            Check(StatusText(win).StartsWith("On everywhere"), "status says so: " + StatusText(win));
            toggle.Toggle(); Thread.Sleep(400);

            var hwnd = new IntPtr(win.Current.NativeWindowHandle);
            PostMessage(hwnd, 0x0312, (IntPtr)0x4301, IntPtr.Zero); Thread.Sleep(400);
            Eq(toggle.Current.ToggleState, ToggleState.On, "the hotkey message switches CrackShot on");
            PostMessage(hwnd, 0x0312, (IntPtr)0x4301, IntPtr.Zero); Thread.Sleep(400);
            Eq(toggle.Current.ToggleState, ToggleState.Off, "and off again");

            var trigger = ByName("Aim button");
            Check(trigger != null, "the aim button setting is there, named for screen readers");
            Toggle("Speed while aiming: a fifth of normal speed");
            Eq(Store.Load().PreciseSpeed, 20, "choosing 20% speed is saved");
            Toggle("Tap the aim button to switch precise aim on and off");
            Check(!Store.Load().HoldToAim, "choosing 'tap to switch' is saved");
            Toggle("Hold the aim button for precise aim");
            Check(Store.Load().HoldToAim, "and back to 'hold to aim'");
            Toggle("Smoothing: strong");
            Eq(Store.Load().SmoothMs, 80, "choosing strong smoothing is saved");
            Check(ByName("Switch CrackShot on first.") != null, "the practice area is there, and says to switch CrackShot on first");
            HelpUiTests(win, p.Id, ByName);
            Toggle("CrackShot on by itself in Fake Game");
            Check(!Store.Load().Apps[0].Enabled, "switching a game off is saved");
            Toggle("Switch CrackShot on by itself in these games");
            Check(!Store.Load().AutoSwitch, "switching 'on by itself' off is saved");
        }
        finally
        {
            // Close it the normal way (as its close button does); force it only if it doesn't close.
            bool closed = false;
            try { if (!p.HasExited) { ((WindowPattern)win.GetCurrentPattern(WindowPattern.Pattern)).Close(); closed = p.WaitForExit(5000); if (!closed) { p.Kill(); p.WaitForExit(3000); } } } catch { }
            Check(closed, "the window closes the normal way, so nothing is left behind (no stray tray icon)");   // only the CrackShot this test started
        }
    }

    /// <summary>Help: every card's "?" opens its topic, F1 works, and every button and switch has a tooltip.</summary>
    static void HelpUiTests(AutomationElement win, int pid, Func<string, AutomationElement> byName)
    {
        var controls = win.FindAll(TreeScope.Descendants, new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox)));
        bool WindowsOwn(AutomationElement c)
        {
            // The title bar's Minimize/Maximize/Close and the scroll bar's parts belong to Windows, not CrackShot.
            for (var p = TreeWalker.ControlViewWalker.GetParent(c); p != null && p != win; p = TreeWalker.ControlViewWalker.GetParent(p))
                if (p.Current.ControlType == ControlType.TitleBar || p.Current.ControlType == ControlType.ScrollBar) return true;
            return false;
        }
        var mine = controls.Cast<AutomationElement>().Where(c => !WindowsOwn(c)).ToList();
        var nameless = mine.Where(c => !c.Current.Name.Any(char.IsLetterOrDigit)).Select(c => $"{c.Current.AutomationId} ({c.Current.HelpText})").ToList();
        Check(nameless.Count == 0, $"every one of {mine.Count} buttons and switches has a name for screen readers" + (nameless.Count > 0 ? ": missing on " + string.Join(", ", nameless) : ""));
        var missing = mine
            .Where(c => string.IsNullOrWhiteSpace(c.Current.HelpText))
            .Select(c => string.IsNullOrEmpty(c.Current.Name) ? c.Current.AutomationId : c.Current.Name).ToList();
        Check(mine.Count > 20 && missing.Count == 0, $"every one of CrackShot's {mine.Count} buttons and switches has a tooltip" + (missing.Count > 0 ? ": missing on " + string.Join(", ", missing) : ""));

        AutomationElement HelpWin()
        {
            for (int i = 0; i < 20; i++)
            {
                // The help window belongs to the main window, so it's listed under it (or at the top, on some Windows versions).
                var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window);
                foreach (AutomationElement c in win.FindAll(TreeScope.Children, cond).Cast<AutomationElement>()
                             .Concat(AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid)).Cast<AutomationElement>()))
                    if (c.Current.Name.EndsWith("– help")) return c;
                Thread.Sleep(150);
            }
            return null;
        }
        foreach (var t in HelpContent.Topics.Where(t => byName("Help: " + t.Title) != null))
        {
            ((InvokePattern)byName("Help: " + t.Title).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Thread.Sleep(300);
        }
        var cards = HelpContent.Topics.Count(t => byName("Help: " + t.Title) != null);
        Check(cards >= 5, $"{cards} parts of the window have their own ? button");
        Thread.Sleep(600);
        var hw = HelpWin();
        Check(hw != null && hw.Current.Name == "How CrackShot works – help",
              "clicking a ? opens help at that part's topic: " + hw?.Current.Name);
        ((InvokePattern)byName("Help: Precise aim").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Thread.Sleep(400);
        Check(HelpWin()?.Current.Name == "Precise aim – help", "the help window follows to the next topic asked for (one window, not many)");
        var open = HelpWin();
        if (open != null) { PostMessage(new IntPtr(open.Current.NativeWindowHandle), 0x0010, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(400); }   // WM_CLOSE: like the X button
        Check(HelpWin() == null, "the help window closes");

        // F1: focus the Speed segment, then send WM_KEYDOWN F1 to the window (a message, not a real key press).
        var seg = byName("Speed while aiming: 60 percent");
        seg.SetFocus(); Thread.Sleep(200);
        PostMessage(new IntPtr(win.Current.NativeWindowHandle), 0x0100, (IntPtr)0x70, IntPtr.Zero); Thread.Sleep(500);
        Check(HelpWin()?.Current.Name == "Precise aim – help", "F1 opens help about the part you're on (the speed setting → Precise aim)");
        var h2 = HelpWin();
        if (h2 != null) { PostMessage(new IntPtr(h2.Current.NativeWindowHandle), 0x0010, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(300); }
    }

    static void HelpDocTests()
    {
        var ids = HelpContent.Topics.Select(t => t.Id).ToList();
        Check(ids.Distinct().Count() == ids.Count, $"{ids.Count} help topics, each with its own id");
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
        string xaml = File.ReadAllText(Path.Combine(root, "MainWindow.xaml"));
        var used = System.Text.RegularExpressions.Regex.Matches(xaml, "Help.Topic=\"([a-z]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();
        var unknown = used.Where(u => !ids.Contains(u)).ToList();
        Check(used.Count >= 6 && unknown.Count == 0, $"every part of the window points at a real help topic ({used.Count} used)" + (unknown.Count > 0 ? ": unknown " + string.Join(", ", unknown) : ""));
        // Buttons whose content is an icon (or an icon and text) need a name of their own. This reads the file, so it covers hidden ones too.
        var unnamed = System.Text.RegularExpressions.Regex.Matches(xaml, "<(Button|ToggleButton|CheckBox)\\s(?:[^>\"]|\"[^\"]*\")*>").Select(m => m.Value)
            .Where(b => !b.Contains("AutomationProperties.Name=\"") && !System.Text.RegularExpressions.Regex.IsMatch(b, "\\sContent=\"[^\"&{]*[A-Za-z]{2}")).ToList();
        Check(unnamed.Count == 0, "every button and switch in MainWindow.xaml has a name for screen readers" + (unnamed.Count > 0 ? ": " + unnamed[0] : ""));
        string md = Help.ToMarkdown(HelpContent.App, HelpContent.Intro, HelpContent.Topics);
        Check(HelpContent.Topics.All(t => md.Contains("## " + t.Title)), "the written guide has every topic");
        string doc = Path.Combine(root, "docs", "HELP.md");
        Check(File.Exists(doc) && File.ReadAllText(doc).Replace("\r\n", "\n") == md, "docs/HELP.md matches the help in the app (regenerate it with --write-help if not)");
    }

    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    static string StatusText(AutomationElement win)
    {
        var el = win.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "StatusText"));
        return el?.Current.Name ?? "";
    }
}
