using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SLLM.Security.Tests.Helpers
{
    internal static class FileSystemTestHelper
    {
        public static void CreateJunction(
            string junctionPath,
            string targetPath)
        {
            if (!OperatingSystem.IsWindows())
            {
                throw new PlatformNotSupportedException();
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(
                    Environment.SystemDirectory,
                    "cmd.exe"),

                Arguments =
                    $"/d /c mklink /J \"{junctionPath}\" \"{targetPath}\"",

                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException(
                    "Failed to start junction creation.");

            var outputTask =
                process.StandardOutput.ReadToEndAsync();

            var errorTask =
                process.StandardError.ReadToEndAsync();

            process.WaitForExit();

            string output = outputTask.GetAwaiter().GetResult();
            string error = errorTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
            {
                throw new IOException(
                    $"Junction creation failed: {output} {error}");
            }

            if ((File.GetAttributes(junctionPath) &
                 FileAttributes.ReparsePoint) == 0)
            {
                throw new IOException(
                    "Created entry is not a reparse point.");
            }
        }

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
