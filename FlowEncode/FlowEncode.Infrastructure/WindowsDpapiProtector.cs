using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace FlowEncode.Infrastructure;

internal static class WindowsDpapiProtector
{
    private const uint CryptProtectUiForbidden = 0x1;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FlowEncode.SlowPics.DPAPI.v1");

    public static byte[] Protect(byte[] plainBytes)
    {
        ArgumentNullException.ThrowIfNull(plainBytes);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI is only supported on Windows.");
        }

        var inputBlob = default(DataBlob);
        var entropyBlob = default(DataBlob);
        var outputBlob = default(DataBlob);

        try
        {
            inputBlob = CreateBlob(plainBytes);
            entropyBlob = CreateBlob(Entropy);

            if (!CryptProtectData(
                ref inputBlob,
                "FlowEncode SlowPics Auth",
                ref entropyBlob,
                IntPtr.Zero,
                IntPtr.Zero,
                CryptProtectUiForbidden,
                out outputBlob))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DPAPI CryptProtectData failed.");
            }

            return ReadBlob(outputBlob);
        }
        finally
        {
            FreeInputBlob(ref inputBlob);
            FreeInputBlob(ref entropyBlob);
            FreeOutputBlob(ref outputBlob);
        }
    }

    public static byte[] Unprotect(byte[] protectedBytes)
    {
        ArgumentNullException.ThrowIfNull(protectedBytes);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI is only supported on Windows.");
        }

        var inputBlob = default(DataBlob);
        var entropyBlob = default(DataBlob);
        var outputBlob = default(DataBlob);

        try
        {
            inputBlob = CreateBlob(protectedBytes);
            entropyBlob = CreateBlob(Entropy);

            if (!CryptUnprotectData(
                ref inputBlob,
                IntPtr.Zero,
                ref entropyBlob,
                IntPtr.Zero,
                IntPtr.Zero,
                CryptProtectUiForbidden,
                out outputBlob))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DPAPI CryptUnprotectData failed.");
            }

            return ReadBlob(outputBlob);
        }
        finally
        {
            FreeInputBlob(ref inputBlob);
            FreeInputBlob(ref entropyBlob);
            FreeOutputBlob(ref outputBlob);
        }
    }

    private static DataBlob CreateBlob(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return new DataBlob { Size = 0, Data = IntPtr.Zero };
        }

        var ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return new DataBlob { Size = bytes.Length, Data = ptr };
    }

    private static byte[] ReadBlob(DataBlob blob)
    {
        if (blob.Size <= 0 || blob.Data == IntPtr.Zero)
        {
            return [];
        }

        var result = new byte[blob.Size];
        Marshal.Copy(blob.Data, result, 0, blob.Size);
        return result;
    }

    private static void FreeInputBlob(ref DataBlob blob)
    {
        if (blob.Data != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(blob.Data);
            blob.Data = IntPtr.Zero;
            blob.Size = 0;
        }
    }

    private static void FreeOutputBlob(ref DataBlob blob)
    {
        if (blob.Data != IntPtr.Zero)
        {
            LocalFree(blob.Data);
            blob.Data = IntPtr.Zero;
            blob.Size = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? dataDescription,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        uint flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr dataDescription,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        uint flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr handle);
}
