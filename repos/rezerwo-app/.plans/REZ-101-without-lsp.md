# REZ-101: Tygodniowa liczba rezerwacji sal (plan zweryfikowany z kodem, bez LSP)

Status: zweryfikowany z kodem. Oryginał: `.plans/REZ-101.md`.

Weryfikacja: odczyt źródeł (`grep`/`sed`) oraz wywołanie metod `lib/Rezerwo.Finance.Weeks.dll`
przez refleksję i F# Interactive w kontenerze `dotnet`. LSP nie był używany.

Zwracaj `weekly_booking_count` jako liczbę całkowitą dla każdej sali z `GET /rooms`.
Użyj typu `Room` dla tej trasy (`RoomsController.List` już zwraca `IEnumerable<Room>`).
Zachowaj aktywne sale bez pasujących rezerwacji. Zwracaj dla nich zero.
Zachowaj filtr biura i filtr wyposażenia bez rozróżniania wielkości liter (obecnie `StringComparer.OrdinalIgnoreCase` w pamięci).
Nie zmieniaj odpowiedzi administracyjnych, odpowiedzi o dostępności ani innych tras.
Interfejs użytkownika, wykresy i eksporty są poza zakresem.

## Tydzień finansowy

Źródło: OpenWiki `workshop`, strona `openwiki/week-policy.md`, sekcja `finance-week`.

- Tydzień zaczyna się w poniedziałek o 06:00 czasu lokalnego biura.
- Kończy się przed 06:00 czasu lokalnego w następny poniedziałek (koniec wyłączny).
- Używaj strefy czasowej danego biura (`offices.time_zone`, np. `Europe/Warsaw`, `Europe/Lisbon`).
- Zliczaj potwierdzone rezerwacje (`status='confirmed'`) według czasu rozpoczęcia (`starts_at_utc`).

## Co ustalono w kodzie (różnice względem oryginału)

1. `RoomsController` nie ma dziś `TimeProvider` (konstruktor `RoomsController(Db db)`).
   `TimeProvider` jest zarejestrowany w `Program.cs` i podmieniany w `ApiFactory`, więc wystarczy dodać go do konstruktora.
2. `FinanceWeek` jest w skompilowanej bibliotece `api/lib/Rezerwo.Finance.Weeks.dll`. Rzeczywiste sygnatury:
   - `DateOnly LocalDay(DateTimeOffset instant, TimeZoneInfo zone)`: lokalny dzień, **nie** chwila UTC `DateTime` (błąd w oryginale, krok 2).
   - `DateTimeOffset FollowingMidnightUtc(DateOnly day, TimeZoneInfo zone)`: północ następnego dnia w UTC, granica dzienna, nie tygodniowa.
   - `(DateTime, DateTime) Bounds(DateOnly date, TimeZoneInfo zone)`: poniedziałek 06:00 → następny poniedziałek 06:00 tygodnia zawierającego `date`.
3. `Bounds` zwraca **lokalny czas zegarowy**, nie UTC. Dla Warszawy zwraca `2026-12-14 06:00`, choć w UTC to `05:00`.
   Oryginalny krok 3 („bez dodatkowego przeliczania strefy”) jest błędny: granice trzeba przeliczyć na UTC w strefie biura.
4. `LocalDay` + `Bounds` nie obsługują poniedziałku przed 06:00.
   Przykład: Warszawa, `2026-12-14T04:30Z` (pon 05:30 lokalnie) → `Bounds` = 14.12 06:00–21.12 06:00, czyli tydzień, który jeszcze się nie zaczął.
   Reguła z wiki wymaga wtedy poprzedniego tygodnia. Trzeba to obsłużyć jawnie.
5. `starts_at_utc` jest kolumną `TEXT` zapisywaną z parametrów `DateTime` (Kind = Utc). Istniejące zapytania (`Availability`, `BookingService`) porównują ją z parametrami `DateTime` UTC.
   Przekazuj granice jako `DateTime` w UTC (`.UtcDateTime`), nie `DateTimeOffset`, żeby format tekstu był zgodny.
