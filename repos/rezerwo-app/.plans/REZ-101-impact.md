# REZ-101: Mapa wpływu zmiany początku tygodnia

Plan: `.plans/REZ-101.md` (tydzień finansowy: poniedziałek 06:00 → następny poniedziałek 06:00 czasu lokalnego biura, źródło: OpenWiki `openwiki/week-policy.md#finance-week`).
Analiza: odczyt kodu (`grep`, `cat`) w `rezerwo-app`, `rezerwo-e2e`, `rezerwo-reports`. Kod nie był zmieniany ani uruchamiany.

Oznaczenia: **U** — ustalenie (sprawdzone w kodzie lub dokumentach), **P** — przypuszczenie (wniosek bez potwierdzenia).

## Sprzeczności do rozstrzygnięcia przed implementacją

1. **Definicja tygodnia.** **U:** OpenWiki: poniedziałek 06:00 → poniedziałek 06:00. `rezerwo-reports/definicje.md` (sekcje „Week”, „Bookings in a week”): poniedziałek 00:00 → koniec niedzieli, w strefie biura.
2. **Zgodność z raportem.** **U:** `tickets/REZ-100.md` (Story 1, „Później w tym story”) wymaga, żeby licznik i raport tygodniowy pokazywały tę samą liczbę dla tej samej sali i tygodnia, z odwołaniem do `definicje.md`.
   Przy regule z wiki rezerwacje z poniedziałku 00:00–05:59 lokalnie trafią do różnych tygodni w API i w raporcie.
3. **Nazwa pola.** **U:** plan: `weekly_booking_count`. `definicje.md` („Field name in other systems”): API i eksporty mają używać `bookings_in_week`.

Te decyzje należą do właściciela produktu/finansów, nie do implementacji. Do czasu decyzji plan i raport są niespójne.

## rezerwo-app

| Plik | Symbol | Skutek zmiany | Status |
|---|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.List` | Miejsce zmiany: nowe liczenie tygodnia od 06:00 w strefie biura, nowe pole w odpowiedzi. | U |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | `Room` | Nowe pole zmienia kontrakt JSON `GET /rooms`. `Room` jest używany tylko w `RoomsController.List`. | U |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.Availability` | Używa `FinanceWeek.LocalDay` i `FollowingMidnightUtc` dla granic doby. Plan jej nie zmienia, więc bez wpływu, o ile nikt nie zmieni zachowania tych metod. | U |
| `api/lib/Rezerwo.Finance.Weeks.dll` | `FinanceWeek.Bounds` | Zwraca poniedziałek 06:00–poniedziałek 06:00 czasu lokalnego; nie obsługuje poniedziałku przed 06:00. Dziś nieużywana. | U (refleksja) |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs` | `OccupancyWindow.ForOffice` | Własna definicja tygodnia: poniedziałek **00:00** w strefie biura. Nieużywana w `src/`, tylko w testach. Jeśli ktoś użyje jej w REZ-101, liczby nie będą zgodne z wiki. | U |
| `api/tests/Rezerwo.Api.Tests/OccupancyWindowTests.cs` | `Office_local_midnight_rotates_the_bucket` | Testuje granicę o północy (`2026-12-13T23:00Z`). REZ-101 jej nie dotyka, ale ten test utrwala regułę „od północy” sprzeczną z wiki. | U |
| `api/src/Rezerwo.Api/Maintenance/OccupancyCacheKey.cs` | `OccupancyCacheKey.ForOffice` | Klucz tygodnia od poniedziałku 00:00 (epoka `2025-01-06`, dzień lokalny). Nieużywany. | U |
| `api/src/Rezerwo.Api/Billing/BookingExportKey.cs` | `BookingExportKey.Build` | Tydzień ISO (poniedziałek 00:00) w strefie biura. Nieużywany. | U |
| `api/src/Rezerwo.Api/Bookings/RecurrenceSlot.cs` | `RecurrenceSlot.NextWeeklyOccurrence` | +7 dni; nie zależy od początku tygodnia. Bez wpływu. | U |
| `api/src/Rezerwo.Api/Infrastructure/SqliteExtensions.cs` | `SeedAsync` | Rezerwacje demo liczone od zegara przy starcie. Wpływa na dokładne liczniki w testach API. | U |
| `web/packages/api-client/src/index.ts` | `ApiRoom`, `mapRoom` | Mapuje wybrane pola; nowe pole zostanie pominięte. UI bez zmian (zgodnie z zakresem). | U |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs` i pozostałe nieużywane klucze tygodnia | — | Mogły powstać dla przyszłych funkcji (cache, eksport). Jeśli kiedyś zostaną podłączone, dadzą inne granice niż licznik z REZ-101. | P |

## rezerwo-e2e

