namespace Sarv.Core.Scenes;

/// <summary>Of everything that can go wrong while a file is written, the student can put only this right.</summary>
public static class FullDisk
{
    // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL.
    private const int DiskFull = unchecked((int)0x80070070), HandleDiskFull = unchecked((int)0x80070027);

    public static bool IsWhy(Exception fault) => fault.HResult is DiskFull or HandleDiskFull;
}
