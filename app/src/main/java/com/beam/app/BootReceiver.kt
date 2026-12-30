package com.beam.app

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/** Brings the receiver back after a reboot or an app update, unless "Start with phone" is off. */
class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val action = intent.action
        if (action != Intent.ACTION_BOOT_COMPLETED && action != Intent.ACTION_MY_PACKAGE_REPLACED) return
        if (!Prefs.autostart(context)) return
        try {
            ReceiverService.start(context, true)
        } catch (_: RuntimeException) {
            // some phones block background starts: opening Beam still turns it on
        }
    }
}
