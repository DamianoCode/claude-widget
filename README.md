# Widżet Claude Code

Mały sygnalizator przy krawędzi ekranu Windows, który pokazuje, co dzieje się w Twoich sesjach
Claude Code — bez przełączania się między terminalami. Przydaje się najbardziej, gdy pracujesz
w kilku sesjach naraz (np. na różnych worktree) i łatwo zapomnieć, że któraś na Ciebie czeka.

- 🔴 **czerwone** — któraś sesja czeka na Ciebie: prośba o zgodę, pytanie albo błąd API (pulsuje;
  przy sesji widać, od ilu minut czeka)
- 🟡 **żółte** — któraś sesja pracuje, także gdy tura się skończyła, a agenci pracują w tle
- 🟢 **zielone** — któraś sesja ma nowy wynik, którego jeszcze nie widziałeś

Każde światło ma licznik sesji w danym stanie. Sesja bezczynna, której wynik już widziałeś,
niczego nie zapala. Obok: limity konta, które obowiązują na Twoim planie — 5 h (plany bez tego
okna, np. Max 20x, go nie widzą), tygodniowy i limity pojedynczych modeli, np. Fable — z prognozą,
czy wystarczą do resetu, oraz zajętość kontekstu każdej sesji — także tych z Orki, IDE i w tle,
w których statusline się nie uruchamia.

## Instalacja

