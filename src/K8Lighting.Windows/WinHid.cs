// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using K8Lighting.Core;
using Microsoft.Win32.SafeHandles;

namespace K8Lighting.Windows;

/// <summary>RAW HID access through the Windows HID class driver (hid.dll, SetupAPI).</summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WinHidProvider : IHidProvider
{
    public IReadOnlyList<HidCandidate> Enumerate()
    {
        var result = new List<HidCandidate>();
        Native.HidD_GetHidGuid(out Guid guid);
        nint set = Native.SetupDiGetClassDevsW(&guid, null, 0, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
        if (set == -1) throw new IOException(new Win32Exception(Marshal.GetLastPInvokeError()).Message);
        try
        {
            for (uint index = 0; ; ++index)
            {
                var data = new Native.SpDeviceInterfaceData { Size = (uint)sizeof(Native.SpDeviceInterfaceData) };
                if (!Native.SetupDiEnumDeviceInterfaces(set, null, &guid, index, &data)) break;
                string? path = InterfacePath(set, &data);
                // Only open interfaces of the K8; the path names VID and PID.
                if (path is null || !path.Contains("vid_3434&pid_fe0e", StringComparison.OrdinalIgnoreCase)) continue;
                if (Describe(path) is HidCandidate candidate) result.Add(candidate);
            }
        }
        finally
        {
            Native.SetupDiDestroyDeviceInfoList(set);
        }
        return result;
    }

    public IHidChannel Open(string path) => new WinHidChannel(path);

    private static string? InterfacePath(nint set, Native.SpDeviceInterfaceData* data)
    {
        Native.SetupDiGetDeviceInterfaceDetailW(set, data, null, 0, out uint required, null);
        if (required < 8 || required > 4096) return null;
        byte* buffer = (byte*)NativeMemory.AllocZeroed(required);
        try
        {
            *(uint*)buffer = IntPtr.Size == 8 ? 8u : 6u; // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
            if (!Native.SetupDiGetDeviceInterfaceDetailW(set, data, buffer, required, out _, null)) return null;
            return new string((char*)(buffer + 4));
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    /// <summary>Reads identity and top-level usage without read/write access.</summary>
    private static HidCandidate? Describe(string path)
    {
        using SafeFileHandle handle = Native.CreateFileW(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
            0, Native.OPEN_EXISTING, 0, 0);
        if (handle.IsInvalid) return null;
        var attributes = new Native.HiddAttributes { Size = (uint)sizeof(Native.HiddAttributes) };
        if (!Native.HidD_GetAttributes(handle, &attributes)) return null;
        if (!Caps(handle, out Native.HidpCaps caps)) return null;
        return new(path, attributes.VendorId, attributes.ProductId, caps.UsagePage, caps.Usage);
    }

    internal static bool Caps(SafeFileHandle handle, out Native.HidpCaps caps)
    {
        caps = default;
        if (!Native.HidD_GetPreparsedData(handle, out nint preparsed)) return false;
        try
        {
            Native.HidpCaps value;
            if (Native.HidP_GetCaps(preparsed, &value) != Native.HIDP_STATUS_SUCCESS) return false;
            caps = value;
            return true;
        }
        finally
        {
            Native.HidD_FreePreparsedData(preparsed);
        }
    }
}

[SupportedOSPlatform("windows")]
internal sealed unsafe class WinHidChannel : IHidChannel
{
    private const int WriteTimeoutMs = 1000;
    private readonly SafeFileHandle _handle;
    private readonly SafeWaitHandle _event;

    public WinHidChannel(string path)
    {
        _handle = Native.CreateFileW(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, 0, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, 0);
        if (_handle.IsInvalid)
            throw new IOException($"Cannot open the keyboard: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
        if (!WinHidProvider.Caps(_handle, out Native.HidpCaps caps) ||
            caps.InputReportByteLength != Protocol.ReportSize || caps.OutputReportByteLength != Protocol.ReportSize)
        {
            _handle.Dispose();
            throw new IOException("The RAW HID interface does not use 64-byte reports.");
        }
        _event = Native.CreateEventW(0, true, false, null);
        if (_event.IsInvalid)
        {
            _handle.Dispose();
            throw new IOException("Cannot create an I/O event.");
        }
    }

    public void Write(byte[] report)
    {
        if (report.Length != Protocol.ReportSize) throw new ArgumentException("A report has 65 bytes.", nameof(report));
        if (!Transfer(report, write: true, WriteTimeoutMs)) throw new TimeoutException("The keyboard did not accept a report.");
    }

    public bool Read(byte[] buffer, int timeoutMs)
    {
        if (buffer.Length < Protocol.ReportSize) throw new ArgumentException("Buffer too small.", nameof(buffer));
        return Transfer(buffer, write: false, timeoutMs);
    }

    public void FlushInput() => Native.HidD_FlushQueue(_handle);

    private bool Transfer(byte[] buffer, bool write, int timeoutMs)
    {
        var overlapped = (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped));
        try
        {
            overlapped->EventHandle = _event.DangerousGetHandle();
            Native.ResetEvent(_event);
            fixed (byte* data = buffer)
            {
                bool done = write
                    ? Native.WriteFile(_handle, data, Protocol.ReportSize, null, overlapped)
                    : Native.ReadFile(_handle, data, Protocol.ReportSize, null, overlapped);
                if (!done)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error != Native.ERROR_IO_PENDING) throw new IOException(new Win32Exception(error).Message);
                }
                if (Native.WaitForSingleObject(_event, (uint)timeoutMs) != 0)
                {
                    Native.CancelIoEx(_handle, overlapped);
                    // Wait for the cancellation so the buffer and OVERLAPPED stay valid.
                    Native.GetOverlappedResult(_handle, overlapped, out _, true);
                    return false;
                }
                if (!Native.GetOverlappedResult(_handle, overlapped, out uint transferred, false))
                    throw new IOException(new Win32Exception(Marshal.GetLastPInvokeError()).Message);
                return transferred > 0;
            }
        }
        finally
        {
            NativeMemory.Free(overlapped);
        }
    }

    public void Dispose()
    {
        _handle.Dispose();
        _event.Dispose();
    }
}

[SupportedOSPlatform("windows")]
internal static unsafe partial class Native
{
    public const uint DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
    public const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
    public const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3, FILE_FLAG_OVERLAPPED = 0x40000000;
    public const int ERROR_IO_PENDING = 997, HIDP_STATUS_SUCCESS = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    public struct SpDeviceInterfaceData
    {
        public uint Size;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HiddAttributes
    {
        public uint Size;
        public ushort VendorId, ProductId, VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HidpCaps
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        public fixed ushort Reserved[17];
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
            NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
            NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    [LibraryImport("hid.dll")]
    public static partial void HidD_GetHidGuid(out Guid guid);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool HidD_GetAttributes(SafeFileHandle device, HiddAttributes* attributes);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool HidD_GetPreparsedData(SafeFileHandle device, out nint preparsed);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool HidD_FreePreparsedData(nint preparsed);

    [LibraryImport("hid.dll")]
    public static partial int HidP_GetCaps(nint preparsed, HidpCaps* caps);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool HidD_FlushQueue(SafeFileHandle device);

    [LibraryImport("setupapi.dll", SetLastError = true)]
    public static partial nint SetupDiGetClassDevsW(Guid* classGuid, char* enumerator, nint parent, uint flags);

    [LibraryImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetupDiEnumDeviceInterfaces(nint set, void* deviceInfo, Guid* classGuid, uint index,
        SpDeviceInterfaceData* data);

    [LibraryImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetupDiGetDeviceInterfaceDetailW(nint set, SpDeviceInterfaceData* data, void* detail,
        uint detailSize, out uint requiredSize, void* deviceInfo);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetupDiDestroyDeviceInfoList(nint set);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint disposition,
        uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial SafeWaitHandle CreateEventW(nint security, [MarshalAs(UnmanagedType.Bool)] bool manualReset,
        [MarshalAs(UnmanagedType.Bool)] bool initialState, string? name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ResetEvent(SafeWaitHandle handle);

    [LibraryImport("kernel32.dll")]
    public static partial uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReadFile(SafeFileHandle file, byte* buffer, int length, uint* read, NativeOverlapped* overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WriteFile(SafeFileHandle file, byte* buffer, int length, uint* written, NativeOverlapped* overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetOverlappedResult(SafeFileHandle file, NativeOverlapped* overlapped, out uint transferred,
        [MarshalAs(UnmanagedType.Bool)] bool wait);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CancelIoEx(SafeFileHandle file, NativeOverlapped* overlapped);
}
