# Kružić Game SDK za Unity

Napredak, rang-liste, dostignuća, prijatelji i sobe za više igrača za Unity igre na [Kružiću](https://www.kruzic.rs).

- Uputstva po temama: [support.kruzic.rs](https://support.kruzic.rs/developeri/sdk/uvod/)
- Build i otpremanje: [Unity igra na Kružiću](https://support.kruzic.rs/developeri/unity/)
- Primer igre za četiri igrača: „Tenkovi“ (Package Manager > Samples)
- Šta je novo: [CHANGELOG.md](CHANGELOG.md)

## Zahtevi

- Unity 2020.3 ili noviji
- WebGL build target za Kružić; za [posebnu aplikaciju](#igra-kao-posebna-aplikacija) iOS ili Android
- Newtonsoft.Json (`com.unity.nuget.newtonsoft-json`): Package Manager ga dodaje sam uz ovaj paket

## Instalacija

### Opcija 1: Unity Package Manager (preporučeno)

1. Otvorite **Window > Package Manager**
2. Kliknite **+** i izaberite **Add package from git URL...**
3. Unesite: `https://github.com/kruzic/game-sdk-unity.git`

### Opcija 2: Ručna instalacija

1. Preuzmite ovaj repozitorijum
2. Kopirajte foldere `Runtime`, `Editor` i `Overlay~` u `Assets/Kruzic` svog projekta
3. Dodajte paket `com.unity.nuget.newtonsoft-json` kroz Package Manager

## Brzi početak

```csharp
using Kruzic.GameSDK;

public class GameManager : MonoBehaviour
{
    void Start()
    {
        // Igra je učitana
        KruzicSDK.Instance.Ready();

        // Da li je igrač prijavljen
        KruzicSDK.Instance.IsSignedIn((signedIn) =>
        {
            Debug.Log($"Korisnik prijavljen: {signedIn}");
        });

        // Podaci o igraču
        KruzicSDK.Instance.GetUserDetails((user) =>
        {
            if (user != null)
            {
                Debug.Log($"Ime: {user.name}");
            }
        });
    }
}
```

## API

### Inicijalizacija

#### `KruzicSDK.Instance.Ready()`

Obaveštava platformu da je igra učitana i spremna. Pozovite ovu metodu kada je igra spremna za igranje.

```csharp
void Start()
{
    KruzicSDK.Instance.Ready();
}
```

### Korisnik

#### `IsSignedIn(Action<bool> callback)`

Proverava da li je korisnik prijavljen.

```csharp
KruzicSDK.Instance.IsSignedIn((signedIn) =>
{
    if (signedIn)
    {
        // Korisnik je prijavljen
    }
});
```

#### `GetUserDetails(Action<UserDetails> callback)`

Vraća detalje o trenutnom korisniku.

```csharp
KruzicSDK.Instance.GetUserDetails((user) =>
{
    if (user != null)
    {
        Debug.Log($"ID: {user.id}");
        Debug.Log($"Ime: {user.name}");
        Debug.Log($"Slika: {user.image}");
    }
});
```

#### `GetUserId(Action<string> callback)`

Vraća samo ID korisnika.

```csharp
KruzicSDK.Instance.GetUserId((userId) =>
{
    Debug.Log($"User ID: {userId}");
});
```

### Podaci

#### `GetData<T>(string key, Action<T> callback)`

Učitava sačuvanu vrednost za trenutnog korisnika.

```csharp
[Serializable]
public class PlayerData
{
    public int level;
    public int coins;
}

KruzicSDK.Instance.GetData<PlayerData>("player", (data) =>
{
    if (data != null)
    {
        Debug.Log($"Level: {data.level}");
    }
});
```

`null` znači ili da ništa nije sačuvano ili da učitavanje nije uspelo. Da ne biste novim početkom
pregazili pravi napredak, koristite verziju sa greškom (postoji i za `LoadProgress` i `GetHighScore`):

```csharp
KruzicSDK.Instance.GetData<PlayerData>("player", (data, error) =>
{
    if (error != null) ShowRetry();      // nije učitano: ne upisujte ništa
    else if (data == null) NewGame();    // ništa nije sačuvano
    else Load(data);
});
```

#### `SetData<T>(string key, T value, Action<bool> callback = null)`

Čuva broj, tekst, `bool` ili klasu koju `JsonUtility` serijalizuje, do 1 KB po vrednosti. Broj u brojčanom polju može na rang-listu.

```csharp
var data = new PlayerData { level = 5, coins = 100 };
KruzicSDK.Instance.SetData("player", data, (success) =>
{
    Debug.Log($"Sačuvano: {success}");
});
KruzicSDK.Instance.SetData("best", 1200);
```

#### `DeleteData(string key, Action<bool> callback = null)`

Briše sačuvanu vrednost.

```csharp
KruzicSDK.Instance.DeleteData("player", (success) =>
{
    Debug.Log($"Obrisano: {success}");
});
```

#### `ListData(Action<string[]> callback)`

Vraća listu svih sačuvanih ključeva.

```csharp
KruzicSDK.Instance.ListData((keys) =>
{
    foreach (var key in keys)
    {
        Debug.Log($"Ključ: {key}");
    }
});
```

### Prijatelji i status

```csharp
var sdk = KruzicSDK.Instance;
sdk.GetIdToken(token => SendToMyServer(token));          // null za goste
sdk.GetFriends(friends => ShowFriends(friends));         // Friend[]
sdk.GetFriendsPresence(list => ShowPresence(list));      // FriendPresence[]
sdk.SetRichPresence("Dan 12 · Niš");                     // do 64 znaka, null briše
sdk.OnFriendsPresenceChanged += list => ShowPresence(list); // kada platforma sama javlja promene
```

### Pozivi prijatelja

Igra javlja da je igrač u grupi; Kružić crta listu prijatelja, šalje poziv
(važi 5 minuta) i igri prijatelja predaje tajnu grupe. Igra nikada ne šalje
pozive sama.

```csharp
sdk.Supports("invites", ok => inviteButton.SetActive(ok)); // starije verzije aplikacije nemaju pozive

sdk.SetJoinable(new JoinableParty {
    partyId = room.Id, size = 1, maxSize = 4,
    joinSecret = room.Code,  // 1-256 znakova bez razmaka; vidi ga svako koga pozovete
    joinable = "friends"     // "invite" (podrazumevano) ili "friends"
});
inviteButton.onClick.AddListener(() => sdk.OpenInviteDialog(invited => { }));

// I kada je igra pokrenuta iz poziva: platforma ga čuva dok se ne prijavite
sdk.OnJoin += secret => JoinRoom(secret);

sdk.ClearJoinable();          // zatvara grupu
sdk.SetGameplayActive(true);  // runda traje: pozivi čekaju do false
```

### Igra za više igrača bez servera

Platforma prenosi poruke između igrača; prvi igrač je domaćin i jedini menja zajedničko stanje.
Poruke i stanje su JSON tekst (`JsonUtility.ToJson` / `FromJson`), do 15 KiB.

```csharp
var sdk = KruzicSDK.Instance;
sdk.Supports("rooms", ok => multiplayerButton.SetActive(ok));

sdk.CreateRoom(new CreateRoomOptions { maxPlayers = 4 }, (room, error) =>
{
    if (room == null) { Debug.Log(error); return; }
    room.On("move", (json, from) => ApplyMove(JsonUtility.FromJson<Move>(json), from));
    room.OnStateChanged += json => Show(JsonUtility.FromJson<Board>(json));
    room.OnPlayersChanged += players => DrawLobby(players);
    room.OnClosed += reason => ShowMenu(reason); // "left", "lost", "replaced", ...
    room.Send("move", JsonUtility.ToJson(new Move { x = 1, y = 2 }));
    if (room.IsHost) room.SetState(JsonUtility.ToJson(board));
});

// Prijatelj koji prihvati poziv dobija kod
sdk.OnJoin += code => sdk.JoinRoom(code, (room, error) => { /* ... */ });
```

- `JoinOrCreateRoom(key, options, cb)` stavlja u istu sobu sve sa istim ključem: `Room.id` iz Discord poziva ili `Party.id`.
- `FindMatch(maxPlayers, ranked, cb)` traži nepoznatog protivnika; domaćin neka pozove `room.SetPublic(false)` kada igra počne.
- `SetState` zamenjuje celo stanje (JS SDK spaja delove). Poruka ili stanje preko 15 KiB baca `TOO_BIG`.
- Do 30 poruka u sekundi; ostale čekaju red.
- Kada veza pukne, platforma sama ponovo ulazi u sobu i igrač 30 s čuva mesto. Poruke poslate njemu u međuvremenu se gube, a po povratku stižu `OnStateChanged` i `OnPlayersChanged`.
- Sobe ne rade u Editoru; probajte ih u WebGL build-u na Kružiću.
- `QuickJoinRoom(tags, maxPlayers, cb)` ulazi u najstariju javnu sobu sa slobodnim mestom i tim oznakama (`null`: bilo koja). Bez takve sobe `cb` dobija grešku; tada napravite svoju sa `isPublic = true`. Proverite `Supports("room-list")`.

### Netcode for GameObjects

Igre na [Netcode for GameObjects](https://docs-multiplayer.unity3d.com/netcode/current/about/) mogu da idu preko Kružić sobe, bez svog servera, Relay-a i otvaranja portova. Domaćin sobe je Netcode host, ostali igrači su klijenti, a pozivi, kod sobe, `JoinOrCreateRoom`, `FindMatch` i `QuickJoinRoom` rade kao i inače.

1. Dodajte paket `com.unity.netcode.gameobjects` (1.0 ili noviji). `KruzicTransport` se pojavljuje tek tada; igre bez Netcode-a ga ne kompajliraju.
2. Na `NetworkManager` dodajte **Netcode > Kruzic Transport** i izaberite ga kao transport.
3. Kada soba postoji, pokrenite Netcode:

```csharp
using Kruzic.GameSDK.Netcode;

sdk.QuickJoinRoom(null, 4, (room, error) =>
{
    if (room == null) { sdk.CreateRoom(new CreateRoomOptions { maxPlayers = 4, isPublic = true }, OnRoom); return; }
    OnRoom(room, null);
});

void OnRoom(GameRoom room, string error)
{
    if (room == null) { Debug.Log(error); return; }
    room.StartNetcode(NetworkManager.Singleton); // StartHost za domaćina sobe, StartClient za ostale
}
```

Šta treba znati:

- **Kašnjenje.** Platforma sve šalje pouzdano i redom, kao TCP, pa `NetworkDelivery.Unreliable` ne pomaže: izgubljen paket zadrži i one iza sebe. Transport skuplja poruke i šalje najviše 25 puta u sekundi (ograničenje sobe je 30), što doda do 40 ms. Dobro radi za poteze, kartaške, društvene i sporije akcione igre; za brze pucačine i trke kašnjenje će se osetiti više nego na UDP-u.
- **Kada domaćin izađe.** Soba bira novog domaćina (sledeći po redu ulaska) i transport sam ponovo pokreće Netcode: novi domaćin postaje host, ostali se povezuju na njega. Netcode ne može da prenese svoje objekte, pa igra kreće od početka scene. Da nastavite gde ste stali, domaćin neka povremeno čuva kratak snimak igre u `room.SetState`, a vi ga vratite kada stigne `OnHostMigrated`:

```csharp
var transport = (KruzicTransport)NetworkManager.Singleton.NetworkConfig.NetworkTransport;
transport.OnHostMigrated += room =>
{
    if (room.IsHost) pendingRestore = JsonUtility.FromJson<Snapshot>(room.StateJson); // primenite posle StartHost
};
```

  Isključite `followNewHost` ako igra radije prekida partiju; tada klijenti samo dobiju disconnect.
- **Pukla veza.** Ako platforma izgubi poruku dok se igrač ponovo povezuje, transport prekida tu vezu umesto da Netcode nastavi sa pogrešnim stanjem. Igrač može ponovo da uđe sa `room.StartNetcode`.
- Protok je oko 250 KB/s po igraču (25 poruka po ~11 KB), dovoljno za uobičajen Netcode saobraćaj; velike poruke se same dele.
- `GetCurrentRtt` vraća 0.
- Sobe, pa ni transport, ne rade u Editoru; probajte u WebGL build-u na Kružiću.
- Ostale poruke u istoj sobi (`room.Send`) i dalje rade, samo ne koristite vrste koje počinju sa `ngo`.

Ceo primer je igra „Tenkovi“ (Package Manager > Samples, vidi `Samples~/Tanks/README.md`).

### Ekipa i Discord poziv

```csharp
sdk.GetParty(party => { if (party != null) Debug.Log($"{party.members.Length} u ekipi"); });
sdk.OnPartyChanged += party => { /* null: igrač više nije u ekipi */ };
sdk.GetRoom(room => { if (room != null) Debug.Log($"{room.players.Length} u pozivu ili ekipi"); });
sdk.OnRoomChanged += room => { };
```

`Room.players[].id` je Kružić ID igrača. Igrač bez naloga ima privremeni ID koji počinje sa `g_`.

### Pauza

```csharp
sdk.OnPause += reason => Pause();  // "menu", "background" ili "invite"
sdk.OnResume += () => Resume();
```

Platforma ne zamrzava igru; WebGL nastavlja da radi u pozadini samo ako je
`Application.runInBackground` uključen. U Editoru, prozor Mock Server ima
dugmad za OnJoin, OnPause i OnResume.

### Isečak ekrana (safe area)

Nema šta da se poziva: kad je paket u projektu, Unity-jev `Screen.safeArea` je tačan i u Web buildu. Igra ili
asset koji ga već koristi ostaje van isečka za kameru i linije za početni ekran bez izmena. Čitajte ga u `Update`,
jer se menja kad se telefon okrene.

### Helper metode

#### `SaveProgress<T>(T progress, Action<bool> callback = null)`

Čuva napredak igre pod ključem "progress".

```csharp
[Serializable]
public class GameProgress
{
    public int level;
    public int[] unlockedAchievements;
}

var progress = new GameProgress { level = 3 };
KruzicSDK.Instance.SaveProgress(progress);
```

#### `LoadProgress<T>(Action<T> callback)`

Učitava napredak igre.

```csharp
KruzicSDK.Instance.LoadProgress<GameProgress>((progress) =>
{
    if (progress != null)
    {
        currentLevel = progress.level;
    }
});
```

#### `SaveHighScore(int score, Action<bool> callback = null)`

Čuva rezultat kao broj pod ključem `highscore`. Za rang-listu na kontrolnoj tabli (**Podaci i rang-liste**) napravite brojčano polje `highscore` i uključite „Najbolji rezultat“, da bi ostao samo bolji.

```csharp
KruzicSDK.Instance.SaveHighScore(1000);
```

#### `GetHighScore(Action<int> callback)`

Učitava rezultat koji je sačuvao `SaveHighScore`, ili 0.

```csharp
KruzicSDK.Instance.GetHighScore((score) =>
{
    Debug.Log($"High score: {score}");
});
```

### Utility

#### `IsInIframe()`

Proverava da li igra radi unutar Kružić iframe-a.

```csharp
if (KruzicSDK.Instance.IsInIframe())
{
    // Igra je na Kružić platformi
}
```

### Unity `Social` API

Igre koje već koriste `UnityEngine.SocialPlatforms` (kao za Game Center ili Google Play Games) rade na Kružiću bez izmena: postavite Kružić kao aktivnu platformu.

```csharp
using UnityEngine.SocialPlatforms;

KruzicSocialPlatform.Activate();

Social.localUser.Authenticate((ok, error) =>
{
    if (ok) Debug.Log($"Zdravo, {Social.localUser.userName}");
});

// ID leaderboarda je polje iz šeme podataka igre (mora imati clientWrite)
Social.ReportScore(1200, "bestScore", ok => { });
Social.LoadScores("bestScore", scores => { });
```

- `localUser` je Kružić nalog. Gostu `Authenticate` nudi prijavu i vraća `false`; posle prijave pozovite ga ponovo.
- `LoadFriends` puni `localUser.friends` Kružić prijateljima.
- `ReportScore` upisuje rezultat samo ako je bolji od dosadašnjeg. Rezultat šalje igra, pa se smatra neproverenim.
- `LoadScores(ILeaderboard)` poštuje `range`; `UserScope.FriendsOnly` i `SetUserFilter` gledaju prvih 100 mesta. `userID` u rezultatima je javni ID igrača.
- Dostignuća su ona iz kontrolne table (ID je API naziv). `ReportProgress(id, procenat)` dostignuću sa ciljem upisuje srazmeran napredak, a bez cilja ga otključava na 100. Obaveštenje o otključavanju prikazuje platforma, pa ga igra ne prikazuje. Gost ne može da otključa dostignuće.
- `LoadAchievementDescriptions` ne učitava ikonice (`image` je `null`). `ShowLeaderboardUI` i `ShowAchievementsUI` ne prikazuju ništa: Kružić ih prikazuje na profilu i stranici igre.

### Dostignuća i rezultati prijatelja

```csharp
var protocol = KruzicSDK.Instance.Protocol;
protocol.UnlockAchievement(new UnlockAchievementPayload { id = "first_win" });
protocol.SetAchievementProgress(new SetAchievementProgressPayload { id = "wins_100", value = 37 }); // ukupno, ne razlika

// Rezultat runde i rezultati prijatelja iz iste runde
protocol.SubmitResult(new SubmitResultPayload { field = "result", round = "2026-12-28", value = 3 }, (r, error) =>
{
    if (error == null) foreach (var f in r.friends) Debug.Log($"{f.rank}. {f.username}: {f.formattedValue}");
});
```

### Sve poruke platforme (`Protocol`)

`KruzicSDK.Instance.Protocol` ima po jedan poziv za svaku poruku platforme, generisan iz istog opisa kao JavaScript SDK. Nova mogućnost platforme radi u Unity-ju čim izađe nova verzija paketa, i pre nego što dobije metodu iznad. Callback dobija odgovor i `null`, ili podrazumevanu vrednost i grešku.

```csharp
KruzicSDK.Instance.Protocol.GetTheme((theme, error) =>
{
    if (error == null) Debug.Log($"Tema: {theme}");
});

KruzicSDK.Instance.Protocol.Haptic(new HapticPayload { style = "success" });

// Svi događaji platforme, kao ime i JSON (imena su u HostEvents)
KruzicSDK.Instance.OnHostEvent += (name, json) =>
{
    if (name == HostEvents.UserChanged)
        Debug.Log(ProtocolJson.Read<UserChangedEvent>(json).userId);
};
```

`Runtime/Generated/KruzicProtocol.g.cs` se ne menja ručno: pravi se iz `packages/game-sdk/src/protocol.ts` u repozitorijumu platforme.

## Igra kao posebna aplikacija

Igra koja ima i svoju aplikaciju na App Store-u ili Google Play-u koristi iste pozive kao na Kružiću. Prijava, prijatelji, dostignuća i rang-liste otvaraju se preko igre, a napredak je isti na oba mesta. Bez interneta se napredak čuva na telefonu i šalje kasnije.

1. U **Project Settings > Kružić** upišite ID igre sa kontrolne table.
2. Pošaljite na contact@kruzic.rs ID igre, Bundle ID (App Store) i package name sa SHA-1 otiskom ključa za potpisivanje (Google Play), da vam uključimo prijavu.
3. Na [developer.apple.com](https://developer.apple.com/account/resources/identifiers/list) za App ID igre uključite **Sign in with Apple**.
4. Napravite iOS ili Android build kao i do sada. Paket sam dodaje sve što prijavi treba.

Potrebni su iOS 13 ili noviji, i Android 6 ili noviji sa target API 35 ili novijim.

```csharp
// Dugme za Kružić u meniju igre: samo tamo gde panel postoji
KruzicSDK.Instance.Supports("panel", supported => kruzicButton.SetActive(supported));

public void OnKruzicButton() => KruzicSDK.Instance.OpenPanel("leaderboards");
```

- `OpenPanel` prima `friends`, `achievements`, `leaderboards` ili `account`. Gostu prvo otvara prijavu.
- Pozovite `Ready()` kad je igra spremna i `SetGameplayActive(true)` na početku runde: ponuda za prijavu se tada ne pojavljuje usred igre.
- Dok je panel otvoren stiže `OnPause("menu")`, a posle njega `OnResume`.
- Kad se igrač prijavi ili promeni nalog, stiže `OnUserChanged`: učitajte napredak ponovo. Igra koja ne koristi taj događaj vraća se na prvu scenu.
- Sobe i pozivi za sada rade samo na Kružiću, pa pre njih proverite `Supports("rooms")`.
- U Unity Editoru se panel ne prikazuje.

## Editor/Dev Mode

U Unity Editoru SDK ne razgovara sa Kružićem: podatke čuva u `PlayerPrefs`, a igrač je probni:

- `IsSignedIn` vraća `true`
- `GetUserDetails` vraća dev korisnika sa ID-jem "dev-user"
- `GetData`/`SetData` koriste `PlayerPrefs`

Rang-liste, dostignuća, sobe i pozivi preko `Protocol` rade tek u Web buildu na Kružiću.

## Primer: Čuvanje napretka

```csharp
using System;
using UnityEngine;
using Kruzic.GameSDK;

[Serializable]
public class GameSave
{
    public int level = 1;
    public int coins = 0;
    public string[] achievements = new string[0];
}

public class SaveManager : MonoBehaviour
{
    private GameSave currentSave;

    void Start()
    {
        KruzicSDK.Instance.Ready();
        LoadGame();
    }

    public void LoadGame()
    {
        KruzicSDK.Instance.LoadProgress<GameSave>((save) =>
        {
            currentSave = save ?? new GameSave();
            Debug.Log($"Loaded: Level {currentSave.level}, Coins {currentSave.coins}");
        });
    }

    public void SaveGame()
    {
        KruzicSDK.Instance.SaveProgress(currentSave, (success) =>
        {
            if (success)
            {
                Debug.Log("Game saved!");
            }
        });
    }

    public void AddCoins(int amount)
    {
        currentSave.coins += amount;
        SaveGame();
    }

    public void CompleteLevel()
    {
        currentSave.level++;
        SaveGame();
    }
}
```

## WebGL Build Settings

**Unity 6 i noviji:** izaberite **Kruzic > Build profil za Kružić**. Komanda pravi profil `Assets/Settings/Build Profiles/Kruzic.asset` i postavlja ga kao aktivan. Podešavanja su samo u tom profilu, pa se buildovi za druge platforme ne menjaju. Profil dodajte u git. Kada ažurirate SDK, pokrenite komandu ponovo.

Profil čuva svoju kopiju Player podešavanja iz trenutka kada je napravljen. Ime, verziju i ikonicu igre posle toga menjajte u samom profilu (**File > Build Profiles > Kruzic**).

**Starije verzije:** ista podešavanja unesite ručno u **Player Settings** (ona koja vaša verzija ima).

| Podešavanje | Vrednost | Zašto |
|---|---|---|
| Texture Compression | ASTC | Telefoni ne podržavaju DXT, pa bi ga raspakovali u memoriju. Računari bez ASTC-a rade isto to, ali imaju više memorije |
| Code Optimization | Disk Size with LTO | Manje preuzimanje. Build traje duže |
| IL2CPP Code Generation | Optimize for code size | Manje preuzimanje |
| Strip Engine Code | uključeno | Izbacuje delove Unity-ja koje igra ne koristi |
| Compression Format | Gzip | |
| Decompression Fallback | uključeno | Igra radi i kada je aplikacija učitava sa telefona |
| Name Files As Hashes | isključeno | Ista imena datoteka u svakoj verziji |
| Data Caching | uključeno | Pretraživač čuva igru za sledeći put |
| Enable Exceptions | Explicitly Thrown Exceptions Only | Sa „None“ svaki izuzetak zaustavlja igru, i kada ga kod hvata |
| Target WebAssembly 2023 | uključeno | Manji i brži kod. Traži Safari (iOS) 16.4, Chrome 91 ili Firefox 89 |
| Debug Symbols | Off | |
| Enable Multithreading | isključeno | Kružić ne šalje zaglavlja koja niti traže |
| Run In Background | uključeno | Igra prima poruke i kada nije u fokusu |

Managed Stripping Level profil ne menja: viši nivo smanjuje igru, ali može da izbaci klase koje se koriste samo kroz JSON ili refleksiju. Probajte ga na svojoj igri.

## Licenca

MIT
