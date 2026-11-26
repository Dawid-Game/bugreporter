# Rubens Bug Reporter

Zgłoszenia błędów prosto z gry na board w Organizerze (`rubensgames.dev`), z możliwością odtworzenia buga w edytorze Unity na savie gracza.

**Gracz** naciska `F8` (albo przycisk w menu gry) → wpisuje tytuł, opis, opcjonalnie e-mail → *Send report*.
**Na serwer leci:** zrzut ekranu (zrobiony zanim pojawi się okienko, zmniejszony do 1080p), `Player.log` i `Player-prev.log`, ostatnie crashe, wszystkie save'y ze wskazaniem bieżącego, specyfikacja sprzętu i systemu, nazwa i wersja gry, nick i profil Steam.
**W Organizerze** powstaje task na boardzie gry (np. `OVERTAKE BUG REPORT`) z opisem, danymi i plikami w załącznikach. Usunięcie taska usuwa zgłoszenie z serwera.
**W Unity** okno *Bug Reports* pokazuje zgłoszenia i jednym przyciskiem uruchamia grę na savie gracza.

## Instalacja

Package Manager ▸ `+` ▸ *Add package from git URL*:

```
https://github.com/Dawid-Game/bugreporter.git
```

Konkretna wersja: dopisz `#v0.1.0`. Wymaga Unity 2021.3 lub nowszego.

## Podłączenie gry (raz na projekt)

1. `Tools ▸ Rubens Bug Reporter ▸ Setup`.
2. Zaloguj się kontem z panelu (`rubensgames.dev/dashboard`) albo wklej klucz agenta.
3. Wpisz nazwę boarda (np. `OVERTAKE BUG REPORT`) i kliknij **Utwórz / podłącz board**. Jeśli boarda nie ma, zostanie założony.
   Powstaje `Assets/Resources/RubensBugReporterSettings.asset` — commitujemy go razem z projektem.
4. **Wyślij testowe zgłoszenie** — na boardzie powinien pojawić się task.
5. (opcjonalnie) **Zainstaluj skille agentów** — agent AI dostaje instrukcje integracji, zmiany wyglądu i odtwarzania zgłoszeń.

Od tej chwili `F8` w grze otwiera okno zgłoszenia.

## Integracja z grą

```csharp
using RubensGames.BugReporting;

// przycisk w menu
BugReporter.Open();

// który save jest bieżący (ścieżka pliku, nazwa pliku albo nazwa slotu)
BugReporter.CurrentSaveProvider = () => SaveSystem.CurrentSlotPath;

// zapisz stan gry tuż przed zgłoszeniem, żeby save odpowiadał temu, co widzi gracz
BugReporter.Opening += () => SaveSystem.SaveNow();

// dodatkowe dane w tasku i dodatkowe pliki
BugReporter.Collecting += draft =>
{
    draft.Custom["Tryb"] = GameMode.Current.ToString();
    draft.AddFile("replay.json", Encoding.UTF8.GetBytes(replayJson));
};

// blokada sterowania gry, kiedy okno jest otwarte
if (BugReporter.IsOpen) return;

// gra uruchomiona w edytorze na save ze zgłoszenia
if (BugReplay.IsActive && BugReplay.CurrentSave != "") SaveSystem.LoadSlot(BugReplay.CurrentSave);
```

Nick i SteamID są wykrywane same (Steamworks.NET i Facepunch.Steamworks). Inne źródło: `BugReporter.SetPlayer(nick, steamId)`.

### Gdzie są save'y

Domyślnie: wszystkie pliki z `Application.persistentDataPath` poza logami i folderem `Unity/`.
Zmienisz to w ustawieniach (*Save files*): lista folderów, wzorzec nazw, wykluczenia, limit rozmiaru.
Save'y, które nie są plikami (np. PlayerPrefs): `draft.AddSaveEntry("prefs.json", bytes)` w zdarzeniu `Collecting`.

## Wygląd okienka

Trzy poziomy, od najprostszego:

1. **Własny arkusz USS** (kolory, czcionki, rozmiary) — przypisz w ustawieniach *Custom Style*. Zmienne `--rgbr-*` w `Runtime/Resources/RubensBugReporter/BugReportStyle.uss`.
2. **Własny układ UXML** — *Custom Layout*; nazwy elementów (`rgbr-title`, `rgbr-send`…) muszą zostać.
3. **Całkiem własne okno** (np. uGUI) — prefab z komponentem implementującym `IBugReportView` w *Custom View Prefab*.

Szczegóły: skill `bug-reporter-custom-ui`.

## Odtwarzanie zgłoszeń w edytorze

`Tools ▸ Rubens Bug Reporter ▸ Bug Reports`:

- **▶ Graj na tym save** — pobiera zgłoszenie, odkłada Twoje save'y do kopii, wgrywa save'y gracza, uruchamia Play Mode.
- **Wgraj save (bez Play)** — to samo bez uruchamiania gry.
- **Pobierz pliki** — wszystko trafia do `Library/RubensBugReports/<board>/<task>/` (logi, zrzut, `saves/`, `crashes/`, `report.json`).
- **Przywróć moje save'y** — usuwa save'y gracza i przywraca Twoje. Opcja na dole okna robi to sama po wyjściu z Play Mode.

## Tłumaczenie tekstów

Teksty okna są w ustawieniach (*Form ▸ Texts*). Tłumaczenie w locie:

```csharp
BugReporter.Localize = (key, english) => MyLocalization.Get("bugreport." + key, english);
```

## Prywatność

Okno informuje gracza, co jest wysyłane, i linkuje politykę prywatności (`privacyUrl`). Zrzut ekranu można odznaczyć. E-mail jest opcjonalny.
Pliki zgłoszeń leżą na serwerze poza dostępem publicznym — otwiera je tylko zalogowany członek zespołu.

## Jak to działa

| Co | Gdzie |
|---|---|
| Wysyłka z gry | `POST <serwer>/bugs/api.php?action=submit&board=<id>` z nagłówkiem `X-Bug-Key` (klucz boarda z ustawień) |
| Format paczki | `RGBR1\n` + długość nagłówka (uint32 LE) + JSON `{report, files}` + pliki jeden za drugim |
| Limity | 46 MB na zgłoszenie, 6 zgłoszeń / 10 min z jednego adresu |
| Lista zgłoszeń dla edytora | `GET /bugs/api.php?action=list&board=<id>` (token z logowania albo klucz agenta) |
| Pliki zgłoszenia | `GET /bugs/files/<board>/<zgłoszenie>/<plik>` |

Opis API po stronie serwera: `agent/API.md` w repozytorium serwera.
