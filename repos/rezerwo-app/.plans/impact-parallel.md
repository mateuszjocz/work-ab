# REZ-101: Wspólna mapa wpływu (analiza równoległa)

Podstawa: `.plans/REZ-101-with-lsp.md` (tydzień: pon 06:00 → nast. pon 06:00 czasu lokalnego biura, pole `weekly_booking_count` w `GET /rooms`).
Metoda: trzech podagentów uruchomionych równolegle, po jednym na projekt, tylko do odczytu. Wyniki zebrane i skrócone. Kilka kluczowych ustaleń sprawdzone osobno (oznaczone ✔).
Status: **U** — ustalenie (sprawdzone w kodzie/dokumentach, z plik:linia), **P** — przypuszczenie.

## Sprzeczności do rozstrzygnięcia przed implementacją

| # | Sprzeczność | Źródła | Status |
|---|---|---|---|
| 1 | Początek tygodnia: plan/OpenWiki — pon **06:00**; raporty — pon **00:00** do końca niedzieli. Epik wymaga, by licznik i raport tygodniowy dawały te same liczby. | `rezerwo-reports/definicje.md:3,7,11`; `tickets/REZ-100.md:34` | U |
| 2 | Nazwa pola: plan `weekly_booking_count`; `definicje.md` wymaga `bookings_in_week` w API i eksportach (tę nazwę ma też fixture e2e). | `definicje.md:23`; `rezerwo-e2e/tests/fixtures/occupancy-response.ts:5` | U |
| 3 | Dostęp: reguła 9 epiku — liczniki widzi tylko office manager biura sali i administrator, „także przy odczycie przez API”. Plan dodaje pole do `GET /rooms`, które nie ma `[Authorize]` i jest czytane przez zwykłego pracownika. Ani ticket REZ-101, ani plan tego nie omawiają. | `tickets/REZ-100.md:52` ✔; `api/src/Rezerwo.Api/Rooms/RoomsController.cs:10-11` ✔; `api/tests/Rezerwo.Api.Tests/HttpSmokeTests.cs:16-19` | U |
| 4 | Poniedziałek przed 06:00: plan — poprzedni tydzień; raport i jego test — już nowy tydzień. | `rezerwo-reports/raport_tygodniowy.py:63`; `tests/test_raport.py:43-54` | U |

Decyzje 1–3 należą do produktu/finansów. Od nich zależy, czy zmieniać plan, czy raporty.

## rezerwo-app

### Zależności

