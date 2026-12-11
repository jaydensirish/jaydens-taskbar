using System;
using System.IO;

namespace JaydensTaskbar
{
    /// <summary>Plain text log next to the exe (log.txt), rolled over at 1 MB.</summary>
    static class Log
    {
        static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "log.txt");
        static readonly object Gate = new();

        public static void Info(string message)
        {
            lock (Gate)
            {
                try
                {
                    var f = new FileInfo(FilePath);
                    if (f.Exists && f.Length > 1_000_000) File.Move(FilePath, FilePath + ".old", true);
                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}] {message}\r\n");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public static void Error(string message, Exception e) => Info($"{message}: {e}");
    }
}
