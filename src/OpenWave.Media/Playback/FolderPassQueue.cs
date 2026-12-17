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

namespace OpenWave.Media.Playback;

/// <summary>
/// One evolving pass. New files enter the pending suffix without replaying completed paths.
/// </summary>
internal sealed class FolderPassQueue
{
    private readonly HashSet<string> _started = new(FolderTrack.PathComparer);
    private readonly Dictionary<string, FolderTrack> _failed = new(FolderTrack.PathComparer);
    private readonly List<FolderTrack> _pending = [];
    private FolderSnapshot? _snapshot;
    private bool _shuffled;
    private int _attempted;

    internal int Position => _attempted;
    internal int Total => _attempted + _pending.Count;
    internal bool HasPlayable => _snapshot is { } snapshot && snapshot.Files.Any(CanPlay);

    internal void Reconcile(FolderSnapshot snapshot, bool shuffle)
    {
        if (!ReferenceEquals(snapshot, _snapshot))
        {
            _snapshot = snapshot;
            UpdateFiles(snapshot.Files, shuffle);
        }

        if (shuffle == _shuffled)
        {
            return;
        }

        _shuffled = shuffle;

        if (shuffle)
        {
            ShufflePending();
        }
        else
        {
            SortPending();
        }
    }

    private void UpdateFiles(FolderTrack[] files, bool shuffle)
    {
        var current = files.ToDictionary(file => file.Track.Path, FolderTrack.PathComparer);

        foreach (var path in _failed.Keys.ToArray())
        {
            if (!current.TryGetValue(path, out var file) || file != _failed[path])
            {
                _failed.Remove(path);
            }
        }

        _pending.RemoveAll(file => !current.ContainsKey(file.Track.Path) || !CanPlay(current[file.Track.Path]));

        for (var index = 0; index < _pending.Count; index++)
        {
            _pending[index] = current[_pending[index].Track.Path];
        }

        var queued = _pending.Select(file => file.Track.Path).ToHashSet(FolderTrack.PathComparer);

        foreach (var file in files)
        {
            if (!CanPlay(file) || _started.Contains(file.Track.Path) || !queued.Add(file.Track.Path))
            {
                continue;
            }

            if (shuffle)
            {
                _pending.Insert(Random.Shared.Next(_pending.Count + 1), file);
            }
            else
            {
                _pending.Add(file);
            }
        }

        if (!shuffle)
        {
            SortPending();
        }
    }

    private bool CanPlay(FolderTrack file)
        => !_failed.TryGetValue(file.Track.Path, out var failed) || failed != file;

    internal FolderTrack? Take()
    {
        if (_pending.Count == 0 || _attempted >= RecastPlaylist.MaximumTracks)
        {
            return null;
        }

        var next = _pending[0];

        _pending.RemoveAt(0);
        _started.Add(next.Track.Path);
        _attempted++;

        return next;
    }

    internal void Reject(FolderTrack file)
    {
        _failed[file.Track.Path] = file;
        _started.Remove(file.Track.Path); // A changed file may be tried again in this pass.
    }

    internal void NextPass()
    {
        _started.Clear();
        _pending.Clear();
        _attempted = 0;
        _snapshot = null;
    }

    private void ShufflePending()
    {
        for (var index = _pending.Count - 1; index > 0; index--)
        {
            var other = Random.Shared.Next(index + 1);

            (_pending[index], _pending[other]) = (_pending[other], _pending[index]);
        }
    }

    private void SortPending() => _pending.Sort((left, right) =>
    {
        var order = StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(left.Track.Path), Path.GetFileName(right.Track.Path));

        return order != 0 ? order : StringComparer.Ordinal.Compare(left.Track.Path, right.Track.Path);
    });
}
