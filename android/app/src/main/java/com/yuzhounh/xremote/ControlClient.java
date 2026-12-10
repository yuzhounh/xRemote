package com.yuzhounh.xremote;

import android.os.Handler;
import android.os.Looper;
import org.json.JSONObject;
import java.io.InputStream;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.security.cert.X509Certificate;
import java.time.Instant;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocketFactory;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

final class ControlClient implements AutoCloseable {
    interface Reply { void done(JSONObject data, String error); }
    private record Response(JSONObject data, String error) {}
    private final SecureStore store;
    private final Object requests = new Object();
    private final ThreadPoolExecutor background = new ThreadPoolExecutor(2, 2, 0, TimeUnit.MILLISECONDS, new LinkedBlockingQueue<>());
    private final ExecutorService interactive = Executors.newFixedThreadPool(2);
    private final HashMap<String, StatusRequest> statusRequests = new HashMap<>();
    private final ConcurrentHashMap<String, SSLSocketFactory> sslFactories = new ConcurrentHashMap<>();
    private final Handler main=new Handler(Looper.getMainLooper());
    private volatile boolean closed;
    private static final DateTimeFormatter DATE_FORMAT = DateTimeFormatter.ofPattern("yyyy-MM-dd");
    ControlClient(SecureStore store){this.store=store;}
    static String certificateWarning(JSONObject data) {
        if (data == null) return null;
        String raw = data.optString("certificateNotAfter", "");
        if (raw.isEmpty()) return null;
        try {
            Instant expires = Instant.parse(raw);
            Instant now = Instant.now();
            String date = expires.atZone(ZoneId.systemDefault()).format(DATE_FORMAT);
            if (!expires.isAfter(now)) return L10n.text(R.string.ui_certificate_expired_detail) + date;
            if (expires.isBefore(now.plus(30, ChronoUnit.DAYS))) return L10n.text(R.string.ui_certificate_expiring_detail) + date;
        } catch (Exception ignored) { }
        return null;
    }
    static String certificateWarningShort(JSONObject data) {
        if (data == null) return null;
        String raw = data.optString("certificateNotAfter", "");
        if (raw.isEmpty()) return null;
        try {
            Instant expires = Instant.parse(raw);
            Instant now = Instant.now();
            if (!expires.isAfter(now)) return L10n.text(R.string.ui_certificate_expired_short);
            if (expires.isBefore(now.plus(30, ChronoUnit.DAYS))) return L10n.text(R.string.ui_certificate_expiring_short);
        } catch (Exception ignored) { }
        return null;
    }
    void importPairing(Device d,InputStream in)throws Exception{
        byte[] bytes=in.readNBytes(16385);if(bytes.length>16384)throw new IllegalArgumentException();
        JSONObject p=new JSONObject(new String(bytes,StandardCharsets.UTF_8));
        validatePairing(d,p);store.put("control."+d.id(),p.toString());
    }
    private void validatePairing(Device d,JSONObject p)throws Exception{
        if(p.optInt("schema")!=1||!d.ip().equals(p.optString("address"))||p.optInt("port")!=24443
            ||!p.optString("token").matches("[a-fA-F0-9]{64}")||!p.optString("certificateSha256").matches("[a-fA-F0-9]{64}"))
            throw new IllegalArgumentException(L10n.text(R.string.ui_pairing_file_does_not_match_the_device));
    }
    void importPairings(InputStream in)throws Exception{
        byte[] bytes=in.readNBytes(16385);if(bytes.length>16384)throw new IllegalArgumentException();
        JSONObject bundle=new JSONObject(new String(bytes,StandardCharsets.UTF_8));if(bundle.optInt("schema")!=1)throw new IllegalArgumentException();
        org.json.JSONArray rows=bundle.getJSONArray("devices");if(rows.length()==0||rows.length()>Device.ALL.length)throw new IllegalArgumentException();
        java.util.LinkedHashMap<String,JSONObject> values=new java.util.LinkedHashMap<>();
        for(int i=0;i<rows.length();i++){JSONObject p=rows.getJSONObject(i);Device match=null;for(Device d:Device.ALL)if(d.ip().equals(p.optString("address")))match=d;if(match==null||values.containsKey(match.id()))throw new IllegalArgumentException();validatePairing(match,p);values.put(match.id(),p);}
        for(var row:values.entrySet())store.put("control."+row.getKey(),row.getValue().toString());
    }
    void status(Device d,Reply reply){status(d, true, reply);}
    void pollStatus(Device d, Reply reply){status(d, false, reply);}

