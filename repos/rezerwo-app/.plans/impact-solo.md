# REZ-101: analiza wpływu (solo, jeden wątek)

Podstawa: `.plans/REZ-101-with-lsp.md`. Zakres: `rezerwo-app`, `rezerwo-e2e`, `rezerwo-reports`.
Analiza statyczna (odczyt kodu, grep); niczego nie uruchamiano.

## Najważniejsze ryzyka (do decyzji przed implementacją)

1. **Sprzeczna definicja tygodnia.** Plan (wiki `finance-week`): poniedziałek 06:00 → poniedziałek 06:00 lokalnie.
   `rezerwo-reports/definicje.md` i `raport_tygodniowy.py::_week_bounds`: poniedziałek 00:00 → poniedziałek 00:00 lokalnie,
   z zastrzeżeniem „Other systems that show these same figures should give the same results”.
   Po wdrożeniu planu API i raport tygodniowy dadzą różne liczby dla rezerwacji pon. 00:00–06:00 lokalnie.
   Trzeba ustalić, które źródło wygrywa (wiki jest wskazane w planie jako źródło polityki), i ewentualnie zaktualizować `definicje.md` lub opisać rozbieżność.
2. **Sprzeczna nazwa pola.** Plan: `weekly_booking_count`. `definicje.md` („Field name in other systems”): API i eksporty mają używać `bookings_in_week`.
   Tę samą nazwę ma fixture `rezerwo-e2e/tests/fixtures/occupancy-response.ts`. Decyzja wymagana przed zmianą kontraktu.
3. **Złamany kontrakt e2e.** `rezerwo-e2e/tests/api-rooms.spec.ts` sprawdza dokładny zestaw kluczy sali z `GET /rooms` (7 pól).
   Nowe pole sprawi, że test (projekt `api`, uruchamiany tylko gdy ustawione `REZERWO_API_URL`) zacznie padać. Test trzeba zaktualizować świadomie (to zmiana kontraktu, nie ukrywanie regresji) – ale reguły repo e2e mówią „Do not implement domain changes in this repository”, więc zmiana ogranicza się do listy pól.

## rezerwo-app

### Miejsca wymagające zmian
| Plik | Zmiana |
|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | `Room` + `int weekly_booking_count` (lub `bookings_in_week`, pkt 2). `Office`, `RoomRequest` bez zmian. |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | konstruktor `RoomsController(Db db, TimeProvider time)`; JOIN `offices` + `time_zone` w `RoomRow`; liczenie granic per strefa; zapytanie `GROUP BY room_id`; mapowanie z domyślnym 0. `Availability` bez zmian. |
| `api/tests/Rezerwo.Api.Tests/` | nowa klasa testów (np. `RoomWeeklyCountTests.cs`) wg kryteriów planu. |

### Zależności
- `TimeProvider` – zarejestrowany w `Program.cs` (wg planu `:10`); w testach `ApiFactory.Clock` (`FakeTimeProvider`).
- `Rezerwo.Finance.Weeks.dll` (`FinanceWeek.LocalDay`, `FinanceWeek.Bounds`) – tylko binarka; zachowanie `Bounds` znane z refleksji, w tym pułapka „poniedziałek przed 06:00”. Wynik `Bounds` to lokalne `DateTime` – wymaga konwersji do UTC.
- `TimeZoneInfo.FindSystemTimeZoneById` z identyfikatorami IANA (`Europe/Warsaw`, `Europe/Lisbon`) – działa na Linux/macOS; na Windows bez ICU może nie działać (to samo ryzyko ma już `Availability`).
- Format `starts_at_utc` (TEXT): parametry jako `DateTime` z `Kind=Utc`, jak w `Availability` i `BookingService.cs:126`. `DateTimeOffset` zepsułby porównania tekstowe.
- Statusy w kodzie: `confirmed`, `cancelled` (`BookingService.cs:172`). Filtr `status='confirmed'` wyklucza anulowane i ewentualne przyszłe statusy.
- `RoomRow` jest `file`-scoped – zmiana lokalna.

### Konsumenci `GET /rooms` w aplikacji
- `web/packages/api-client/src/index.ts` – `ApiRoom`/`mapRoom` ignorują nieznane pola, więc frontend się nie zepsuje. Typ `Room` po stronie web nie dostaje pola (UI poza zakresem). `index.test.ts` mockuje fetch – bez wpływu.
- `HttpSmokeTests` (`/rooms` → 200) – pozostaje zielony; po zmianie zależy od JOIN-u i stref, więc pośrednio pokrywa błędy strefy.
- `HttpSmokeTests.Lisbon_room_availability_...` używa `/rooms?officeId=2` – musi dalej działać (filtr biura po JOIN: kwalifikuj `r.office_id`, `r.is_active`, `r.id` – kolizja nazw kolumn `id`/`name` z `offices`).
- Admin (`/admin/rooms`) używa innych typów – bez wpływu (potwierdzone w planie przez findReferences `Room`).

