// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using K8Lighting.Core;

namespace K8Lighting.Tests;

/// <summary>A host model of the K8 firmware's OpenRGB 0x0D handler (quantum/openrgb.c).</summary>
public sealed class FakeKeyboard : IHidProvider
{
    public byte Mode = 3, Speed = 128, Hue = 10, Saturation = 255, Value = 150;
    public Rgb[] Direct = Enumerable.Range(0, KeyMap.Count).Select(i => new Rgb((byte)i, 1, 2)).ToArray();
    public int EepromWrites, SetLedsReports, SetModeReports;
    public bool Present = true, WrongGeometry, Silent;
    public byte ProtocolVersion = 0x0D;
    public int StaleRepliesBeforeAnswer;
    public readonly Queue<byte[]> Replies = new();
    public int OpenCount;

    public IReadOnlyList<HidCandidate> Enumerate() => Present
        ? [new("fake://k8", 0x3434, 0xFE0E, 0xFF60, 0x61), new("fake://kbd", 0x3434, 0xFE0E, 0x0001, 0x06)]
        : [];

    public IHidChannel Open(string path)
    {
        if (!Present || path != "fake://k8") throw new IOException("Device not found.");
        ++OpenCount;
        return new Channel(this);
    }

    private void Handle(byte[] report)
    {
        if (report.Length != Protocol.ReportSize || report[0] != 0) throw new IOException("Bad report.");
        byte[] data = report[1..];
        var reply = new byte[Protocol.PayloadSize];
        reply[0] = data[0];
        switch (data[0])
        {
            case Protocol.GetProtocolVersion: reply[1] = ProtocolVersion; break;
            case Protocol.GetQmkVersion: "v1.0.0-beta.3"u8.ToArray().CopyTo(reply, 1); break;
            case Protocol.GetDeviceInfo:
                reply[1] = KeyMap.Count; reply[2] = 6 * 17;
                "K8"u8.ToArray().CopyTo(reply, 3); break;
            case Protocol.GetModeInfo:
                reply[1] = Mode; reply[2] = Speed; reply[3] = Hue; reply[4] = Saturation; reply[5] = Value; break;
            case Protocol.GetLedInfo:
                for (int i = 0; i < data[2]; ++i)
                {
                    int led = data[1] + i, p = 1 + 7 * i;
                    if (led >= KeyMap.Count) { reply[p + 2] = Protocol.Failure; continue; }
                    Key key = KeyMap.Keys[led];
                    reply[p] = (byte)(WrongGeometry && led == 40 ? key.LedX + 1 : key.LedX);
                    reply[p + 1] = key.LedY;
                    reply[p + 3] = Direct[led].R; reply[p + 4] = Direct[led].G; reply[p + 5] = Direct[led].B;
                }
                break;
            case Protocol.SetMode:
                ++SetModeReports;
                if (data[6] == 1) ++EepromWrites;
                Hue = data[1]; Saturation = data[2]; Value = data[3]; Mode = data[4]; Speed = data[5];
                reply[62] = Protocol.Success; break;
            case Protocol.SetLeds:
                ++SetLedsReports;
                if (data[1] > 15) throw new IOException("Too many LEDs in one report.");
                for (int i = 0; i < data[1]; ++i)
                {
                    int p = 2 + 4 * i;
                    Direct[data[p]] = new(data[p + 1], data[p + 2], data[p + 3]);
                }
                return; // no reply, as in the firmware
            default: reply[62] = Protocol.Failure; break;
        }
        reply[63] = Protocol.EndOfMessage;
        if (Silent) return;
        for (int i = 0; i < StaleRepliesBeforeAnswer; ++i)
        {
            var stale = new byte[Protocol.PayloadSize];
            stale[0] = 0xEE; stale[63] = Protocol.EndOfMessage;
            Replies.Enqueue(stale);
        }
        Replies.Enqueue(reply);
    }

    private sealed class Channel(FakeKeyboard keyboard) : IHidChannel
    {
        private bool _disposed;

        public void Write(byte[] report)
        {
            if (_disposed || !keyboard.Present) throw new IOException("Disconnected.");
            lock (keyboard) keyboard.Handle(report);
        }

        public bool Read(byte[] buffer, int timeoutMs)
        {
            if (_disposed || !keyboard.Present) throw new IOException("Disconnected.");
            lock (keyboard)
            {
                if (keyboard.Replies.Count == 0) return false;
                buffer[0] = 0;
                keyboard.Replies.Dequeue().CopyTo(buffer, 1);
                return true;
            }
        }

        public void FlushInput()
        {
            lock (keyboard) keyboard.Replies.Clear();
        }

        public void Dispose() => _disposed = true;
    }
}
