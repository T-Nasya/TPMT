using System;
using System.IO;
using System.Linq;
using TPMT.Core.Logging;

namespace TPMT.Core.Service;

/// <summary>清理旧版本（文件保护功能）遗留的数据文件。</summary>
public static class LegacyCleanup
{
    public static void Run()
    {
        try
        {
            var data = TpmtPaths.DataDir;

            var store = Path.Combine(data, "protections.json");
            if (File.Exists(store))
            {
                File.Delete(store);
                TpmtLog.Info("已清理旧版本保护清单：" + store);
            }

            var backup = Path.Combine(data, "backup");
            if (Directory.Exists(backup) && !Directory.EnumerateFileSystemEntries(backup).Any())
            {
                Directory.Delete(backup);
                TpmtLog.Info("已清理旧版本备份目录：" + backup);
            }

            // 更新过程中被重命名保留的旧二进制
            foreach (var old in Directory.EnumerateFiles(AppContext.BaseDirectory, "TPMT.*.old"))
            {
                try
                {
                    File.Delete(old);
                    TpmtLog.Info("已清理旧版本文件：" + Path.GetFileName(old));
                }
                catch
                {
                    // 仍被占用时留待下次启动
                }
            }
        }
        catch (Exception ex)
        {
            TpmtLog.Debug("旧版本残留清理失败：" + ex.Message);
        }
    }
}