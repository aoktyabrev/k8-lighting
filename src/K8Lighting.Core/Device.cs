// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Text;

namespace K8Lighting.Core;

public sealed record HidCandidate(string Path, ushort VendorId, ushort ProductId, ushort UsagePage, ushort Usage);

/// <summary>One opened RAW HID interface.</summary>
public interface IHidChannel : IDisposable
{
    void Write(byte[] report);

    /// <summary>Reads one input report; returns false on timeout.</summary>
    bool Read(byte[] buffer, int timeoutMs);

    /// <summary>Drops input reports queued by the OS.</summary>
    void FlushInput();
}

public interface IHidProvider
{
    IReadOnlyList<HidCandidate> Enumerate();
    IHidChannel Open(string path);
}

public sealed record DeviceInfo(string Firmware, string Product, string Path);

/// <summary>
/// A session with one keyboard: checks it is the K8 this program knows,
/// remembers what it showed, switches to Direct mode, sends only changed keys
/// and gives the previous lighting back on close. Only volatile commands are
/// used; nothing is written to the keyboard's Flash.
/// </summary>
public sealed class DeviceSession : IDisposable
{
    public const ushort VendorId = 0x3434, ProductId = 0xFE0E, UsagePage = 0xFF60, Usage = 0x61;
    private const int ReplyTimeoutMs = 500;

    private readonly IHidChannel _channel;
    private readonly byte[] _buffer = new byte[Protocol.ReportSize];
    private Rgb[]? _sent;
    private byte _brightness;
    private ModeInfo _previous;
    private Rgb[] _previousColors = new Rgb[KeyMap.Count];

    public DeviceInfo Info { get; private set; } = null!;
    public ModeInfo Previous => _previous;

    private DeviceSession(IHidChannel channel) => _channel = channel;

    public static bool Matches(HidCandidate c) =>
        c.VendorId == VendorId && c.ProductId == ProductId && c.UsagePage == UsagePage && c.Usage == Usage;

    public static DeviceSession Open(IHidProvider provider, HidCandidate candidate)
    {
        IHidChannel channel = provider.Open(candidate.Path);
        var session = new DeviceSession(channel);
        try
        {
            session.Handshake(candidate.Path);
            return session;
        }
        catch
        {
            channel.Dispose();
            throw;
        }
    }

    private void Handshake(string path)
    {
        if (Query(Protocol.GetProtocolVersion)[1] != Protocol.Version)
            throw new ProtocolException("The keyboard does not speak OpenRGB protocol 0x0D.");
        byte[] info = Query(Protocol.GetDeviceInfo);
        if (info[1] != KeyMap.Count) throw new ProtocolException($"Expected {KeyMap.Count} LEDs, the keyboard reports {info[1]}.");
        string product = Text(info, 3, Protocol.PayloadSize / 2);
        string firmware = Text(Query(Protocol.GetQmkVersion), 1, Protocol.PayloadSize - 2);
        _previous = Protocol.ParseMode(Query(Protocol.GetModeInfo));
        for (int first = 0; first < KeyMap.Count; first += Protocol.LedsPerInfo)
        {
            int count = Math.Min(Protocol.LedsPerInfo, KeyMap.Count - first);
            foreach (LedInfo led in Protocol.ParseLeds(Query(Protocol.GetLedInfo, (byte)first, (byte)count), first, count))
            {
                Key key = KeyMap.Keys[led.Index];
                if (led.X != key.LedX || led.Y != key.LedY)
                    throw new ProtocolException($"LED {led.Index} is not where the K8 ANSI layout expects it.");
                _previousColors[led.Index] = led.Color;
            }
        }
        Info = new(firmware, product, path);
    }

    /// <summary>Shows <paramref name="frame"/>; sends the mode only when brightness changes.</summary>
    public void Show(Rgb[] frame, byte brightness)
    {
        if (frame.Length != KeyMap.Count) throw new ArgumentException("A frame has 87 colours.", nameof(frame));
        if (_sent is null || brightness != _brightness)
        {
            Query(Protocol.SetMode, Protocol.SetModeRequest(_previous with { Mode = Protocol.DirectMode, Value = brightness }));
            _brightness = brightness;
        }
        var changed = new List<(int, Rgb)>();
        for (int i = 0; i < frame.Length; ++i)
            if (_sent is null || _sent[i] != frame[i]) changed.Add((i, frame[i]));
        foreach (byte[] report in Protocol.SetLedsRequests(changed)) _channel.Write(report);
        _sent = (Rgb[])frame.Clone();
    }

    /// <summary>Reads the current mode; used to notice changes made on the keyboard itself.</summary>
    public ModeInfo ReadMode() => Protocol.ParseMode(Query(Protocol.GetModeInfo));

    /// <summary>Puts back the Direct colours and the mode found when the session opened.</summary>
    public void Restore()
    {
        var all = Enumerable.Range(0, KeyMap.Count).Select(i => (i, _previousColors[i])).ToList();
        foreach (byte[] report in Protocol.SetLedsRequests(all)) _channel.Write(report);
        Query(Protocol.SetMode, Protocol.SetModeRequest(_previous));
        _sent = null;
    }

    /// <summary>Forget what was sent so the next frame is sent in full.</summary>
    public void Invalidate() => _sent = null;

    /// <summary>Adopt a mode the user chose on the keyboard as the one to restore later.</summary>
    public void Adopt(ModeInfo mode) => _previous = mode;

    private byte[] Query(byte command, byte a = 0, byte b = 0) => Query(command, Protocol.Request(command, a, b));

    private byte[] Query(byte command, byte[] request)
    {
        _channel.FlushInput();
        _channel.Write(request);
        for (int attempt = 0; attempt < 4; ++attempt)
        {
            if (!_channel.Read(_buffer, ReplyTimeoutMs)) break;
            if (_buffer[0] != 0) throw new ProtocolException("Unexpected report id.");
            if (_buffer[1] != command) continue; // a stale reply to an earlier request
            return Protocol.Payload(_buffer, command).ToArray();
        }
        throw new ProtocolException($"No reply to command {command}.");
    }

    private static string Text(byte[] payload, int start, int end)
    {
        int stop = start;
        while (stop < end && payload[stop] != 0) ++stop;
        return Encoding.ASCII.GetString(payload, start, stop - start).Trim();
    }

    public void Dispose() => _channel.Dispose();
}
