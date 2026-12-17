using System.Runtime.InteropServices;

namespace SLLM.Core.Security.Sandbox.Windows;

internal static class WindowsAppContainerNative
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct SecurityCapabilities
    {
        public IntPtr AppContainerSid;

        public IntPtr Capabilities;

        public uint CapabilityCount;

        public uint Reserved;
    }

    [DllImport(
        "userenv.dll",
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    internal static extern int CreateAppContainerProfile(
        string appContainerName,
        string displayName,
        string description,
        IntPtr capabilities,
        uint capabilityCount,
        out IntPtr appContainerSid);

    [DllImport(
        "userenv.dll",
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    internal static extern int DeleteAppContainerProfile(
        string appContainerName);

    [DllImport(
        "advapi32.dll",
        ExactSpelling = true)]
    internal static extern IntPtr FreeSid(
        IntPtr sid);
}