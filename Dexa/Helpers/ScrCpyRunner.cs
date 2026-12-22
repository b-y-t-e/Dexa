using System.Diagnostics;
using System.IO;
using System.Threading;
using Dexa.Helpers;
using Else.PhoneMirror.Repositories;
using Else.PhoneMirror.ViewModels;

namespace Dexa;

public class ScrCpyRunner : IDisposable
{
    private Process? _scrCpyProcess;
    private IntPtr _scrCpyHwnd;
    private int _restartPending;
    private int _restartRequested;
    private string? _recordFile;
    private Stopwatch? _stopwatch;
    private int _reconnectAttempts;

    private const int ScrcpyExitDisconnected = 2;
    private const int MaxReconnectAttempts = 6;

    public bool IsRunning { get; private set; }
    public Device Device { get; }

    public ScrCpyRunner(Device device)
    {
        Device = device;
        KeyboardInterceptorWinForms.KeyboardEvent += OnKeyboardEvent;
        Start();
    }

    private void OnKeyboardEvent(KeyboardInterceptorWinForms.KeyboardEventArgs e)
    {
        LogMessage($"Otrzymano zdarzenie klawisza {e.KeyCode} dla okna 0x{e.WindowHandle.ToInt64():X}");

        if (!IsKeypressForScrCpyWindow(e.WindowHandle) || !e.IsKeyDown)
            return;

        HandleKeypress(e.KeyCode);
    }

    private bool IsKeypressForScrCpyWindow(IntPtr windowHandle)
    {
        return _scrCpyHwnd != IntPtr.Zero && windowHandle == _scrCpyHwnd;
    }

    private void HandleKeypress(int keyCode)
    {
        switch (keyCode)
        {
            case KeyboardInterceptorWinForms.VirtualKeys.F10:
                ToggleOrientation();
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.F11:
                // F11 already forwarded to scrcpy via hook passthrough — just sync state
                Device.IsFullscreen = !Device.IsFullscreen;
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.F9:
                ToggleGameMode();
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.F5:
                ToggleRecording();
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.F1:
                ShowHelp();
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.ESCAPE:
                CloseApplication();
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.HOME:
                ShowDesktop();
                break;

            case KeyboardInterceptorWinForms.VirtualKeys.F12:
                ToggleAlwaysOnTop();
                break;

            default:
                LogMessage($"Otrzymano nieobsługiwany klawisz o kodzie {keyCode}");
                break;
        }
    }

    public void ToggleOrientation()
    {
        LogMessage("Przełączanie orientacji ekranu");
        Task.Run(() => ScrCpy.ToggleScreenOrientation(Device.Name));
    }

    public void ToggleFullscreen()
    {
        LogMessage("Przełączanie trybu pełnoekranowego");
        Device.IsFullscreen = !Device.IsFullscreen;
        PostF11ToScrcpyWindow();
    }

    private void PostF11ToScrcpyWindow()
    {
        if (_scrCpyHwnd == IntPtr.Zero) return;
        const uint WM_KEYDOWN = 0x0100;
        const uint WM_KEYUP = 0x0101;
        const int VK_F11 = 0x7A;
        NativeWindowHelper.PostMessage(_scrCpyHwnd, WM_KEYDOWN, (IntPtr)VK_F11, (IntPtr)0x00570001);
        NativeWindowHelper.PostMessage(_scrCpyHwnd, WM_KEYUP,   (IntPtr)VK_F11, (IntPtr)0xC0570001);
    }

    public void ToggleGameMode()
    {
        LogMessage("Przełączanie trybu gamingowego");
        Device.IsGameMode = !Device.IsGameMode;
        ScheduleRestart();
    }

    private void ScheduleRestart()
    {
        if (Interlocked.CompareExchange(ref _restartPending, 1, 0) != 0)
            return;
        Task.Run(() =>
        {
            try { RestartScrcpy(forceKill: true); }
            finally
            {
                Interlocked.Exchange(ref _restartPending, 0);
            }
        });
    }

