package rs.kruzic.overlay;

import android.app.Activity;
import android.app.Application;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ApplicationInfo;
import android.graphics.Color;
import android.graphics.Insets;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.util.Base64;
import android.util.Log;
import android.view.HapticFeedbackConstants;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.inputmethod.InputMethodManager;
import android.webkit.JavascriptInterface;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.window.OnBackInvokedCallback;
import android.window.OnBackInvokedDispatcher;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Kružić over a running game: a see-through web view with the overlay page. The messages are
 * described in packages/overlay/src/bridge.ts of the platform. Knows nothing about the engine:
 * the engine's part passes the game's messages in and gets the answers through {@link Game}.
 * Everything here runs on the main thread.
 */
public final class KruzicOverlay {
    /** Gets "sdk" and "restart" messages, as the page sent them. */
    public interface Game {
        void onMessage(String json);
    }

    static final String TAG = "Kruzic";
    static final String PAGE_URL = "https://www.kruzic.rs/overlay/v1";
    /** A page that hasn't said hello by then is broken; the one that came with the game replaces it. */
    private static final long HELLO_MS = 15000;

    private static KruzicOverlay current;

    private final Activity activity;
    private final String gameId;
    private final Game game;
    private final SharedPreferences store;
    private final SharedPreferences secrets;
    private final OverlayPage page;
    private final Handler main = new Handler(Looper.getMainLooper());

    private WebView web;
    private boolean ready;
    private boolean open;
    private boolean online = true;
    private int crashes;
    private String gameReady;
    private final List<String> waiting = new ArrayList<>();
    private Object backCallback;

    // The sign-in that waits for the browser
    private int browserSignIn = -1;
    private String verifier;

    public KruzicOverlay(Activity activity, String gameId, Game game) {
        this.activity = activity;
        this.gameId = gameId;
        this.game = game;
        store = activity.getSharedPreferences("kruzic_overlay", Activity.MODE_PRIVATE);
        secrets = activity.getSharedPreferences("kruzic_overlay_key", Activity.MODE_PRIVATE);
        page = new OverlayPage(activity);
        current = this;
        watchApp();
        watchNetwork();
        load();
        page.update();
    }

    /** A message from the game: {type, requestId, payload}. */
    public void send(String message) {
        // Said once; a page that had to start again must hear it too
        if (message.startsWith("{\"type\":\"GAME_READY\"")) gameReady = message;
        String json = "{\"t\":\"sdk\",\"message\":" + message + "}";
        if (ready) tell(json);
        else if (!message.equals(gameReady)) waiting.add(json);
    }

    // ─── The page ───────────────────────────────────────────────────────

