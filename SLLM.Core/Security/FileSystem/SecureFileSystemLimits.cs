namespace SLLM.Core.Security.FileSystem;

internal static class SecureFileSystemLimits
{
    public const int MaxPathDepth = 64;

    public const int MaxPathLength = 32767;

    public const int MaxSegmentLength = 255;

    public const int MaxReadBytes = 16 * 1024 * 1024;
}