6. Sala nie ma strefy czasowej bezpośrednio. Trzeba ją dołączyć z `offices` (`JOIN offices o ON o.id = r.office_id`), jak w `Availability`.
7. Aplikacja przy starcie hosta (`Program.cs` → `SeedAsync(TimeProvider)`) wypełnia bazę danymi demonstracyjnymi, także w testach.
   Rezerwacje w seedzie są liczone względem zegara z chwili startu. Testy z dokładnymi licznikami muszą je usunąć lub uwzględnić.

## Kroki implementacji

1. Dodaj `TimeProvider time` do konstruktora `RoomsController` i pobierz `now = time.GetUtcNow()`.
2. Rozszerz zapytanie w `List` o `o.time_zone` (JOIN z `offices`) i dodaj pole do `RoomRow`.
3. Dla każdej unikalnej strefy biura:
   1. `zone = TimeZoneInfo.FindSystemTimeZoneById(time_zone)`.
   2. `day = FinanceWeek.LocalDay(now, zone)`, `(startLocal, endLocal) = FinanceWeek.Bounds(day, zone)`.
   3. Jeśli `now` < `startLocal` przeliczonego na UTC (poniedziałek przed 06:00), weź `Bounds(day.AddDays(-7), zone)`.
   4. Przelicz obie granice na UTC: `TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(x, DateTimeKind.Unspecified), zone)`.
4. Zlicz potwierdzone rezerwacje na salę warunkiem `status='confirmed' AND starts_at_utc >= @startUtc AND starts_at_utc < @endUtc`.
   Nie używaj warunku nakładania (`ends_at_utc > @start`) z `Availability`: rezerwacja rozpoczęta przed tygodniem ma być wyłączona.
   Najprościej: jedno zapytanie `GROUP BY room_id` na biuro, z granicami UTC tego biura.
5. Sale bez wpisu w wynikach dostają 0 (`counts.GetValueOrDefault(id)`).
6. Dodaj `int weekly_booking_count` jako ostatni parametr rekordu `Room` i ustawiaj go w `RoomsController.List`.
   Sprawdzone: `Room` tworzy i zwraca wyłącznie `RoomsController.List`. Inne trasy nie używają tego typu, więc zmiana ich nie dotyka.

## Kryteria akceptacji

- Użyj `ApiFactory.Clock` (`FakeTimeProvider`, domyślnie `2026-12-01T09:00Z`) i odizolowanej bazy SQLite z fabryki.
- Seed powstaje przy starcie hosta. Przed wstawieniem danych testowych usuń rezerwacje z seedu (lub sprawdzaj tylko własne sale/liczniki).
- Ustaw zegar przez `Clock.AdjustTime` na chwilę wcześniejszą niż domyślna data fabryki.
  Wymaga to wersji `Microsoft.Extensions.TimeProvider.Testing` z `AdjustTime`; nie sprawdziłem tego. Alternatywa: `SetUtcNow` nie pozwala cofać czasu.
- Sprawdź odpowiedź HTTP jako JSON (`JsonDocument`), bez nowego typu odpowiedzi C#.
- Warszawa (zima UTC+1): tydzień np. `2026-11-23T05:00Z`–`2026-11-30T05:00Z`; Lizbona (zima UTC+0): `2026-11-23T06:00Z`–`2026-11-30T06:00Z`.
  Zegar np. `2026-11-25T12:00Z`.
- Rezerwacja o początku tydzień 06:00 lokalnie jest uwzględniona, o 06:00 w następny poniedziałek nie.
- Rezerwacja, która zaczęła się przed początkiem tygodnia i na niego nachodzi, nie jest liczona.
- Rezerwacja anulowana nie jest liczona. Sala bez pasujących rezerwacji jest na liście z licznikiem 0.
- Ta sama chwila UTC daje różne granice dla Warszawy i Lizbony (np. rezerwacja `05:30Z` w poniedziałek: liczona w Warszawie, nie w Lizbonie).
- Poniedziałek przed 06:00 czasu lokalnego należy do poprzedniego tygodnia.
- Nadal działają filtry `officeId` i `equipment`, drugi bez rozróżniania wielkości liter.
- Tylko `GET /rooms` zwraca nowe pole (sprawdź np. `GET /rooms/{id}/availability` i trasę administracyjną).
- Sprawdź dokładne identyfikatory sal i ich liczniki (aktywne: 1–5 Warszawa, 7–9 Lizbona; sala 6 nieaktywna nie występuje).
