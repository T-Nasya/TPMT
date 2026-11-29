using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TPMT.Core.Logging;

public static class TpmtPaths
{
    public const string ServiceName = "TPMTBroker";
    public const string ServiceDisplayName = "TPMT 权限管理服务";
    public const string DefaultPipeName = "TPMT.Broker.v1";

    /// <summary>每次发布递增；界面发现服务构建号不一致时会自动重启服务以加载新版本。</summary>
    public const string BuildId = "2026-11-29-r24";

    /// <summary>管道名，可通过 AEGIS_PIPE_NAME 覆盖（便于并行测试）。</summary>
    public static string PipeName
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("AEGIS_PIPE_NAME");
            return string.IsNullOrWhiteSpace(custom) ? DefaultPipeName : custom;
        }
    }

    public static readonly string[] LogSources = Array.Empty<string>();

    private static string? _dataDir;

    public static string DataDir
    {
        get
        {
            if (_dataDir != null) return _dataDir;
            var overridden = Environment.GetEnvironmentVariable("AEGIS_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overridden)) return _dataDir = overridden;
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            return _dataDir = Path.Combine(programData, "TPMT");
        }
    }

    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string LogFile => Path.Combine(LogDir, "tpmt-" + DateTime.Now.ToString("yyyyMMdd") + ".log");

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(LogDir);
    }
}

public enum LogLevel { Debug, Info, Warn, Error }

public static class TpmtLog
{
    private static readonly object Sync = new();
    private static readonly ConcurrentQueue<string> Ring = new();
    private const int RingCapacity = 800;

    public static void Debug(string message) => Write(LogLevel.Debug, message);
    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Warn(string message) => Write(LogLevel.Warn, message);
    public static void Error(string message) => Write(LogLevel.Error, message);

    public static void Write(LogLevel level, string message)
    {
        var line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + level.ToString().ToUpperInvariant() + "] " + message;
        lock (Sync)
        {
            Ring.Enqueue(line);
            while (Ring.Count > RingCapacity) Ring.TryDequeue(out _);

            try
            {
                TpmtPaths.EnsureDirectories();
                File.AppendAllText(TpmtPaths.LogFile, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch
            {
                // 日志失败不影响主流程
            }
        }
    }

    public static string Tail(int count)
    {
        var lines = Ring.ToArray();
        if (lines.Length == 0)
        {
            try
            {
                if (File.Exists(TpmtPaths.LogFile)) lines = File.ReadAllLines(TpmtPaths.LogFile);
            }
            catch
            {
            }
        }

        var start = Math.Max(0, lines.Length - count);
        return string.Join(Environment.NewLine, lines.Skip(start));
    }
}