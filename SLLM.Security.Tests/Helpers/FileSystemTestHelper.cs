using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SLLM.Security.Tests.Helpers
{
    internal static class FileSystemTestHelper
    {
        public static void CreateHardLink(
            string linkPath,
            string targetPath)
        {
            if (OperatingSystem.IsWindows())
            {
                if (!CreateHardLinkW(
                        linkPath,
                        targetPath,
                        IntPtr.Zero))
                {
                    throw new IOException(
                        $"CreateHardLinkW failed: " +
                        Marshal.GetLastPInvokeError());
                }

                return;
            }

            if (OperatingSystem.IsLinux())
            {
                if (LinuxLink(targetPath, linkPath) != 0)
                {
                    throw new IOException(
                        $"link failed: " +
                        Marshal.GetLastPInvokeError());
                }

                return;
            }

            throw new PlatformNotSupportedException();
        }

        [DllImport(
          "kernel32.dll",
          EntryPoint = "CreateHardLinkW",
          CharSet = CharSet.Unicode,
          ExactSpelling = true,
          SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkW(
          string fileName,
          string existingFileName,
          IntPtr securityAttributes);

        [DllImport(
            "libc",
            EntryPoint = "link",
            SetLastError = true)]
        private static extern int LinuxLink(
                    [MarshalAs(UnmanagedType.LPUTF8Str)]
            string oldPath,
                    [MarshalAs(UnmanagedType.LPUTF8Str)]
            string newPath);
    }
}