### Wydajność
- Jedno zapytanie zliczające na strefę (2 biura) albo jedno z warunkiem per biuro; brak N+1 per sala. Indeks na `bookings(room_id, starts_at_utc)` – nie sprawdzano, przy danych warsztatowych pomijalne.

## rezerwo-e2e

- `tests/api-rooms.spec.ts` – **pęknie** (dokładny zestaw kluczy). Dodać nowe pole; opcjonalnie sprawdzić, że jest nieujemną liczbą całkowitą.
- `playwright.config.ts` – projekt `api` aktywny tylko z `REZERWO_API_URL`; jeśli Rooms CI go nie ustawia, regresja kontraktu nie zostanie wykryta w CI (luka).
- `tests/fixtures/occupancy-response.ts` – używa `bookings_in_week` i granicy o północy (`2026-12-13T23:00Z` = pon. 00:00 Warszawa). Nie jest importowany przez żaden spec (grep), ale dokumentuje oczekiwanie zgodne z `definicje.md`, nie z planem – kolejny sygnał konfliktu z pkt 1–2.
- `admin-rooms.spec.ts`, `booking.spec.ts` – UI; bez wpływu (frontend nie pokazuje pola).

## rezerwo-reports

- Brak zależności kodowej od API (raporty czytają SQLite) – zmiana nic tu nie zepsuje technicznie.
- Wpływ semantyczny: `raport_tygodniowy.py` liczy tę samą metrykę inną definicją tygodnia (00:00) i pod nazwą `bookings_in_week` – patrz pkt 1–2.
- `exports/finance_partition.py` (epoka 2025-01-06, okresy po 7 dni, bez strefy i bez 06:00) i `exports/rolling_activity.py` (okno kroczące 7 dni) – inne pojęcia „tygodnia”; nie należy ich używać jako wzorca dla API.
- `sql/office_utilization.sql` używa `date_trunc('week', ...)` (składnia PostgreSQL, tydzień od 00:00) – również niespójne z finance week.
- Jeśli wygrywa finance week, potrzebna osobna zmiana w raportach z testami in-memory (`tests/test_raport.py`) – poza zakresem REZ-101, warto założyć ticket.

## Luki w testach

1. Brak testu kontraktu JSON `GET /rooms` po stronie .NET (dokładne klucze) – dziś pilnuje go tylko e2e uruchamiany warunkowo.
2. Poniedziałek przed 06:00 – kryterium jest w planie, ale łatwo je pominąć; potrzebne dwa przypadki: 05:59:59 lokalnie (poprzedni tydzień) i 06:00:00 (nowy).
3. Zmiana czasu (DST): tydzień obejmujący ostatnią niedzielę marca/października (Warszawa i Lizbona) – długość tygodnia ≠ 168 h; plan nie ma takiego przypadku. `Bounds` zwraca lokalne `DateTime` – konwersja w nieistniejącej/niejednoznacznej godzinie (06:00 nie wypada w przejściu, więc ryzyko niskie, ale warto mieć test).
4. Granica liczona per biuro przy jednym żądaniu bez `officeId` (obie strefy naraz) – plan ma przykład 05:30Z; upewnić się, że test robi to w jednym wywołaniu.
5. Seed (`SeedAsync` w `Program.cs`) tworzy rezerwacje względem zegara – testy muszą je usunąć lub liczyć deltę; inaczej będą kruche przy zmianie seedu.
6. Kolejność ustawiania zegara: seed działa przy starcie hosta – `Clock.AdjustTime` przed pierwszym `CreateClient` vs. po – wpływa na to, które rezerwacje seedu wpadają w tydzień.
7. Filtr `equipment` po zmianie zapytania – test regresji z inną wielkością liter.
8. Sala nieaktywna (6) nie występuje mimo rezerwacji – dodać rezerwację do sali 6 i sprawdzić brak.
9. Rezerwacja potwierdzona, potem anulowana przez API (status `cancelled`) – lepiej niż wstawianie wiersza z gotowym statusem.
10. Brak testu zgodności API ↔ raport (ta sama baza, ta sama chwila → te same liczby). Po decyzji z pkt 1 warto dodać choć jeden przypadek referencyjny w obu repo.

## Rekomendacja

Przed implementacją rozstrzygnąć pkt 1 i 2 (definicja tygodnia i nazwa pola) z właścicielem metryki. Następnie: zmiany w `rezerwo-app` wg planu + testy z listy luk; aktualizacja listy pól w `rezerwo-e2e/tests/api-rooms.spec.ts`; dla `rezerwo-reports` – osobny ticket na ujednolicenie definicji.
