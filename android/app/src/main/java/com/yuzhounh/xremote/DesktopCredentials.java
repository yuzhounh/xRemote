package com.yuzhounh.xremote;

import android.app.Activity;
import android.content.Intent;
import android.widget.Toast;
import org.json.JSONObject;

record DesktopCredentials(String user, String password, SavePolicy savePolicy) {
    static final int RETRY_RESULT = Activity.RESULT_FIRST_USER;
    static final int RECONNECT_RESULT = Activity.RESULT_FIRST_USER + 1;
    private static final String SAVE_POLICY = "credentialSavePolicy";

    enum SavePolicy { KEEP, REMEMBER, FORGET }

    @Override public String toString() { return "DesktopCredentials[" + savePolicy + "]"; }

    Intent putInto(Intent intent) {
        return intent.putExtra("user", user).putExtra("password", password).putExtra(SAVE_POLICY, savePolicy.name());
    }

    static DesktopCredentials takeFrom(Intent intent) {
        String user = intent.getStringExtra("user");
        String password = intent.getStringExtra("password");
        intent.removeExtra("password");
        if (password == null) return null;
        String policy = intent.getStringExtra(SAVE_POLICY);
        SavePolicy savePolicy = SavePolicy.REMEMBER.name().equals(policy) ? SavePolicy.REMEMBER
            : SavePolicy.FORGET.name().equals(policy) ? SavePolicy.FORGET : SavePolicy.KEEP;
        return new DesktopCredentials(user == null ? "" : user, password, savePolicy);
    }

    static DesktopCredentials load(SecureStore store, Device device) throws Exception {
        String saved = store.get(key(device));
        if (saved == null) return null;
        JSONObject data = new JSONObject(saved);
        return new DesktopCredentials(data.getString("user"), data.getString("password"), SavePolicy.KEEP);
    }

    static void updateSaved(SecureStore store, Device device, String user, String password, boolean remember) throws Exception {
        if (remember) store.put(key(device), new JSONObject().put("user", user).put("password", password).toString());
        else store.remove(key(device));
    }

    private static String key(Device device) {
        return "credential." + device.id();
    }

    void saveAfterAuthentication(Activity activity, Device device) {
        if (savePolicy == SavePolicy.KEEP) return;
        try {
            updateSaved(((XRemoteApp)activity.getApplication()).store, device, user, password, savePolicy == SavePolicy.REMEMBER);
        } catch (Exception error) {
            activity.runOnUiThread(() -> {
                if (!activity.isFinishing() && !activity.isDestroyed())
                    Toast.makeText(activity, L10n.text(R.string.ui_connected_credential_change_failed), Toast.LENGTH_LONG).show();
            });
        }
    }

    Retry retry(Device device) {
        return new Retry(device.id(), user, savePolicy != SavePolicy.FORGET);
    }

    record Retry(String deviceId, String user, boolean remember) {
        Intent toResult() {
            return new Intent().putExtra("device", deviceId).putExtra("user", user).putExtra("remember", remember);
        }

        static Retry fromResult(Intent result) {
            if (result == null) return null;
            String id = result.getStringExtra("device");
            if (id == null) return null;
            String user = result.getStringExtra("user");
            return new Retry(id, user == null ? "" : user, result.getBooleanExtra("remember", false));
        }
    }

    static void showFailure(Activity activity, String title, String message, Retry retry) {
        var dialog = Ui.dialog(activity).setTitle(title).setMessage(message).setCancelable(false);
        if (retry == null) {
            dialog.setPositiveButton(L10n.text(R.string.ui_return_to_devices), (d, which) -> activity.finish());
        } else {
            dialog.setNegativeButton(L10n.text(R.string.ui_return_to_devices), (d, which) -> activity.finish());
            dialog.setPositiveButton(L10n.text(R.string.ui_edit_credentials_and_retry), (d, which) -> {
                activity.setResult(RETRY_RESULT, retry.toResult());
                activity.finish();
            });
        }
        dialog.show();
    }
}
