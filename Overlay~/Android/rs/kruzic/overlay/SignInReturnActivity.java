package rs.kruzic.overlay;

import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;

/** The browser opens this with the player's one-use code; it closes the browser's tab and goes back to the game. */
public final class SignInReturnActivity extends Activity {
    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        KruzicOverlay.returned(getIntent().getData());
        Intent game = getPackageManager().getLaunchIntentForPackage(getPackageName());
        if (game != null) startActivity(game.addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP));
        finish();
    }
}
