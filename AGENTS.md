# Dexa — Claude Code onboarding

## Czym jest Dexa

WPF tray application (C#, .NET) do zarządzania urządzeniami Android z systemowego zasobnika.
Funkcje: mirroring ekranu (przez scrcpy), audio passthrough, auto-rotate, zarządzanie wieloma urządzeniami.

## Jak budować

### Dexa (C#)
```
dotnet build Dexa/Dexa.csproj
```

### scrcpy (C, MSYS2 MINGW64)
scrcpy jest dołączone jako patched binary w `Dexa/scrcpy/`. Rebuild tylko gdy zmieniasz patche.

```powershell
$bash = "C:\tools\msys64\usr\bin\bash.exe"
$buildDir = "D:/work/sources/scrcpy-src/build-dexa"
& $bash --login -c "export MSYSTEM=MINGW64 && source /etc/profile && ninja -C '$buildDir'"
Copy-Item "$buildDir\app\scrcpy.exe" "Dexa\scrcpy\scrcpy.exe" -Force
dotnet build Dexa/Dexa.csproj   # WYMAGANE — kopiuje scrcpy.exe do bin/Debug
```

**Ważne:** Dexa uruchamia scrcpy z `bin\Debug\net10.0-windows\scrcpy\`, nie z `Dexa\scrcpy\`.
Po każdej zmianie scrcpy.exe trzeba też przebudować Dexa, żeby nowy exe trafił do bin.

Pełna instrukcja (setup meson, zależności): patrz `D:\work\sources\scrcpy-src\scrcpy-patches.md`.

**Krytyczne:** scrcpy musi być zbudowane z `-Dportable=true` — bez tego szuka `scrcpy-server`
pod ścieżką instalacji MSYS2 zamiast obok `scrcpy.exe`.

## Release i auto-update

- `python deploy.py` — podbija patch w `version.txt`, commituje, pushuje tag `vX.Y.Z`
- `python publish_site.py` — stronę (`index.html`) i instalator z GitHub Release wysyła przez FTP na
  https://else.net.pl/dexa/ i https://greysource.eu/dexa/; `deploy.py` uruchamia to sam po wydaniu,
  `--page-only` wysyła samą stronę. Dostęp w `.env` (poza gitem, wzór w `.env.example`)
- `.github/workflows/release.yml` — na tagu: `dotnet publish` → `vpk pack --packId Dexa` → GitHub Release
  (`Dexa-win-Setup.exe`, `*-full.nupkg`, `releases.win.json`)
- `Helpers/UpdateService` — Velopack `GithubSource` (repo musi być publiczne), sprawdza co 10 min,
  pobiera w tle; restart dopiero po kliknięciu „Restart and update” w oknie tray (nie przerywa mirroringu)

## Architektura

```
App.xaml.cs                  — entry point, DeviceWatcherThread (10s poll)
  └─ ScrCpyRunner            — jeden per urządzenie, zarządza procesem scrcpy
       ├─ BuildScrcpyArguments (ScrCpy.cs) — buduje argumenty CLI
       ├─ SaveWindowPosition  — zapis pozycji okna przy zamknięciu
       └─ KeyboardInterceptorWinForms — globalny hook klawiszy (F9/F10/F11/F5)

Repositories/DeviceRepository — persystencja urządzeń (JSON)
Helpers/AppSettings           — konfiguracja aplikacji (JSON, z cache'owaniem)
Helpers/WindowInfoUtils       — ValidateWindowBounds, GetWindowInfo, SetWindowInfo
Entites/Device                — model urządzenia (DeviceWindow, DeviceMedia)
```

## Przepływ: uruchamianie scrcpy

1. `ScrCpyRunner` odpytuje co 1s czy `Device.IsRunning`
2. `BuildScrcpyArguments` — składa argumenty: serial, title, pozycja okna (z `Device.DeviceWindow`),
   opcje trybu (RATIO FREE → `--no-auto-resize --auto-rotate-on-resize`)
3. Scrcpy startuje z `--window-x/y/width/height` — okno pojawia się od razu w dobrej pozycji
4. `WaitForProcessExit` (500ms poll) → `NotifyDeviceStatus` co 30s
5. Przy zamknięciu: `SaveWindowPosition` zapisuje pozycję do `Device.DeviceWindow`

## Patche scrcpy

Źródła: `D:\work\sources\scrcpy-src` (v5.1, gałąź `dexa-patches` zrebase’owana na tag `v5.1`)
Dokumentacja patchów: `D:\work\sources\scrcpy-src\scrcpy-patches.md`

Aktywne patche:
- **`--no-auto-resize`** — blokuje automatyczne zmienianie rozmiaru okna przy rotacji urządzenia
- **`--auto-rotate-on-resize`** — gdy użytkownik zmienia rozmiar okna, po 1s debounce obraca telefon przez ADB

Przy upgrade scrcpy: w scrcpy-src `git fetch --tags && git rebase <nowy-tag>` na gałęzi `dexa-patches`, podmienić `Dexa/scrcpy/scrcpy-server` oraz DLL-e (FFmpeg/SDL/libusb/adb) na wersje z oficjalnego `scrcpy-win64-<tag>.zip` (server musi zgadzać się z klientem, a major wersje DLL z tymi, które linkuje build MSYS2 — sprawdź `objdump -p scrcpy.exe | grep "DLL Name"`; przy zmianie nazw DLL zaktualizuj `Dexa.csproj` oraz krok „Verify bundled scrcpy” w `.github/workflows/release.yml`), rebuild.

## Konwencje

- Ostrzeżenia nullable są preistniejące — nie dodawaj nowych, nie naprawiaj masowo
- Namespaces są niespójne (legacy `Else.PhoneMirror.*` w encjach i kilku helperach) — nie mieszać
  nowych zmian z namespace refactoringiem
- Każda zmiana: `dotnet build` dla weryfikacji przed commitem
- Teksty interfejsu tylko przez `Helpers/Texts.cs` (tabela en/pl): w XAML `{helpers:Text Klucz}`, w kodzie
  `Texts.Get("Klucz")`; domyślnie język Windows, wybór w `AppSettings.Language`
- Strona `index.html`: tekst polski w HTML, angielski obok w `data-en` / `data-en-<atrybut>`, w skrypcie `tr(pl, en)`;
  nazwy opcji na stronie mają być takie same jak w `Texts.cs`
- Logi do pliku przez `FileLogger.Log(...)` — nie Console.WriteLine
