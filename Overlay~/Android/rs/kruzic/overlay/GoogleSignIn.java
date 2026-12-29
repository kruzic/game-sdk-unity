package rs.kruzic.overlay;

import android.app.Activity;
import android.os.CancellationSignal;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.NoCredentialException;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;

/** Google's own account sheet over the game. */
final class GoogleSignIn {
    interface Answer {
        void token(String idToken, String name);

        void failed(String error);
    }

    static void show(Activity activity, String clientId, Answer answer) {
        GetCredentialRequest request = new GetCredentialRequest.Builder()
                .addCredentialOption(new GetSignInWithGoogleOption.Builder(clientId).build())
                .build();
        CredentialManager.create(activity).getCredentialAsync(activity, request, new CancellationSignal(),
                new Handler(Looper.getMainLooper())::post,
                new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                    @Override
                    public void onResult(GetCredentialResponse response) {
                        GoogleIdTokenCredential google;
                        try {
                            google = GoogleIdTokenCredential.createFrom(response.getCredential().getData());
                        } catch (RuntimeException e) {
                            Log.w(KruzicOverlay.TAG, "Not a Google account", e);
                            answer.failed("failed");
                            return;
                        }
                        answer.token(google.getIdToken(), google.getDisplayName());
                    }

                    @Override
                    public void onError(GetCredentialException e) {
                        Log.w(KruzicOverlay.TAG, "Google sign-in", e);
                        answer.failed(e instanceof GetCredentialCancellationException ? "cancelled"
                                : e instanceof NoCredentialException ? "unavailable" : "failed");
                    }
                });
    }

    private GoogleSignIn() {}
}
