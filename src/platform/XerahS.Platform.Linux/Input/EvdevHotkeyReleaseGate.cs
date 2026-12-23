#region License Information (GPL v3)

/*
    XerahS - The Avalonia UI implementation of ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using System.Collections.Generic;
using System.Threading;
using XerahS.Platform.Abstractions;

namespace XerahS.Platform.Linux.Input;

/// <summary>
/// Defers firing a matched evdev hotkey until its pressed keys (the trigger key and any
/// currently held modifiers) are released, bounded by a timeout (default 1 s). Because evdev
/// listens passively without grabbing the keyboard, waiting for key-up lets the focused
/// application receive the release events before a capture overlay steals keyboard focus (#324).
/// </summary>
internal sealed class EvdevHotkeyReleaseGate : IDisposable
{
    public const int DefaultReleaseTimeoutMs = 1000;

    private sealed class PendingTrigger
    {
        public PendingTrigger(HotkeyInfo hotkey, HashSet<ushort> remainingKeys)
        {
            Hotkey = hotkey;
            RemainingKeys = remainingKeys;
        }

        public HotkeyInfo Hotkey { get; }
        public HashSet<ushort> RemainingKeys { get; }
        public Timer? Timer { get; set; }
    }

    private readonly Action<HotkeyInfo> _dispatch;
    private readonly int _releaseTimeoutMs;
    private readonly List<PendingTrigger> _pending = new();
    private readonly Lock _lock = new();
    private bool _disposed;

    public EvdevHotkeyReleaseGate(Action<HotkeyInfo> dispatch, int releaseTimeoutMs = DefaultReleaseTimeoutMs)
    {
        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _releaseTimeoutMs = Math.Max(1, releaseTimeoutMs);
    }

    public int PendingCount
    {
        get
        {
            lock (_lock)
            {
                return _pending.Count;
            }
        }
    }

    public void Schedule(HotkeyInfo hotkey, ushort triggerKeyCode, IReadOnlyCollection<ushort> pressedModifierCodes)
    {
        var remaining = new HashSet<ushort> { triggerKeyCode };
        foreach (ushort code in pressedModifierCodes)
        {
            remaining.Add(code);
        }

        var entry = new PendingTrigger(hotkey, remaining);
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            entry.Timer = new Timer(OnTimeout, entry, _releaseTimeoutMs, Timeout.Infinite);
            _pending.Add(entry);
        }
    }

    public void OnKeyUp(ushort keyCode)
    {
        List<PendingTrigger>? ready = null;

        lock (_lock)
        {
            if (_disposed || _pending.Count == 0)
            {
                return;
            }

            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                PendingTrigger entry = _pending[i];
                entry.RemainingKeys.Remove(keyCode);
                if (entry.RemainingKeys.Count == 0)
                {
                    _pending.RemoveAt(i);
                    entry.Timer?.Dispose();
                    entry.Timer = null;
                    ready ??= new List<PendingTrigger>();
                    ready.Add(entry);
                }
            }
        }

        if (ready == null)
        {
            return;
        }

        // Preserve FIFO order if multiple triggers completed on the same key-up.
        for (int i = ready.Count - 1; i >= 0; i--)
        {
            _dispatch(ready[i].Hotkey);
        }
    }

    public void Clear()
    {
        List<PendingTrigger> toDispose;
        lock (_lock)
        {
            if (_pending.Count == 0)
            {
                return;
            }

            toDispose = new List<PendingTrigger>(_pending);
            _pending.Clear();
        }

        foreach (PendingTrigger entry in toDispose)
        {
            entry.Timer?.Dispose();
            entry.Timer = null;
        }
    }

    private void OnTimeout(object? state)
    {
        if (state is not PendingTrigger entry)
        {
            return;
        }

        bool shouldDispatch;
        lock (_lock)
        {
            shouldDispatch = !_disposed && _pending.Remove(entry);
            entry.Timer?.Dispose();
            entry.Timer = null;
        }

        if (shouldDispatch)
        {
            _dispatch(entry.Hotkey);
        }
    }

    public void Dispose()
    {
        List<PendingTrigger> toDispose;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            toDispose = new List<PendingTrigger>(_pending);
            _pending.Clear();
        }

        foreach (PendingTrigger entry in toDispose)
        {
            entry.Timer?.Dispose();
            entry.Timer = null;
        }
    }
}
