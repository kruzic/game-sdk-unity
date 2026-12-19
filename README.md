# Kružić Game SDK za Unity

SDK za integraciju Unity igara sa [Kružić](https://kruzic.rs) platformom.

## Zahtevi

- Unity 2020.3 ili noviji
- WebGL build target
- Newtonsoft.Json (`com.unity.nuget.newtonsoft-json`): Package Manager ga dodaje sam uz ovaj paket

## Instalacija

### Opcija 1: Unity Package Manager (preporučeno)

1. Otvori **Window > Package Manager**
2. Klikni **+** dugme i izaberi **Add package from git URL...**
3. Unesi: `https://github.com/kruzic/game-sdk-unity.git`

### Opcija 2: Ručna instalacija

1. Preuzmi ovaj repozitorijum
2. Kopiraj `Runtime` folder u `Assets/Kruzic` folder tvog projekta
3. Dodaj paket `com.unity.nuget.newtonsoft-json` kroz Package Manager

## Brzi početak

```csharp
using Kruzic.GameSDK;

public class GameManager : MonoBehaviour
{
    void Start()
    {
        // Obavesti platformu da je igra spremna
        KruzicSDK.Instance.Ready();

        // Proveri da li je korisnik prijavljen
        KruzicSDK.Instance.IsSignedIn((signedIn) =>
        {
            Debug.Log($"Korisnik prijavljen: {signedIn}");
        });

        // Dobij podatke o korisniku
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

## API Reference

### Inicijalizacija

#### `KruzicSDK.Instance.Ready()`

Obaveštava platformu da je igra učitana i spremna. Pozovi ovu metodu kada se igra inicijalizuje.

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

#### `SetData<T>(string key, T value, Action<bool> callback = null)`

Čuva vrednost za trenutnog korisnika. Vrednost mora biti serijalizabilna.

```csharp
var data = new PlayerData { level = 5, coins = 100 };
KruzicSDK.Instance.SetData("player", data, (success) =>
{
    Debug.Log($"Sačuvano: {success}");
});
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

### Ekipa i Discord poziv

```csharp
sdk.GetParty(party => { if (party != null) Debug.Log($"{party.members.Length} u ekipi"); });
sdk.OnPartyChanged += party => { /* null: igrač više nije u ekipi */ };
sdk.GetRoom(room => { if (room != null) Debug.Log($"{room.players.Length} u Discord pozivu"); });
sdk.OnRoomChanged += room => { };
```

`Room.players` nose Discord ID, ne Kružić ID.

### Pauza

```csharp
sdk.OnPause += reason => Pause();  // "menu", "background" ili "invite"
sdk.OnResume += () => Resume();
```

Platforma ne zamrzava igru; WebGL nastavlja da radi u pozadini samo ako je
`Application.runInBackground` uključen. U Editoru, prozor Mock Server ima
dugmad za OnJoin, OnPause i OnResume.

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

Čuva high score.

```csharp
KruzicSDK.Instance.SaveHighScore(1000);
```

#### `GetHighScore(Action<int> callback)`

Učitava high score.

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
- Dostignuća još ne postoje na Kružiću: `ReportProgress` vraća `false`, a liste su prazne. `ShowLeaderboardUI` i `ShowAchievementsUI` ne prikazuju ništa.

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

## Editor/Dev Mode

Kada razvijaš u Unity Editoru (van WebGL build-a), SDK automatski koristi `PlayerPrefs` za čuvanje podataka i vraća mock podatke za korisnika:

- `IsSignedIn` vraća `true`
- `GetUserDetails` vraća dev korisnika sa ID-jem "dev-user"
- `GetData`/`SetData` koriste `PlayerPrefs`

Ovo omogućava testiranje bez potrebe za deploy-ovanjem na Kružić.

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

Za optimalan rad na Kružić platformi, preporučujemo sledeća podešavanja:

1. **Player Settings > Resolution and Presentation**
   - Run In Background: ✓ Enabled

2. **Player Settings > Publishing Settings**
   - Compression Format: Gzip ili Brotli
   - Decompression Fallback: ✓ Enabled

## Licenca

MIT
