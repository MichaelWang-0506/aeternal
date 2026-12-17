using System.Collections.Generic;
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
            ApplySpeed();
        }

        const string SpeedKey = "Aeternal.GameSpeed";
        static readonly float[] Speeds = { 1f, 1.5f, 2f };

        /// <summary>Which game speed is chosen: 0 is normal speed.</summary>
        public static int SpeedLevel => Mathf.Clamp(PlayerPrefs.GetInt(SpeedKey, 0), 0, Speeds.Length - 1);
        /// <summary>The time scale the game runs at while nothing pauses or slows it.</summary>
        public static float SpeedScale => Speeds[SpeedLevel];
        public static string SpeedLabel => $"Game Speed: {SpeedScale:0.#}x";

        /// <summary>Steps to the next game speed (wrapping round) and saves it.</summary>
        public static void CycleSpeed()
        {
            PlayerPrefs.SetInt(SpeedKey, (SpeedLevel + 1) % Speeds.Length);
            PlayerPrefs.Save();
            ApplySpeed();
        }

        // The pause menu holds time at zero; it hands back SpeedScale when it closes.
        static void ApplySpeed()
        {
            if (!PauseMenu.IsPaused) Time.timeScale = SpeedScale;
        }

        static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440),
        };
        // Screen changes land at the end of the frame, so labels read what was asked for.
        static Vector2Int requestedSize;
        static bool requestedFullscreen, requested;

        static void ReadScreen()
        {
            if (requested) return;
            requested = true;
            requestedSize = new Vector2Int(Screen.width, Screen.height);
            requestedFullscreen = Screen.fullScreen;
        }

        /// <summary>The sizes offered on this display: the listed ones that fit it, plus its own.</summary>
        public static List<Vector2Int> Resolutions()
        {
            var display = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
            var list = new List<Vector2Int>();
            foreach (var size in Sizes)
                if (size.x <= display.x && size.y <= display.y) list.Add(size);
            if (!list.Contains(display)) list.Add(display);
            list.Sort((a, b) => a.x.CompareTo(b.x));
            return list;
        }

        /// <summary>The resolution in use (or just asked for).</summary>
        public static Vector2Int Resolution { get { ReadScreen(); return requestedSize; } }
        public static string ResolutionLabel => $"{Resolution.x} x {Resolution.y}";

        /// <summary>
        /// Moves to the next larger (direction 1) or smaller (-1) offered resolution, keeping
        /// fullscreen as it is. Unity remembers the result for the next launch.
        /// </summary>
        public static void StepResolution(int direction)
        {
            ReadScreen();
            var list = Resolutions();
            int index = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (direction > 0 && list[i].x > requestedSize.x) { index = i; break; }
                if (direction < 0 && list[i].x < requestedSize.x) index = i;
            }
            if (index < 0) return;
            requestedSize = list[index];
            Screen.SetResolution(requestedSize.x, requestedSize.y, requestedFullscreen);
        }

        /// <summary>Whether the game is fullscreen (or was just asked to be).</summary>
        public static bool Fullscreen { get { ReadScreen(); return requestedFullscreen; } }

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
        /// Toggles fullscreen at the chosen resolution. It applies at the end of the frame,
        /// so this returns the requested state for labels to show.
        /// </summary>
        public static bool ToggleFullscreen()
        {
            ReadScreen();
            requestedFullscreen = !requestedFullscreen;
            Screen.SetResolution(requestedSize.x, requestedSize.y, requestedFullscreen);
            return requestedFullscreen;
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
