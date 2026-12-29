package rs.kruzic.overlay;

import android.content.Context;
import android.content.SharedPreferences;
import android.util.Log;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/** The overlay page: the last one downloaded, or the one that came with the game. */
final class OverlayPage {
    static final String ASSET = "kruzic-overlay.html";

    private final Context context;
    private final File file;
    private final SharedPreferences about;

    OverlayPage(Context context) {
        this.context = context;
        file = new File(context.getFilesDir(), ASSET);
        about = context.getSharedPreferences("kruzic_overlay_page", Context.MODE_PRIVATE);
        // An updated game may bring a newer page than the one it downloaded before
        String version = installed();
        if (!version.equals(about.getString("game", null))) {
            dropDownloaded();
            about.edit().putString("game", version).apply();
        }
    }

    private String installed() {
        try {
            return String.valueOf(context.getPackageManager()
                    .getPackageInfo(context.getPackageName(), 0).lastUpdateTime);
        } catch (Exception e) {
            return "";
        }
    }

    String read() {
        try {
            if (file.exists()) return text(new FileInputStream(file));
        } catch (IOException e) {
            Log.w(KruzicOverlay.TAG, "Could not read the downloaded page", e);
        }
        try {
            return text(context.getAssets().open(ASSET));
        } catch (IOException e) {
            throw new IllegalStateException("The build has no " + ASSET, e);
        }
    }

    /** False when there was none. */
    boolean dropDownloaded() {
        about.edit().remove("etag").apply();
        return file.delete();
    }

    /** For the next launch; a page never changes under a running game. */
    void update() {
        String etag = file.exists() ? about.getString("etag", null) : null;
        new Thread(() -> {
            HttpURLConnection http = null;
            try {
                http = (HttpURLConnection) new URL(KruzicOverlay.PAGE_URL).openConnection();
                http.setConnectTimeout(15000);
                http.setReadTimeout(30000);
                if (etag != null) http.setRequestProperty("If-None-Match", etag);
                if (http.getResponseCode() != 200) return;
                String html = text(http.getInputStream());
                if (!html.contains("kruzicOverlay")) return;
                File part = new File(file.getPath() + ".part");
                try (FileOutputStream out = new FileOutputStream(part)) {
                    out.write(html.getBytes("UTF-8"));
                }
                if (part.renameTo(file)) about.edit().putString("etag", http.getHeaderField("ETag")).apply();
            } catch (IOException e) {
                Log.i(KruzicOverlay.TAG, "No new page: " + e.getMessage());
            } finally {
                if (http != null) http.disconnect();
            }
        }, "kruzic-overlay").start();
    }

    private static String text(InputStream in) throws IOException {
        try (InputStream from = in) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buffer = new byte[16384];
            for (int n; (n = from.read(buffer)) > 0; ) out.write(buffer, 0, n);
            return out.toString("UTF-8");
        }
    }
}
