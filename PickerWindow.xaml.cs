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
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CrackShot
{
    public sealed class RunningApp
    {
        public string Path { get; init; }
        public string Name { get; init; }
        public string Detail { get; init; }
        public ImageSource Icon => IconHelper.ForExe(Path);
    }

    /// <summary>"Add a running app": lists the apps that have a window open, one row per program.</summary>
    public partial class PickerWindow : Window
    {
        public string ChosenPath { get; private set; }

        public PickerWindow()
        {
            InitializeComponent();
            Loaded += (_, __) => Refresh();
        }

        async void Refresh()
        {
            Loading.Visibility = Visibility.Visible;
            List.ItemsSource = null;
            var apps = await Task.Run(() => Processes.WithWindows()
                .Select(p => new RunningApp
                {
                    Path = p.Path,
                    Name = AppMatch.Friendly(p.Path, p.Title),
                    Detail = $"{System.IO.Path.GetFileName(p.Path)} · {p.Title}"
                })
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
            List.ItemsSource = apps;
            Loading.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Loading.Text = "No other apps have a window open.";
            if (apps.Count > 0) { List.SelectedIndex = 0; List.Focus(); }
        }

        void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();
        void List_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => AddButton.IsEnabled = List.SelectedItem != null;
        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e) { if (List.SelectedItem != null) Add_Click(sender, e); }

        void Add_Click(object sender, RoutedEventArgs e)
        {
            if (!(List.SelectedItem is RunningApp a)) return;
            ChosenPath = a.Path;
            DialogResult = true;
        }
    }
}
