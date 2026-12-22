using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using GpsTrackerPc.App.Infrastructure;
using GpsTrackerPc.Core.Appearance;
using GpsTrackerPc.Core.Settings;
using GpsTrackerPc.Core.Updates;

namespace GpsTrackerPc.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\GpsTrackerPc-SingleInstance";
    private const string ActivateEventName = @"Local\GpsTrackerPc-Activate";
    private const long MaxCrashLogBytes = 1024 * 1024;
    private static readonly object CrashLogGate = new();
    private static string? _lastCrashKey;
    private static DateTime _lastCrashAtUtc;
    private bool _crashReported;
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _activateEvent;

    /// <summary>設定的本機資料夾無法使用時，這裡會有提示文字，主視窗載入後顯示。</summary>
    public static string? StartupDataDirectoryWarning { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        // 先註冊例外攔截，任何視窗開啟前的錯誤也要留下記錄。
        DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        if (!AcquireSingleInstance(e.Args))
        {
            Shutdown();
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        ThreadPool.RegisterWaitForSingleObject(
            _activateEvent,
            (_, _) => Dispatcher.BeginInvoke(() => Windows.OfType<MainWindow>().FirstOrDefault()?.ShowFromTray()),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        // 剛安裝的新版本連續啟動失敗（首頁一直沒載入成功）時，自動換回上一個版本。
        var executable = UpdateInstaller.CurrentExecutablePath;
        if (UpdateInstaller.RollbackIfStartupKeepsFailing(executable, () =>
                Process.Start(new ProcessStartInfo(executable)
                {
                    UseShellExecute = true,
                    Arguments = "--restarted-for-update",
                })))
        {
            Shutdown();
            return;
        }

        ThemeManager.Apply(new ThemeSettingsStore(AppPaths.ThemeFile).Load());

        // 本機資料夾可在設定畫面指定；必須在主視窗建立前套用，同步與網頁對應才會用新路徑。
        var storage = new StorageSettingsStore(AppPaths.StorageSettingsFile).Load();
        if (!string.IsNullOrWhiteSpace(storage.DataDirectory))
        {
            if (!AppPaths.TryApplyDataDirectory(storage.DataDirectory, out var error))
            {
                StartupDataDirectoryWarning =
                    $"設定的本機資料夾無法使用，已改用預設資料夾：\n{AppPaths.DefaultDataDirectory}\n\n" +
                    $"原因：{error}\n\n紀錄清單可能是空的，請到設定畫面重新選擇資料夾。";
            }
        }

        // 上次更新留下的 .old 不在這裡刪：要等新版本真的啟動成功，
        // 由主視窗在網頁載入完成後呼叫 UpdateInstaller.CleanupOldVersion。

        base.OnStartup(e);
    }

    /// <summary>
    /// 只允許一個實例。更新／回復重啟時新舊行程會短暫重疊，帶 --restarted-for-update
    /// 的新行程會等舊行程結束再接手。
    /// </summary>
    private bool AcquireSingleInstance(string[] args)
    {
        _singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            SingleInstanceMutexName,
            out var created);
        if (created)
        {
            return true;
        }

        var restartedForUpdate = args.Any(argument =>
            string.Equals(argument, "--restarted-for-update", StringComparison.OrdinalIgnoreCase));
        if (restartedForUpdate)
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed < TimeSpan.FromSeconds(20))
            {
                Thread.Sleep(250);
                try
                {
                    if (_singleInstanceMutex.WaitOne(0))
                    {
                        return true;
                    }
                }
                catch (AbandonedMutexException)
                {
                    // 舊行程沒釋放就結束（例如當掉）；此時已取得擁有權。
                    return true;
                }
            }
        }

        _singleInstanceMutex.Dispose();
        _singleInstanceMutex = null;

        // 叫已開啟的視窗出來（可能縮在系統匣，不好找）；舊版沒有這個訊號時才跳提示。
        if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var activate))
        {
            using (activate)
            {
                activate.Set();
            }

            return false;
        }

        MessageBox.Show(
            "GPS Tracker PC 已經在執行中，請使用已開啟的視窗。",
            "程式已在執行",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        return false;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // 不是目前執行緒持有時忽略。
        }

        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        _activateEvent?.Dispose();
        base.OnExit(e);
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("UI 執行緒未處理例外", e.Exception);

        // 不要讓程式直接消失：記錄後攔下來，並提示使用者記錄檔位置。
        e.Handled = true;

        if (_crashReported)
        {
            return;
        }

        _crashReported = true;
        try
        {
            MessageBox.Show(
                "程式發生未預期的錯誤，已寫入記錄檔：\n\n" +
                AppPaths.CrashLogFile +
                "\n\n畫面可能不太正常，建議關閉程式後重新啟動。",
                "發生錯誤",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (Exception)
        {
            // 連提示都失敗時至少已經留下記錄。
        }
    }

    private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            WriteCrashLog("非 UI 執行緒未處理例外", exception);
        }
    }

    private static void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCrashLog("未觀察的工作例外", e.Exception);
        e.SetObserved();
    }

    private static void WriteCrashLog(string source, Exception exception)
    {
        try
        {
            lock (CrashLogGate)
            {
                // 同一個錯誤 30 秒內只記一次（例如 WebView2 掛掉後計時器每 0.5 秒失敗一次）。
                var key = exception.GetType().FullName + "|" + exception.Message;
                var now = DateTime.UtcNow;
                if (key == _lastCrashKey && now - _lastCrashAtUtc < TimeSpan.FromSeconds(30))
                {
                    return;
                }

                _lastCrashKey = key;
                _lastCrashAtUtc = now;

                Directory.CreateDirectory(AppPaths.Root);
                var log = new FileInfo(AppPaths.CrashLogFile);
                if (log.Exists && log.Length > MaxCrashLogBytes)
                {
                    // 只保留一份舊記錄（crash.log.1），總共最多約 2 MB。
                    File.Move(log.FullName, log.FullName + ".1", overwrite: true);
                }

                var entry =
                    $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {source}{Environment.NewLine}" +
                    exception + Environment.NewLine + Environment.NewLine;
                File.AppendAllText(AppPaths.CrashLogFile, entry, Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // 寫記錄失敗時不要再丟出新的例外。
        }
    }
}
