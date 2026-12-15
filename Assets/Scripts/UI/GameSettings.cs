using UnityEngine;

namespace Aeternal.UI
{
    /// <summary>
    /// Player settings shared by the main menu and the pause menu, saved on this machine.
    /// </summary>
    public static class GameSettings
    {
        const string VolumeKey = "Aeternal.MasterVolume";
        public const float VolumeStep = 0.1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySaved()
        {
            ApplyVolume();
        }

        const string MuteKey = "Aeternal.Muted";

        /// <summary>Master volume, 0-1 in steps of 10% (kept while muted).</summary>
        public static float Volume => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));

        /// <summary>Whether all sound is switched off.</summary>
        public static bool Muted => PlayerPrefs.GetInt(MuteKey, 0) == 1;

        static void ApplyVolume() => AudioListener.volume = Muted ? 0f : Volume;

        /// <summary>Switches all sound off or back on and saves it.</summary>
        public static void ToggleMute()
        {
            PlayerPrefs.SetInt(MuteKey, Muted ? 0 : 1);
            PlayerPrefs.Save();
            ApplyVolume();
        }

        public static string MuteLabel => $"Sound: {(Muted ? "Muted" : "On")}";

        /// <summary>Raises or lowers the master volume by delta and saves it.</summary>
        public static void ChangeVolume(float delta)
        {
            float volume = Mathf.Clamp01(Mathf.Round((Volume + delta) * 10f) / 10f);
            PlayerPrefs.SetFloat(VolumeKey, volume);
            PlayerPrefs.Save();
            ApplyVolume();
        }

        /// <summary>
        /// Toggles fullscreen. Screen.fullScreen applies at the end of the frame, so this
        /// returns the requested state for labels to show.
        /// </summary>
        public static bool ToggleFullscreen()
        {
            bool fullscreen = !Screen.fullScreen;
            Screen.fullScreen = fullscreen;
            return fullscreen;
        }

        const string MusicKey = "Aeternal.MusicVolume";
        const string EffectsKey = "Aeternal.EffectsVolume";

        /// <summary>Music level under the master volume, 0-1 in steps of 10%.</summary>
        public static float MusicVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
        /// <summary>Sound effect level under the master volume, 0-1 in steps of 10%.</summary>
        public static float EffectsVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));

        /// <summary>Raises or lowers the music level by delta and saves it.</summary>
        public static void ChangeMusic(float delta) => Step(MusicKey, MusicVolume, delta);
        /// <summary>Raises or lowers the sound effect level by delta and saves it.</summary>
        public static void ChangeEffects(float delta) => Step(EffectsKey, EffectsVolume, delta);

        static void Step(string key, float current, float delta)
        {
            PlayerPrefs.SetFloat(key, Mathf.Clamp01(Mathf.Round((current + delta) * 10f) / 10f));
            PlayerPrefs.Save();
        }

        public static string MusicLabel => $"Music: {Mathf.RoundToInt(MusicVolume * 100f)}%";
        public static string EffectsLabel => $"Effects: {Mathf.RoundToInt(EffectsVolume * 100f)}%";

        const string ShakeKey = "Aeternal.ScreenShake";
        const string FlashKey = "Aeternal.ReducedFlashing";
        static readonly string[] ShakeNames = { "Off", "Low", "Full" };
        static readonly float[] ShakeScales = { 0f, 0.5f, 1f };
        /// <summary>How much of a full flash is shown with reduced flashing on.</summary>
        public const float ReducedFlashScale = 0.25f;

        /// <summary>Screen shake level: 0 Off, 1 Low, 2 Full (the default).</summary>
        public static int ShakeLevel => Mathf.Clamp(PlayerPrefs.GetInt(ShakeKey, 2), 0, 2);
        /// <summary>Multiplier for every camera shake (0 switches shake and hit-stop off).</summary>
        public static float ShakeScale => ShakeScales[ShakeLevel];
        /// <summary>Whether full-screen flashes are toned down.</summary>
        public static bool ReducedFlashing => PlayerPrefs.GetInt(FlashKey, 0) == 1;
        /// <summary>Multiplier for the opacity of full-screen flashes.</summary>
        public static float FlashScale => ReducedFlashing ? ReducedFlashScale : 1f;

        /// <summary>Steps screen shake Full, Low, Off and saves it.</summary>
        public static void CycleShake()
        {
            PlayerPrefs.SetInt(ShakeKey, (ShakeLevel + 2) % 3);
            PlayerPrefs.Save();
        }

        /// <summary>Switches reduced flashing on or off and saves it.</summary>
        public static void ToggleFlashing()
        {
            PlayerPrefs.SetInt(FlashKey, ReducedFlashing ? 0 : 1);
            PlayerPrefs.Save();
        }

        public static string ShakeLabel => $"Screen Shake: {ShakeNames[ShakeLevel]}";

        public static string FlashLabel => $"Flashes: {(ReducedFlashing ? "Reduced" : "Full")}";

        public static string VolumeLabel => $"Volume: {Mathf.RoundToInt(Volume * 100f)}%";

        public static string FullscreenLabel(bool fullscreen) => $"Fullscreen: {(fullscreen ? "On" : "Off")}";
    }
}
