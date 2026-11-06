using System;
using System.IO;

namespace LEDSwitch.Platform;

public interface IFileSystem
{
    bool FileExists(string p);
    bool DirectoryExists(string p);
    void CopyDirectory(string from, string to);
    void CopyProduct(string from, string to);
    void DeleteDirectory(string p);
}

public sealed class FileSystem : IFileSystem
{
    public bool FileExists(string p) => File.Exists(p);
    public bool DirectoryExists(string p) => Directory.Exists(p);
    public void CopyDirectory(string from, string to)
    {
        var source = Path.GetFullPath(from).TrimEnd(Path.DirectorySeparatorChar);
        var target = Path.GetFullPath(to).TrimEnd(Path.DirectorySeparatorChar);
        if (target.Equals(source, StringComparison.OrdinalIgnoreCase)
            || target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Copy destination must be outside the source directory.");
        Copy(new DirectoryInfo(source), target);
    }
    public void CopyProduct(string from, string to)
    {
        var source = Path.GetFullPath(from).TrimEnd(Path.DirectorySeparatorChar);
        var target = Path.GetFullPath(to).TrimEnd(Path.DirectorySeparatorChar);
        if (target.Equals(source, StringComparison.OrdinalIgnoreCase)
            || target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Copy destination must be outside the source directory.");
        var root = new DirectoryInfo(source);
        if ((root.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Linked directories cannot be installed.");
        Directory.CreateDirectory(target);
        foreach (var file in root.GetFiles())
        {
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (!AdminCopy.IncludeFile(file.Name)) continue;
            file.CopyTo(Path.Combine(target, file.Name), true);
        }
        var openRgb = new DirectoryInfo(Path.Combine(source, "OpenRGB"));
        if (openRgb.Exists)
        {
            if ((openRgb.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked directories cannot be installed.");
            Copy(openRgb, Path.Combine(target, "OpenRGB"));
        }
    }
    private static void Copy(DirectoryInfo source, string target)
    {
        if ((source.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Linked directories cannot be installed.");
        Directory.CreateDirectory(target);
        foreach (var file in source.GetFiles()) file.CopyTo(Path.Combine(target, file.Name), true);
        foreach (var directory in source.GetDirectories()) Copy(directory, Path.Combine(target, directory.Name));
    }
    public void DeleteDirectory(string p) { if (Directory.Exists(p)) Directory.Delete(p, true); }
}
