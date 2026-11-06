using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LEDSwitch.Platform;

public interface ILog { void Info(string message); }

public sealed class FileLog : ILog
{
    private readonly string path;
    private readonly object gate = new();
    public FileLog(string path) => this.path = Path.GetFullPath(path);
    public void Info(string message)
    {
        // Logging is best-effort. A locked file or a full disk must not fail Wake,
        // service shutdown, or the next apply. service.log uses this same class.
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                {
                    if (File.Exists(path + ".old")) File.Delete(path + ".old");
                    File.Move(path, path + ".old");
                }
                var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    + " " + message.Replace('\r', ' ').Replace('\n', ' ') + Environment.NewLine;
                File.AppendAllText(path, line, new UTF8Encoding(false));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
