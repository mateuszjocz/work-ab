# REZ-101: Tygodniowa liczba rezerwacji sal (plan zweryfikowany z kodem, z LSP)

Status: zweryfikowany z kodem. Oryginał: `.plans/REZ-101.md` (bez zmian).

Metoda weryfikacji: symbole C# sprawdzone przez LSP (`csharp-ls`: hover, findReferences, documentSymbol).
Biblioteka `Rezerwo.Finance.Weeks` jest dostępna tylko jako DLL (`api/lib/Rezerwo.Finance.Weeks.dll`). LSP pokazuje sygnatury jej metod użytych w kodzie, ale nie wylistuje metod nieużywanych.
Zachowanie `FinanceWeek.Bounds` pochodzi z wcześniejszego wywołania metody przez refleksję w kontenerze `dotnet` (oznaczone niżej jako „refleksja”).

Zwracaj `weekly_booking_count` jako liczbę całkowitą dla każdej sali z `GET /rooms`.
Użyj typu `Room` dla tej trasy.
Zachowaj aktywne sale bez pasujących rezerwacji. Zwracaj dla nich zero.
Zachowaj filtr biura i filtr wyposażenia bez rozróżniania wielkości liter.
Nie zmieniaj odpowiedzi administracyjnych, odpowiedzi o dostępności ani innych tras.
Interfejs użytkownika, wykresy i eksporty są poza zakresem.

## Tydzień finansowy

Źródło: OpenWiki `workshop`, strona `openwiki/week-policy.md`, sekcja `finance-week`.

- Tydzień zaczyna się w poniedziałek o 06:00 czasu lokalnego biura.
- Kończy się przed 06:00 czasu lokalnego w następny poniedziałek (koniec wyłączny).
- Używaj strefy czasowej danego biura.
- Zliczaj potwierdzone rezerwacje według czasu rozpoczęcia.

## Wyniki weryfikacji

| Założenie w oryginale | Stan w kodzie | Źródło |
|---|---|---|
| `RoomsController.List` zwraca `Room` | Tak: `Task<IEnumerable<Room>> List(int? officeId, string? equipment)` | LSP documentSymbol |
| Zmiana `Room` nie dotknie innych tras | Tak: `Room` ma referencje tylko w `RoomModels.cs:3` i `RoomsController.cs:14`, `:35` | LSP findReferences |
| Kontroler ma `TimeProvider` | **Nie.** Konstruktor główny ma tylko `Db` (`RoomsController(Db db)`). `TimeProvider` trzeba wstrzyknąć; jest zarejestrowany w `Program.cs`. | LSP hover, `Program.cs:10` |
| `RoomRow` da się rozszerzyć o strefę | Tak: `file sealed record RoomRow`, używany tylko w `List` (`RoomsController.cs:20`). Obecny SQL nie łączy `offices`, więc trzeba dodać JOIN i kolumnę `time_zone`. | LSP findReferences |
| `FinanceWeek.LocalDay` | `DateOnly LocalDay(DateTimeOffset instant, TimeZoneInfo zone)`: lokalny dzień, nie chwila UTC. Użycie: tylko `RoomsController.cs:61`. | LSP hover, findReferences |
| (nieujęte w oryginale) `FinanceWeek.FollowingMidnightUtc` | `DateTimeOffset FollowingMidnightUtc(DateOnly day, TimeZoneInfo zone)`: granica dzienna, nie tygodniowa. Nieprzydatna tutaj. | LSP hover |
| (nieujęte w oryginale) `FinanceWeek.Bounds` | `(DateTime, DateTime) Bounds(DateOnly date, TimeZoneInfo zone)`: poniedziałek 06:00 → następny poniedziałek 06:00 **czasu lokalnego**. Dla poniedziałku przed 06:00 zwraca tydzień, który się jeszcze nie zaczął. Przykład: Warszawa, `2026-12-14T04:30Z` (pon 05:30 lokalnie) → `LocalDay` = 2026-12-14, `Bounds` = 14.12 06:00–21.12 06:00, a według reguły z wiki obowiązuje jeszcze tydzień 07.12 06:00–14.12 06:00. Nieużywana w aplikacji. | refleksja |
| `ApiFactory.Clock` | Tak: `FakeTimeProvider`, domyślnie `2026-12-01T09:00Z` (wtorek). | LSP hover, `ApiFactory.cs:16` |
| `Clock.AdjustTime` | Istnieje w `Microsoft.Extensions.TimeProvider.Testing` 9.10.0, której używają testy. Pozwala też cofnąć czas. | dokumentacja XML pakietu |
| Odizolowane dane SQLite | Częściowo: każda fabryka ma własny plik bazy, ale start hosta (`Program.cs`) uruchamia `SeedAsync` z rezerwacjami demo liczonymi od zegara. | `Program.cs:34` |

