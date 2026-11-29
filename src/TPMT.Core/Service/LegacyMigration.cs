using System;
using System.IO;
using System.Threading;
using TPMT.Core.Interop;
using TPMT.Core.Logging;
using TPMT.Core.Security;

namespace TPMT.Core.Service;

/// <summary>把旧版 Aegis 的服务、数据目录与安装目录迁移清理为 TPMT。</summary>
public static class LegacyMigration
{
    private const string OldServiceName = "AegisBroker";
    private const string OldFolderName = "Aegis";
    private const string OldBrokerExe = "Aegis.Broker.exe";

    public static void Run()
    {
        if (!TokenService.IsCurrentProcessElevated()) return;

        RemoveOldService();
        DeleteOldData();
        DeleteOldInstallFolder();
    }

    private static void RemoveOldService()
    {
        var scm = Native.OpenSCManagerW(null, null, Native.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return;

        IntPtr service = IntPtr.Zero;
        try
        {
            service = Native.OpenServiceW(scm, OldServiceName,
                Native.SERVICE_STOP | Native.SERVICE_QUERY_STATUS | Native.DELETE);
            if (service == IntPtr.Zero) return;

            var status = new Native.SERVICE_STATUS();
            Native.ControlService(service, Native.SERVICE_CONTROL_STOP, ref status);
            Thread.Sleep(600);
            if (Native.DeleteService(service))
                TpmtLog.Info("已移除旧版代理服务：" + OldServiceName);
        }
        catch (Exception ex)
        {
            TpmtLog.Warn("移除旧版代理服务失败：" + ex.Message);
        }
        finally
        {
            if (service != IntPtr.Zero) Native.CloseServiceHandle(service);
            Native.CloseServiceHandle(scm);
        }
    }

    private static void DeleteOldData()
    {
        try
        {
            var oldData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), OldFolderName);
            if (Directory.Exists(oldData))
            {
                Directory.Delete(oldData, true);
                TpmtLog.Info("已删除旧版数据目录：" + oldData);
            }
        }
        catch (Exception ex)
        {
            TpmtLog.Debug("删除旧版数据目录失败：" + ex.Message);
        }

        try
        {
            var oldAppData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), OldFolderName);
            if (Directory.Exists(oldAppData))
            {
                Directory.Delete(oldAppData, true);
                TpmtLog.Info("已删除旧版用户配置：" + oldAppData);
            }
        }
        catch (Exception ex)
        {
            TpmtLog.Debug("删除旧版用户配置失败：" + ex.Message);
        }
    }

    private static void DeleteOldInstallFolder()
    {
        try
        {
            var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            var parent = Directory.GetParent(baseDir)?.FullName;
            if (parent == null) return;

            var oldFolder = Path.Combine(parent, OldFolderName);
            if (!File.Exists(Path.Combine(oldFolder, OldBrokerExe))) return;

            Directory.Delete(oldFolder, true);
            TpmtLog.Info("已删除旧版安装目录：" + oldFolder);
        }
        catch (Exception ex)
        {
            TpmtLog.Debug("删除旧版安装目录失败：" + ex.Message);
        }
    }
}
