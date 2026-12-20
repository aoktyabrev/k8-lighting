// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Diagnostics;

namespace K8Lighting.Core;

public enum EngineState { Searching, Connected, Paused, KeyboardTookOver, Error }

public sealed record EngineStatus(EngineState State, DeviceInfo? Device = null, string? Detail = null);

/// <summary>
/// Owns the keyboard on a background thread: finds and opens it, keeps it
/// showing the current <see cref="Scene"/>, plays flashes and reconnects after
/// an unplug. Events are raised on that thread.
/// </summary>
public sealed class LightingEngine : IDisposable
{
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ModeCheckInterval = TimeSpan.FromSeconds(2);
    private const int FrameMs = 16;

    private readonly IHidProvider _provider;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile Scene? _scene;
    private volatile bool _paused, _stopping;
    private EngineStatus _status = new(EngineState.Searching);

    public event Action<EngineStatus>? StatusChanged;

    /// <summary>The keyboard's own brightness keys changed the brightness.</summary>
    public event Action<byte>? BrightnessChangedOnKeyboard;

    public LightingEngine(IHidProvider provider, bool startPaused = false)
    {
        _provider = provider;
        _paused = startPaused;
        _thread = new Thread(Run) { IsBackground = true, Name = "K8 lighting" };
    }

    public EngineStatus Status => _status;

    public bool Paused => _paused;

    public void Start() => _thread.Start();

    public void Show(Scene scene)
    {
        _scene = scene;
        _wake.Set();
    }

    public void Pause()
    {
        _paused = true;
        _wake.Set();
    }

    public void Resume()
    {
        _paused = false;
        _wake.Set();
    }

    private void Report(EngineStatus status)
    {
        if (status == _status) return;
        _status = status;
        StatusChanged?.Invoke(status);
    }

    private void Run()
    {
        DeviceSession? session = null;
        bool restoreOnClose = true;
        long nextAttempt = 0, nextModeCheck = 0;
        try
        {
            while (!_stopping)
            {
                long now = Stopwatch.GetTimestamp();
                if (_paused)
                {
                    Close(ref session, restoreOnClose);
                    if (_status.State != EngineState.KeyboardTookOver) Report(new(EngineState.Paused));
                    _wake.WaitOne(1000);
                    restoreOnClose = true;
                    continue;
                }
                if (session is null)
                {
                    if (now < nextAttempt)
                    {
                        _wake.WaitOne(Ms(nextAttempt - now));
                        continue;
                    }
                    nextAttempt = now + Ticks(RetryInterval);
                    session = TryOpen();
                    if (session is null) continue;
                    nextModeCheck = now + Ticks(ModeCheckInterval);
                }
                Scene? scene = _scene;
                if (scene is null)
                {
                    _wake.WaitOne(1000);
                    continue;
                }
                try
                {
                    session.Show(scene.Render(now), scene.Brightness);
                    if (scene.Animating(now))
                    {
                        _wake.WaitOne(FrameMs);
                        continue;
                    }
                    if (now >= nextModeCheck)
                    {
                        nextModeCheck = now + Ticks(ModeCheckInterval);
                        ModeInfo mode = session.ReadMode();
                        if (mode.Mode != Protocol.DirectMode)
                        {
                            // A profile or effect was chosen on the keyboard: step aside.
                            session.Adopt(mode);
                            restoreOnClose = false;
                            _paused = true;
                            Report(new(EngineState.KeyboardTookOver, session.Info));
                            continue;
                        }
                        if (mode.Value != scene.Brightness) BrightnessChangedOnKeyboard?.Invoke(mode.Value);
                    }
                    _wake.WaitOne(1000);
                }
                catch (Exception e) when (e is IOException or ProtocolException or TimeoutException or UnauthorizedAccessException)
                {
                    Close(ref session, restore: false);
                    Report(new(EngineState.Error, null, e.Message));
                    nextAttempt = Stopwatch.GetTimestamp() + Ticks(RetryInterval);
                }
            }
        }
        finally
        {
            Close(ref session, restoreOnClose && !_paused);
        }
    }

    private DeviceSession? TryOpen()
    {
        HidCandidate? candidate;
        try
        {
            candidate = _provider.Enumerate().FirstOrDefault(DeviceSession.Matches);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Report(new(EngineState.Error, null, e.Message));
            return null;
        }
        if (candidate is null)
        {
            Report(new(EngineState.Searching));
            return null;
        }
        try
        {
            DeviceSession session = DeviceSession.Open(_provider, candidate);
            Report(new(EngineState.Connected, session.Info));
            return session;
        }
        catch (Exception e) when (e is IOException or ProtocolException or TimeoutException or UnauthorizedAccessException)
        {
            Report(new(EngineState.Error, null, e.Message));
            return null;
        }
    }

    private static void Close(ref DeviceSession? session, bool restore)
    {
        if (session is null) return;
        try
        {
            if (restore) session.Restore();
        }
        catch (Exception e) when (e is IOException or ProtocolException or TimeoutException or UnauthorizedAccessException)
        {
            // The keyboard is gone or busy; there is nothing to give back.
        }
        finally
        {
            session.Dispose();
            session = null;
        }
    }

    private static long Ticks(TimeSpan span) => (long)(span.TotalSeconds * Stopwatch.Frequency);

    private static int Ms(long ticks) => (int)Math.Clamp(ticks * 1000 / Stopwatch.Frequency, 1, 1000);

    public void Dispose()
    {
        _stopping = true;
        _wake.Set();
        if (!_thread.IsAlive || _thread.Join(TimeSpan.FromSeconds(3))) _wake.Dispose();
    }
}
