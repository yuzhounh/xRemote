package com.yuzhounh.xremote;

import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import com.easytier.jni.EasyTierJNI;
import org.json.JSONArray;
import org.json.JSONObject;
import java.io.IOException;
import java.io.InputStream;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.function.Consumer;

final class TunnelController {
    private static final Object NATIVE_LOCK = new Object();
    private static final long REACHABILITY_FRESH_MS = 15000;
    private static final long CONFIGURATION_TIMEOUT_MS = 15000;
    private static final String ACTIVE_CONFIG = "network";
    private static final String PENDING_CONFIG = "network.pending";
    private static final String INSTANCE_NAME = "xremote-foreground";
    interface Listener {
        void changed(String message, int[] states);
        default void configurationResult(int message) { }
    }
    private final SecureStore store;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ScheduledExecutorService io = Executors.newSingleThreadScheduledExecutor();
    private final int[] states = new int[Device.ALL.length]; // 0 waiting; 1 reachable; -1 not reachable; 2 checking
    private final long[] observedAt = new long[states.length];
    private final ArrayDeque<Integer> pendingChecks = new ArrayDeque<>();
    private final Map<Integer, Consumer<Boolean>> requestedConnections = new HashMap<>();
    private int checking = -1;
    private int networkGeneration, checkingGeneration;
    private Listener listener;
    private boolean running, starting, switching, refreshingAll;
    private String pendingConfiguration;
    private int configurationResult;
    private volatile boolean stopped;
    private java.util.function.Supplier<String> message = () -> L10n.text(R.string.ui_connecting_starts_after_importing_the_network_configura);
    TunnelController(SecureStore store) {
        this.store = store;
        try { pendingConfiguration = store.get(PENDING_CONFIG); } catch (Exception ignored) { }
    }
    boolean isClosed() { return stopped; }
    synchronized boolean isActive() { return running || starting || switching; }
    synchronized boolean isSwitchingConfiguration() { return switching; }
    synchronized void listen(Listener value) {
        listener = value;
        if (value == null) {
            refreshingAll = false;
            pendingChecks.clear();
            requestedConnections.clear();
        }
        publish();
    }
    private synchronized void publish() {
        Listener l = listener;
        if (l == null) return;
        String text = switching ? L10n.text(R.string.ui_applying_network_configuration)
            : pendingConfiguration != null ? L10n.text(R.string.ui_network_configuration_pending) : message.get();
        int[] copy = states.clone();
        main.post(() -> {
            int result;
            synchronized (TunnelController.this) {
                if (listener != l || stopped) return;
                result = configurationResult;
                configurationResult = 0;
            }
            l.changed(text, copy);
            if (result != 0) l.configurationResult(result);
        });
    }
    synchronized boolean isConfigured() { return pendingConfiguration != null || hasSavedConfiguration(); }
    private boolean hasSavedConfiguration() {
        try { return store.get(ACTIVE_CONFIG) != null; } catch (Exception e) { return false; }
    }
    void importConfig(InputStream in) throws Exception {
        byte[] data = in.readNBytes(65537); if (data.length > 65536) throw new IllegalArgumentException(L10n.text(R.string.ui_configuration_file_too_large));
        JSONObject cfg = new JSONObject(new String(data, StandardCharsets.UTF_8));
        if (cfg.optInt("schema", 0) != 1 || cfg.optString("networkName").isBlank() || cfg.optString("networkSecret").isBlank())
            throw new IllegalArgumentException(L10n.text(R.string.ui_select_xremote_network_configuration_file));
        JSONArray peers = cfg.getJSONArray("peers");
        if (peers.length() == 0 || peers.length() > 16) throw new IllegalArgumentException(L10n.text(R.string.ui_invalid_network_node_count));
        for (int i = 0; i < peers.length(); i++) {
            URI uri = new URI(peers.getString(i));
            if (!Arrays.asList("tcp", "udp", "quic", "ws", "wss").contains(uri.getScheme()) || uri.getHost() == null)
                throw new IllegalArgumentException(L10n.text(R.string.ui_invalid_network_node_address));
        }
        synchronized (this) {
            if (switching || stopped) throw new IllegalStateException("Configuration cannot be changed now");
            String candidate = cfg.toString();
            store.put(PENDING_CONFIG, candidate);
            pendingConfiguration = candidate;
            publish();
        }
    }
    private static String config(String stored) throws Exception {
        JSONObject c = new JSONObject(stored);
        StringBuilder t = new StringBuilder("instance_name = \"").append(INSTANCE_NAME).append("\"\n")
            .append("instance_id = \"acfc7306-b448-478d-9dc5-cec55d823a34\"\n")
            .append("hostname = \"xremote-android\"\nipv4 = \"10.126.126.4/24\"\ndhcp = false\nlisteners = []\n")
            .append("[network_identity]\nnetwork_name = ").append(tomlString(c.getString("networkName")))
            .append("\nnetwork_secret = ").append(tomlString(c.getString("networkSecret"))).append('\n');
        JSONArray peers = c.getJSONArray("peers");
        for (int i = 0; i < peers.length(); i++) t.append("[[peer]]\nuri = ").append(tomlString(peers.getString(i))).append('\n');
        for (Device d : Device.ALL) t.append("[[port_forward]]\nbind_addr = \"127.0.0.1:").append(d.port())
            .append("\"\ndst_addr = \"").append(d.ip()).append(':').append(d.remotePort()).append("\"\nproto = \"tcp\"\n");
        for (Device d : Device.ALL) t.append("[[port_forward]]\nbind_addr = \"127.0.0.1:").append(d.port()+1000)
            .append("\"\ndst_addr = \"").append(d.ip()).append(":24443\"\nproto = \"tcp\"\n");
        return t.append("[flags]\nno_tun = true\nmulti_thread = false\n").toString();
    }
    private static String tomlString(String value) {
        // Android JSONStringer escapes every slash; TOML basic strings do not allow the \/ escape.
        return JSONObject.quote(value).replace("\\/", "/");
    }

