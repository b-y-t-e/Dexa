using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using Binding = System.Windows.Data.Binding;

namespace Dexa.Helpers
{
    /// <summary>
    /// Wszystkie teksty interfejsu po angielsku i po polsku. W XAML: {helpers:Text Klucz}, w kodzie: Texts.Get("Klucz").
    /// Bez wyboru użytkownika obowiązuje język systemu Windows (polski albo angielski).
    /// </summary>
    public sealed class Texts : INotifyPropertyChanged
    {
        private static readonly Dictionary<string, (string En, string Pl)> Table = new()
        {
            ["ExitDexa"] = ("Exit Dexa", "Zamknij Dexę"),
            ["EmptyTitle"] = ("Connect your phone", "Podłącz telefon"),
            ["EmptyHint"] = (
                "Turn on USB debugging in the phone's developer options, plug it in with a cable and accept the prompt on its screen.",
                "Włącz debugowanie USB w opcjach programisty telefonu, podłącz go kablem i zaakceptuj pytanie na jego ekranie."),

            ["StatusMirroring"] = ("Mirroring · {0}", "Podgląd działa · {0}"),
            ["StatusReady"] = ("Ready · {0}", "Gotowy · {0}"),
            ["StatusOffline"] = ("Offline · {0}", "Niedostępny · {0}"),
            ["StatusOfflineUsb"] = ("Offline · connect with USB", "Niedostępny · podłącz kabel USB"),
            ["StatusUnauthorized"] = ("Allow USB debugging on the phone", "Zezwól w telefonie na debugowanie USB"),
            ["StatusFailed"] = ("Couldn't start, check the phone", "Błąd startu, sprawdź telefon"),

            ["Mirror"] = ("Mirror", "Pokaż"),
            ["Connect"] = ("Connect", "Połącz"),
            ["Stop"] = ("Stop", "Zatrzymaj"),
            ["StopTip"] = ("Stop mirroring", "Zatrzymaj podgląd ekranu"),
            ["Wifi"] = ("Switch to Wi-Fi", "Przełącz na Wi-Fi"),
            ["WifiTip"] = (
                "Switch this phone to Wi-Fi, so you can unplug the cable",
                "Przełącz ten telefon na Wi-Fi, żeby można było odłączyć kabel"),
            ["RemoveFromList"] = ("Remove from the list", "Usuń z listy"),
            ["RemoveWifiTip"] = ("Disconnect Wi-Fi and remove from the list", "Rozłącz Wi-Fi i usuń z listy"),
            ["Remove"] = ("Remove", "Usuń"),
            ["Cancel"] = ("Cancel", "Anuluj"),

            ["Record"] = ("Record", "Nagraj"),
            ["RecordStarting"] = ("Starting…", "Uruchamianie…"),
            ["Recording"] = ("Recording {0}", "Nagranie {0}"),
            ["RecordTip"] = ("Record the phone screen to a file (F5)", "Nagraj ekran telefonu do pliku (F5)"),
            ["RecordStopTip"] = ("Stop recording and save the file (F5)", "Zakończ nagrywanie i zapisz plik (F5)"),
            ["Fullscreen"] = ("Fullscreen", "Pełny ekran"),
            ["FullscreenTip"] = ("Fullscreen (F11)", "Pełny ekran (F11)"),
            ["Rotate"] = ("Rotate", "Obróć"),
            ["RotateTip"] = ("Rotate the phone screen (F10)", "Obróć ekran telefonu (F10)"),
            ["Home"] = ("Home", "Ekran główny"),
            ["HomeTip"] = ("Go to the phone home screen (Home)", "Przejdź do ekranu głównego telefonu (Home)"),
            ["OnTop"] = ("On top", "Na wierzchu"),
            ["OnTopTip"] = ("Keep the window above other windows (F12)", "Trzymaj okno nad innymi oknami (F12)"),
            ["GameMode"] = ("Game mode", "Tryb gry"),
            ["GameModeTip"] = (
                "Lower resolution for less delay (F9). Restarts mirroring.",
                "Niższa rozdzielczość, mniejsze opóźnienie (F9). Uruchamia podgląd od nowa."),

            ["Sound"] = ("Sound", "Dźwięk"),
            ["SoundPc"] = ("PC", "Komputer"),
            ["SoundPhone"] = ("Phone", "Telefon"),
            ["SoundTip"] = (
                "PC: sound plays on the computer and the phone is muted.\nPhone: sound stays on the phone.\nChanging this restarts mirroring.",
                "Komputer: dźwięk gra na komputerze, a telefon jest wyciszony.\nTelefon: dźwięk zostaje w telefonie.\nZmiana uruchamia podgląd od nowa."),
            ["PhoneScreen"] = ("Phone screen", "Ekran telefonu"),
            ["ScreenOn"] = ("On", "Włączony"),
            ["ScreenOff"] = ("Off", "Wygaszony"),
            ["PhoneScreenTip"] = (
                "On: the phone screen stays on while mirroring.\nOff: the phone screen goes dark, you see the image only on the computer.\nChanging this restarts mirroring.",
                "Włączony: ekran telefonu świeci podczas podglądu.\nWygaszony: ekran telefonu gaśnie, obraz widać tylko na komputerze.\nZmiana uruchamia podgląd od nowa."),
            ["Keyboard"] = ("Keyboard", "Klawiatura"),
            ["KeyboardVirtual"] = ("Virtual", "Wirtualna"),
            ["KeyboardPhysical"] = ("Physical", "Fizyczna"),
            ["KeyboardTip"] = (
                "Virtual: you type from the computer, the phone still shows its on-screen keyboard.\nPhysical: the phone sees the computer keyboard as a real one (no on-screen keyboard, gamepad supported).\nChanging this restarts mirroring.",
                "Wirtualna: piszesz z komputera, a telefon nadal pokazuje klawiaturę ekranową.\nFizyczna: telefon widzi klawiaturę komputera jako prawdziwą (bez klawiatury ekranowej, działa też pad).\nZmiana uruchamia podgląd od nowa."),
            ["WindowShape"] = ("Window shape", "Kształt okna"),
            ["ShapeLocked"] = ("Locked", "Stały"),
            ["ShapeFree"] = ("Free", "Dowolny"),
            ["WindowShapeTip"] = (
                "Locked: the window keeps the proportions of the phone screen.\nFree: resize the window freely, the phone rotates to match its shape.\nChanging this restarts mirroring.",
                "Stały: okno zachowuje proporcje ekranu telefonu.\nDowolny: zmieniasz rozmiar okna swobodnie, a telefon obraca się do jego kształtu.\nZmiana uruchamia podgląd od nowa."),
            ["Language"] = ("Language", "Język"),

            ["UpdateReady"] = ("Version {0} is ready", "Wersja {0} jest gotowa"),
            ["UpdateNow"] = ("Restart and update", "Zaktualizuj i uruchom"),
            ["UpdateTip"] = (
                "The new version is already downloaded. Dexa will restart to install it.",
                "Nowa wersja jest już pobrana. Dexa zamknie się, zainstaluje ją i uruchomi ponownie."),

            ["SaveRecordingTitle"] = ("Save recording", "Zapisz nagranie"),
            ["VideoFiles"] = ("Video files", "Pliki wideo"),
            ["AllFiles"] = ("All files", "Wszystkie pliki"),
            ["AlreadyRunning"] = (
                "Dexa is already running. You will find it in the system tray, next to the clock.",
                "Dexa już działa. Znajdziesz ją w zasobniku systemowym, obok zegara."),
            ["UnhandledException"] = ("Unhandled exception: {0}", "Nieobsłużony błąd: {0}")
        };

        public static Texts Current { get; } = new();

        private bool _isPolish = (AppSettings.Load().Language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "pl";

        public bool IsPolish
        {
            get => _isPolish;
            set
            {
                if (_isPolish == value) return;
                _isPolish = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
            }
        }

        public string this[string key] => _isPolish ? Table[key].Pl : Table[key].En;

        public static string Get(string key, params object?[] args) =>
            args.Length == 0 ? Current[key] : string.Format(Current[key], args);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>Tekst z <see cref="Texts"/>, który sam zmienia się po przełączeniu języka.</summary>
    public sealed class TextExtension(string key) : MarkupExtension
    {
        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            _ = Texts.Get(key); // literówka w kluczu ma się wysypać od razu, a nie dać pusty napis
            return new Binding($"[{key}]") { Source = Texts.Current, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
        }
    }
}
