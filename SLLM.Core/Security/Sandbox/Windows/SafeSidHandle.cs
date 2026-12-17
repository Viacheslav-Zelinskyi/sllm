using Microsoft.Win32.SafeHandles;
using System.Runtime.Versioning;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal sealed class SafeSidHandle
    : SafeHandleZeroOrMinusOneIsInvalid
{
    internal SafeSidHandle(IntPtr sid)
        : base(ownsHandle: true)
    {
        SetHandle(sid);
    }

    protected override bool ReleaseHandle()
    {
        return WindowsAppContainerNative.FreeSid(handle)
            == IntPtr.Zero;
    }
}