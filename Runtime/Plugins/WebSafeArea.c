// Puts a function of ours in front of the engine's Screen.safeArea, so games and assets that already use it
// see the phone's notch on the web. If a Unity version names it differently, nothing changes.
typedef struct { float x, y, width, height; } Rect;
typedef void (*Method)(void);
typedef void (*GetSafeArea)(Rect *);

// Weak: a Unity without IL2CPP's API still links
extern Method il2cpp_resolve_icall(const char *name) __attribute__((weak));
extern void il2cpp_add_internal_call(const char *name, Method method) __attribute__((weak));
extern void KruzicTrimSafeArea(Rect *area); // KruzicSDK.jslib

static const char *NAME = "UnityEngine.Screen::get_safeArea_Injected(UnityEngine.Rect&)";
static GetSafeArea engineSafeArea;

static void safeArea(Rect *area)
{
    engineSafeArea(area);
    KruzicTrimSafeArea(area);
}

void KruzicHookSafeArea(void)
{
    if (engineSafeArea || !il2cpp_resolve_icall || !il2cpp_add_internal_call) return;
    engineSafeArea = (GetSafeArea)il2cpp_resolve_icall(NAME);
    if (engineSafeArea) il2cpp_add_internal_call(NAME, (Method)safeArea);
}
