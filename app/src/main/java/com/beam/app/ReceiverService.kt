package com.beam.app

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.net.ConnectivityManager
import android.net.Network
import android.net.wifi.WifiManager
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import java.io.IOException

/** Keeps the DLNA receiver alive: HTTP server, SSDP announcements, multicast lock. Stays on until the user taps Stop. */
class ReceiverService : Service() {
    companion object {
        private const val CHANNEL = "beam"
        private const val NOTIF_ID = 1
        private const val ACTION_STOP = "com.beam.app.STOP"

        @Volatile var running = false
            private set
        @Volatile var address: String? = null
            private set

        private const val EXTRA_BACKGROUND = "background"

        /** [background] is true for starts with no screen open (boot, app update). */
        fun start(c: Context, background: Boolean = false) {
            c.startForegroundService(Intent(c, ReceiverService::class.java).putExtra(EXTRA_BACKGROUND, background))
        }

        fun stop(c: Context) {
            c.stopService(Intent(c, ReceiverService::class.java))
        }
    }

    private val main = Handler(Looper.getMainLooper())
    private var http: MiniHttp? = null
    private var ssdp: SsdpServer? = null
    private var device: UpnpDevice? = null
    private var multicast: WifiManager.MulticastLock? = null
    private var netCallback: ConnectivityManager.NetworkCallback? = null
    private var lastRestart = 0L
    private var starting = false

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopSelf()
            return START_NOT_STICKY
        }
        // a null intent is the system restarting the service after killing it
        val background = intent == null || intent.getBooleanExtra(EXTRA_BACKGROUND, false)
        if (!running && !starting) boot(background)
        return START_STICKY
    }

    private fun boot(background: Boolean) {
        starting = true
        val nm = getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(CHANNEL, "Receiver", NotificationManager.IMPORTANCE_LOW))
        // Android 15 refuses a mediaPlayback service started at boot, so background starts use connectedDevice only.
        var type = ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE
        if (!background) type = type or ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK
        startForeground(NOTIF_ID, notification("Starting…"), type)

        Playback.init(this)
        Playback.launcher = {
            startActivity(
                Intent(this, PlayerActivity::class.java)
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_REORDER_TO_FRONT or Intent.FLAG_ACTIVITY_SINGLE_TOP)
            )
        }
        Playback.onInfo = { text -> postStatus(text) }

        // sockets must not be opened on the main thread
        Thread(null, {
            try {
                val uuid = Prefs.uuid(this)
                val name = Prefs.name(this)
                val dev = UpnpDevice(uuid, name, Playback)
                Playback.device = dev
                val server = MiniHttp(dev)
                val port = try {
                    server.start(Prefs.port(this))
                } catch (e: IOException) {
                    server.start(0)
                }
                Prefs.setPort(this, port)
                val wifi = applicationContext.getSystemService(Context.WIFI_SERVICE) as WifiManager
                multicast = wifi.createMulticastLock("beam").apply {
                    setReferenceCounted(false)
                    acquire()
                }
                val s = SsdpServer(uuid, port)
                s.start()
                device = dev
                http = server
                ssdp = s
                address = (Net.localIpFor(null) ?: "?") + ":" + port
                running = true
                watchNetwork()
                main.post { postStatus("Ready · $name") }
            } catch (e: Exception) {
                main.post {
                    postStatus("Couldn't start: ${e.message ?: "network error"}")
                    stopSelf()
                }
            } finally {
                starting = false
            }
        }, "beam-boot", 256 * 1024).start()
    }

    /** Re-announces after Wi-Fi/mobile-hotspot changes and retries transient multicast failures. */
    private fun watchNetwork() {
        val cm = getSystemService(ConnectivityManager::class.java)
        val cb = object : ConnectivityManager.NetworkCallback() {
            override fun onAvailable(network: Network) {
                scheduleNetworkRefresh()
            }

            override fun onLost(network: Network) {
                address = null
                main.post { postStatus("Network changed · reconnecting…") }
                scheduleNetworkRefresh()
            }
        }
        lastRestart = System.currentTimeMillis()
        try {
            cm.registerDefaultNetworkCallback(cb)
            netCallback = cb
        } catch (e: RuntimeException) {
            main.post { postStatus("Network monitor unavailable · receiver still active") }
        }
        scheduleNetworkRefresh()
    }

    private fun scheduleNetworkRefresh() {
        main.removeCallbacks(networkRefresh)
        main.postDelayed(networkRefresh, 900)
    }

    private val networkRefresh: Runnable = object : Runnable {
        override fun run() {
            if (!running) return
            val now = System.currentTimeMillis()
            if (now - lastRestart < 1200) {
                main.postDelayed(this, 1200 - (now - lastRestart))
                return
            }
            lastRestart = now
            Thread(null, {
                var lastError: String? = null
                for (attempt in 1..4) {
                    try {
                        ssdp?.restart()
                        val ip = Net.localIpFor(null)
                        address = if (ip == null) "No IPv4 address" else "$ip:${Prefs.port(this@ReceiverService)}"
                        main.post {
                            postStatus(if (ip == null) "Receiver running · waiting for Wi-Fi/hotspot" else "Ready · $address")
                        }
                        return@Thread
                    } catch (e: Exception) {
                        lastError = e.message ?: e.javaClass.simpleName
                        try { Thread.sleep(700L * attempt) } catch (_: InterruptedException) { return@Thread }
                    }
                }
                main.post {
                    postStatus("Discovery retry needed · ${lastError ?: "network unavailable"}")
                    main.postDelayed(networkRefresh, 5000)
                }
            }, "beam-network-refresh", 128 * 1024).start()
        }
    }

    private fun notification(text: String): Notification {
        val target = if (Playback.uiWanted) PlayerActivity::class.java else MainActivity::class.java
        val open = PendingIntent.getActivity(this, 0, Intent(this, target), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val stop = PendingIntent.getService(
            this, 1, Intent(this, ReceiverService::class.java).setAction(ACTION_STOP), PendingIntent.FLAG_IMMUTABLE
        )
        val icon = Icon.createWithResource(this, R.drawable.ic_stat)
        return Notification.Builder(this, CHANNEL)
            .setSmallIcon(icon)
            .setContentTitle("Beam")
            .setContentText(text)
            .setContentIntent(open)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .addAction(Notification.Action.Builder(icon, "Stop", stop).build())
            .build()
    }

    private fun postStatus(text: String) {
        getSystemService(NotificationManager::class.java).notify(NOTIF_ID, notification(text))
    }

    override fun onDestroy() {
        running = false
        address = null
        val cm = getSystemService(ConnectivityManager::class.java)
        netCallback?.let { try { cm.unregisterNetworkCallback(it) } catch (e: RuntimeException) { } }
        netCallback = null
        main.removeCallbacks(networkRefresh)
        Playback.shutdown()
        val s = ssdp
        val h = http
        val d = device
        val m = multicast
        ssdp = null
        http = null
        device = null
        multicast = null
        // sending the "byebye" announcement is network I/O, so not on the main thread
        Thread(null, {
            try { s?.shutdown() } catch (e: Exception) { }
            h?.stop()
            d?.shutdown()
            try { if (m != null && m.isHeld) m.release() } catch (e: Exception) { }
        }, "beam-stop", 128 * 1024).start()
        super.onDestroy()
    }
}
