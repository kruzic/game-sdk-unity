// Stand-in for Unity: IL2CPP's internal call table (libil2cpp vm/InternalCalls.cpp: last Add wins, Resolve
// falls back to the name without parameters) and the code it generates for Screen.safeArea.
#include <map>
#include <string>
#include <emscripten.h>

struct Rect { float x, y, width, height; };
typedef void (*Method)();
static std::map<std::string, Method> calls;

extern "C" {
void il2cpp_add_internal_call(const char *name, Method method) { calls[name] = method; }
Method il2cpp_resolve_icall(const char *name)
{
    auto it = calls.find(name);
    if (it != calls.end()) return it->second;
    std::string shortName(name);
    it = calls.find(shortName.substr(0, shortName.find('(')));
    return it == calls.end() ? nullptr : it->second;
}
void KruzicHookSafeArea();
}

static void engineSafeArea(Rect *r)
{
    *r = {0, 0, (float)EM_ASM_INT(return Module.screen ? Module.screen[0] : Module.canvas.width), (float)EM_ASM_INT(return Module.screen ? Module.screen[1] : Module.canvas.height)};
}

extern "C" EMSCRIPTEN_KEEPALIVE void start(int registered)
{
    if (registered) il2cpp_add_internal_call("UnityEngine.Screen::get_safeArea_Injected", (Method)engineSafeArea);
    KruzicHookSafeArea();
    KruzicHookSafeArea(); // twice must not make it call itself
}

extern "C" EMSCRIPTEN_KEEPALIVE float *read()
{
    static Rect out;
    static void (*icall)(Rect *);
    if (!icall) icall = (void (*)(Rect *))il2cpp_resolve_icall("UnityEngine.Screen::get_safeArea_Injected(UnityEngine.Rect&)");
    if (icall) icall(&out);
    return &out.x;
}