    synchronized void applyPendingConfiguration() {
        if (stopped || switching || pendingConfiguration == null) return;
        String candidate = pendingConfiguration;
        switching = true;
        networkGeneration++;
        refreshingAll = false;
        Arrays.fill(states, 2);
        Arrays.fill(observedAt, 0);
        pendingChecks.clear();
        pendingChecks.addAll(requestedConnections.keySet());
        publish();
        io.execute(() -> switchConfiguration(candidate));
    }

    private void switchConfiguration(String candidate) {
        String previous = null;
        boolean replaced = false;
        try {
            previous = store.get(ACTIVE_CONFIG);
            String cfg = config(candidate);
            synchronized (NATIVE_LOCK) {
                if (stopped) return;
                validateNativeConfiguration(cfg);
                replaced = true;
                replaceNativeInstance(cfg);
            }
            // First-time setup can start offline. Keep the saved configuration until a desktop
            // answers through the candidate's forwarding ports.
            awaitNetwork(previous != null);
            if (previous != null) awaitReachableDevice();
            synchronized (this) {
                if (stopped) return;
                store.move(PENDING_CONFIG, ACTIVE_CONFIG);
                finishSwitch(true, R.string.ui_network_configuration_applied);
            }
        } catch (Throwable error) {
            if (stopped) return;
            // Native errors may include the TOML and its credentials.
            boolean devicesUnreachable = error instanceof TimeoutException;
            Log.w("XRemoteTunnel", "Configuration switch failed: "
                + (devicesUnreachable ? "no configured desktop replied" : error.getClass().getSimpleName()));
            boolean restored = replaced && restoreConfiguration(previous);
            synchronized (this) {
                if (stopped) return;
                store.remove(PENDING_CONFIG);
                boolean available = replaced ? restored : running;
                int result = available ? R.string.ui_network_configuration_restored
                    : previous != null ? R.string.ui_network_configuration_retained : R.string.ui_network_configuration_failed;
                if (available && devicesUnreachable) result = R.string.ui_network_configuration_devices_unreachable;
                finishSwitch(available, result);
            }
        }
    }

    private boolean restoreConfiguration(String previous) {
        try {
            synchronized (NATIVE_LOCK) {
                if (stopped) return false;
                replaceNativeInstance(previous == null ? null : config(previous));
            }
            if (previous == null) return false;
            awaitNetwork(false);
            return true;
        } catch (Throwable error) {
            if (!stopped) Log.w("XRemoteTunnel", "Configuration restore failed: " + error.getClass().getSimpleName());
            synchronized (NATIVE_LOCK) {
                if (!stopped) try { replaceNativeInstance(null); } catch (Throwable ignored) { }
            }
            return false;
        }
    }