    private void load() {
        ready = false;
        web = new Page(activity);
        activity.addContentView(web, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        setView("hidden");
        final WebView loading = web;
        web.loadDataWithBaseURL(PAGE_URL, page.read(), "text/html", "utf-8", null);
        main.postDelayed(() -> {
            if (ready || web != loading || !page.dropDownloaded()) return;
            Log.w(TAG, "The downloaded page did not start, using the one from the game");
            remove();
            load();
        }, HELLO_MS);
    }

    private void remove() {
        ((ViewGroup) web.getParent()).removeView(web);
        web.destroy();
    }

    private void tell(String json) {
        web.evaluateJavascript("window.kruzicOverlay(" + json + ")", null);
    }

    private void tell(JSONObject message) {
        if (ready) tell(message.toString());
    }

    private void receive(String json) {
        try {
            JSONObject m = new JSONObject(json);
            switch (m.getString("t")) {
                case "hello":
                    begin();
                    break;
                case "sdk":
                case "restart":
                    game.onMessage(json);
                    break;
                case "view":
                    setView(m.getString("mode"));
                    break;
                case "token":
                    put(secrets, "token", m);
                    break;
                case "store":
                    keep(m);
                    break;
                case "signIn":
                    signIn(m);
                    break;
                case "open":
                    openOutside(m.getString("url"));
                    break;
                case "haptic":
                    haptic(m.optString("style"));
                    break;
                case "share":
                    share(m.getInt("id"), m.getString("text"));
                    break;
                default: // from a newer page
            }
        } catch (JSONException e) {
            Log.e(TAG, "Bad message from the page", e);
        }
    }

    private void begin() throws JSONException {
        JSONObject saved = new JSONObject();
        for (Map.Entry<String, ?> e : store.getAll().entrySet()) saved.put(e.getKey(), e.getValue());
        String token = secrets.getString("token", null);
        JSONObject init = new JSONObject()
                .put("t", "init")
                .put("gameId", gameId)
                .put("appId", activity.getPackageName())
                .put("platform", "android")
                .put("token", token == null ? JSONObject.NULL : token)
                .put("store", saved)
                .put("insets", insets(web.getRootWindowInsets()))
                .put("online", online)
                .put("signIn", new JSONArray().put("google").put("browser"));
        ready = true;
        tell(init);
        for (String message : waiting) tell(message);
        waiting.clear();
        if (gameReady != null) tell("{\"t\":\"sdk\",\"message\":" + gameReady + "}");
    }

    private void keep(JSONObject m) throws JSONException {
        put(store, m.getString("key"), "value", m);
    }

    private static void put(SharedPreferences where, String key, JSONObject m) {
        put(where, key, key, m);
    }

    private static void put(SharedPreferences where, String key, String field, JSONObject m) {
        SharedPreferences.Editor edit = where.edit();
        if (m.isNull(field)) edit.remove(key);
        else edit.putString(key, m.optString(field));
        edit.apply();
    }

    /** "open" takes all touches, "notice" only shows, "hidden" costs the game nothing. */
    private void setView(String mode) {
        web.setVisibility(mode.equals("hidden") ? View.INVISIBLE : View.VISIBLE);
        open = mode.equals("open");
        web.setFocusable(open);
        web.setFocusableInTouchMode(open);
        if (open) web.requestFocus();
        else {
            InputMethodManager keyboard = (InputMethodManager) activity.getSystemService(Activity.INPUT_METHOD_SERVICE);
            keyboard.hideSoftInputFromWindow(web.getWindowToken(), 0);
            web.clearFocus();
        }
        catchBack(open);
    }

    private final class Page extends WebView {
        Page(Activity activity) {
            super(activity);
            setBackgroundColor(Color.TRANSPARENT);
            setOverScrollMode(View.OVER_SCROLL_NEVER);
            setVerticalScrollBarEnabled(false);
            setHorizontalScrollBarEnabled(false);
            setHapticFeedbackEnabled(false);
            // No text selection, no "copy link" menu
            setOnLongClickListener(v -> true);
            WebSettings s = getSettings();
            s.setJavaScriptEnabled(true);
            s.setTextZoom(100);
            s.setSupportZoom(false);
            s.setAllowFileAccess(false);
            s.setAllowContentAccess(false);
            boolean debug = (activity.getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0;
            WebView.setWebContentsDebuggingEnabled(debug);
            addJavascriptInterface(new Object() {
                @JavascriptInterface
                public void post(String json) {
                    main.post(() -> {
                        if (web == Page.this) receive(json);
                    });
                }
            }, "KruzicApp");
            setWebViewClient(new WebViewClient() {
                @Override
                public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                    openOutside(request.getUrl().toString());
                    return true;
                }

                @Override
                public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
                    if (view == web) {
                        remove();
                        crashes++;
                        // The phone has no memory for it: the game goes on without Kružić
                        if (crashes < 4) load();
                        else ready = false;
                    }
                    return true; // without this Android closes the game
                }
            });
            setOnApplyWindowInsetsListener((v, i) -> {
                keyboard(i);
                try {
                    tell(new JSONObject().put("t", "insets").put("insets", insets(i)));
                } catch (JSONException ignored) {
                }
                return i;
            });
        }

        @Override
        public boolean dispatchTouchEvent(MotionEvent event) {
            return open && super.dispatchTouchEvent(event);
        }

        @Override
        public boolean dispatchKeyEvent(KeyEvent event) {
            if (open && event.getKeyCode() == KeyEvent.KEYCODE_BACK) {
                if (event.getAction() == KeyEvent.ACTION_UP) back();
                return true;
            }
            return super.dispatchKeyEvent(event);
        }
    }

