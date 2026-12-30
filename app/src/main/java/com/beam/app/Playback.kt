package com.beam.app

import android.content.Context
import android.graphics.Bitmap
import android.graphics.ImageDecoder
import org.videolan.libvlc.LibVLC
import org.videolan.libvlc.Media
import org.videolan.libvlc.MediaPlayer as VLCMediaPlayer
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.view.SurfaceHolder
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.nio.ByteBuffer
import kotlin.math.max
import kotlin.math.roundToInt

/**
 * VLC-backed playback for broad container/codec support (MKV, MP4, WebM, MP3, FLAC, AAC, OGG, WAV and more).
 * UPnP calls arrive on HTTP threads and are handed to the main thread; reads use cached values and never block.
 */
object Playback : UpnpDevice.Player {
    /** What the full-screen player screen listens to. All calls are on the main thread. */
    interface Ui {
        fun onMedia()
        fun onClose()
        fun onVideoSize(w: Int, h: Int)
        fun onPlaybackStarted()
    }

    private val main = Handler(Looper.getMainLooper())
    private lateinit var app: Context

    var device: UpnpDevice? = null
    var ui: Ui? = null
    /** Opens the player screen (set by the service). */
    var launcher: (() -> Unit)? = null
    /** One-line status for the notification. */
    var onInfo: ((String) -> Unit)? = null

    @Volatile var kind = "video"
        private set
    @Volatile var title = ""
        private set
    @Volatile var image: Bitmap? = null
        private set
    @Volatile var error: String? = null
        private set
    /** True while the player screen should be on screen (video or picture is loaded). */
    @Volatile var uiWanted = false
        private set
    @Volatile var videoW = 0
        private set
    @Volatile var videoH = 0
        private set

    @Volatile private var pos = 0L
    @Volatile private var dur = 0L
    @Volatile private var vol = 100
    @Volatile private var mute = false

    private var holder: SurfaceHolder? = null
    private var outW = 0
    private var outH = 0
    private var vlc: LibVLC? = null
    private var mp: VLCMediaPlayer? = null
    private var prepared = false
    private var wantPlay = false
    private var pendingSeek = -1L
    private var uri: String? = null
    private var gen = 0
    /** Set after the hardware decoder failed on this media. */
    private var software = false
    /** Video is loaded but must not start until the screen has a surface to draw on. */
    private var waiting = false

    /** VLC can sit in "loading" forever without reporting an error, so give every start a deadline. */
    private val watchdog = Runnable {
        if (mp == null || prepared || waiting || !wantPlay) return@Runnable
        onPlayError()
    }

    private fun play(m: VLCMediaPlayer) {
        m.play()
        main.removeCallbacks(watchdog)
        main.postDelayed(watchdog, if (software) 30_000L else 15_000L)
    }

    private val ticker = object : Runnable {
        override fun run() {
            val m = mp
            if (m != null && prepared) {
                try {
                    pos = m.time.coerceAtLeast(0L)
                    dur = m.length.coerceAtLeast(0L)
                    if (m.isPlaying) main.postDelayed(this, 500)
                } catch (_: Exception) {
                    // player was released meanwhile
                }
            }
        }
    }

    fun init(ctx: Context) {
        app = ctx.applicationContext
    }

    fun isPlaying(): Boolean = try { mp?.isPlaying == true } catch (_: Exception) { false }

    // ------------------------------------------------------------------ UpnpDevice.Player (any thread)

    override fun load(uri: String, meta: String, kind: String, title: String) {
        main.post { doLoad(uri, kind, title) }
    }

    override fun play() {
        main.post {
            wantPlay = true
            if (kind == "image") return@post
            val m = mp
            if (m == null) uri?.let { prepare(it) }
            else if (prepared) startPlayback(m)
            else startWaiting()
        }
    }

    override fun pause() {
        main.post { doPause() }
    }

    override fun stop() {
        main.post { doStop() }
    }

    override fun seek(ms: Long) {
        main.post { doSeek(ms) }
    }

    override fun positionMs(): Long = pos
    override fun durationMs(): Long = dur

    override fun setVolume(percent: Int) {
        vol = percent
        main.post { applyVolume() }
    }

    override fun volume(): Int = vol

    override fun setMute(mute: Boolean) {
        this.mute = mute
        main.post { applyVolume() }
    }