    // forceKill: false — zamyka okno i czeka na wyjście, żeby scrcpy domknęło plik nagrania
    private void RestartScrcpy(bool forceKill)
    {
        Interlocked.Exchange(ref _restartRequested, 1);
        DisposeProcess(clearRecording: false, forceKill: forceKill);
    }

    public void ToggleRecording()
    {
        if (Device.IsRecording)
        {
            this._recordFile = null;
            Device.IsRecording = false;
            Task.Run(() => RestartScrcpy(forceKill: false));
        }
        else
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
            {
                var saveFileDialog = new SaveFileDialog
                {
                    Title = "Save recording",
                    FileName =
                        $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{string.Join("_", Device.FriendlyName.Split(Path.GetInvalidFileNameChars()))}.mp4",
                    DefaultExt = ".mp4",
                    Filter = "Video files|*.mp4;*.mkv|All files|*.*"
                };

                var result = saveFileDialog.ShowDialog();
                if (result != DialogResult.OK)
                    return;

                this._recordFile = saveFileDialog.FileName;
                Device.IsRecording = true;
                Task.Run(() => RestartScrcpy(forceKill: false));
            });
        }
    }

    private void StopRecording()
    {
        this._recordFile = null;
        Device.IsRecording = false;
    }

    private void ShowHelp()
    {
        LogMessage("Wyświetlanie pomocy");
        // Implementacja wyświetlania pomocy
    }

    private void CloseApplication()
    {
        LogMessage("Zamykanie aplikacji");
        // Implementacja zamykania aplikacji
    }

    public void ShowDesktop()
    {
        LogMessage("Wyświetlanie pulpitu na urządzeniu");
        Task.Run(() => ScrCpy.ExecuteHome(Device.Name));
    }

    public void ToggleAlwaysOnTop()
    {
        LogMessage("Przełączanie trybu zawsze na wierzchu");
        Device.IsAlwaysOnTop = !Device.IsAlwaysOnTop;
        ApplyAlwaysOnTop(_scrCpyHwnd);
    }

    private void ApplyAlwaysOnTop(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        var insertAfter = Device.IsAlwaysOnTop ? NativeWindowHelper.HWND_TOPMOST : NativeWindowHelper.HWND_NOTOPMOST;
        NativeWindowHelper.SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0,
            NativeWindowHelper.SWP_NOMOVE | NativeWindowHelper.SWP_NOSIZE | NativeWindowHelper.SWP_NOACTIVATE);
    }

    public void Start()
    {
        if (IsRunning)
            return;
        IsRunning = true;
        StartScrcpyThread();
    }

    private void StartScrcpyThread()
    {
        var thread = new Thread(RunScrcpyProcess);
        thread.IsBackground = true;
        thread.Start();
    }

    private void RunScrcpyProcess(object state)
    {
        try
        {
            var maxRetries = 5;
            var retryCount = 0;

            while (IsRunning)
            {
                if (Device?.IsRunning != true)
                {
                    Thread.Sleep(1000);
                    continue;
                }

                try
                {
                    CleanupPreviousProcess();
                    // Nowy proces i tak startuje z aktualnymi ustawieniami — zaległe żądanie restartu
                    // przejęłoby późniejsze zamknięcie okna przez użytkownika
                    Interlocked.Exchange(ref _restartRequested, 0);
                    if (!StartNewScrcpyProcess())
                    {
                        retryCount++;
                        if (maxRetries == retryCount)
                        {
                            Stop();
                            break;
                        }
                    }
                    else
                    {
                        retryCount = 0;
                        _reconnectAttempts = 0;
                    }

                    ZmieńIkonęProcesu();
                    AudioResume();
                    WaitForProcessExit(() =>
                    {
                        NotifyDeviceStatus();
                    });

                    // Odczytaj exit code zanim proces zostanie zdisposowany
                    var exitCode = (_scrCpyProcess?.HasExited == true) ? _scrCpyProcess.ExitCode : -1;

                    if (!IsRunning)
                        break;

                    // Restart zlecony przez Dexa (nagrywanie, tryb gamingowy) — nie wyłączaj urządzenia
                    if (Interlocked.Exchange(ref _restartRequested, 0) == 1)
                    {
                        LogMessage("Restart scrcpy na żądanie");
                        continue;
                    }

                    if (exitCode == ScrcpyExitDisconnected && Device?.IsRunning == true)
                    {
                        _reconnectAttempts++;
                        if (_reconnectAttempts > MaxReconnectAttempts)
                        {
                            LogMessage($"Auto-reconnect: przekroczono limit prób ({MaxReconnectAttempts}), wyłączam urządzenie");
                            Stop();
                            break;
                        }
                        LogMessage($"Auto-reconnect: próba {_reconnectAttempts}/{MaxReconnectAttempts}");
                        PrepareReconnect();
                        DisposeProcess(clearRecording: false, forceKill: true);
                        continue;
                    }
                    else
                    {
                        Stop();
                        break;
                    }
                }
                catch (Exception ex)
                {
                    LogMessage(ex.Message);
                    DisposeProcess();
                }
            }
        }
        finally
        {
            IsRunning = false;
            DisposeProcess();
        }
    }

    private void NotifyDeviceStatus()
    {
        if (_stopwatch == null ||
            _stopwatch.Elapsed > TimeSpan.FromSeconds(30))
        {
            Device.InformRunning();
            DeviceRepository.UpdateRunData(Device);
            _stopwatch = Stopwatch.StartNew();
        }
    }

    private void PrepareReconnect()
    {
        var backoffSeconds = Math.Min(_reconnectAttempts, 4);
        LogMessage($"Auto-reconnect: oczekiwanie {backoffSeconds}s przed ponownym połączeniem");
        Thread.Sleep(TimeSpan.FromSeconds(backoffSeconds));

        if (!Device.IsRemoteConnection)
            return;

        // WiFi: odśwież połączenie adb przed ponownym startem scrcpy
        LogMessage($"Auto-reconnect: adb connect {Device.Name}");
        ScrCpy.RunAdb($"connect {Device.Name}");

        // Poczekaj aż urządzenie pojawi się w adb devices (max ~10s)
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(10) && IsRunning)
        {
            var online = ScrCpy.GetAllDevices().Any(d => d.Name == Device.Name);
            if (online)
            {
                LogMessage($"Auto-reconnect: urządzenie {Device.Name} ponownie online");
                return;
            }
            Thread.Sleep(500);
        }
        LogMessage($"Auto-reconnect: urządzenie {Device.Name} niedostępne po 10s, próba startu scrcpy mimo to");
    }

    private void Stop()
    {
        Device.Disable();
        DeviceRepository.UpdateRunData(Device);
    }

    private void ZmieńIkonęProcesu()
    {
        if (_scrCpyHwnd == IntPtr.Zero)
            return;

        // Zmiana ikony okna procesu
        var nowaIkona = IconHelper.GetAppIcon();
        IconHelper.ZmieńIkonęOkna(_scrCpyHwnd, nowaIkona);
    }

    private void CleanupPreviousProcess()
    {
        if (_scrCpyProcess != null)
            DisposeProcess();
    }

    private bool StartNewScrcpyProcess()
    {
        LogMessage("Uruchamianie procesu scrcpy");
        CreateScrCpyIcon();
        var startInfo = CreateProcessStartInfo();

        StartProcess(startInfo);

        WaitForWindowHandle();

        if (IsValidWindowHandle())
        {
            RegisterWindowForKeyboardEvents();
            ActivateWindow();
            return true;
        }
        else
        {
            DisposeProcess();
            return false;
        }
    }

    private void StartProcess(ProcessStartInfo startInfo)
    {
        _scrCpyProcess = Process.Start(startInfo);
        if (_scrCpyProcess == null) return;
        _scrCpyProcess.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                LogMessage($"scrcpy stderr: {e.Data}");
        };
        _scrCpyProcess.BeginErrorReadLine();
        try
        {
            _scrCpyProcess.PriorityClass = ProcessPriorityClass.AboveNormal;
        }
        catch
        {
        }
    }

    private static void CreateScrCpyIcon()
    {
        IconHelper.UstawIkonęWMenuStart(@"scrcpy\scrcpy.exe");
    }

    private ProcessStartInfo CreateProcessStartInfo()
    {
        var args = ScrCpy.BuildScrcpyArguments(
            Device,
            Device.DeviceWindow,
            _recordFile,
            Device.IsFullscreen,
            Device.IsGameMode);
        LogMessage($"scrcpy args: {args}");

        var startInfo = new ProcessStartInfo
        {
            FileName = @"scrcpy\scrcpy.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            Arguments = args
        };

        if (!Device.IsFullscreen)
            startInfo.WindowStyle = ProcessWindowStyle.Minimized;

        return startInfo;
    }

    private void WaitForWindowHandle()
    {
        var stopwatch = Stopwatch.StartNew();
        const int maxWaitTimeSeconds = 30;

        while (_scrCpyHwnd == IntPtr.Zero &&
               _scrCpyProcess?.HasExited == false &&
               stopwatch.Elapsed < TimeSpan.FromSeconds(maxWaitTimeSeconds))
        {
            _scrCpyHwnd = _scrCpyProcess?.MainWindowHandle ?? IntPtr.Zero;
            Thread.Sleep(5);
        }
    }

    private bool IsValidWindowHandle()
    {
        return _scrCpyHwnd != IntPtr.Zero && !_scrCpyProcess.HasExited;
    }

    private void RegisterWindowForKeyboardEvents()
    {
        KeyboardInterceptorWinForms.AddWindowHandle(_scrCpyHwnd);
    }

    private void ActivateWindow()
    {
        LogMessage($"Aktywacja okna scrcpy (hwnd: 0x{_scrCpyHwnd.ToInt64():X})");

        // Przywróć i pokaż okno
        NativeWindowHelper.ShowWindow(_scrCpyHwnd, NativeWindowHelper.SW_RESTORE);
        NativeWindowHelper.ShowWindow(_scrCpyHwnd, NativeWindowHelper.SW_SHOW);

        // Próba ustawienia na pierwszym planie
        if (NativeWindowHelper.SetForegroundWindow(_scrCpyHwnd))
        {
            LogMessage("Okno scrcpy zostało aktywowane pomyślnie");
        }
        else
        {
            LogMessage("Nie udało się aktywować okna scrcpy");
            TryAlternativeWindowActivation();
        }

        ApplyAlwaysOnTop(_scrCpyHwnd);
    }

    private void TryAlternativeWindowActivation()
    {
        if (NativeWindowHelper.ShowWindowAsync(_scrCpyHwnd, NativeWindowHelper.SW_SHOWNORMAL))
        {
            LogMessage("Alternatywna metoda aktywacji okna zakończona sukcesem");
            Thread.Sleep(100);
            NativeWindowHelper.SetForegroundWindow(_scrCpyHwnd);
        }
    }

    private void WaitForProcessExit(Action action)
    {
        while (true)
        {
            Thread.Sleep(500);

            if (_scrCpyProcess == null ||
                _scrCpyProcess.HasExited ||
                !IsRunning)
            {
                LogMessage("Proces scrcpy zakończył działanie");
                break;
            }

            // Track position in memory every 500ms so DisposeProcess has the latest value.
            // Disk write is throttled inside action() to every 30s.
            SaveWindowPosition(_scrCpyHwnd);
            action();
        }
    }

    private void DisposeProcess(bool clearRecording = true, bool forceKill = true)
    {
        var (scrCpyHwnd, scrCpyProcess) = RemoveReferencesToProcess();
        SaveWindowPosition(scrCpyHwnd);
        DeviceRepository.UpdateRunData(Device);
        if (clearRecording)
            StopRecording();
        AudioPause(scrCpyProcess);
        UnregisterWindowFromKeyboardEvents(scrCpyHwnd);
        CloseScrcpyProcess(scrCpyProcess, forceKill);
    }

    private void SaveWindowPosition(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || Device.IsFullscreen) return;
        var windowInfo = WindowInfoUtils.GetWindowInfo(hwnd);
        if (windowInfo?.State != FormWindowState.Normal) return;

        Device.DeviceWindow = new DeviceWindow
        {
            X = windowInfo.Bounds.X,
            Y = windowInfo.Bounds.Y,
            Width = windowInfo.Bounds.Width,
            Height = windowInfo.Bounds.Height,
            WindowState = windowInfo.State
        };
        LogMessage($"Zapis pozycji okna: {windowInfo.Bounds.Width}x{windowInfo.Bounds.Height} @ {windowInfo.Bounds.X},{windowInfo.Bounds.Y}");
    }

    private (IntPtr scrCpyHwnd, Process? scrCpyProcess) RemoveReferencesToProcess()
    {
        var scrCpyHwnd = _scrCpyHwnd;
        var scrCpyProcess = _scrCpyProcess;
        _scrCpyHwnd = IntPtr.Zero;
        _scrCpyProcess = null;
        return (scrCpyHwnd, scrCpyProcess);
    }

    private void AudioPause(Process? scrCpyProcess)
    {
        if (scrCpyProcess == null)
            return;

        var isMediaPlaying = ScrCpy.IsMediaPlay(this.Device?.Name);
        Device?.UpdateMediaPlaying(isMediaPlaying);
        DeviceRepository.UpdateRunData(this.Device);

        if (isMediaPlaying)
            ScrCpy.MediaPause(this.Device?.Name);
    }

    private void AudioResume()
    {
        if (Device.DeviceMedia?.WasMediaPlaying == true &&
            Device.DeviceMedia?.GetTimeSinceMediaPaused() < TimeSpan.FromMinutes(5))
        {
            ScrCpy.MediaPlay(this.Device?.Name);
            Device.ResetMedia();
            DeviceRepository.UpdateRunData(Device);
        }
    }

    private void UnregisterWindowFromKeyboardEvents(IntPtr scrCpyHwnd)
    {
        if (scrCpyHwnd != IntPtr.Zero)
            KeyboardInterceptorWinForms.RemoveWindowHandle(scrCpyHwnd);
    }

    private void CloseScrcpyProcess(Process? _scrCpyProcess, Boolean waitForExit = true)
    {
        if (_scrCpyProcess == null)
            return;

        LogMessage("Zamykanie procesu scrcpy");

        try
        {
            CloseMainWindow(_scrCpyProcess);
            if (waitForExit)
                EnsureProcessTerminated(_scrCpyProcess);
            else
                WaitProcessTerminated(_scrCpyProcess);
        }
        catch (Exception ex)
        {
            LogMessage($"Wyjątek podczas zamykania procesu: {ex.Message}");
        }
        finally
        {
            _scrCpyProcess?.Dispose();
            _scrCpyProcess = null;
        }
    }

    private void CloseMainWindow(Process _scrCpyProcess)
    {
        _scrCpyProcess.CloseMainWindow();
    }

    private void EnsureProcessTerminated(Process _scrCpyProcess)
    {
        if (!_scrCpyProcess.HasExited)
        {
            _scrCpyProcess.Kill(true);
            _scrCpyProcess.WaitForExit2(200);
        }
    }
    private void WaitProcessTerminated(Process _scrCpyProcess)
    {
        if (!_scrCpyProcess.HasExited)
        {
            _scrCpyProcess.WaitForExit2(99999);
        }
    }

    private void LogMessage(string message)
    {
        FileLogger.Log($"ScrCpyRunner [{Device?.Name}]: {message}");
    }

    public void RestartProcess()
    {
        Interlocked.Exchange(ref _restartRequested, 1);
        DisposeProcess();
    }

    public void Dispose()
    {
        DisposeProcess();
        Stop();
        KeyboardInterceptorWinForms.KeyboardEvent -= OnKeyboardEvent;
    }
}
