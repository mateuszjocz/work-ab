# REZ-101: Lista zmian w plikach

Ścieżki są podane względem katalogu głównego klonu warsztatowego.

## Zmień `repos/rezerwo-app/api/src/Rezerwo.Api/Rooms/RoomsController.cs`

Wstrzyknij `TimeProvider` do `RoomsController`. Pobierz strefę czasową biura przez projekcję `RoomRow`. Użyj `FinanceWeek.LocalDay(now, zone)`, która zwraca lokalny `DateOnly`. Wyznacz od niej lokalne granice tygodnia (poniedziałek 06:00 – następny poniedziałek 06:00, zgodnie z OpenWiki `openwiki/week-policy.md#finance-week`). Przelicz je na UTC w strefie biura i porównaj ze `starts_at_utc`. Zaktualizuj istniejący typ odpowiedzi `Room` zwracany przez `List`.

## Zmień `repos/rezerwo-app/api/src/Rezerwo.Api/Rooms/RoomModels.cs`

Dodaj `weekly_booking_count` do `Room`. Nie zmieniaj typów używanych przez pozostałe trasy.

## Dodaj `repos/rezerwo-app/api/tests/Rezerwo.Api.Tests/WeeklyRoomCountTests.cs`

Użyj stałego zegara dla Warszawy i Lizbony. Sprawdź obie granice tygodnia, anulowane rezerwacje, liczniki zerowe i oba filtry sal.