| Plik | Symbol | Skutek zmiany | Status |
|---|---|---|---|
| `tests/api-rooms.spec.ts` | test „GET /rooms zwraca uzgodniony zestaw pól sali” | Porównuje **dokładny** zestaw kluczy sali (7 pól). Nowe pole (`weekly_booking_count` lub `bookings_in_week`) sprawi, że test nie przejdzie. Wymaga uzgodnionej aktualizacji kontraktu. | U |
| `tests/fixtures/occupancy-response.ts` | `occupancyResponse`, `occupancyAt` | Oczekuje `bookings_in_week: 1` dla Warszawy przy granicy `2026-12-13T23:00Z` (poniedziałek 00:00). Przy tygodniu od 06:00 rezerwacja o 23:00Z należy do poprzedniego tygodnia i liczba się zmieni. Fixture nie jest dziś importowany przez żaden spec. | U |
| `tests/fixtures/dashboard-calendar.ts` | `dashboardCalendar` | `firstDayOfWeek: 1` (poniedziałek), bez godziny. Nieimportowany. | U |
| `tests/fixtures/recurring-booking.ts` | `weeklySeries` | Serie co 7 dni; nie zależą od początku tygodnia. Nieimportowany. | U |
| `tests/fixtures/occupancy-response.ts` | — | Najpewniej przygotowany pod przyszły test licznika tygodniowego (pole `bookings_in_week`, przypadek północy). Po podłączeniu zakoduje regułę z `definicje.md`, nie z wiki. | P |
| `tests/booking.spec.ts`, `tests/admin-rooms.spec.ts` | — | Nie sprawdzają liczników tygodniowych. Bez wpływu. | U |

## rezerwo-reports

| Plik | Symbol | Skutek zmiany | Status |
|---|---|---|---|
| `definicje.md` | sekcje „Week”, „Bookings in a week”, „Field name in other systems” | Wymaga tygodnia od poniedziałku 00:00 i nazwy `bookings_in_week`. Sprzeczne z planem (06:00, `weekly_booking_count`). | U |
| `raport_tygodniowy.py` | `_week_bounds`, `rows_for_report`, `rows_as_json` | Tydzień od poniedziałku 00:00 w strefie biura; JSON z polem `bookings_in_week`. Raport i API dadzą różne liczby dla rezerwacji z poniedziałku 00:00–05:59. | U |
| `tests/test_raport.py` | `test_report_shows_new_week_at_0030_on_monday_office_time`, `test_boundary_and_dst_week_end_are_local_boundaries` | Utrwalają granicę o północy. Zmiana API ich nie zepsuje (raport nie czyta API), ale ujednolicenie definicji na 06:00 wymagałoby zmiany tych testów. | U |
| `sql/manager_digest.sql` | CTE `cutoff` | Tydzień od poniedziałku (dzień lokalny, bez godziny). Rozbieżny z 06:00 w ten sam sposób. | U |
| `sql/office_utilization.sql` | `date_trunc('week', …)` | Tydzień od poniedziałku 00:00 w strefie biura. Rozbieżny z 06:00. Składnia (`date_trunc`, `AT TIME ZONE`, `::date`) nie jest SQLite. | U |
| `sql/room_history.sql` | `strftime('%Y-P%W', …)` | Tydzień od poniedziałku (SQLite `%W`), dzień lokalny. Rozbieżny z 06:00. | U |
| `exports/finance_partition.py` | `partition_key` | Okresy 7-dniowe od poniedziałku `2025-01-06`, na dniach (bez godziny). „Finance” w nazwie, ale granica o północy. Test `tests/test_export_contract.py` utrwala przejście 12→13.01.2025. | U |
| `exports/rolling_activity.py`, `sql/data_freshness.sql` | `last_week_activity`, `seen_last_week` | Okno kroczące 7 dni; nie zależy od początku tygodnia. Bez wpływu. | U |
| `sql/office_utilization.sql` | — | Nie wiem, gdzie jest uruchamiany (składnia nie pasuje do SQLite z `AGENTS.md`). | P |
| `exports/finance_partition.py` | — | Nazwa sugeruje użycie przez finanse; jeśli finanse liczą tydzień od 06:00 (wiki), partycje mogą być już rozbieżne z ich regułą. | P |

## Podsumowanie

- **Zepsuje się na pewno (U):** `rezerwo-e2e/tests/api-rooms.spec.ts`. Każde nowe pole w `GET /rooms` łamie test dokładnego zestawu kluczy.
- **Rozbieżność wyników (U):** API (06:00) vs. `raport_tygodniowy.py` i zapytania SQL w `rezerwo-reports` (00:00) dla rezerwacji z poniedziałku 00:00–05:59 czasu lokalnego. Epik REZ-100 wymaga zgodności.
- **Nazwa pola (U):** `definicje.md` wymaga `bookings_in_week`, plan używa `weekly_booking_count`.
- **Bez wpływu teraz (U):** nieużywane klucze tygodnia w aplikacji, fixture'y e2e niepodłączone do specyfikacji, okna kroczące.
