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

using Avalonia.Controls.Notifications;
using Avalonia.Threading;

namespace OpenWave.Desktop.Views.Shell;

public partial class MainWindow
{
    private WindowNotificationManager? _notificationManager;

    private void InitializeNotifications()
    {
        _notificationManager = new WindowNotificationManager(this)
        {
            Position = NotificationPosition.TopRight,
            // Preferences and port-conflict warnings can coincide during startup.
            // Keep both visible without one replacing the other.
            MaxItems = 2
        };
    }

    private void ShowNotification(string title, string message, NotificationType type)
        => Dispatcher.UIThread.Post(() =>
        {
            // Opened runs after attachment. Defer until the notification adorner is ready.
            if (!_coordinator.IsClosing)
            {
                _notificationManager?.Show(new Notification(title, message, type, TimeSpan.FromSeconds(8)));
            }
        }, DispatcherPriority.Background);
}
