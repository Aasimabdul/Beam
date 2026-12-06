package com.beam.app;

import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** Finds the phone's LAN addresses (plain Java). */
public final class Net {
    private Net() { }

    /** Up, non-loopback interfaces with an IPv4 address (includes Wi-Fi hotspot/AP interfaces). */
    public static List<NetworkInterface> ipv4Interfaces() {
        List<NetworkInterface> out = new ArrayList<>();
        try {
            for (NetworkInterface ni : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!ni.isUp() || ni.isLoopback() || ni.isPointToPoint()) continue;
                if (ipv4(ni) != null) out.add(ni);
            }
        } catch (Exception e) {
            // No active network interfaces.
        }
        return out;
    }

    /** Interfaces that can carry SSDP multicast traffic. */
    public static List<NetworkInterface> lanInterfaces() {
        List<NetworkInterface> out = new ArrayList<>();
        for (NetworkInterface ni : ipv4Interfaces()) {
            try {
                if (ni.supportsMulticast()) out.add(ni);
            } catch (Exception e) {
                // This interface may still be usable for HTTP/address reporting.
            }
        }
        return out;
    }

    public static InterfaceAddress ipv4(NetworkInterface ni) {
        for (InterfaceAddress a : ni.getInterfaceAddresses()) {
            if (a.getAddress() instanceof Inet4Address) return a;
        }
        return null;
    }

    /** Prefer the interface sharing the sender's subnet; otherwise prefer multicast-capable LANs, then any IPv4 interface. */
    public static String localIpFor(InetAddress remote) {
        List<NetworkInterface> all = ipv4Interfaces();
        if (remote != null) {
            for (NetworkInterface ni : all) {
                InterfaceAddress ia = ipv4(ni);
                if (ia != null && sameSubnet(ia.getAddress().getAddress(), remote.getAddress(), ia.getNetworkPrefixLength())) {
                    return ia.getAddress().getHostAddress();
                }
            }
        }
        for (NetworkInterface ni : lanInterfaces()) {
            InterfaceAddress ia = ipv4(ni);
            if (ia != null) return ia.getAddress().getHostAddress();
        }
        for (NetworkInterface ni : all) {
            InterfaceAddress ia = ipv4(ni);
            if (ia != null) return ia.getAddress().getHostAddress();
        }
        return null;
    }

    static boolean sameSubnet(byte[] a, byte[] b, int prefix) {
        if (a.length != b.length) return false;
        int bits = prefix;
        for (int i = 0; i < a.length && bits > 0; i++) {
            int mask = bits >= 8 ? 0xFF : (0xFF << (8 - bits)) & 0xFF;
            if ((a[i] & mask) != (b[i] & mask)) return false;
            bits -= 8;
        }
        return true;
    }
}
