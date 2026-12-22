using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.ComponentModel;
using System.Windows.Threading;
using System.Runtime.CompilerServices;
using GalaSoft.MvvmLight.Command;
using Dexa.Views;
using Dexa.Helpers;
using Else.PhoneMirror.Repositories;
using Else.PhoneMirror.ViewModels;

namespace Dexa.ViewModels
{
    public class TrayWindowViewModel : INotifyPropertyChanged
    {
        private ObservableCollection<Device> _devices;

        public ObservableCollection<Device> Devices
        {
            get => _devices;
            set
            {
                if (_devices != null)
                    _devices.CollectionChanged -= Devices_CollectionChanged;

                SetProperty(ref _devices, value);
                IsDeviceListEmpty = value.Count == 0;

                if (_devices != null)
                    _devices.CollectionChanged += Devices_CollectionChanged;
            }
        }

        private bool _isDeviceListEmpty;

        public bool IsDeviceListEmpty
        {
            get => _isDeviceListEmpty;
            set => SetProperty(ref _isDeviceListEmpty, value);
        }

        private AppSettings _settings;
        private readonly UpdateService _updateService;

        public bool HasUpdate => _updateService.HasUpdate;
        public string UpdateText => Texts.Get("UpdateReady", _updateService.NewVersion);
        public string? CurrentVersion => _updateService.CurrentVersion;

        // Odświeża licznik nagrywania i listę telefonów, dopóki okno jest otwarte.
        private readonly DispatcherTimer _liveRefresh = new() { Interval = TimeSpan.FromSeconds(1) };

        private bool _isKeyboardEnabled;
        public bool IsKeyboardEnabled
        {
            get => _isKeyboardEnabled;
            set
            {
                if (!SetProperty(ref _isKeyboardEnabled, value)) return;
                _settings.IsKeyboardEnabled = value;
                ApplySettings();
            }
        }

        private bool _isScreenOffEnabled;
        public bool IsScreenOffEnabled
        {
            get => _isScreenOffEnabled;
            set
            {
                if (!SetProperty(ref _isScreenOffEnabled, value)) return;
                _settings.IsScreenOffEnabled = value;
                ApplySettings();
            }
        }

        private bool _isAspectRatioUnlocked;
        public bool IsAspectRatioUnlocked
        {
            get => _isAspectRatioUnlocked;
            set
            {
                if (!SetProperty(ref _isAspectRatioUnlocked, value)) return;
                _settings.IsAspectRatioUnlocked = value;
                ApplySettings();
            }
        }

        private bool _isAudioEnabled;
        public bool IsAudioEnabled
        {
            get => _isAudioEnabled;
            set
            {
                if (!SetProperty(ref _isAudioEnabled, value)) return;
                _settings.IsAudioEnabled = value;
                ApplySettings();
            }
        }

        // Zmienia tylko napisy, więc działający podgląd i nagrywanie zostają nietknięte.
        public bool IsPolish
        {
            get => Texts.Current.IsPolish;
            set
            {
                if (Texts.Current.IsPolish == value) return;
                Texts.Current.IsPolish = value;
                _settings.Language = value ? "pl" : "en";
                _settings.Save();

                OnPropertyChanged();
                OnPropertyChanged(nameof(UpdateText));
                foreach (var device in Devices)
                    device.RefreshLanguage();
            }
        }

        private void ApplySettings()
        {
            _settings.Save();
            ScrCpyRunners.RestartAll();
        }

        public TrayWindowViewModel(UpdateService updateService)
        {
            _updateService = updateService;
            _updateService.UpdateAvailable += () =>
            {
                OnPropertyChanged(nameof(HasUpdate));
                OnPropertyChanged(nameof(UpdateText));
            };

            _settings = AppSettings.Load();
            _isKeyboardEnabled = _settings.IsKeyboardEnabled;
            _isScreenOffEnabled = _settings.IsScreenOffEnabled;
            _isAspectRatioUnlocked = _settings.IsAspectRatioUnlocked;
            _isAudioEnabled = _settings.IsAudioEnabled;

            _liveRefresh.Tick += (_, _) => OnLiveRefresh();

            _devices = new ObservableCollection<Device>(LoadDevices());
            _devices.CollectionChanged += Devices_CollectionChanged;
            IsDeviceListEmpty = _devices.Count == 0;

            RefreshDevicesCommand = new RelayCommand(RefreshDevices);
            ExitApplicationCommand = new RelayCommand(ExitApplication);
            ApplyUpdateCommand = new RelayCommand(_updateService.ApplyUpdate);
            TurnOnDeviceCommand = new RelayCommand<Device>(TurnOnDevice);
            ConnectWirelessCommand = new RelayCommand<Device>(ConnectWireless);
            TurnOffDeviceCommand = new RelayCommand<Device>(d => ScrCpyRunners.TurnOff(d));
            AskRemoveDeviceCommand = new RelayCommand<Device>(d => d.IsRemovalPending = true);
            CancelRemoveDeviceCommand = new RelayCommand<Device>(d => d.IsRemovalPending = false);
            RemoveDeviceCommand = new RelayCommand<Device>(RemoveDevice);
            ToggleFullscreenCommand = new RelayCommand<Device>(d => ScrCpyRunners.ToggleFullscreen(d));
            ToggleGameModeCommand = new RelayCommand<Device>(d => ScrCpyRunners.ToggleGameMode(d));
            ToggleRecordingCommand = new RelayCommand<Device>(d => ScrCpyRunners.ToggleRecording(d));
            ToggleOrientationCommand = new RelayCommand<Device>(d => ScrCpyRunners.ToggleOrientation(d));
            ShowDesktopCommand = new RelayCommand<Device>(d => ScrCpyRunners.ShowDesktop(d));
            ToggleAlwaysOnTopCommand = new RelayCommand<Device>(d => ScrCpyRunners.ToggleAlwaysOnTop(d));
        }

