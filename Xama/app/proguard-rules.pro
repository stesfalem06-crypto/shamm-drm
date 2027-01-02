# JNI names must stay exact.
-keep class com.shammapps.xama.crypto.NativeCrypto { *; }
-keep class com.shammapps.xama.player.FfmpegNative { *; }

# Gson reads these by field name.
-keep class com.shammapps.xama.data.LocalVideo { *; }
-keep class com.shammapps.xama.data.ShammMeta { *; }
-keep class com.shammapps.xama.data.FeedbackFormat$* { *; }
-keep class com.shammapps.xama.privatefolder.PrivateItem { *; }
-keep class com.shammapps.xama.storage.StorageScanner$DirEntry { *; }
-keep class com.shammapps.xama.storage.StorageScanner$FileEntry { *; }
-keep class com.shammapps.xama.storage.XamaStorage$Identity { *; }
-keep class com.shammapps.xama.data.PlaybackPositions$Entry { *; }
-keep class com.shammapps.xama.data.ReceiptLedger$Receipt { *; }
-keep class com.shammapps.xama.data.ReceiptLedger$FileDoc { *; }
# Sport pack JSON is read by Gson field name. R8 must not rename these fields.
-keep class com.shammapps.xama.sport.** { *; }
-keepclassmembers class * {
    @com.google.gson.annotations.SerializedName <fields>;
}

# Media3 / ExoPlayer
-keep class androidx.media3.** { *; }
-dontwarn androidx.media3.**

# QR pairing
-keep class com.google.zxing.** { *; }
-keep class com.journeyapps.barcodescanner.** { *; }
-dontwarn com.google.zxing.**

-keepattributes Signature, InnerClasses, EnclosingMethod, *Annotation*

-repackageclasses ''
-allowaccessmodification
-overloadaggressively