    private void back() {
        if (ready) tell("{\"t\":\"back\"}");
    }

    /** Android 13 and later can send the back gesture here instead of as a key. */
    private void catchBack(boolean on) {
        if (Build.VERSION.SDK_INT < 33) return;
        OnBackInvokedDispatcher dispatcher = activity.getOnBackInvokedDispatcher();
        if (on && backCallback == null) {
            OnBackInvokedCallback callback = this::back;
            dispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_OVERLAY, callback);
            backCallback = callback;
        } else if (!on && backCallback != null) {
            dispatcher.unregisterOnBackInvokedCallback((OnBackInvokedCallback) backCallback);
            backCallback = null;
        }
    }

    // ─── The phone ──────────────────────────────────────────────────────

    /** In the page's pixels. */
    private JSONObject insets(WindowInsets i) throws JSONException {
        int top = 0, right = 0, bottom = 0, left = 0;
        if (i != null && Build.VERSION.SDK_INT >= 30) {
            Insets a = i.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            top = a.top;
            right = a.right;
            bottom = i.isVisible(WindowInsets.Type.ime()) ? 0 : a.bottom;
            left = a.left;
        } else if (i != null) {
            top = i.getSystemWindowInsetTop();
            right = i.getSystemWindowInsetRight();
            left = i.getSystemWindowInsetLeft();
            bottom = Math.min(i.getSystemWindowInsetBottom(), i.getStableInsetBottom());
        }
        float d = activity.getResources().getDisplayMetrics().density;
        return new JSONObject()
                .put("top", top / d)
                .put("right", right / d)
                .put("bottom", bottom / d)
                .put("left", left / d);
    }

    /** The page ends above the keyboard. */
    private void keyboard(WindowInsets i) {
        if (Build.VERSION.SDK_INT < 30 || web == null || web.getLayoutParams() == null) return;
        int height = open && i.isVisible(WindowInsets.Type.ime())
                ? i.getInsets(WindowInsets.Type.ime()).bottom : 0;
        ViewGroup.MarginLayoutParams p = (ViewGroup.MarginLayoutParams) web.getLayoutParams();
        if (p.bottomMargin == height) return;
        p.bottomMargin = height;
        web.setLayoutParams(p);
    }

    private void watchApp() {
        activity.getApplication().registerActivityLifecycleCallbacks(new Application.ActivityLifecycleCallbacks() {
            @Override
            public void onActivityStarted(Activity a) {
                active(a, true);
            }

            @Override
            public void onActivityStopped(Activity a) {
                active(a, false);
            }

            private void active(Activity a, boolean active) {
                if (a == activity && ready) tell("{\"t\":\"active\",\"active\":" + active + "}");
            }

            @Override
            public void onActivityCreated(Activity a, Bundle b) {}

            @Override
            public void onActivityResumed(Activity a) {}

            @Override
            public void onActivityPaused(Activity a) {}

            @Override
            public void onActivitySaveInstanceState(Activity a, Bundle b) {}

            @Override
            public void onActivityDestroyed(Activity a) {
                if (a != activity) return;
                a.getApplication().unregisterActivityLifecycleCallbacks(this);
                if (current == KruzicOverlay.this) current = null;
            }
        });
    }

    private void watchNetwork() {
        if (Build.VERSION.SDK_INT < 24) return;
        ConnectivityManager net = (ConnectivityManager) activity.getSystemService(Activity.CONNECTIVITY_SERVICE);
        online = net.getActiveNetwork() != null;
        net.registerDefaultNetworkCallback(new ConnectivityManager.NetworkCallback() {
            @Override
            public void onAvailable(Network network) {
                set(true);
            }

            @Override
            public void onLost(Network network) {
                set(false);
            }

            private void set(boolean now) {
                main.post(() -> {
                    if (online == now) return;
                    online = now;
                    if (ready) tell("{\"t\":\"online\",\"online\":" + now + "}");
                });
            }
        });
    }

    private void openOutside(String url) {
        if (!url.startsWith("https://")) return;
        try {
            activity.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)));
        } catch (ActivityNotFoundException e) {
            Log.w(TAG, "Nothing opens " + url);
        }
    }

    private void haptic(String style) {
        boolean r = Build.VERSION.SDK_INT >= 30;
        int kind;
        switch (style) {
            case "heavy":
                kind = HapticFeedbackConstants.LONG_PRESS;
                break;
            case "success":
                kind = r ? HapticFeedbackConstants.CONFIRM : HapticFeedbackConstants.VIRTUAL_KEY;
                break;
            case "warning":
            case "error":
                kind = r ? HapticFeedbackConstants.REJECT : HapticFeedbackConstants.LONG_PRESS;
                break;
            case "selection":
                kind = HapticFeedbackConstants.CLOCK_TICK;
                break;
            default:
                kind = HapticFeedbackConstants.VIRTUAL_KEY;
        }
        // The web view's own is off, and a hidden view gives none
        activity.getWindow().getDecorView().performHapticFeedback(kind);
    }

    private void share(int id, String text) throws JSONException {
        Intent send = new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, text);
        activity.startActivity(Intent.createChooser(send, null));
        // Android doesn't say whether it was sent
        tell(new JSONObject().put("t", "shared").put("id", id).put("done", true));
    }

    // ─── Sign-in ────────────────────────────────────────────────────────

    private void signIn(JSONObject m) throws JSONException {
        int id = m.getInt("id");
        if (m.getString("way").equals("google")) {
            GoogleSignIn.show(activity, m.getString("clientId"), new GoogleSignIn.Answer() {
                @Override
                public void token(String idToken, String name) {
                    answer(id, "idToken", idToken, "name", name);
                }

                @Override
                public void failed(String error) {
                    KruzicOverlay.this.failed(id, error);
                }
            });
        } else if (m.getString("way").equals("browser")) {
            browserSignIn = id;
            verifier = random();
            openTab(id, m.getString("url") + "&challenge=" + challenge(verifier));
        } else failed(id, "unavailable");
    }

    /** The browser as a tab over the game, with the player's own sign-ins. Same as androidx.browser's CustomTabsIntent. */
    private void openTab(int id, String url) {
        Bundle session = new Bundle();
        session.putBinder("android.support.customtabs.extra.SESSION", null);
        try {
            activity.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)).putExtras(session));
        } catch (ActivityNotFoundException e) {
            failed(id, "unavailable");
        }
    }

    /** From {@link SignInReturnActivity}: the browser came back with a one-use code. */
    static void returned(Uri link) {
        KruzicOverlay o = current;
        String code = link == null ? null : link.getQueryParameter("code");
        if (o == null || code == null || o.browserSignIn < 0) return;
        o.answer(o.browserSignIn, "code", code, "verifier", o.verifier);
        o.browserSignIn = -1;
        o.verifier = null;
    }

    private void answer(int id, String k1, String v1, String k2, String v2) {
        try {
            // put() leaves out a null
            tell(new JSONObject().put("t", "signIn").put("id", id).put("ok", true).put(k1, v1).put(k2, v2));
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
    }

    private void failed(int id, String error) {
        try {
            tell(new JSONObject().put("t", "signIn").put("id", id).put("ok", false).put("error", error));
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
    }

    private static String random() {
        byte[] bytes = new byte[32];
        new SecureRandom().nextBytes(bytes);
        return base64Url(bytes);
    }

    private static String challenge(String verifier) {
        try {
            return base64Url(MessageDigest.getInstance("SHA-256").digest(verifier.getBytes("US-ASCII")));
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }

    private static String base64Url(byte[] bytes) {
        return Base64.encodeToString(bytes, Base64.URL_SAFE | Base64.NO_PADDING | Base64.NO_WRAP);
    }
}
