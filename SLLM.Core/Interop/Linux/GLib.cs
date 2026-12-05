using System.Runtime.InteropServices;

namespace SLLM.Core.Interop.Linux;

internal static class GLib
{
    private const string Library = "libglib-2.0.so.0";

    [StructLayout(LayoutKind.Sequential)]
    internal struct GError
    {
        public uint Domain;
        public int Code;
        public IntPtr Message;
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr g_hash_table_new_full(
        IntPtr hashFunc,
        IntPtr equalFunc,
        IntPtr keyDestroyFunc,
        IntPtr valueDestroyFunc);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int g_hash_table_insert(
        IntPtr hashTable,
        IntPtr key,
        IntPtr value);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void g_hash_table_unref(
        IntPtr hashTable);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr g_strdup(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void g_error_free(
        IntPtr error);
}