/*
 * This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
 * Copyright (C) 2026-2027 Steven Jenkins De Haro.
 *
 * OpenWave P2P Radio is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * OpenWave P2P Radio is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.
 */

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenWave.Desktop.Services;

namespace OpenWave.Desktop.Views.Shell;

public partial class MainWindow
{
    Task<bool> IDesktopSessionHost.ConfirmIdentityRegenerationAsync()
        => ShowConfirmationAsync("Confirm station identity regeneration",
            "Regenerate station identity?",
            "This permanently replaces the station ID and signing key. " +
                "Previously shared invitation links will no longer identify this station.",
            "Regenerate identity", "This cannot be undone.",
            new SolidColorBrush(Color.Parse("#A93947")));

    Task<bool> IDesktopSessionHost.ConfirmFavoriteRemovalAsync(string stationName)
        => ShowConfirmationAsync("Confirm favorite removal", "Remove favorite?",
            $"Remove ‘{stationName}’ from your saved stations? Its saved invitation and connection hints will be removed.",
            "Remove favorite", primaryCancel: true);

    private async Task<bool> ShowConfirmationAsync(string title, string heading,
        string message, string confirmText, string? warning = null, IBrush? confirmBackground = null,
        bool primaryCancel = false)
    {
        var cancel = new Button
        {
            Content = "Cancel",
            MinWidth = 100,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            IsDefault = true,
            IsCancel = true
        };

        if (primaryCancel)
        {
            cancel.Classes.Add("primary");
        }

        var confirm = new Button
        {
            Content = confirmText,
            MinWidth = 175,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        if (confirmBackground is not null)
        {
            confirm.Background = confirmBackground;
            confirm.Foreground = Brushes.White;
        }

        var details = new StackPanel
        {
            Spacing = 12,
            Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap } }
        };

        if (warning is not null)
        {
            details.Children.Add(new TextBlock { Text = warning, FontWeight = FontWeight.SemiBold });
        }

        var dialog = new Window
        {
            Title = title,
            Width = 470,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = this.Background,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = heading,
                        FontSize = 18,
                        FontWeight = FontWeight.SemiBold
                    },
                    // Match the main window's panel cards while keeping the title and actions outside.
                    new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#141E32")),
                        CornerRadius = new CornerRadius(18),
                        Padding = new Thickness(22),
                        Child = details
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 10,
                        Children = { cancel, confirm }
                    }
                }
            }
        };

        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);

        return await dialog.ShowDialog<bool>(this);
    }

    async Task<LinkAction> IDesktopSessionHost.AskWhereToPlayAsync(bool canUseCurrent)
    {
        var current = new Button
        {
            Content = "Play in current instance",
            MinWidth = 160,
            IsEnabled = canUseCurrent,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        var another = new Button
        {
            Content = "Play in new instance",
            MinWidth = 160,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };

        another.Classes.Add("primary");

        var cancel = new Button
        {
            Content = "Cancel",
            MinWidth = 90,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        var dialog = new Window
        {
            Title = "OpenWave P2P Radio invitation",
            Width = 545,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Background,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Where would you like to listen?",
                        FontSize = 18,
                        FontWeight = FontWeight.SemiBold
                    },
                    new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#141E32")),
                        CornerRadius = new CornerRadius(18),
                        Padding = new Thickness(18),
                        Child = new TextBlock
                        {
                            Text = canUseCurrent
                                ? "Using this instance will stop its current Tuner playback, if any. " +
                                  "You can keep it playing by opening a new instance instead."
                                : "This instance is broadcasting or changing sessions. " +
                                  "Open a new instance to listen without interrupting it.",
                            TextWrapping = TextWrapping.Wrap
                        }
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 9,
                        Children = { cancel, current, another }
                    }
                }
            }
        };

        cancel.Click += (_, _) => dialog.Close(LinkAction.Cancel);
        current.Click += (_, _) => dialog.Close(LinkAction.Current);
        another.Click += (_, _) => dialog.Close(LinkAction.New);

        return await dialog.ShowDialog<LinkAction>(this);
    }
}
