using UnityEngine;

// Short phone vibrations (Android only; does nothing in the editor and on other platforms).
// Use Haptics.Pulse(milliseconds). Pulses closer together than Cooldown are dropped, so it never buzzes nonstop.
public static class Haptics
{
    const float Cooldown = 0.08f;   // seconds between two pulses, for the whole game

    static int enabledState = -1;   // -1 = not read from PlayerPrefs yet, then 0 / 1
    static float nextAllowed;

    // The player's choice (settings), kept between runs. On until chosen.
    public static bool Enabled
    {
        get
        {
            if (enabledState < 0) enabledState = PlayerPrefs.GetInt("Vibration", 1);
            return enabledState == 1;
        }
        set
        {
            enabledState = value ? 1 : 0;
            PlayerPrefs.SetInt("Vibration", enabledState);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        enabledState = -1;
        nextAllowed = 0f;
#if UNITY_ANDROID && !UNITY_EDITOR
        vibrator = null;
        effectClass = null;
        failed = false;
#endif
    }

    public static void Pulse(int milliseconds)
    {
        if (!Enabled) return;
        float now = Time.unscaledTime;
        if (now < nextAllowed) return;
        nextAllowed = now + Cooldown;
#if UNITY_ANDROID && !UNITY_EDITOR
        Vibrate(milliseconds);
#endif
    }

    // Never called. Unity only adds the VIBRATE permission to the Android manifest when it sees Handheld.Vibrate
    // used in a script, and Pulse talks to the Vibrator service directly. Delete this and vibration silently stops.
    [UnityEngine.Scripting.Preserve]
    static void KeepVibratePermission() { Handheld.Vibrate(); }

#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject vibrator;
    static AndroidJavaClass effectClass;   // android.os.VibrationEffect, only on Android 8 (API 26) and newer
    static bool failed;                    // no vibrator or a JNI error: stop trying

    // shortcut: AndroidJavaObject calls allocate a little, fine because pulses are rare and throttled; move to a
    // native plugin only if profiling shows spikes.
    static void Vibrate(int milliseconds)
    {
        if (failed) return;
        try
        {
            if (vibrator == null)
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                    if (version.GetStatic<int>("SDK_INT") >= 26) effectClass = new AndroidJavaClass("android.os.VibrationEffect");
                if (vibrator == null) { failed = true; return; }
            }

            if (effectClass != null)
            {
                // -1 = VibrationEffect.DEFAULT_AMPLITUDE
                using (var effect = effectClass.CallStatic<AndroidJavaObject>("createOneShot", (long)milliseconds, -1))
                    vibrator.Call("vibrate", effect);
            }
            else vibrator.Call("vibrate", (long)milliseconds);
        }
        catch (System.Exception e)
        {
            failed = true;
            Debug.LogWarning("Haptics: vibration failed and is switched off. " + e.Message);
        }
    }
#endif
}
