package rs.kruzic.overlay;

import android.app.Activity;
import android.content.pm.PackageManager;
import android.os.Bundle;
import android.util.Log;
import com.unity3d.player.UnityPlayer;

/** Called from Runtime/Overlay/KruzicOverlay.cs, on Unity's own thread. */
public final class KruzicUnity {
    private static KruzicOverlay overlay;

    public static void start(String receiver, String method) {
        Activity activity = UnityPlayer.currentActivity;
        activity.runOnUiThread(() -> {
            if (overlay == null)
                overlay = new KruzicOverlay(activity, gameId(activity),
                        json -> UnityPlayer.UnitySendMessage(receiver, method, json));
        });
    }

    public static void send(String message) {
        UnityPlayer.currentActivity.runOnUiThread(() -> overlay.send(message));
    }

    /** Written into the manifest by the build (Editor/KruzicOverlayAndroid.cs). */
    private static String gameId(Activity activity) {
        try {
            Bundle meta = activity.getPackageManager()
                    .getApplicationInfo(activity.getPackageName(), PackageManager.GET_META_DATA).metaData;
            // An id of digits only comes out as a number
            return String.valueOf(meta.get("rs.kruzic.GAME_ID"));
        } catch (PackageManager.NameNotFoundException e) {
            Log.e(KruzicOverlay.TAG, "No game id", e);
            return null;
        }
    }

    private KruzicUnity() {}
}
