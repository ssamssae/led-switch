using System;
using System.Collections.Generic;
using LEDSwitch.Platform;

namespace LEDSwitch.Tests.Fakes;

public sealed class FakeFileSystem : IFileSystem
{
    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string From, string To)> Copies { get; } = new();
    public List<string> Deletes { get; } = new();
    public Action? OnCopy { get; set; }
    public Action<string>? OnDeleteDirectory { get; set; }
    public bool FileExists(string p) => Files.Contains(p);
    public bool DirectoryExists(string p) => Directories.Contains(p);
    public void CopyDirectory(string from, string to) { Copies.Add((from, to)); OnCopy?.Invoke(); Directories.Add(to); }
    public void CopyProduct(string from, string to) => CopyDirectory(from, to);
    public void DeleteDirectory(string p) { OnDeleteDirectory?.Invoke(p); Deletes.Add(p); Directories.Remove(p); }
}
