using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Squill.Platform.Files;

/// <summary>The <see cref="IFileShell"/> of the running operating system: the shell API on Windows, <c>osascript</c> and <c>open</c> on macOS, <c>gio</c> and <c>xdg-open</c> on Linux.</summary>
public sealed partial class OsFileShell : IFileShell
{
    private const uint FoDelete = 3;
    private const ushort FofAllowUndo = 0x40;
    private const ushort FofNoConfirmation = 0x10;
    private const ushort FofSilent = 0x4;
    private const ushort FofNoErrorUi = 0x400;

    /// <inheritdoc/>
    public void Trash(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (OperatingSystem.IsWindows())
        {
            var from = Marshal.StringToHGlobalUni(path + "\0");
            try
            {
                var op = new ShFileOp { Func = FoDelete, From = from, Flags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi };
                var result = SHFileOperationW(ref op);
                if (result != 0 || op.Aborted != 0)
                    throw new IOException($"The recycle bin refused '{path}' (code {result}).");
            }
            finally
            {
                Marshal.FreeHGlobal(from);
            }

            return;
        }

        if (OperatingSystem.IsMacOS())
            Run("osascript", "-e", $"tell application \"Finder\" to delete POSIX file \"{path.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"");
        else
            Run("gio", "trash", path);
    }

    /// <inheritdoc/>
    public void Reveal(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (OperatingSystem.IsWindows())
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
        else if (OperatingSystem.IsMacOS())
            Run("open", "-R", path);
        else
            Run("xdg-open", Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path);
    }

    private static void Run(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(info);
            process?.WaitForExit(5000);
            if (process is { HasExited: true, ExitCode: not 0 })
                throw new IOException($"'{file}' failed with code {process.ExitCode}.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHFileOperationW(ref ShFileOp op);

    [StructLayout(LayoutKind.Sequential)]
    private struct ShFileOp
    {
        public nint Hwnd;
        public uint Func;
        public nint From;
        public nint To;
        public ushort Flags;
        public int Aborted;
        public nint NameMappings;
        public nint ProgressTitle;
    }
}
