// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

public sealed class ProtocolException(string message) : Exception(message);

public readonly record struct ModeInfo(byte Mode, byte Speed, byte Hue, byte Saturation, byte Value);

public readonly record struct LedInfo(int Index, byte X, byte Y, byte Flags, Rgb Color);

/// <summary>
/// The legacy QMK OpenRGB protocol 0x0D as implemented by the K8 firmware
/// (quantum/openrgb.c). A HID report is 65 bytes: report id 0 and a 64-byte payload.
/// </summary>
public static class Protocol
{
    public const int ReportSize = 65, PayloadSize = 64;
    public const byte Version = 0x0D, DirectMode = 41;
    public const byte GetProtocolVersion = 1, GetQmkVersion = 2, GetDeviceInfo = 3, GetModeInfo = 4,
        GetLedInfo = 5, SetMode = 7, SetLeds = 9;
    public const byte Failure = 25, Success = 50, EndOfMessage = 100;
    public const int LedsPerInfo = 8, LedsPerSet = 15;

    public static byte[] Request(byte command, byte a = 0, byte b = 0)
    {
        var report = new byte[ReportSize];
        report[1] = command;
        report[2] = a;
        report[3] = b;
        return report;
    }

    /// <summary>SET_MODE without the EEPROM flag: volatile, never written to Flash.</summary>
    public static byte[] SetModeRequest(ModeInfo mode)
    {
        var report = new byte[ReportSize];
        report[1] = SetMode;
        report[2] = mode.Hue;
        report[3] = mode.Saturation;
        report[4] = mode.Value;
        report[5] = mode.Mode;
        report[6] = mode.Speed;
        report[7] = 0;
        return report;
    }

    /// <summary>DIRECT_MODE_SET_LEDS reports of at most 15 LEDs; the firmware sends no reply.</summary>
    public static List<byte[]> SetLedsRequests(IReadOnlyList<(int Index, Rgb Color)> leds)
    {
        var reports = new List<byte[]>();
        for (int start = 0; start < leds.Count; start += LedsPerSet)
        {
            int count = Math.Min(LedsPerSet, leds.Count - start);
            var report = new byte[ReportSize];
            report[1] = SetLeds;
            report[2] = (byte)count;
            for (int i = 0; i < count; ++i)
            {
                var (index, color) = leds[start + i];
                if (index is < 0 or >= KeyMap.Count) throw new ArgumentOutOfRangeException(nameof(leds));
                int p = 3 + 4 * i;
                report[p] = (byte)index;
                report[p + 1] = color.R;
                report[p + 2] = color.G;
                report[p + 3] = color.B;
            }
            reports.Add(report);
        }
        return reports;
    }

    /// <summary>Validates a 65-byte input report and returns its 64-byte payload.</summary>
    public static ReadOnlySpan<byte> Payload(ReadOnlySpan<byte> report, byte command)
    {
        if (report.Length != ReportSize || report[0] != 0) throw new ProtocolException("Malformed input report.");
        ReadOnlySpan<byte> reply = report[1..];
        if (reply[0] != command || reply[0] != command || reply[63] != EndOfMessage)
            throw new ProtocolException($"Unexpected reply to command {command}.");
        if (reply[62] == Failure) throw new ProtocolException($"The keyboard rejected command {command}.");
        if (command == SetMode && reply[62] != Success) throw new ProtocolException("The keyboard did not accept the mode.");
        return reply;
    }

    public static ModeInfo ParseMode(ReadOnlySpan<byte> payload) =>
        new(payload[1], payload[2], payload[3], payload[4], payload[5]);

    public static IEnumerable<LedInfo> ParseLeds(byte[] payload, int first, int count)
    {
        for (int i = 0; i < count; ++i)
        {
            int p = 1 + 7 * i;
            yield return new(first + i, payload[p], payload[p + 1], payload[p + 2],
                new(payload[p + 3], payload[p + 4], payload[p + 5]));
        }
    }
}