    override fun muted(): Boolean = mute

    // ------------------------------------------------------------------ from the player screen (main thread)

    fun userToggle() {
        if (kind == "image") return
        if (isPlaying()) {
            doPause()
            device?.onPlayerState("PAUSED_PLAYBACK")
        } else {
            wantPlay = true
            val m = mp
            if (m == null) uri?.let { prepare(it) } else if (prepared) startPlayback(m) else startWaiting()
            device?.onPlayerState("PLAYING")
        }
    }

    fun userSeekTo(ms: Long) = doSeek(ms)

    fun userStop() {
        doStop()
        device?.onPlayerState("STOPPED")
    }


    /** Returns selectable VLC audio tracks as (track id, display name). */
    fun audioTracks(): List<Pair<Int, String>> {
        return try {
            mp?.audioTracks?.map { it.id to (it.name?.takeIf { n -> n.isNotBlank() } ?: "Audio ${it.id}") } ?: emptyList()
        } catch (_: Exception) { emptyList() }
    }

    fun selectAudioTrack(id: Int): Boolean {
        return try { mp?.setAudioTrack(id) ?: false } catch (_: Exception) { false }
    }

    /** Returns selectable embedded subtitle tracks as (track id, display name). */
    fun subtitleTracks(): List<Pair<Int, String>> {
        return try {
            mp?.spuTracks?.map { it.id to (it.name?.takeIf { n -> n.isNotBlank() } ?: "Subtitle ${it.id}") } ?: emptyList()
        } catch (_: Exception) { emptyList() }
    }

    fun selectSubtitleTrack(id: Int): Boolean {
        return try { mp?.setSpuTrack(id) ?: false } catch (_: Exception) { false }
    }

    /** Adds a user-selected subtitle URI to the active VLC playback session. */
    fun addSubtitle(subtitleUri: String): Boolean {
        return try { mp?.addSlave(0, Uri.parse(subtitleUri), true) ?: false } catch (_: Exception) { false }
    }

    fun setSurface(h: SurfaceHolder?) {
        holder = h
        if (h == null) detachSurface() else attachSurface()
        startWaiting()
    }

    private fun surfaceReady() = holder?.surface?.isValid == true

    private fun startWaiting() {
        val m = mp ?: return
        if (!waiting || !wantPlay || !surfaceReady()) return
        waiting = false
        try { play(m) } catch (e: Exception) { fail("Can't start playback: ${e.message ?: "unknown error"}") }
    }

    private fun detachSurface() {
        try { mp?.vlcVout?.let { if (it.areViewsAttached()) it.detachViews() } } catch (_: Exception) { }
    }

    private fun attachSurface() {
        val surfaceHolder = holder ?: return
        val player = mp ?: return
        if (!surfaceReady()) return
        try {
            detachSurface()
            val output = player.vlcVout
            output.setVideoSurface(surfaceHolder.surface, surfaceHolder)
            output.attachViews()
            applyOutputSize()
        } catch (_: Exception) {
            // Surface can be recreated during rotation or when the player screen closes.
        }
    }

    /** The player screen reports the video surface size. VLC does not track it by itself. */
    fun setOutputSize(width: Int, height: Int) {
        outW = width
        outH = height
        applyOutputSize()
    }

    private fun applyOutputSize() {
        val player = mp ?: return
        if (outW <= 0 || outH <= 0) return
        try {
            player.vlcVout.setWindowSize(outW, outH)
            // The surface already has the shape of the chosen picture mode, so VLC fills it exactly.
            player.aspectRatio = if (videoW > 0) "$outW:$outH" else null
            player.scale = 0f
        } catch (_: Exception) {
            // player or surface was released meanwhile
        }
    }

    /** Reads the picture size (with pixel shape and rotation) so the screen can shape the surface. */
    private fun updateVideoSize(m: VLCMediaPlayer) {
        try {
            val track = m.currentVideoTrack ?: return
            var w = track.width
            var h = track.height
            if (w <= 0 || h <= 0) return
            if (track.sarNum > 0 && track.sarDen > 0) w = (w.toLong() * track.sarNum / track.sarDen).toInt()
            if (track.orientation >= 4) w = h.also { h = w } // stored sideways
            if (w != videoW || h != videoH) {
                videoW = w
                videoH = h
                ui?.onVideoSize(w, h)
                applyOutputSize()
            }
        } catch (_: Exception) {
            // track details are not available yet
        }
    }