        private void Devices_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            IsDeviceListEmpty = Devices.Count == 0;
        }

        private void RefreshDevices()
        {
            var devices = LoadDevices();
            foreach (var device in devices)
                device.IsRemovalPending = false;
            Devices = new ObservableCollection<Device>(devices);
        }

        private static List<Device> LoadDevices() => DeviceRepository.GetDevices()
            .OrderByDescending(d => d.IsRunning)
            .ThenByDescending(d => d.IsAvailable)
            .ThenByDescending(d => d.LastUsage)
            .ToList();

        public void SetLiveRefresh(bool enabled) => _liveRefresh.IsEnabled = enabled;

        private void OnLiveRefresh()
        {
            foreach (var device in Devices.Where(d => d.IsRecording))
                device.RefreshRecordingText();

            // Kolejność zmieniamy tylko, gdy doszedł lub zniknął telefon — inaczej karty uciekałyby spod kursora.
            var devices = LoadDevices();
            if (!devices.ToHashSet().SetEquals(Devices))
                Devices = new ObservableCollection<Device>(devices);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        public RelayCommand RefreshDevicesCommand { get; private set; }
        public RelayCommand ExitApplicationCommand { get; private set; }
        public RelayCommand ApplyUpdateCommand { get; private set; }

        private void ExitApplication()
        {
            System.Windows.Application.Current.Shutdown();
        }

        public RelayCommand<Device> TurnOnDeviceCommand { get; private set; }
        public RelayCommand<Device> TurnOffDeviceCommand { get; private set; }
        public RelayCommand<Device> ToggleFullscreenCommand { get; private set; }
        public RelayCommand<Device> ToggleGameModeCommand { get; private set; }
        public RelayCommand<Device> ToggleRecordingCommand { get; private set; }
        public RelayCommand<Device> ToggleOrientationCommand { get; private set; }
        public RelayCommand<Device> ShowDesktopCommand { get; private set; }
        public RelayCommand<Device> ToggleAlwaysOnTopCommand { get; private set; }

        private void TurnOnDevice(Device device)
        {
            if (device == null) return;

            HideTrayWindow();
            // W tle: adb connect do niedostępnego telefonu potrafi trwać kilkanaście sekund
            Task.Run(() =>
            {
                if (device.IsRemoteConnection)
                    ScrCpy.ConnectWirelessTo(device.Name, device.IpAddress);

                ScrCpyRunners.TurnOn(device);
            });
        }

        public RelayCommand<Device> ConnectWirelessCommand { get; private set; }

        private void ConnectWireless(Device device)
        {
            HideTrayWindow();
            if (device != null && !string.IsNullOrEmpty(device.Name) && !string.IsNullOrEmpty(device.IpAddress))
            {
                ScrCpy.ConnectWireless(device.Name);
                ScrCpy.ConnectWirelessTo(device.Name, device.IpAddress);
            }
        }

        public RelayCommand<Device> AskRemoveDeviceCommand { get; private set; }
        public RelayCommand<Device> CancelRemoveDeviceCommand { get; private set; }
        public RelayCommand<Device> RemoveDeviceCommand { get; private set; }

        private void RemoveDevice(Device device)
        {
            if (device == null || string.IsNullOrEmpty(device.Name)) return;

            // Działający mirroring po rozłączeniu sam połączyłby telefon ponownie
            ScrCpyRunners.TurnOff(device);

            if (device.IsRemoteConnection)
                ScrCpy.DisconnectWireless(device.Name);

            DeviceRepository.Remove(device.Name);
            RefreshDevices();
        }

        private static void HideTrayWindow()
        {
            foreach (Window w in System.Windows.Application.Current.Windows)
            {
                if (w is TrayWindow)
                {
                    w.Hide();
                    return;
                }
            }
        }
    }
}
