# libvlc's native code looks these classes up by name: R8 must not remove or rename them,
# otherwise libvlcjni fails to load in release builds and nothing plays.
-keep class org.videolan.** { *; }
-dontwarn org.videolan.**
