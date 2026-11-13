using UnityEngine;

namespace PopScanAR.Audio
{
    /// <summary>Short vibration ticks. Android uses VibrationEffect; other platforms do nothing (or the long default buzz for Heavy).</summary>
    public static class Haptics
    {
        public static bool Enabled = true;

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static bool failed;

        static AndroidJavaObject Vibrator
        {
            get
            {
                if (vibrator != null || failed) return vibrator;
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                catch { failed = true; }
                return vibrator;
            }
        }

        static void Vibrate(long ms, int amplitude)
        {
            if (!Enabled || Vibrator == null) return;
            try
            {
                using var effectClass = new AndroidJavaClass("android.os.VibrationEffect");
                using var effect = effectClass.CallStatic<AndroidJavaObject>("createOneShot", ms, amplitude);
                Vibrator.Call("vibrate", effect);
            }
            catch
            {
                failed = true;
                // Also makes Unity add android.permission.VIBRATE to the manifest.
                if (amplitude >= 255) Handheld.Vibrate();
            }
        }
#else
        static void Vibrate(long ms, int amplitude) { }
#endif

        /// <summary>Tiny tick for hits and UI taps.</summary>
        public static void Light() => Vibrate(12, 80);

        /// <summary>Firmer bump for bonuses and penalties.</summary>
        public static void Medium() => Vibrate(28, 160);

        /// <summary>Strong buzz for big moments (fizz burst, win).</summary>
        public static void Heavy() => Vibrate(60, 255);
    }
}