    fun shutdown() {
        gen++
        release()
        image = null
        uri = null
        uiWanted = false
        device = null
        ui = null
        launcher = null
        onInfo = null
        try { vlc?.release() } catch (_: Exception) { }
        vlc = null
    }

    // ------------------------------------------------------------------ main-thread work

    private fun info(text: String) {
        onInfo?.invoke(text)
    }

    private fun doLoad(u: String, k: String, t: String) {
        gen++
        release()
        uri = u
        kind = k
        title = if (t.isNotEmpty()) t else Uri.parse(u).lastPathSegment ?: u
        error = null
        image = null
        pos = 0
        dur = 0
        videoW = 0
        videoH = 0
        software = false
        // Some DLNA senders set the URI but omit the follow-up Play SOAP action.
        // Start automatically when media is loaded; an explicit Pause still cancels this.
        wantPlay = true
        pendingSeek = -1
        info("Loading: $title")
        uiWanted = k != "audio"
        if (uiWanted) launcher?.invoke()
        if (k == "image") loadImage(u, gen) else prepare(u)
        ui?.onMedia()
    }

    private fun prepare(u: String) {
        val g = gen
        try {
            if (vlc == null) {
                vlc = LibVLC(app, arrayListOf("--no-video-title-show", "--sub-autodetect-file", "--network-caching=1000"))
            }
            val engine = vlc ?: throw IllegalStateException("VLC engine could not start")
            val m = VLCMediaPlayer(engine)
            mp = m
            prepared = false
            m.setEventListener { event ->
                main.post {
                    if (g != gen || mp !== m) return@post
                    when (event.type) {
                        VLCMediaPlayer.Event.Opening -> info("Opening: $title")
                        VLCMediaPlayer.Event.Playing -> {
                            prepared = true
                            updateVideoSize(m)
                            dur = m.length.coerceAtLeast(0L)
                            // LibVLC exposes track metadata separately from the video output.
                            // Keep the SurfaceView at its normal size until Android reports dimensions.
                            applyVolume()
                            if (pendingSeek >= 0) {
                                m.time = pendingSeek
                                pos = pendingSeek
                                pendingSeek = -1
                            }
                            device?.onMediaReady()
                            ui?.onPlaybackStarted()
                            info("Playing: $title")
                            main.removeCallbacks(ticker)
                            main.post(ticker)
                        }
                        VLCMediaPlayer.Event.Paused -> {
                            pos = m.time.coerceAtLeast(0L)
                            main.removeCallbacks(ticker)
                            info("Paused: $title")
                        }
                        VLCMediaPlayer.Event.TimeChanged -> {
                            pos = m.time.coerceAtLeast(0L)
                            dur = m.length.coerceAtLeast(0L)
                        }
                        VLCMediaPlayer.Event.ESAdded, VLCMediaPlayer.Event.ESSelected -> updateVideoSize(m)
                        VLCMediaPlayer.Event.LengthChanged -> dur = m.length.coerceAtLeast(0L)
                        VLCMediaPlayer.Event.Vout -> {
                            updateVideoSize(m)
                            applyOutputSize()
                        }
                        VLCMediaPlayer.Event.EndReached -> {
                            wantPlay = false
                            pos = dur
                            main.removeCallbacks(ticker)
                            device?.onPlayerState("STOPPED")
                            info("Ready")
                            if (uiWanted) main.postDelayed({ if (g == gen) closeUi() }, 1500)
                        }
                        VLCMediaPlayer.Event.EncounteredError -> onPlayError()
                        VLCMediaPlayer.Event.Stopped -> {
                            if (!wantPlay) main.removeCallbacks(ticker)
                        }
                    }
                }
            }
            val media = Media(engine, Uri.parse(u)).apply {
                setHWDecoderEnabled(!software, !software)
                if (software) {
                    addOption(":avcodec-hw=none")
                    addOption(":avcodec-skiploopfilter=1") // cheaper software decoding
                }
                addOption(":network-caching=1000")
                addOption(":http-reconnect")
                if (kind == "video") addOption(":sub-autodetect-file")
            }
            m.media = media
            media.release()
            attachSurface()
            m.volume = if (mute) 0 else vol
            if (kind == "video" && !surfaceReady()) waiting = true else play(m)
        } catch (e: Exception) {
            mp?.release()
            mp = null
            prepared = false
            fail("Can't play this: ${e.message ?: "unknown error"}")
        }
    }

