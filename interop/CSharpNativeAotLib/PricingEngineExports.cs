using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SmallSharp.NativeAotLib;

public static class PricingEngineExports
{
    [UnmanagedCallersOnly(EntryPoint = "ss_calculate_tax")]
    public static double CalculateTax(double amount, double taxRate) =>
        Math.Round(amount * (1.0 + taxRate), 2);

    [UnmanagedCallersOnly(EntryPoint = "ss_sha256_hex")]
    public static IntPtr ComputeSha256Hex(IntPtr utf8InputPtr)
    {
        var input = Marshal.PtrToStringUTF8(utf8InputPtr) ?? string.Empty;
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var hex = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return Marshal.StringToCoTaskMemUTF8(hex);
    }

    [UnmanagedCallersOnly(EntryPoint = "ss_free_string")]
    public static void FreeString(IntPtr ptr)
    {
        if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
    }
}