    private void awaitNetwork(boolean requirePeer) throws Exception {
        long until = SystemClock.elapsedRealtime() + CONFIGURATION_TIMEOUT_MS;
        while (true) {
            JSONObject instance;
            synchronized (NATIVE_LOCK) {
                if (stopped) throw new InterruptedException();
                JSONObject map = new JSONObject(EasyTierJNI.collectNetworkInfos(1)).optJSONObject("map");
                instance = map == null ? null : map.optJSONObject(INSTANCE_NAME);
            }
            if (instance != null) {
                if (!instance.isNull("error_msg") && !instance.optString("error_msg").isEmpty())
                    throw new IllegalStateException("Network instance reported an error");
                JSONArray peers = instance.optJSONArray("peers");
                if (instance.optBoolean("running") && (!requirePeer || (peers != null && peers.length() > 0))) return;
            }
            long remaining = until - SystemClock.elapsedRealtime();
            if (remaining <= 0) throw new java.net.SocketTimeoutException();
            Thread.sleep(Math.min(1000, remaining));
        }
    }

    private static void awaitReachableDevice() throws InterruptedException, TimeoutException {
        var checks = new ArrayList<Callable<Void>>(Device.ALL.length);
        for (Device device : Device.ALL) {
            checks.add(() -> {
                if (!probe(device)) throw new IOException();
                return null;
            });
        }
        var workers = Executors.newFixedThreadPool(4);
        long until = SystemClock.elapsedRealtime() + CONFIGURATION_TIMEOUT_MS;
        try {
            while (true) {
                long remaining = until - SystemClock.elapsedRealtime();
                if (remaining <= 0) throw new TimeoutException();
                try {
                    workers.invokeAny(checks, remaining, TimeUnit.MILLISECONDS);
                    return;
                } catch (ExecutionException ignored) {
                    // EasyTier can report a connected peer before the desktop routes have converged.
                    Thread.sleep(Math.min(1000, remaining));
                }
            }
        } finally { workers.shutdownNow(); }
    }

    private static void validateNativeConfiguration(String cfg) {
        if (EasyTierJNI.parseConfig(cfg) != 0) throw new IllegalStateException("Configuration parsing failed");
    }

    // Call with NATIVE_LOCK held. Both configurations use the same loopback forwarding ports.
    private static void replaceNativeInstance(String cfg) {
        if (EasyTierJNI.retainNetworkInstance(null) != 0) throw new IllegalStateException("Failed to clean up the old instance");
        if (cfg != null && EasyTierJNI.runNetworkInstance(cfg) != 0) throw new IllegalStateException("Kernel failed to start");
    }

    private void finishSwitch(boolean available, int result) {
        pendingConfiguration = null;
        switching = false;
        configurationResult = result;
        if (available) {
            networkStarted();
        } else {
            running = false;
            Arrays.fill(states, 0);
            message = () -> L10n.text(result);
            failPendingChecks();
            publish();
        }
    }

    private void networkStarted() {
        running = true;
        starting = false;
        if (switching) return;
        Arrays.fill(states, 2);
        message = () -> L10n.text(R.string.ui_checking_2) + Device.ALL.length + L10n.text(R.string.ui_devices_2);
        publish();
        scheduleNext();
        for (int delay : new int[]{1, 6, 12}) io.schedule(this::refresh, delay, TimeUnit.SECONDS);
    }

    private void failPendingChecks() {
        pendingChecks.clear();
        for (var reply : requestedConnections.values()) main.post(() -> reply.accept(false));
        requestedConnections.clear();
    }

