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

using OpenWave.Media.Files;

namespace OpenWave.Media.Playback;

/// <summary>
/// Coalesced filesystem notifications, with polling limited to uncertain volumes and failed watchers.
/// </summary>
internal sealed class FolderPlaybackSource : IAsyncDisposable
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);
    private readonly string _folder;
    private readonly Action<string>? _diagnostic;
    private readonly SemaphoreSlim _dirty = new(0, 1);
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly CancellationTokenSource _stop;
    private readonly Task _worker;
    private FileSystemWatcher? _watcher;
    private FileSystemWatcher? _parentWatcher;
    private readonly TaskCompletionSource _initial = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _watcherFailed;
    private FolderSnapshot _snapshot = new([]);
    private bool _polling;
    private bool _unavailable;

    internal FolderPlaybackSource(string folder, Action<string>? diagnostic, CancellationToken ct)
    {
        _folder = folder;
        _diagnostic = diagnostic;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _worker = Task.Run(() => MonitorAsync(_stop.Token), CancellationToken.None);
    }

    internal FolderSnapshot Snapshot => Volatile.Read(ref _snapshot);
    internal Task InitialScan => _initial.Task;
    internal void RequestRefresh() => Signal(_dirty);
    internal Task CheckHealthAsync() => _worker.IsCompleted ? _worker : Task.CompletedTask;

    internal async Task WaitForChangeAsync(FolderSnapshot previous, CancellationToken ct)
    {
        while (ReferenceEquals(previous, Snapshot))
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var notification = _changed.WaitAsync(wait.Token);

            if (await Task.WhenAny(notification, _worker) == _worker)
            {
                await wait.CancelAsync();
                await _worker;
                ct.ThrowIfCancellationRequested();

                throw new IOException("Audio folder monitoring stopped unexpectedly.");
            }

            await notification;
        }
    }

    private static void Signal(SemaphoreSlim signal)
    {
        try
        {
            signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // A pending notification already fills the semaphore.
        }
        catch (ObjectDisposedException)
        {
            // Late OS notification during disposal.
        }
    }

    private void OnChange(object sender, FileSystemEventArgs e) => Signal(_dirty);
    private void OnRename(object sender, RenamedEventArgs e) => Signal(_dirty);
    private void OnError(object sender, ErrorEventArgs e)
    {
        Interlocked.Exchange(ref _watcherFailed, 1);
        Signal(_dirty);
    }

    private void OnFolderChanged(object sender, FileSystemEventArgs e)
    {
        Interlocked.Exchange(ref _watcherFailed, 1);
        Signal(_dirty);
    }

    private bool EnsureWatcher()
    {
        var failed = Interlocked.Exchange(ref _watcherFailed, 0) != 0;

        if (_watcher is not null && !failed)
        {
            return true;
        }

        _watcher?.Dispose();
        _parentWatcher?.Dispose();
        _watcher = null;
        _parentWatcher = null;

        try
        {
            var watcher = new FileSystemWatcher(_folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                    NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime
            };

            _watcher = watcher;
            watcher.Created += OnChange;
            watcher.Deleted += OnChange;
            watcher.Changed += OnChange;
            watcher.Renamed += OnRename;
            watcher.Error += OnError;
            watcher.EnableRaisingEvents = true;

            var parent = Directory.GetParent(_folder);

            if (parent is not null)
            {
                _parentWatcher = new FileSystemWatcher(parent.FullName, Path.GetFileName(_folder))
                {
                    NotifyFilter = NotifyFilters.DirectoryName
                };
                _parentWatcher.Created += OnFolderChanged;
                _parentWatcher.Deleted += OnFolderChanged;
                _parentWatcher.Renamed += OnFolderChanged;
                _parentWatcher.Error += OnError;
                _parentWatcher.EnableRaisingEvents = true;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            _watcher?.Dispose();
            _parentWatcher?.Dispose();
            _watcher = null;
            _parentWatcher = null;

            return false;
        }
    }

    private async Task MonitorAsync(CancellationToken ct)
    {
        try
        {
            // Watch before enumeration so changes during the initial scan are not lost.
            // Watch the folder name in its parent as well, so deletion/recreation
            // triggers recovery even if the old directory handle stops delivering events.
            while (true)
            {
                ct.ThrowIfCancellationRequested();

                var watched = EnsureWatcher();
                var files = ReadFiles();

                SetPolling(!watched || files is null || !FolderNotificationPolicy.IsKnownLocal(_folder));
                PublishFiles(files);
                _initial.TrySetResult();
                await WaitForNotificationAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected cancellation when the folder monitor stops.
        }
        catch (Exception ex)
        {
            _initial.TrySetException(ex);

            throw;
        }
        finally
        {
            _initial.TrySetCanceled(ct);
            _watcher?.Dispose();
            _parentWatcher?.Dispose();
        }
    }

    private void PublishFiles(FolderTrack[]? files)
    {
        if (_unavailable != (files is null))
        {
            _unavailable = files is null;
            _diagnostic?.Invoke(_unavailable ? "Audio folder temporarily unavailable." : "Audio folder available again.");
        }

        var next = files ?? [];
        var previous = Snapshot.Files;

        if (next.SequenceEqual(previous))
        {
            return;
        }

        if (next.Length != previous.Length || !next.Select(file => file.Track.Path).SequenceEqual(previous.Select(file => file.Track.Path)))
        {
            _diagnostic?.Invoke($"Playlist updated — {next.Length} track(s) available.");
        }

        Volatile.Write(ref _snapshot, new FolderSnapshot(next));
        Signal(_changed);
    }

    private async Task WaitForNotificationAsync(CancellationToken ct)
    {
        // On known local volumes use notifications only. Uncertain volumes are
        // audited even when a watcher opens successfully but silently drops events.
        if (_polling)
        {
            await _dirty.WaitAsync(PollInterval, ct);
        }
        else
        {
            await _dirty.WaitAsync(ct);
        }

        await Task.Delay(Debounce, ct);

        while (await _dirty.WaitAsync(0, ct))
        {
            // Drain pending notifications after the debounce interval.
        }
    }

    private FolderTrack[]? ReadFiles()
    {
        try
        {
            return FolderTrack.Scan(_folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Interlocked.Exchange(ref _watcherFailed, 1);

            return null;
        }
    }

    private void SetPolling(bool polling)
    {
        if (_polling == polling)
        {
            return;
        }

        _polling = polling;
        _diagnostic?.Invoke(polling ? "Audio folder monitoring: bounded polling fallback."
            : "Audio folder monitoring: filesystem notifications restored.");
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();

        try
        {
            await _worker;
        }
        finally
        {
            _stop.Dispose();
            _dirty.Dispose();
            _changed.Dispose();
        }
    }
}

internal sealed record FolderSnapshot(FolderTrack[] Files);

/// <summary>
/// A file version, used to quarantine failed files until they actually change.
/// </summary>
internal sealed record FolderTrack(RecastTrack Track, long Length, DateTime LastWriteUtc, DateTime CreationUtc)
{
    internal static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static FolderTrack? Read(RecastTrack track)
    {
        try
        {
            var info = new FileInfo(track.Path);

            return info.Exists ? new FolderTrack(track, info.Length, info.LastWriteTimeUtc, info.CreationTimeUtc) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static FolderTrack[] Scan(string folder)
    {
        var paths = Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
            .Where(AudioInputFormats.IsSupportedInput)
            .Where(path => !Path.GetFileName(path).StartsWith('.'))
            .Take(RecastPlaylist.MaximumTracks + 1).ToArray();

        if (paths.Length > RecastPlaylist.MaximumTracks)
        {
            throw new InvalidDataException($"A playlist cannot exceed {RecastPlaylist.MaximumTracks} tracks.");
        }

        return paths.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => path, StringComparer.Ordinal)
            .Select(path => Read(new RecastTrack(path))).OfType<FolderTrack>().ToArray();
    }
}
