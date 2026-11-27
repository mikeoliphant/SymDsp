using System.Text;

namespace SymDsp.AudioPlugSharp;

/// <summary>
/// Plugin IDs that are the same on every run and every machine. DAWs store a plugin's ID in saved
/// sessions, so it must never change. string.GetHashCode() can't be used: .NET randomizes it per process.
/// </summary>
public static class StablePluginId
{
    private const ulong FnvOffsetBasis = 0xCBF29CE484222325;
    private const ulong FnvPrime = 0x00000100000001B3;

    /// <summary>64-bit FNV-1a hash of the name's UTF-8 bytes.</summary>
    public static ulong FromName(string name)
    {
        ulong hash = FnvOffsetBasis;

        foreach (byte b in Encoding.UTF8.GetBytes(name))
        {
            hash ^= b;
            hash *= FnvPrime;
        }

        return hash;
    }
}
