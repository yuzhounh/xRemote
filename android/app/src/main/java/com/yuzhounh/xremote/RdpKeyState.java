package com.yuzhounh.xremote;

import java.util.HashMap;
import java.util.HashSet;
import java.util.function.BiConsumer;

/** Pairs each Android key with the virtual key sent to the current RDP session. */
final class RdpKeyState {
    private final HashMap<Long, Integer> pressed = new HashMap<>();
    private final BiConsumer<Integer, Boolean> send;

    RdpKeyState(BiConsumer<Integer, Boolean> send) {
        this.send = send;
    }

    boolean press(long physicalKey, int mapping) {
        Integer previous = pressed.get(physicalKey);
        if (previous != null) {
            send.accept(previous, true);
            return true;
        }
        if (mapping == 0) return false;
        pressed.put(physicalKey, mapping);
        send.accept(mapping, true);
        return true;
    }

    void release(long physicalKey) {
        Integer mapping = pressed.remove(physicalKey);
        // Left and right modifiers may share one Windows virtual key.
        if (mapping != null && !pressed.containsValue(mapping)) send.accept(mapping, false);
    }

    void releaseAll() {
        for (int mapping : new HashSet<>(pressed.values())) send.accept(mapping, false);
        pressed.clear();
    }
}