1. Pobierz **`ClaudeWidget-win-Setup.exe`** z [najnowszego wydania](https://github.com/DamianoCode/claude-widget/releases/latest).
2. Uruchom go. Instalator nie jest podpisany, więc Windows pokaże „System Windows ochronił ten
   komputer” — kliknij **Więcej informacji → Uruchom mimo to**.

Instalacja nie wymaga uprawnień administratora ani Node.js. Widżet trafia do
`%LocalAppData%\ClaudeWidget`, dopisuje swoje hooki i statusline do `~\.claude\settings.json`
(kopia zapasowa ląduje obok jako `settings.json.bak-widget-*`) i uruchamia się przy logowaniu.
Twoje własne hooki i ustawienia zostają.

Wymagania: Windows 10 lub 11 (x64) i Claude Code. Limity konta pokazują się w planach Pro i Max
— także wtedy, gdy pracujesz bez terminala (Orca, rozszerzenie IDE, `claude -p`): widżet pobiera je
wtedy sam, z logowania Claude Code, bez żadnej konfiguracji.

**Aktualizacje** przychodzą same: widżet przy starcie i co kilka godzin sprawdza nowe wydanie,
pobiera je w tle (zwykle jako małą paczkę różnicową) i instaluje przy następnym uruchomieniu,
np. po restarcie komputera. Kto nie chce czekać, wybiera w menu ikony w zasobniku „Sprawdź
aktualizacje”, a po pobraniu „Zaktualizuj do … i uruchom ponownie”. Zainstalowaną wersję
widać na górze tego menu.

**Odinstalowanie:** Ustawienia Windows → Aplikacje → *Claude Code widget*. Hooki i statusline
widżetu znikają z `settings.json`; stan w `~\.claude\widget` zostaje.

**Przejście z wersji na PowerShellu:** po prostu zainstaluj nową. Instalator zatrzyma stary widżet,
usunie jego skrót z Autostartu, stare skrypty i wpisy w `settings.json`. Stan sesji, pozycja okna
i przejrzane wyniki przechodzą bez zmian.

### Gdy masz już własną statusline

Instalator jej nie nadpisuje i nie zmienia jej wyglądu. Jeśli masz Git Bash (Git for Windows)
i Twoja komenda jest prosta (bez `&&`, `|`, `;`), instalator wstawia przed nią przekaźnik widżetu:
`{ …/ClaudeWidgetRelay.exe tee || cat; } 2>/dev/null | <Twoja komenda>`. Przekaźnik zapisuje dane
o limitach i kontekście i oddaje Twojej komendzie wejście bez zmian — a gdyby go zabrakło, `cat`
oddaje je sam, więc Twoja statusline działa i bez widżetu. Odinstalowanie przywraca komendę
w oryginale; widżet sprawdza to też przy każdym starcie (np. gdy odinstalujesz Git Bash).

W pozostałych przypadkach (złożona komenda, brak Git Bash — wtedy Claude Code uruchamia statusline
przez PowerShell) widżet pokazuje limity (pobiera je sam), a kontekst sesji liczy z jej transkryptu — procent bywa
wtedy przybliżony („≈”), a panel pokazuje podpowiedź. Wystarczy
jedna linia na początku Twojego skryptu, która przekaże mu wejście (wyjście przekaźnika się
wyrzuca, więc wygląd zostaje):

```bash
# bash (np. ~/.claude/statusline.sh)
input=$(cat)
printf '%s' "$input" | "$(cygpath "$LOCALAPPDATA")/ClaudeWidget/current/ClaudeWidgetHook.exe" statusline > /dev/null
# ...a dalej Twoja dotychczasowa linia statusu, czytająca z "$input"
```

```powershell
# PowerShell
$json = [Console]::In.ReadToEnd()
$json | & "$env:LOCALAPPDATA\ClaudeWidget\current\ClaudeWidgetHook.exe" statusline | Out-Null
# ...a dalej Twoja dotychczasowa linia statusu, czytająca z $json
```

## Obsługa

| Gdzie | Co robi |
|---|---|
| najechanie na sygnalizator | po chwili otwiera panel: lista sesji, limity, podgląd nowych wyników |
| kliknięcie sygnalizatora | przypina panel; drugie kliknięcie go zamyka |
| kliknięcie sesji w panelu | przenosi do okna jej terminala i oznacza wynik jako przejrzany |
| **Ctrl+Alt+K** (zmienisz w ustawieniach) | przenosi do sesji, która najdłużej czeka na Ciebie (a gdy żadna — do najnowszego wyniku) |
| przeciągnięcie | przesuwa widżet; blisko krawędzi ekranu przykleja się do niej (u góry i u dołu jako wyspa) |
| „–” w rogu karty / „˅” pod światłami w mini | zmniejsza do widoku mini / rozwija do pełnego (widać je po najechaniu) |
| pinezka / „˄” na wyspie | zostawia wyspę rozwiniętą / zwija ją z powrotem, gdy nie najeżdżasz |
| prawy przycisk | widok (pełny / mini / pet), dźwięki, powiadomienia, wyciszenie na czas, ustawienia, przyklejenie do wybranej krawędzi, ukrycie, zamknięcie |
| ikona w zasobniku | kolor najpilniejszego stanu; kliknięcie chowa i pokazuje widżet, menu ma też wersję, autostart i aktualizacje |

### Widok „pet”

Zamiast świateł widżet może pokazywać animowanego robota z monitorem CRT (prawy przycisk → **Widok → Pet**,
to samo w menu ikony w zasobniku). Robot pokazuje najpilniejszy stan: gdy sesja czeka — podskakuje
dwa razy, macha i wyświetla czerwony wykrzyknik na ciemnym kineskopie. Podczas pracy na ekranie pojawiają
się wiersze terminala, a w dymku dopisują się kropki. Przy nowym wyniku Pet dwa razy cieszy się
z zielonym „✓”, a potem spokojnie czeka. Gdy nic się nie dzieje — drzemie. Przy każdej zmianie stanu
kineskop włącza się na nowo.
Pet obraca się w stronę środka ekranu, na którym stoi. W pobliżu środka patrzy przed siebie.

W menu **Strój Peta** (także w zasobniku) oraz w ustawieniach wybierzesz robota, strój
„Bluza i sneakersy”, strój świąteczny z czapką Mikołaja albo **Pikselowy (pierwsza wersja)**, czyli
kanciastego, pixel-artowego robota z wersji 1.7.0. Wybór działa od razu i zapisuje się w pliku
ustawień jako `petSkin` (`classic`, `portfolio`, `christmas` lub `pixel`).

Obok robota stoją liczniki tego, co wymaga Twojej akcji, w kolejności świateł: czerwony (ile sesji
czeka) nad zielonym (ile ma nowy wynik). Przy jednej sesji wymagającej akcji wystarczy alert lub
zielony dymek, jeśli Pet już sygnalizuje jej stan. Dzięki temu nowy wynik widać także wtedy, gdy robot
pokazuje pracę innej sesji. Najechanie, kliknięcie i przeciąganie działają jak przy światłach. Robot przykleja się do
każdej krawędzi tak samo — także u góry i u dołu, gdzie zamiast wyspy stoi on sam.

Wynik uznaje się za przejrzany, gdy wpiszesz w tej sesji nowe polecenie, klikniesz ją w panelu
albo przez około 3 s patrzysz na jej okno terminala. Widżet chowa się sam, gdy na jego monitorze
działa coś na pełnym ekranie (prezentacja, film).

Ctrl+Alt+C byłoby naturalniejsze, ale na polskiej klawiaturze to AltGr+C, czyli „ć”.

### Krawędzie ekranu i wyspa

Widżet przykleja się do dowolnej krawędzi — przeciągnięciem albo z menu „Przyklej do”. Po bokach
jest pionowy, jak dotąd. U góry i u dołu (nad paskiem zadań) staje się poziomą **wyspą**: w spoczynku
to tylko trzy światła, a po najechaniu rozwija się w pasek ze stanem najpilniejszej sesji i limitami,
z panelem sesji pod nią (u dołu — nad nią). Wyspę przesuwa się wzdłuż krawędzi; w widoku pełnym
zostaje rozwinięta. Karta upuszczona w rogu ekranu zostaje pionowa i przykleja się do boku.
Po zmianie rozdzielczości albo paska zadań przyklejony widżet wraca na swoją krawędź.

### Dźwięki i powiadomienia

Gdy sesja zaczyna czekać na Ciebie albo kończy z nowym wynikiem, widżet gra dźwięk (dwa różne)
i pokazuje powiadomienie Windows z nazwą sesji. Kliknięcie w powiadomienie przenosi do sesji,
a samo powiadomienie znika, gdy sesja przestaje czekać albo przejrzysz wynik. Gdy właśnie patrzysz
na terminal tej sesji, widżet milczy. Seria próśb o zgodę w jednej sesji gra najwyżej raz na 15 s.

Oba włącza się i wyłącza w menu pod prawym przyciskiem albo w menu ikony w zasobniku
(„Dźwięki”, „Powiadomienia Windows”). „Wycisz” ucisza jedno i drugie na 30 minut, godzinę albo
do jutra — potem wracają same.

### Co mnie ominęło

Gdy wracasz do komputera, przy widżecie otwiera się karta z tym, co wydarzyło się pod Twoją
nieobecność: sesje, które czekają na Ciebie, i ostatnie wyniki — także sesji, które zdążyły się
zamknąć. Nieobecność to zablokowanie albo uśpienie komputera lub 10 minut bez myszy i klawiatury.
Gdy nic się nie wydarzyło albo nie było Cię krócej niż minutę, karta się nie pokazuje. Nie zabiera
fokusu i zostaje, dopóki jej nie zamkniesz; potem wrócisz do niej z panelu („Co mnie ominęło”), aż
pojawi się następna. Karta pamięta tylko to, co widżet widział, więc nic nie wie o czasie, gdy był wyłączony.

### Ustawienia

„Ustawienia…” w obu menu otwiera okno z zakładkami, w którym każda zmiana działa od razu:

- **dźwięk „czeka” i „nowy wynik”** osobno: wbudowany, cisza, dźwięk systemowy Windows albo
  własny plik (WAV, MP3, WMA, M4A); wybrany dźwięk gra na próbę, ▶ odtwarza go ponownie,
- **głośność** dźwięków,
- **powtórzenia** — jak często seria próśb o zgodę w jednej sesji może grać dźwięk (domyślnie raz na 15 s),
- **wyciszenie** na czas,
- **pytania Claude** — czy odpowiadać na nie z widżetu,
- **podpowiedzi** nad polem odpowiedzi — do pięciu, każda w osobnej linii,
- **odpowiadanie** czatom Orca — czy w ogóle, czy klik w nowy wynik rozwija odpowiedź, czy otwiera Orkę,
  i czy wysyła Enter, czy Ctrl+Enter,
- **po powrocie** — czy pokazywać, co Cię ominęło, i po jakim czasie bez ruchu uznać, że Cię nie ma,
- **skrót klawiszowy** — kliknij pole i naciśnij nową kombinację (Ctrl/Alt/Shift/Win + litera,
  cyfra albo F1–F24); „Wyłącz” go wyłącza, a gdy skrót zajmuje inny program, okno o tym mówi.
  Na polskiej klawiaturze Ctrl+Alt z A, C, E, L, N, O, S, X, Z to polskie litery (AltGr) — takich lepiej nie używać,
- **krycie** karty widżetu (pod kursorem zawsze pełne),
- **chowanie przy pełnym ekranie**,
- **limity konta** — czy paski pokazują, ile limitu zużyto (domyślnie), czy ile zostało do resetu.
  Tryb widać w nagłówku „Limity” nad paskami; w panelu ten znacznik („zużyte ⇅ / zostało ⇅”)
  też go przełącza. Pod paskami widać, skąd jest odczyt: ze statusline sesji czy z serwera.

Wszystko ląduje w `~\.claude\widget\widget-config.json` („Otwórz plik ustawień”). Plik można
też poprawić ręcznie — widżet wczytuje zmiany na bieżąco:

```json
{
  "soundWaiting": "C:\\Windows\\Media\\Windows Notify Calendar.wav",
  "soundDone": "none",
  "volume": 60,
  "soundRepeatSeconds": 30,
  "hotkey": "Ctrl+Alt+K",
  "opacity": 80,
  "hideOnFullscreen": true,
  "limitDisplay": "left",
  "replies": true,
  "replyClick": "open",
  "replySend": "ctrlEnter",
  "questions": true,
  "replyHints": ["Tak, ", "Scal", "Zrób commit i PR"],
  "awaySummary": true,
  "awayMinutes": 10
}
```

`soundWaiting` / `soundDone` przyjmują `builtin`, `none` albo ścieżkę do pliku; `hotkey` pusty
(`""`) wyłącza skrót; `limitDisplay` to `used` (zużyte) albo `left` (zostało); `replies` włącza odpowiadanie, `replyClick` to `reply` albo `open`, a `replySend` — `enter` albo `ctrlEnter`; `awaySummary` włącza kartę po powrocie, a `awayMinutes` równe `0` znaczy „tylko po zablokowaniu albo uśpieniu”. Bez wybranego dźwięku nadal działa dawny sposób: pliki `need.wav` (czeka)
i `done.wav` (nowy wynik) w `~\.claude\widget\sounds` zastępują wbudowane. Wybrany plik, którego
już nie ma, ustępuje wbudowanemu.

Najlżejsze są pliki WAV: grają od razu, prawie bez kosztu dla procesora i pamięci, także
z ustawioną głośnością. MP3, WMA i M4A odtwarza odtwarzacz Windows Media, który przy pierwszym
dźwięku dokłada widżetowi kilkadziesiąt MB pamięci i kilka wątków (po odtworzeniu nie zużywa
procesora). Na Windows N bez Media Feature Pack takie pliki nie zagrają — zamiast nich gra wbudowany dźwięk.

### Sesje w terminalu VS Code

Kliknięcie sesji, która działa w terminalu VS Code, wyciąga właściwe okno VS Code (także gdy masz
ich kilka, np. dla różnych worktree), pokazuje panel terminala i przełącza na kartę z tą sesją.
Robi to małe rozszerzenie *Claude Code widget bridge*, które widżet instaluje sam przy starcie
w VS Code (a także w Cursorze i Windsurfie, jeśli ich polecenie jest w `PATH`). Dzięki niemu nowy
wynik uznaje się za przejrzany dopiero wtedy, gdy terminal tej sesji jest aktywny w oknie, na które
patrzysz. Bez rozszerzenia (np. gdy VS Code zainstalujesz po widżecie — dojdzie przy następnym
starcie widżetu) kliknięcie tylko wyciąga właściwe okno.

### Sesje w Orca

Widżet pokazuje też sesje uruchomione w Orca, zarówno w jej
terminalach, jak i w czatach. Czaty dostają te same światła co sesje w terminalu (czeka, pracuje,
nowy wynik), a w panelu nazywają się tak jak w Orca: tytuł czatu, pod nim nazwa workspace. Kliknięcie takiej sesji wyciąga okno Orca i przełącza je przez CLI Orca (`orca.exe`):

- sesja w terminalu Orca: Orca pokazuje dokładnie ten terminal,
- czat Orca: Orca pokazuje workspace czatu. Konkretnej karty czatu CLI Orca jeszcze nie umie wybrać.

**Odpowiadanie bez przełączania okien.** Kliknięcie czatu Orca z nowym wynikiem rozwija w panelu
ostatnią odpowiedź Claude i pole na Twoją. **Enter** wysyła (w ustawieniach możesz wybrać Ctrl+Enter), **Shift+Enter** dodaje linię, **Esc** zwija
(niewysłany tekst czeka do zamknięcia widżetu), a „Otwórz w Orce” przenosi do Orki. Do czatu, który
pracuje albo stoi, napiszesz z menu pod prawym przyciskiem myszy („Odpowiedz…”); wiadomość do
pracującego czeka w kolejce za bieżącą turą. Gdy nie wiadomo, czy wiadomość doszła, widżet mówi to
wprost i sam jej nie powtarza. Nad polem stoją podpowiedzi („Tak, ”, „Scal”…): klik tylko wpisuje tekst,
a listę zmienisz w ustawieniach. Wyniki sesji w terminalu dalej tylko się otwierają.

**Pytania z opcjami.** Gdy Claude pyta o wybór, kliknięcie czerwonej sesji pokazuje jego pytania
z opcjami — jedną albo kilkoma do zaznaczenia — i polem na własną odpowiedź. Działa to w czatach Orca
i w terminalu. To samo pytanie wisi cały czas w Orce albo terminalu; liczy się odpowiedź, która
przyjdzie pierwsza. Prośby o zgodę na polecenia zatwierdzasz tylko w oknie sesji.

Gdy czatu nie ma już w Orce, a jego proces nadal działa (np. po awarii Orki), sesja nie zapala
żadnego światła, a w panelu ma opis „bez dostępu” i dwa przyciski: **Zakończ sesję** (kończy proces;
rozmowa zostaje na dysku) i **Ukryj**. Każdą inną sesję ukryjesz prawym przyciskiem myszy — wróci
sama, gdy coś się w niej wydarzy.

Nie trzeba niczego doinstalowywać. Widżet sam znajduje `orca.exe` w instalacji Orca albo w `PATH`.
Gdy Orca nie odpowiada, zostaje samo wyciągnięte okno, a przyczyna trafia do `widget.log`.

## Jak to działa

- `ClaudeWidgetHook.exe hook` dostaje zdarzenia sesji od Claude Code (start, polecenie, prośba
  o zgodę, koniec tury, błąd, koniec sesji) i zapisuje stan sesji w
  `~\.claude\widget\state\<sesja>.state.json`. To mały program skompilowany z góry (Native AOT),
  więc startuje w kilkadziesiąt milisekund i nie potrzebuje Node ani runtime .NET.
- `ClaudeWidgetHook.exe ask` uruchamia się przy pytaniu z opcjami (AskUserQuestion). Zapisuje je
  w `<sesja>.question.json` i czeka na `<sesja>.answer.json` z widżetu, a potem oddaje odpowiedź
  Claude Code. Kończy się sam, gdy odpowiesz gdzie indziej albo sesja się zamknie.
- `ClaudeWidgetHook.exe statusline` to jednocześnie linia statusu w terminalu i źródło danych
  o kontekście sesji oraz limitach konta (`<sesja>.usage.json`, `limits.json`). Zapamiętuje też
  rozmiar okna kontekstu każdego modelu (`context-windows.json`).
- Sesje bez statusline (Orca, Agent SDK, IDE, sesje w tle) mają kontekst z końcówki transkryptu
  (`~\.claude\projects\…\<sesja>.jsonl`): wejście ostatniej odpowiedzi. Okno kontekstu bierze się
  z `context-windows.json`; model, którego żadna statusline jeszcze nie podała albo który widziano
  z różnymi oknami (np. wariant `[1m]`), ma okno szacowane (najmniejsze pasujące; bez wiedzy 200 tys.,
  a gdy rozmowa jest większa — 1 mln) i procent z „≈”. Gdy statusline sesji ucichła (sesja zaczęta
  w CLI, wznowiona w Orce), a transkrypt ma nowszą odpowiedź, kontekst też bierze się z transkryptu.
- Gdy żadna statusline nie odświeżyła limitów od 5 minut (np. agenci w Orce, IDE, `claude -p`),
  widżet pobiera je sam z `api.anthropic.com/api/oauth/usage` (tego samego endpointu używa panel
  limitów w Orce) i zapisuje do tego samego `limits.json`. Pełny odczyt serwera — czy plan ma okno
  5 h i limity pojedynczych modeli, których statusline nie zna — trafia do `limits-server.json`
  i odświeża się co 15 minut także wtedy, gdy statusline działa.
  Używa tokenu logowania Claude Code (`~\.claude\.credentials.json`, z `CLAUDE_CONFIG_DIR`, gdy
  jest ustawiony) **tylko do odczytu**: nigdy go nie odświeża ani nie zapisuje. Token żyje kilka
  godzin; gdy wygaśnie, widżet czeka, aż odnowi go następne uruchomienie Claude Code. Konto
  rozliczane kluczem API nie ma tych limitów, więc widżet wtedy niczego nie pobiera.
- `ClaudeWidget.exe` (WPF, .NET 10) czyta te pliki i rysuje widżet. Sam zapisuje
  `limits.json` i `limits-server.json` (gdy pobiera limity z serwera) i `<sesja>.seen.json` — kiedy przejrzałeś
  wynik — i sprząta pliki sesji zamkniętych bez SessionEnd (zamknięte okno terminala, awaria)
  oraz porzucone pliki starsze niż doba. Sesję
  uznaje za zamkniętą, gdy jej proces nie żyje albo jego PID dostał już inny proces.
- Hook prośby o zgodę odzywa się także wtedy, gdy host sesji (np. czat Orca) zaraz zgodzi się sam,
  a o udzielonej zgodzie żadne zdarzenie nie mówi. Dlatego czerwone zapala się dopiero, gdy ktoś
  naprawdę czeka: widżet sprawdza, czy narzędzie już ruszyło (wpis `call-started` w transkrypcie),
  i co o sesji mówi `claude agents` (`busy`, `waiting`, `idle`). Tak samo prostuje sesję, która
  ruszyła dalej po błędzie API albo stanęła bez zdarzenia końca tury.
- Widżet pyta też `claude agents --json --all` o listę sesji — co 4 s, gdy coś czeka albo pracuje
  w tle lub panel jest otwarty, co 8 s, gdy pracuje zwykła sesja, a poza tym co 20 s. Dzięki temu pokazuje **sesje w tle** (widok
  agentów, `claude --bg`, `/bg`, `/fork`) z dopiskiem „w tle”; kliknięcie otwiera taką sesję
  w nowej karcie terminala (`claude attach`). Zna też sesje w terminalu, które nie wysłały jeszcze
  żadnego zdarzenia. Bez `claude` w `PATH` widżet działa dalej, tylko bez sesji w tle.
- Turę przerwaną klawiszem Esc (także odmową w oknie zgody) widżet rozpoznaje po wpisie
  o przerwaniu na końcu transkryptu sesji, bo Claude Code nie wysyła wtedy żadnego zdarzenia.
  Sesja od razu przestaje świecić na żółto albo czerwono, bez zielonego, bo to Ty ją przerwałeś;
  lokalne polecenia wpisane potem (`/config`, `!git status`) tego nie zmieniają. Transkrypt
  czyta się tylko dla sesji, które pracują albo czekają na zgodę, i tylko jego koniec po zmianie
  pliku.

Sesje uruchamiane ze skryptów (`claude -p`, SDK) nie trafiają do widżetu. Sesja w tle, którą
widżet zastał już skończoną (np. po restarcie komputera), nie zapala zielonego — nowy wynik to
tylko taki, którego zakończenie widżet widział.

## Ograniczenia

- Po zatwierdzeniu polecenia podagenta czerwone gaśnie po kilku sekundach, nie od razu — start jego
  narzędzi widać dopiero na liście `claude agents`. Bez `claude` w `PATH` gaśnie, gdy polecenie się skończy.
- Kliknięcie sesji aktywuje okno terminala, ale nie przełącza karty w Windows Terminal.
- Limity odświeżają się co ok. 5 minut, dopóki token logowania Claude Code jest ważny (kilka godzin
  od ostatniego użycia Claude); „stan z …” mówi, jak są świeże.
- Endpoint limitów nie jest oficjalnie udokumentowany. Gdyby się zmienił, widżet wraca do samych
  danych ze statusline (5 h i tydzień); limity modeli zostają z ostatnim odczytem i godziną „stan z …”.

## Rozwój

Potrzebny [.NET 10 SDK](https://dotnet.microsoft.com/download), a do kompilacji hooka (Native AOT)
także Visual Studio Build Tools z komponentem C++.

```powershell
dotnet build ClaudeWidget.slnx
dotnet test ClaudeWidget.slnx
dotnet run --project src/ClaudeWidget -- --state-dir $env:TEMP\widget-dev\state   # osobna instancja na próbnym stanie
```

| Projekt | Co to jest |
|---|---|
| `src/ClaudeWidget.Core` | logika: stan sesji, hook, statusline, `settings.json`, lista agentów, limity, teksty |
| `src/ClaudeWidget.Hook` | `ClaudeWidgetHook.exe` — hook i statusline (Native AOT) |
| `src/ClaudeWidget` | `ClaudeWidget.exe` — widżet WPF, instalacja i aktualizacje (Velopack) |
| `tests/ClaudeWidget.Tests` | testy xUnit, także `ClaudeWidgetHook.exe` uruchamiany jako proces potomny |

**Wydania** prowadzi [release-please](https://github.com/googleapis/release-please). Po każdym
scaleniu do `main` aktualizuje PR „chore: wydanie X.Y.Z”: numer wersji wynika z typów commitów
(`fix:` → poprawka, `feat:` → nowa funkcja, `feat!:` → nowa wersja główna), a zmiany trafiają do
`CHANGELOG.md`. Scalenie tego PR publikuje wydanie: workflow `release` zbuduje widżet z własnym
runtime .NET i hook, spakuje je [Velopackiem](https://velopack.io) i dołączy `Setup.exe` oraz
paczki, z których zainstalowane widżety same się zaktualizują. Commity `docs:`, `ci:`, `chore:`
itp. nie tworzą nowej wersji.