    synchronized void start() {
        if (stopped || running || starting || switching) return;
        if (!hasSavedConfiguration()) { message = () -> L10n.text(R.string.ui_import_the_existing_network_configuration_first); publish(); return; }
        starting = true; message = () -> L10n.text(R.string.ui_connecting_to_the_private_network); publish();
        io.execute(() -> {
            int phase = R.string.ui_reading_configuration;
            try {
                String cfg = config(store.get(ACTIVE_CONFIG));
                if (stopped) return;
                synchronized (NATIVE_LOCK) {
                    if (stopped) return;
                    phase = R.string.ui_parsing_configuration;
                    validateNativeConfiguration(cfg);
                    phase = R.string.ui_starting_network;
                    replaceNativeInstance(cfg);
                }
                synchronized (this) {
                    if (stopped) return;
                    networkStarted();
                }
            } catch (Throwable e) {
                // Native parse errors can contain the complete TOML; never log it without redacting its identity.
                String detail = "Details unavailable";
                try {
                    JSONObject c = new JSONObject(store.get(ACTIVE_CONFIG));
                    detail = String.valueOf(e.getMessage());
                    for (String field : new String[]{"networkSecret", "networkName"}) {
                        String value = c.getString(field);
                        detail = detail.replace(value, "[REDACTED]").replace(JSONObject.quote(value), "[REDACTED]");
                    }
                } catch (Exception ignored) { }
                Log.e("XRemoteTunnel", L10n.text(phase) + "/" + e.getClass().getSimpleName() + ": " + detail);
                int failedPhase=phase;
                String reason=e.getClass().getSimpleName();
                synchronized (this) {
                    starting = false;
                    if (stopped || switching) return;
                    Arrays.fill(states, 0);
                    message = () -> L10n.text(failedPhase) + L10n.text(R.string.ui_failed) + reason + L10n.text(R.string.ui_tap_refresh_to_retry);
                    failPendingChecks();
                    publish();
                }
            }
        });
    }
    synchronized void refresh() {
        if (stopped || listener == null || refreshingAll || switching) return;
        if (!running) { start(); return; }
        refreshingAll = true;
        for (int i = 0; i < states.length; i++) {
            if (!isCheckingCurrentNetwork(i) && !pendingChecks.contains(i)) pendingChecks.addLast(i);
        }
        scheduleNext();
    }
    synchronized void networkChanged() {
        networkGeneration++;
        refreshingAll = false;
        Arrays.fill(observedAt, 0);
        if (running) {
            Arrays.fill(states, 2);
            message = () -> Device.reachabilitySummary(states);
            publish();
        }
        refresh();
    }
    synchronized void checkForConnection(int index, Consumer<Boolean> reply) {
        if (!isActive()) start();
        if (stopped || !isActive()) {
            main.post(() -> reply.accept(false));
            return;
        }
        if (isRecentlyReachable(index)) {
            deliverCheck(index, reply, true, networkGeneration);
            return;
        }
        requestedConnections.put(index, reply);
        if (!isCheckingCurrentNetwork(index)) {
            pendingChecks.remove(Integer.valueOf(index));
            pendingChecks.addFirst(index);
        }
        scheduleNext();
    }
    private boolean isRecentlyReachable(int index) {
        return states[index] == 1 && observedAt[index] != 0
            && SystemClock.elapsedRealtime() - observedAt[index] < REACHABILITY_FRESH_MS;
    }
    private boolean isCheckingCurrentNetwork(int index) {
        return checking == index && checkingGeneration == networkGeneration;
    }
    // Called while holding this monitor. A user-selected device goes ahead of the rest of a refresh.
    private void scheduleNext() {
        if (!running || stopped || switching || checking != -1) return;
        if (pendingChecks.isEmpty()) {
            refreshingAll = false;
            return;
        }
        int index = pendingChecks.removeFirst();
        int generation = networkGeneration;
        checking = index;
        checkingGeneration = generation;
        io.execute(() -> check(index, generation));
    }
    private void check(int index, int generation) {
        boolean ok = !stopped && probe(Device.ALL[index]);
        synchronized (this) {
            checking = -1;
            if (stopped) return;
            if (generation == networkGeneration) {
                states[index] = ok ? 1 : -1;
                observedAt[index] = SystemClock.elapsedRealtime();
                message = () -> Device.reachabilitySummary(states);
                publish();
                Consumer<Boolean> reply = requestedConnections.remove(index);
                if (reply != null) deliverCheck(index, reply, ok, generation);
            }
            scheduleNext();
        }
    }
    private void deliverCheck(int index, Consumer<Boolean> reply, boolean ok, int generation) {
        main.post(() -> {
            synchronized (this) {
                if (stopped || listener == null) return;
                if (networkGeneration != generation) {
                    if (!requestedConnections.containsKey(index)) checkForConnection(index, reply);
                    return;
                }
            }
            reply.accept(ok);
        });
    }
    static boolean probe(Device device) {
        try (Socket s = new Socket()) {
            s.connect(new InetSocketAddress(device.connectHost(), device.connectPort()), 1400); s.setSoTimeout(1800);
            if (device.protocol() == Device.Protocol.VNC) {
                String banner = new String(s.getInputStream().readNBytes(12), StandardCharsets.US_ASCII);
                return banner.matches("RFB [0-9]{3}\\.[0-9]{3}\\n");
            }
            s.getOutputStream().write(new byte[]{3,0,0,19,14,(byte)224,0,0,0,0,0,1,0,8,0,3,0,0,0});
            byte[] h = s.getInputStream().readNBytes(4);
            return h.length == 4 && h[0] == 3 && h[1] == 0;
        } catch (Exception e) { return false; }
    }
    void close() {
        boolean hadInstance;
        synchronized (this) {
            hadInstance = isActive();
            stopped = true;
            listener = null;
            pendingChecks.clear();
            requestedConnections.clear();
        }
        io.shutdownNow();
        if (hadInstance) synchronized (NATIVE_LOCK) {
            try { EasyTierJNI.retainNetworkInstance(null); } catch (Throwable ignored) { }
        }
    }
}