    private void status(Device device, boolean urgent, Reply reply) {
        synchronized (requests) {
            if (closed) return;
            StatusRequest request = statusRequests.get(device.id());
            if (request == null) {
                request = new StatusRequest(device, urgent);
                request.replies.add(reply);
                statusRequests.put(device.id(), request);
                (urgent ? interactive : background).execute(request);
                return;
            }
            request.replies.add(reply);
            // An explicit open/refresh can promote a poll that hasn't started.
            if (urgent && !request.started && !request.urgent) {
                request.urgent = true;
                background.remove(request);
                interactive.execute(request);
            }
        }
    }

    private final class StatusRequest implements Runnable {
        private final Device device;
        private final ArrayList<Reply> replies = new ArrayList<>();
        private boolean urgent, started;

        StatusRequest(Device device, boolean urgent) {
            this.device = device;
            this.urgent = urgent;
        }

        @Override public void run() {
            synchronized (requests) {
                if (closed || started) return;
                started = true;
            }
            Response response = readResponse(device, "GET", "/v1/status?tickets=false", null);
            synchronized (requests) {
                if (closed) return;
                statusRequests.remove(device.id());
            }
            main.post(() -> {
                for (Reply reply : replies) {
                    if (closed) return;
                    reply.done(response.data(), response.error());
                }
            });
        }
    }

    void hardware(Device d,boolean refresh,Reply reply){request(d,"GET","/v1/hardware?refresh="+refresh,null,refresh,reply);}
    void storage(Device d,Reply reply){request(d,"GET","/v1/storage?refresh=true",null,true,reply);}
    private static String sessionIdentity(JSONObject session) {
        return session.optInt("id") + "|" + session.optString("user") + "|" + session.optString("client")
            + "|" + session.optInt("protocol") + "|" + session.optLong("logonTime") + "|" + session.optLong("connectTime");
    }
    void disconnect(Device d,JSONObject row,Reply reply){
        int targetId;
        String targetIdentity;
        try {
            JSONObject selected = row.getJSONObject("session");
            targetId = selected.getInt("id");
            targetIdentity = sessionIdentity(selected);
        } catch (Exception e) {
            reply.done(null, L10n.text(R.string.ui_session_state_changed_please_refresh));
            return;
        }
        synchronized (requests) {
            if (closed) return;
            interactive.execute(() -> {
                if (closed) return;
                Response fresh = readResponse(d, "GET", "/v1/status?tickets=true", null);
                Response outcome;
                if (fresh.data() == null) {
                    outcome = fresh;
                } else {
                    String freshTicket = null;
                    try {
                        org.json.JSONArray rows = fresh.data().getJSONArray("sessions");
                        for (int i = 0; i < rows.length(); i++) {
                            JSONObject candidate = rows.getJSONObject(i);
                            JSONObject s = candidate.getJSONObject("session");
                            if (s.optInt("id") == targetId && s.optBoolean("isRemoteActive")
                                && targetIdentity.equals(sessionIdentity(s)) && !candidate.isNull("ticket")) {
                                String t = candidate.optString("ticket", "");
                                if (!t.isEmpty()) { freshTicket = t; break; }
                            }
                        }
                    } catch (Exception ignored) { }
                    if (freshTicket == null) {
                        outcome = new Response(null, L10n.text(R.string.ui_the_session_changed_please_refresh_and_retry));
                    } else {
                        try {
                            JSONObject payload = new JSONObject().put("sessionId", targetId).put("ticket", freshTicket);
                            outcome = readResponse(d, "POST", "/v1/disconnect", payload);
                        } catch (Exception e) {
                            outcome = new Response(null, L10n.text(R.string.ui_session_state_changed_please_refresh));
                        }
                    }
                }
                Response finalOutcome = outcome;
                main.post(() -> { if (!closed) reply.done(finalOutcome.data(), finalOutcome.error()); });
            });
        }
    }
    private void request(Device d, String verb, String path, JSONObject body, boolean urgent, Reply reply) {
        synchronized (requests) {
            if (closed) return;
            (urgent ? interactive : background).execute(() -> {
                if (closed) return;
                Response response = readResponse(d, verb, path, body);
                main.post(() -> { if (!closed) reply.done(response.data(), response.error()); });
            });
        }
    }

