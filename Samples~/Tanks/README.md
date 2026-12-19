# Tenkovi: Netcode for GameObjects na Kružić sobama

Mala arena za do 4 igrača: vozite tenk, pogodite druge pet puta. Pokazuje `KruzicTransport`:
igra nema svoj server, Relay ni Lobby, sve ide kroz Kružić sobu (`QuickJoinRoom`, `CreateRoom`, pozivi prijatelja).

## Pokretanje

1. Novi projekat sa šablonom **3D (Built-In Render Pipeline)**, Unity 2022.3 ili noviji.
2. Package Manager: dodajte `com.unity.netcode.gameobjects` (1.0+) i ovaj paket
   (`https://github.com/kruzic/game-sdk-unity.git`), pa u njegovom delu **Samples** uvezite „Tenkovi“.
3. Meni **Kružić > Tenkovi > Napravite scenu** pravi tenk, arenu i `Generated/Tanks.unity` i podešava WebGL
   (šablon stranice preko celog ekrana, bez Unity okvira, Gzip sa rezervom za dekompresiju, Active Input Handling „Both“: ako Unity to traži, ponovo ga pokrenite).
4. **File > Build Settings > WebGL > Build**, pa otpremite folder igre na Kružić (`kruzic deploy`).
5. U podešavanjima igre na Kružiću, na strani SDK, uključite SDK i „Sobe“ (`rooms`). Bez toga dugmad javljaju da igra za više igrača nije uključena.

U Editoru nema soba, pa igra za više igrača radi tek u WebGL buildu na kruzic.rs ili u aplikaciji.
Iz komandne linije: `Unity -batchmode -quit -projectPath . -executeMethod Kruzic.Samples.Tanks.Editor.TanksSceneBuilder.BuildAndMakeWebGL`.

## Kako radi

- `TanksGame`: meni, soba i `room.StartNetcode(NetworkManager.Singleton)`. Domaćin sobe je Netcode host.
- `Tank`: vlasnik vozi i upisuje poziciju (`NetworkVariable` sa pravom upisa vlasnika), ostali je glatko prate.
  Host odlučuje o pogocima, životima i poenima. Granata leti kod svih, ali štetu računa samo hostova kopija.
- Kada domaćin izađe, transport bira novog i igra kreće ispočetka.

Kontrole: WASD ili strelice i razmak ili klik; na telefonu levi palac vozi, desni puca.

Zasnovano na primeru „Tanks“ iz [Mirror](https://github.com/MirrorNetworking/Mirror) (MIT). Zasluge za grafiku i zvuk su u `CREDITS.md`.