Kroki 1–3 oryginału są co do zasady poprawne. Krok 3 da się uprościć przez `FinanceWeek.Bounds`, ale wtedy trzeba obsłużyć poniedziałek przed 06:00 i przeliczyć wynik na UTC.

## Kroki implementacji

1. Wstrzyknij `TimeProvider time` do `RoomsController` (konstruktor główny: `RoomsController(Db db, TimeProvider time)`) i pobierz `now = time.GetUtcNow()`.
2. W zapytaniu `List` dołącz `offices` (`JOIN offices o ON o.id = r.office_id`) i dodaj `time_zone` do `RoomRow`.
3. Dla każdej strefy biura z wyniku:
   1. `zone = TimeZoneInfo.FindSystemTimeZoneById(time_zone)`.
   2. `day = FinanceWeek.LocalDay(now, zone)`, `(startLocal, endLocal) = FinanceWeek.Bounds(day, zone)`.
   3. Przelicz na UTC: `TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(x, DateTimeKind.Unspecified), zone)`.
   4. Jeśli `now` jest przed początkiem tygodnia w UTC (poniedziałek przed 06:00 lokalnie), weź `Bounds(day.AddDays(-7), zone)` i przelicz ponownie.
4. Zlicz rezerwacje na salę: `status='confirmed' AND starts_at_utc >= @startUtc AND starts_at_utc < @endUtc`, `GROUP BY room_id`.
   Granice przekazuj jako `DateTime` z `Kind = Utc`, tak jak `Availability` (`localStart.UtcDateTime`) i zapytania w `BookingService` (porównania `starts_at_utc < @end AND ends_at_utc > @start`), bo `starts_at_utc` to kolumna `TEXT` zapisywana z parametrów `DateTime` UTC. Parametr `DateTimeOffset` dałby inny format tekstu i błędne porównania.
   Nie kopiuj warunku nakładania z `Availability` (`ends_at_utc > @start`): liczy się tylko początek rezerwacji.
5. Sale bez wpisu w wyniku zliczania dostają 0.
6. Dodaj `int weekly_booking_count` do rekordu `Room` (`RoomModels.cs`) i ustawiaj go w `RoomsController.List` (`RoomsController.cs:35`). Inne typy bez zmian.

## Kryteria akceptacji

- Użyj `ApiFactory.Clock` i bazy SQLite z fabryki. Usuń lub pomiń rezerwacje z seedu, zanim sprawdzisz dokładne liczniki.
- Ustaw zegar przez `Clock.AdjustTime` na chwilę wcześniejszą niż `2026-12-01T09:00Z`, np. `2026-11-25T12:00Z` (środa).
- Sprawdź odpowiedź HTTP jako JSON, bez nowego typu odpowiedzi C#.
- Granice dla tego zegara: Warszawa (UTC+1) `2026-11-23T05:00Z`–`2026-11-30T05:00Z`, Lizbona (UTC+0) `2026-11-23T06:00Z`–`2026-11-30T06:00Z`.
- Rezerwacja potwierdzona dokładnie na początku tygodnia jest liczona, na końcu tygodnia nie.
- Rezerwacja rozpoczęta przed tygodniem i na niego nachodząca nie jest liczona.
- Rezerwacja anulowana nie jest liczona. Sala bez pasujących rezerwacji ma licznik 0.
- Ta sama chwila UTC daje różne wyniki dla biur, np. rezerwacja `2026-11-23T05:30Z` jest liczona w Warszawie, a w Lizbonie nie.
- Zegar w poniedziałek przed 06:00 czasu lokalnego daje poprzedni tydzień.
- Filtry `officeId` i `equipment` nadal działają, drugi bez rozróżniania wielkości liter.
- Tylko `GET /rooms` zwraca nowe pole; `GET /rooms/{id}/availability` bez zmian.
- Sprawdź dokładne identyfikatory sal i liczniki (aktywne sale z seedu: 1–5 Warszawa, 7–9 Lizbona; sala 6 jest nieaktywna i nie występuje).