    private SSLSocketFactory socketFactory(String hex) throws Exception {
        String key = hex.toUpperCase(java.util.Locale.ROOT);
        SSLSocketFactory cached = sslFactories.get(key);
        if (cached != null) return cached;
        byte[] pin = new byte[32];
        for (int i = 0; i < 32; i++) pin[i] = (byte) Integer.parseInt(key.substring(i * 2, i * 2 + 2), 16);
        SSLContext ssl = SSLContext.getInstance("TLS");
        // Management trusts the exact SHA-256 certificate pin + Bearer token; expiry is surfaced in UI instead of breaking all devices at once.
        ssl.init(null, new TrustManager[]{new X509TrustManager() {
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
            public void checkClientTrusted(X509Certificate[] chain, String auth) throws java.security.cert.CertificateException { throw new java.security.cert.CertificateException(); }
            public void checkServerTrusted(X509Certificate[] chain, String auth) throws java.security.cert.CertificateException {
                try {
                    if (chain.length == 0) throw new java.security.cert.CertificateException();
                    if (!MessageDigest.isEqual(pin, MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded())))
                        throw new java.security.cert.CertificateException();
                } catch (java.security.cert.CertificateException e) { throw e; }
                catch (Exception e) { throw new java.security.cert.CertificateException(e); }
            }
        }}, new SecureRandom());
        SSLSocketFactory created = ssl.getSocketFactory();
        sslFactories.putIfAbsent(key, created);
        return created;
    }

    private Response readResponse(Device d, String verb, String path, JSONObject body) {
            JSONObject result=null;String error=null;
            HttpsURLConnection c=null;
            try{
                String saved=store.get("control."+d.id());if(saved==null)throw new IllegalStateException(L10n.text(R.string.ui_the_management_pairing_file_for_this_device_has_not_bee));
                JSONObject p=new JSONObject(saved);String hex=p.getString("certificateSha256");
                c=(HttpsURLConnection)new URL("https://"+d.connectHost()+":"+d.controlPort()+path).openConnection();
                c.setSSLSocketFactory(socketFactory(hex));c.setHostnameVerifier((host,session)->host.equals(d.connectHost()));
                c.setInstanceFollowRedirects(false);c.setConnectTimeout(3500);c.setReadTimeout(path.startsWith("/v1/hardware")||path.startsWith("/v1/storage")?22000:3500);c.setRequestMethod(verb);
                c.setRequestProperty("Authorization","Bearer "+p.getString("token"));c.setRequestProperty("Cache-Control","no-store");
                if(body!=null){c.setDoOutput(true);c.setRequestProperty("Content-Type","application/json");try(var out=c.getOutputStream()){out.write(body.toString().getBytes(StandardCharsets.UTF_8));}}
                int code=c.getResponseCode();if(code!=200)throw new IllegalStateException(path.startsWith("/v1/storage")?(code==404?L10n.text(R.string.ui_the_device_management_service_must_be_updated_to_refres):L10n.text(R.string.ui_storage_information_unavailable_check_the_service_and_p)):path.startsWith("/v1/hardware")?(code==404?L10n.text(R.string.ui_the_device_management_service_must_be_updated_to_read_h):L10n.text(R.string.ui_hardware_information_unavailable_check_the_service_and)):code==409?L10n.text(R.string.ui_the_session_changed_please_refresh_and_retry):code==423?L10n.text(R.string.ui_management_service_is_in_read_only_verification_mode):L10n.text(R.string.ui_management_service_unavailable_or_pairing_failed));
                try(InputStream in=c.getInputStream()){byte[] bytes=in.readNBytes(65537);if(bytes.length>65536)throw new IllegalStateException();result=new JSONObject(new String(bytes,StandardCharsets.UTF_8));}
            }catch(Exception e){error=e instanceof IllegalStateException&&e.getMessage()!=null?e.getMessage():path.startsWith("/v1/storage")?L10n.text(R.string.ui_storage_information_unavailable_check_the_network_servi):path.startsWith("/v1/hardware")?L10n.text(R.string.ui_hardware_information_unavailable_check_the_network_serv):L10n.text(R.string.ui_usage_state_unknown_check_the_network_service_and_pairi);}
            finally{if(c!=null)c.disconnect();}
            return new Response(result, error);
    }

    @Override public void close() {
        synchronized (requests) {
            closed = true;
            statusRequests.clear();
            background.shutdownNow();
            interactive.shutdownNow();
        }
        main.removeCallbacksAndMessages(null);
    }
}