| Plik | Symbol | Zależność / skutek | Status |
|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs:11` | `RoomsController(Db db)` | Brak `TimeProvider`; trzeba wstrzyknąć. | U |
| `RoomsController.cs:14-43` | `List` | SQL bez `offices` → brak `time_zone`; filtr wyposażenia w pamięci (`OrdinalIgnoreCase`, :33). | U |
| `RoomsController.cs:78` | `RoomRow` | Używany tylko w `List` (:20). | U |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs:3` | `Room` | Tworzony tylko w `RoomsController.cs:35`; `AdminRoomsController` używa `RoomRequest` — bez wpływu. | U |
| `RoomsController.cs:61-62` | `FinanceWeek.LocalDay`, `FollowingMidnightUtc` | Jedyne użycia biblioteki; `Bounds` nieużywana. | U |
| `api/src/Rezerwo.Api/Program.cs:10,34` | `TimeProvider`, `SeedAsync` | Seed liczy daty od zegara przy starcie hosta. | U |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs` | `ForOffice` | Tydzień od pon **00:00**; używany tylko w teście. Użycie w REZ-101 dałoby złe granice. | U |
| `api/src/Rezerwo.Api/Maintenance/OccupancyCacheKey.cs`, `Billing/BookingExportKey.cs`, `Bookings/RecurrenceSlot.cs` | — | Inne definicje tygodnia (epoka 2025-01-06, ISOWeek) lub +7 dni; nieużywane. | U |
| `api/tests/Rezerwo.Api.Tests/HttpSmokeTests.cs:16,36` | smoke `GET /rooms` | Czyta JSON przez `JsonElement`; nowe pole go nie zepsuje. | U |
| `web/packages/api-client/src/index.ts:48,51` | `ApiRoom`, `mapRoom` | Nowe pole po cichu pomijane; UI bez zmian (zgodnie z zakresem). | U |

### Miejsca wymagające zmian

| Plik | Symbol | Zmiana | Status |
|---|---|---|---|
| `RoomsController.cs:11` | konstruktor | `RoomsController(Db db, TimeProvider time)` | U |
| `RoomsController.cs:20-23` | SQL w `List` | `JOIN offices o` + `o.time_zone`; kwalifikować kolumny `r.` (kolizja `id`, `name`). | U |
| `RoomsController.cs:78` | `RoomRow` | pole `time_zone` | U |
| `RoomsController.cs` (nowe) | zapytanie zliczające | `status='confirmed' AND starts_at_utc >= @s AND < @e GROUP BY room_id`, granice jako `DateTime` UTC; ignorować nieaktywną salę 6 (ma rezerwacje w seedzie). | U |
| `RoomModels.cs:3`, `RoomsController.cs:35` | `Room`, `new Room(...)` | nowe pole, domyślnie 0 | U |
| `RoomsController.cs` | autoryzacja | Jeśli przyjąć regułę 9: pole tylko dla managera biura/admina. | P (zależy od decyzji) |

## rezerwo-e2e

Żaden spec nie importuje `tests/fixtures/` ani `tests/support/` — to dziś martwy kod. (U, raport podagenta)

| Plik | Symbol | Zależność / skutek | Status |
|---|---|---|---|
| `tests/api-rooms.spec.ts:14-22` | „GET /rooms zwraca uzgodniony zestaw pól sali” | Dokładny zestaw 7 kluczy → nowe pole **łamie test**. Trzeba dopisać nazwę pola. | U |
| `playwright.config.ts:6,23-25` | projekt `api` | Działa tylko z `REZERWO_API_URL`. Job E2E w CI tej zmiennej nie ustawia, więc test kontraktu w CI jest najpewniej pomijany i regresja przejdzie niezauważona. | U (CI ✔ `.github/workflows`) / P (pominięcie, nie uruchamiano) |
| `tests/fixtures/occupancy-response.ts:1-9` | `occupancyResponse` | `bookings_in_week`, granica pon 00:00 Warszawa (`2026-12-13T23:00Z`), oczekuje 1. Wg planu byłoby 2 (obie rezerwacje w tygodniu 07.12). Nieimportowany. | U (wynik 2 — wyliczenie podagenta) |
| `tests/support/booking-summary.ts:1-6` | `ledgerBucket` | Tydzień od poniedziałku po dacie, bez strefy i 06:00. Nieimportowany. | U |
| `tests/fixtures/admin-kpi.json`, `dashboard-calendar.ts`, `finance-csv.ts` | — | Okresy od pon 00:00; kalendarz z końcem **włącznym**. Dotyczą UI/eksportów poza zakresem; nieimportowane. | U |
| `tests/admin-rooms.spec.ts:11-16` | kolumny tabeli sal | Dziś bez wpływu; przyszła kolumna z licznikiem go złamie. | P |
| `AGENTS.md:6` | — | Logika domenowa nie należy do e2e; tylko asercje kontraktu. | U |

## rezerwo-reports

| Plik | Symbol | Zależność / skutek | Status |
|---|---|---|---|
| `definicje.md:3,7,11,23` | Week, Bookings in a week, Field name | Pon 00:00 → koniec niedzieli; `bookings_in_week`; wymóg zgodności innych systemów. Reszta reguł (potwierdzone, po starcie, zero dla pustych sal) zgodna z planem. | U |
| `raport_tygodniowy.py:20-25` | `_week_bounds` | Granice `time.min` (00:00) lokalnie → UTC, z obsługą DST. | U |
| `raport_tygodniowy.py:48-65` | `rows_for_report` | Pon 00:00–05:59 lokalnie → już nowy tydzień (API: poprzedni). | U |
| `raport_tygodniowy.py:28-34,87-93` | `--tydzien` | Dzień bez godziny; przy 06:00 trzeba ustalić semantykę. | U |
| `raport_tygodniowy.py:72` | `rows_as_json` | klucz `bookings_in_week` | U |
| `exports/finance_partition.py:4-9` | `partition_key` | Okresy 7-dniowe od pon 2025-01-06 po dacie — granica 00:00 mimo nazwy „finance”. | U |
| `sql/manager_digest.sql:2,5`, `sql/room_history.sql:3` | `cutoff`, `%Y-P%W` | Tydzień od poniedziałku na danych dziennych (`room_occupancy_day`, tabeli brak w schemacie aplikacji); `%W` dzieli tydzień na przełomie roku; brak widocznego filtra `confirmed`. | U / P (pochodzenie tabeli) |
| `sql/office_utilization.sql:3,6` | `date_trunc('week', …)` | Pon 00:00; składnia PostgreSQL, nie SQLite (wbrew `AGENTS.md:3`); źródło `booking_fact` spoza aplikacji. | U |
| `exports/rolling_activity.py`, `sql/data_freshness.sql` | okna kroczące 7 dni | Bez wpływu. | U |

### Konkretne rozbieżności API (plan) vs raport

| Przypadek | Raport | API wg planu |
|---|---|---|
| Warszawa, start `2026-11-23T04:30Z` (pon 05:30) | tydzień 23.11 | tydzień 16.11 |
| Lizbona, start `2026-11-23T05:30Z` (pon 05:30) | tydzień 23.11 | tydzień 16.11 |
| Warszawa, start `2026-11-23T05:30Z` (pon 06:30) | tydzień 23.11 | tydzień 23.11 |
| Zegar `2026-12-13T23:30Z` (Warszawa pon 00:30), bez `--tydzien` | tydzień 14.12 | tydzień 07.12 |

## Luki w testach

**rezerwo-app**
- Brak testów `GET /rooms`: kształt JSON, filtry `officeId`/`equipment`, wielkość liter, pomijanie sali 6. (U)
- Seed tworzy rezerwacje zależnie od chwili startu hosta względem `Clock.AdjustTime` → wyniki zależne od kolejności; testy muszą czyścić `bookings`. (U kod / P dokładne liczby)
- Brak testu granicy 06:00 przy zmianie czasu (marzec/październik). (P — ryzyko)
- Brak testu granic tekstowych `starts_at_utc` (dokładnie na początku tygodnia). (U)
- `OccupancyWindowTests` utrwala granicę o północy. (U)
- Brak testów uprawnień do licznika (reguła 9). (U)
- `web/packages/api-client/src/index.test.ts:19-21`: nowe pole nie jest pokryte (mapowanie je pomija). (U)

**rezerwo-e2e**
- Brak testów wartości licznika, zera, granic 06:00, Warszawa vs Lizbona, poniedziałku przed 06:00, anulowanych, filtrów i niezmienionego `availability`. (U)
- Przyczyna: e2e nie steruje zegarem ani seedem, a projekt `api` jest opcjonalny. Te kryteria realnie należą do testów integracyjnych w `rezerwo-app` (`ApiFactory.Clock`). (P)

**rezerwo-reports**
- Brak testów granicy 06:00, drugiego biura (Lizbona), rezerwacji nachodzącej na tydzień, formatu `starts_at_utc` z .NET. (U)
- `test_raport.py:43-54` i `:65-75` utrwalają granicę 00:00 (w tym DST w marcu); brak odpowiednika dla października. (U)
- `finance_partition` testowany tylko na datach, bez godziny i strefy. (U)
- `sql/*.sql` bez żadnych testów, wbrew `AGENTS.md:5`. (U)
- Brak testu kontraktowego API ↔ raport, choć epik wymaga zgodności. (U)

## Co zmienić, zależnie od decyzji

- **Wygrywa 06:00 (wiki/plan):** `definicje.md`, `raport_tygodniowy.py` (`_week_bounds`, `rows_for_report`, `--tydzien`), `finance_partition.py`, `sql/manager_digest.sql`, `sql/room_history.sql` (potrzebne źródło z `starts_at_utc`), `sql/office_utilization.sql`, testy `test_raport.py`, `test_export_contract.py`; fixture e2e `occupancy-response.ts`.
- **Wygrywa 00:00 (`definicje.md`):** plan REZ-101 (sekcja tygodnia, kroki 3.2–3.4, kryteria z 05:00Z/06:00Z i poniedziałkiem przed 06:00); nie używać `FinanceWeek.Bounds`.
- **W obu wariantach:** nazwa pola, reguła dostępu 9, aktualizacja `rezerwo-e2e/tests/api-rooms.spec.ts`, uruchamianie projektu `api` e2e w CI.