    /** Some phones reject a codec or profile in hardware: try once more in software before giving up. */
    private fun onPlayError() {
        val u = uri
        if (software || kind != "video" || u == null) {
            fail("Can't play this media. Try another stream or file.")
            return
        }
        software = true
        if (pos > 0) pendingSeek = pos
        release()
        prepare(u)
    }

    private fun startPlayback(m: VLCMediaPlayer) {
        try {
            if (!m.isPlaying) m.play()
        } catch (e: Exception) {
            fail("Can't start playback: ${e.message ?: "unknown error"}")
            return
        }
        main.removeCallbacks(ticker)
        main.post(ticker)
        info("Playing: $title")
    }

    private fun doPause() {
        wantPlay = false
        val m = mp
        if (m != null && prepared) {
            try { if (m.isPlaying) m.pause() } catch (_: Exception) { }
        }
        main.removeCallbacks(ticker)
        info("Paused: $title")
    }

    private fun doStop() {
        wantPlay = false
        release()
        pos = 0
        pendingSeek = -1
        info("Ready")
        closeUi()
    }

    private fun closeUi() {
        uiWanted = false
        ui?.onClose()
    }

    private fun doSeek(ms: Long) {
        val m = mp
        if (m != null && prepared) {
            try {
                m.time = ms.coerceAtLeast(0L)
                pos = ms
            } catch (_: Exception) { }
        } else {
            pendingSeek = ms
            pos = ms
        }
    }

    private fun applyVolume() {
        try { mp?.volume = if (mute) 0 else vol } catch (_: Exception) { }
    }

    private fun release() {
        main.removeCallbacks(ticker)
        waiting = false
        main.removeCallbacks(watchdog)
        val m = mp ?: return
        mp = null
        prepared = false
        try {
            m.setEventListener(null)
            try { if (m.vlcVout.areViewsAttached()) m.vlcVout.detachViews() } catch (_: Exception) { }
            m.stop()
            m.release()
        } catch (_: Exception) { }
    }

    private fun fail(msg: String) {
        release()
        wantPlay = false
        error = msg
        info(msg)
        device?.onPlayerState("STOPPED")
        ui?.onMedia()
    }

    // ------------------------------------------------------------------ pictures

    private fun loadImage(u: String, g: Int) {
        Thread(null, {
            try {
                val bytes = download(u)
                val bmp = ImageDecoder.decodeBitmap(ImageDecoder.createSource(ByteBuffer.wrap(bytes))) { d, info, _ ->
                    val longSide = max(info.size.width, info.size.height)
                    if (longSide > 2400) {
                        val k = 2400.0 / longSide
                        d.setTargetSize(max(1, (info.size.width * k).roundToInt()), max(1, (info.size.height * k).roundToInt()))
                    }
                }
                main.post {
                    if (g == gen) {
                        image = bmp
                        info("Showing: $title")
                        ui?.onMedia()
                    }
                }
            } catch (e: Exception) {
                main.post { if (g == gen) fail("Can't open this picture") }
            } catch (e: OutOfMemoryError) {
                main.post { if (g == gen) fail("Picture is too big for this device") }
            }
        }, "beam-image", 256 * 1024).start()
    }

    private fun download(u: String): ByteArray {
        val c = URL(u).openConnection() as HttpURLConnection
        try {
            c.connectTimeout = 10_000
            c.readTimeout = 20_000
            if (c.responseCode !in 200..299) throw IOException("HTTP ${c.responseCode}")
            val limit = 25 * 1024 * 1024
            if (c.contentLength > limit) throw IOException("too big")
            val out = ByteArrayOutputStream(if (c.contentLength > 0) c.contentLength else 64 * 1024)
            val buf = ByteArray(32 * 1024)
            c.inputStream.use { i ->
                while (true) {
                    val n = i.read(buf)
                    if (n < 0) break
                    out.write(buf, 0, n)
                    if (out.size() > limit) throw IOException("too big")
                }
            }
            return out.toByteArray()
        } finally {
            c.disconnect()
        }
    }
}
