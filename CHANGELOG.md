# Šta je novo

Verzija prati `@kruzic/game-sdk`: ista prva dva broja znače iste mogućnosti platforme.

## 0.22.0

- Kružić u igri koja je posebna aplikacija na App Store-u ili Google Play-u: prijava, prijatelji, dostignuća, rang-liste i čuvanje napretka rade preko igre, sa istim pozivima kao na Kružiću. Uključuje se u **Project Settings > Kružić**.
- `OpenPanel` otvara Kružić panel u toj aplikaciji.
- `OnUserChanged`: igrač se prijavio ili odjavio dok igra radi.
- `Protocol` poznaje čet u sobi.

## 0.20.4

- **Kruzic > Build profil za Kružić** (Unity 6 i noviji): pravi Web build profil sa podešavanjima za Kružić. Podešavanja ostalih buildova se ne menjaju.

## 0.20.3

- Unity-jev `Screen.safeArea` je tačan i u Web buildu: igra koja ga koristi ostaje van isečka za kameru bez izmena.

## 0.20.2

- `GetData` čita i brojeve i `bool`: `GetData<int>("level", …)`.
- `ScheduleReminder` prima vreme kao `double`, pa se milisekunde ne zaokružuju.

## 0.20.1

- `SaveHighScore` čuva broj. Ranije je čuvao objekat, pa rezultat nije stizao na rang-listu. `GetHighScore` čita i stare zapise.
- `SetData` čuva brojeve, tekst i `bool`. Ranije je umesto njih slao prazan objekat.
- `Protocol.SubmitResult` i `Protocol.OpenFriendResults`: rezultati prijatelja posle runde.
- `Protocol.RoomsList`: spisak javnih soba.
- `connected` kod igrača u sobi: `false` dok se ponovo povezuje.

## 0.16.1

- `GetData`, `LoadProgress` i `GetHighScore` imaju verziju sa greškom, pa neuspelo učitavanje ne izgleda kao nova igra.
- Sačuvani `0`, `false` i prazan tekst stižu do igre.

## 0.16.0

- Dostignuća: `Social.ReportProgress` i `Protocol.UnlockAchievement`.
- Igre na Netcode for GameObjects rade preko soba (`KruzicTransport`).
- Unity `Social` API (`KruzicSocialPlatform`).
- `Protocol`: poziv za svaku poruku platforme.
- `QuickJoinRoom`.
- Primer „Tenkovi“.

## Ranije

- Sobe, ekipa i Discord poziv.
- Prijatelji, status, pozivi, token za server i pauza.
- Čuvanje podataka, rang-liste i prijava.
