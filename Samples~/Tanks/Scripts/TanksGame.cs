using Kruzic.GameSDK;
using Kruzic.GameSDK.Netcode;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Kruzic.Samples.Tanks
{
    // Menu, Kružić room and HUD. A room is opened (quick play or with friends), then
    // room.StartNetcode makes the room's host the Netcode host and everyone else a client.
    public class TanksGame : MonoBehaviour
    {
        public static TanksGame Instance { get; private set; }

        public Font font;
        public Material shellMaterial;
        public AudioClip shotSound, explosionSound;
        public float shellSpeed = 45f;

        KruzicSDK _sdk;
        GameRoom _room;
        GameObject _menu, _hud;
        Text _status, _hudText, _centerText;
        Button[] _menuButtons;

        void Awake()
        {
            Instance = this;
            BuildUi();
        }

        void Start()
        {
            _sdk = KruzicSDK.Instance;
            _sdk.Ready();
            _sdk.OnJoin += code => WhenSignedIn(() => _sdk.JoinRoom(code, OnRoom));
            _sdk.OnPause += _ => AudioListener.pause = true;
            _sdk.OnResume += () => AudioListener.pause = false;
            ((KruzicTransport)NetworkManager.Singleton.NetworkConfig.NetworkTransport).OnHostMigrated +=
                room => _centerText.text = "Domaćin je izašao. Igra počinje ispočetka…";

            ShowMenu(Application.isMobilePlatform ? "Vozite levim palcem, pucajte desnim." : "Vozite sa WASD, pucajte razmakom ili klikom.", true);
        }

        void QuickPlay() => WhenSignedIn(() =>
        {
            ShowMenu("Tražimo sobu…", false);
            _sdk.QuickJoinRoom(null, 4, (room, error) =>
            {
                if (room != null) Enter(room);
                else _sdk.CreateRoom(new CreateRoomOptions { maxPlayers = 4, isPublic = true, invitePopup = false }, OnRoom);
            });
        });

        void PlayWithFriends() => WhenSignedIn(() =>
        {
            ShowMenu("Pravimo sobu…", false);
            _sdk.CreateRoom(new CreateRoomOptions { maxPlayers = 4, invitePopup = true }, OnRoom);
        });

        // Buttons always answer: no rooms here, not signed in, or the room itself fails all say why
        void WhenSignedIn(System.Action then)
        {
            ShowMenu("Povezivanje…", false);
            _sdk.Supports("rooms", rooms =>
            {
                if (!rooms) ShowMenu("Igra za više igrača ovde nije uključena. Probajte na kruzic.rs ili u Kružić aplikaciji.", true);
                else _sdk.IsSignedIn(signedIn =>
                {
                    if (signedIn) then();
                    else ShowMenu("Prijavite se na Kružić da biste igrali sa drugima.", true);
                });
            });
        }

        void OnRoom(GameRoom room, string error)
        {
            if (room == null) ShowMenu($"Soba nije otvorena ({error}).", true);
            else Enter(room);
        }

        void Enter(GameRoom room)
        {
            _room = room;
            room.OnClosed += Closed;
            if (!room.StartNetcode(NetworkManager.Singleton))
            {
                room.Leave();
                _status.text = "Igra nije mogla da počne.";
                return;
            }
            _menu.SetActive(false);
            _hud.SetActive(true);
            _centerText.text = "";
            TanksInput.Enabled = true;
        }

        void Closed(string reason)
        {
            if (NetworkManager.Singleton.IsListening) NetworkManager.Singleton.Shutdown();
            _room = null;
            TanksCamera.Follow(null);
            ShowMenu(reason == "left" ? "" : "Veza sa sobom je prekinuta.", true);
        }

        void ShowMenu(string status, bool buttons)
        {
            _menu.SetActive(true);
            _hud.SetActive(false);
            TanksInput.Enabled = false;
            _status.text = status;
            foreach (var b in _menuButtons) b.interactable = buttons;
        }

        void Update()
        {
            if (_room == null) return;
            var me = Tank.Local;
            _hudText.text = $"Soba {_room.Code} · {_room.Players.Length}/{_room.MaxPlayers}\nPogoci: {(me ? me.Kills.Value : 0)}";
            if (!me) _centerText.text = string.IsNullOrEmpty(_centerText.text) ? "Povezivanje…" : _centerText.text;
            else _centerText.text = me.Alive ? "" : "Uništeni ste";
        }

        public void SpawnShell(Tank shooter, Vector3 from, Vector3 direction)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Shell";
            go.transform.position = from;
            go.transform.localScale = Vector3.one * 0.6f;
            go.GetComponent<Renderer>().sharedMaterial = shellMaterial;
            go.GetComponent<Collider>().isTrigger = true;
            go.AddComponent<Rigidbody>().isKinematic = true;
            var shell = go.AddComponent<Shell>();
            shell.shooter = shooter;
            shell.velocity = direction * shellSpeed;
            shell.dealsDamage = NetworkManager.Singleton.IsServer;
            if (shotSound) AudioSource.PlayClipAtPoint(shotSound, from);
        }

        public void Explode(Vector3 at)
        {
            if (explosionSound) AudioSource.PlayClipAtPoint(explosionSound, at);
        }

        #region UI built in code, so the sample needs no hand-made scene

        void BuildUi()
        {
            var canvasGo = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;

            _menu = Panel(canvas.transform, new Color(0f, 0f, 0f, 0.55f));
            Label(_menu.transform, "Tenkovi", 96, new Vector2(0.5f, 0.72f));
            _status = Label(_menu.transform, "", 28, new Vector2(0.5f, 0.58f));
            _menuButtons = new[]
            {
                MakeButton(_menu.transform, "Brza igra", new Vector2(0.5f, 0.44f), QuickPlay),
                MakeButton(_menu.transform, "Igrajte sa prijateljima", new Vector2(0.5f, 0.31f), PlayWithFriends),
            };

            _hud = new GameObject("HUD", typeof(RectTransform));
            Stretch(_hud.transform, canvas.transform);
            _hudText = Label(_hud.transform, "", 28, new Vector2(0f, 1f));
            _hudText.alignment = TextAnchor.UpperLeft;
            var r = _hudText.rectTransform;
            r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(24, -24);
            _centerText = Label(_hud.transform, "", 48, new Vector2(0.5f, 0.6f));
            var exit = MakeButton(_hud.transform, "Izađite", new Vector2(1f, 1f), () => _room?.Leave());
            var e = (RectTransform)exit.transform;
            e.pivot = new Vector2(1f, 1f);
            e.sizeDelta = new Vector2(200, 72);
            e.anchoredPosition = new Vector2(-24, -24);

            var circle = Circle();
            var ring = Image(canvas.transform, circle, new Color(1f, 1f, 1f, 0.15f));
            var knob = Image(canvas.transform, circle, new Color(1f, 1f, 1f, 0.45f));
            var input = gameObject.AddComponent<TanksInput>();
            input.canvas = canvas;
            input.stickRing = ring;
            input.stickKnob = knob;
        }

        static void Stretch(Transform child, Transform parent)
        {
            var r = (RectTransform)child;
            r.SetParent(parent, false);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        static GameObject Panel(Transform parent, Color color)
        {
            var go = new GameObject("Menu", typeof(RectTransform), typeof(Image));
            Stretch(go.transform, parent);
            go.GetComponent<Image>().color = color;
            return go;
        }

        Text Label(Transform parent, string text, int size, Vector2 anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.sizeDelta = new Vector2(1100, size * 2.6f);
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.text = text;
            t.raycastTarget = false;
            return t;
        }

        Button MakeButton(Transform parent, string text, Vector2 anchor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.sizeDelta = new Vector2(520, 88);
            go.GetComponent<Image>().color = new Color(0.16f, 0.45f, 1f);
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(onClick);
            Label(go.transform, text, 32, new Vector2(0.5f, 0.5f)).rectTransform.sizeDelta = r.sizeDelta;
            return button;
        }

        static RectTransform Image(Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject("Stick", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            go.SetActive(false);
            return (RectTransform)go.transform;
        }

        static Sprite Circle()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x - size / 2f + 0.5f, y - size / 2f + 0.5f).magnitude;
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(size / 2f - d)));
            }
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        #endregion
    }
}
