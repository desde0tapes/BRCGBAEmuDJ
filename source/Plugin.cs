using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using CustomAppAPI;
using HarmonyLib;
using Reptile;
using Reptile.Phone;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace BRCGBAEmu
{
    public enum GbaScreenSizeMode
    {
        Default,
        Zoomed
    }

    [BepInPlugin("com.desdezerotapes.brcgbaemu", "BRCGBAEmu", "0.3.0")]
    [BepInDependency("dance.tari.bombrushcyberfunk.customappapi")]
    [BepInProcess("Bomb Rush Cyberfunk.exe")]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance { get; private set; }
        public string ModFolderPath => Path.GetDirectoryName(Info.Location);
        public string SkinFilePath => Path.Combine(Path.Combine(ModFolderPath, "Skins"), "GBASkin.png");

        internal static ConfigEntry<string> RomFolder;
        internal static ConfigEntry<string> LibretroCorePath;
        internal static ConfigEntry<bool> KeepEmulatingUnfocused;
        internal static ConfigEntry<bool> StartInEmulatorInputMode;
        internal static ConfigEntry<KeyCode> InputModeToggleKey;
        internal static ConfigEntry<KeyCode> HardResetKey;
        internal static ConfigEntry<KeyCode> UpKey;
        internal static ConfigEntry<KeyCode> DownKey;
        internal static ConfigEntry<KeyCode> LeftKey;
        internal static ConfigEntry<KeyCode> RightKey;
        internal static ConfigEntry<KeyCode> AKey;
        internal static ConfigEntry<KeyCode> BKey;
        internal static ConfigEntry<KeyCode> StartKey;
        internal static ConfigEntry<KeyCode> SelectKey;
        internal static ConfigEntry<KeyCode> LKey;
        internal static ConfigEntry<KeyCode> RKey;
        internal static ConfigEntry<GbaScreenSizeMode> ScreenSizeMode;
        internal static ConfigEntry<bool> BackdropEnabled;
        internal static ConfigEntry<bool> EnableSecondScreen;
        internal static ConfigEntry<string> LibretroCorePath2;
        internal static ConfigEntry<float> SecondScreenGapX;
        internal static ConfigEntry<bool> SecondScreenSolidBackdrop;
        internal static ConfigEntry<float> SecondScreenDeckVolume;
        internal static ConfigEntry<bool> SecondScreenUnclipMasks;

        private Harmony _harmony;
        private Texture2D _appIcon;

        internal ManualLogSource LogSource => Logger;

        private void Awake()
        {
            Instance = this;

            RomFolder = Config.Bind("Emulator", "RomFolder", "ROMs", "Folder scanned for ROM files (.gba, .gbc, .gb). They are listed in a menu when the phone app opens. A PNG with the same name as a ROM (for example game.png next to game.gba) is shown as that ROM's 128x128 icon; the app icon is used when there is no PNG. Relative paths are resolved from the BRCGBAEmu plugin folder.");
            LibretroCorePath = Config.Bind("Emulator", "LibretroCorePath", "mGBA_libretro.dll", "Path to a 64-bit mGBA Libretro core DLL. Relative paths are resolved from the BRCGBAEmu plugin folder.");
            KeepEmulatingUnfocused = Config.Bind("Emulator", "Keep Emulating Unfocused", true, "Keep GBA emulation and audio running when input is toggled to Bomb Rush Cyberfunk controls.");
            StartInEmulatorInputMode = Config.Bind("Input", "StartInEmulatorInputMode", true, "Start with keyboard/controller input routed to the GBA. Use the toggle key to return control to BRC.");
            InputModeToggleKey = Config.Bind("Input", "InputModeToggleKey", KeyCode.Keypad8, "Toggle between GBA controls and normal BRC gameplay controls while this phone app is open. When Enable Second Screen is on, each press cycles GBA 1 input -> GBA 2 input -> BRC controls.");
            HardResetKey = Config.Bind("Input", "HardResetKey", KeyCode.Keypad9, "Reset the currently loaded game and return to the ROM selection menu (the battery save is kept). While in the menu, rescans the ROM folder.");

            UpKey = Config.Bind("Input - Keyboard", "Up", KeyCode.W, "GBA D-pad Up (also moves up in the ROM menu)");
            DownKey = Config.Bind("Input - Keyboard", "Down", KeyCode.S, "GBA D-pad Down (also moves down in the ROM menu)");
            LeftKey = Config.Bind("Input - Keyboard", "Left", KeyCode.A, "GBA D-pad Left (also pages up in the ROM menu)");
            RightKey = Config.Bind("Input - Keyboard", "Right", KeyCode.D, "GBA D-pad Right (also pages down in the ROM menu)");
            AKey = Config.Bind("Input - Keyboard", "A", KeyCode.Period, "GBA A button (also selects a ROM in the menu)");
            BKey = Config.Bind("Input - Keyboard", "B", KeyCode.Comma, "GBA B button");
            StartKey = Config.Bind("Input - Keyboard", "Start", KeyCode.Return, "GBA Start button (also selects a ROM in the menu)");
            SelectKey = Config.Bind("Input - Keyboard", "Select", KeyCode.RightControl, "GBA Select button");
            LKey = Config.Bind("Input - Keyboard", "L", KeyCode.Keypad4, "GBA L button");
            RKey = Config.Bind("Input - Keyboard", "R", KeyCode.Keypad6, "GBA R button");

            ScreenSizeMode = Config.Bind(
                "Display",
                "ScreenSizeMode",
                GbaScreenSizeMode.Zoomed,
                "Screen size. Zoomed is the default and uses the available phone width while preserving the loaded system's native aspect ratio. Default uses a 900-unit display width, also preserving the native aspect ratio.");

            BackdropEnabled = Config.Bind(
                "Display",
                "Backdrop Enabled",
                false,
                "Show the backdrop overlay behind the emulator. When enabled, a solid backdrop is shown and any PNG skin at Skins/GBASkin.png inside the BRCGBAEmu plugin folder (recommended size 280x450) is stretched over it to fill the phone app area; if no PNG is present, only the solid backdrop is shown. When disabled, the entire backdrop overlay is hidden so the phone's own background shows through.");

            EnableSecondScreen = Config.Bind(
                "Second Screen",
                "Enable Second Screen",
                true,
                "Open a second, fully independent GBA screen (GBA 2) to the right of the first one, each with its own ROM menu, emulator core, audio and save file (Saves/<ROM>_1.sav and <ROM>_2.sav). The input toggle key then cycles GBA 1 -> GBA 2 -> BRC. When disabled the app behaves as a single GBA screen with the original <ROM>.sav save name.");

            LibretroCorePath2 = Config.Bind(
                "Second Screen",
                "LibretroCorePath2",
                "mGBA_libretro_2.dll",
                "Path to a SECOND copy of the 64-bit mGBA Libretro core DLL, used by GBA 2. It must be a separate file from LibretroCorePath so Windows loads an independent DLL image for each screen. If the file is missing it is created automatically as a copy of LibretroCorePath. Relative paths are resolved from the BRCGBAEmu plugin folder.");

            SecondScreenGapX = Config.Bind(
                "Second Screen",
                "Second Screen Gap X",
                100f,
                "Extra horizontal space (Unity UI units) between GBA 1 and GBA 2. GBA 2 is always placed exactly one phone-content width to the right of GBA 1 and then moved this many extra units to the right, so increasing the value moves it further right in small steps (it never replaces GBA 1). Raise it if the phone frame overlaps the left edge of GBA 2; negative values move it closer.");

            SecondScreenSolidBackdrop = Config.Bind(
                "Second Screen",
                "Second Screen Solid Backdrop",
                false,
                "Always draw a solid backdrop behind GBA 2, even when Backdrop Enabled is off. GBA 2 floats outside the phone, so there is no phone background behind it and this keeps the phone's scrolling wallpaper from showing through. Off by default so GBA 2 matches GBA 1 (nothing behind it while Backdrop Enabled is off). It is never drawn while a skin PNG is showing, so transparent skins stay transparent.");

            SecondScreenDeckVolume = Config.Bind(
                "Second Screen",
                "Deck Volume",
                0.6f,
                "Volume (0 to 1) of each GBA screen while the second screen is enabled. Lower values leave headroom so two loud tracker/chiptune streams do not clip when mixed together.");

            SecondScreenUnclipMasks = Config.Bind(
                "Second Screen",
                "Unclip Phone Masks",
                true,
                "While the app is open with the second screen enabled, widen the phone's RectMask2D clipping area to the right just enough to include GBA 2 (the masks stay enabled, so the rest of the phone is still clipped). The original clipping is restored when the app closes or when this is turned off. Takes effect immediately.");

            Directory.CreateDirectory(Path.Combine(ModFolderPath, "ROMs"));
            Directory.CreateDirectory(Path.Combine(ModFolderPath, "BIOS"));
            Directory.CreateDirectory(Path.Combine(ModFolderPath, "Saves"));
            Directory.CreateDirectory(Path.Combine(ModFolderPath, "Skins"));

            _harmony = new Harmony("com.desdezerotapes.brcgbaemu.patch");
            _harmony.PatchAll(typeof(Plugin).Assembly);

            Logger.LogInfo("BRCGBAEmu initialized. The ROM menu is shown and the Libretro core is loaded when a ROM is selected in the phone app.");
        }

        internal Texture2D GetAppIcon()
        {
            if (_appIcon != null)
                return _appIcon;

            string iconPath = Path.Combine(ModFolderPath, "appicon.png");
            if (File.Exists(iconPath))
                _appIcon = CustomApp.LoadTexture(iconPath);

            if (_appIcon == null)
                _appIcon = CreateFallbackIcon();

            return _appIcon;
        }

        private static Texture2D CreateFallbackIcon()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            Color32[] pixels = new Color32[size * size];

            Color32 shell = new Color32(68, 74, 78, 255);
            Color32 dark = new Color32(20, 25, 28, 255);
            Color32 screen = new Color32(137, 190, 113, 255);
            Color32 light = new Color32(210, 220, 215, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color32 color = shell;
                    if (x >= 11 && x <= 52 && y >= 13 && y <= 53)
                        color = dark;
                    if (x >= 16 && x <= 47 && y >= 34 && y <= 48)
                        color = screen;
                    if ((x >= 18 && x <= 25 && y >= 20 && y <= 26) || (x >= 39 && x <= 46 && y >= 20 && y <= 26))
                        color = light;
                    if ((x >= 25 && x <= 38 && y >= 7 && y <= 9) || (x >= 28 && x <= 35 && y >= 4 && y <= 6))
                        color = dark;
                    pixels[y * size + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private void OnDestroy()
        {
            if (_harmony != null)
                _harmony.UnpatchSelf();

            if (_appIcon != null)
                Destroy(_appIcon);

            if (Instance == this)
                Instance = null;
        }
    }

    // Pulls emulator audio on Unity's audio thread
    public class GbaAudioFilter : MonoBehaviour
    {
        private BRCGBAApp.AudioRingBuffer _queue;
        private volatile int _outputSampleRate = 48000;

        internal void Configure(BRCGBAApp.AudioRingBuffer queue)
        {
            _outputSampleRate = Mathf.Max(8000, UnityEngine.AudioSettings.outputSampleRate);
            _queue = queue;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            BRCGBAApp.AudioRingBuffer queue = _queue;
            if (queue == null || data == null || channels <= 0)
            {
                if (data != null)
                    Array.Clear(data, 0, data.Length);
                return;
            }

            queue.Read(data, channels, _outputSampleRate);
        }
    }

    public class BRCGBAApp : CustomApp
    {
        // Input targets, cycled by the toggle key
        internal const int InputTargetGba1 = 0;
        internal const int InputTargetGba2 = 1;
        internal const int InputTargetBrc = 2;
        internal const int ActionPhoneReturn = 20;

        private static BRCGBAApp _activeApp;

        public override string DisplayName => "Game Boy Advance";
        public override Texture2D Icon => Plugin.Instance.GetAppIcon();

        internal static bool ShouldCaptureBrcInput
        {
            get
            {
                return _activeApp != null && _activeApp._appOpen && _activeApp._inputTarget != InputTargetBrc;
            }
        }

        internal static bool ShouldBlockPhoneBack
        {
            get
            {
                return _activeApp != null && _activeApp._appOpen && _activeApp._inputTarget != InputTargetBrc;
            }
        }

        private bool _appOpen;
        private int _inputTarget = InputTargetGba1;
        private bool _secondScreenActive;
        private GbaDeck _deck1;
        private GbaDeck _deck2;
        private struct ClipperState
        {
            public RectMask2D Mask;
            public Vector4 OriginalPadding;
        }

        private readonly List<ClipperState> _expandedClippers = new List<ClipperState>();
        private readonly Vector3[] _deckCorners = new Vector3[4];
        private readonly Vector3[] _maskCorners = new Vector3[4];
        private bool _clippersDiscovered;

        internal bool AppOpen { get { return _appOpen; } }
        internal int InputTarget { get { return _inputTarget; } }
        internal bool SecondScreenActive { get { return _secondScreenActive; } }
        internal bool IsBrcInputTarget { get { return _inputTarget == InputTargetBrc; } }
        internal bool IsAnyGbaInputActive { get { return _appOpen && _inputTarget != InputTargetBrc; } }

        internal bool IsDeckInputActive(int deckIndex)
        {
            return _appOpen && _inputTarget == deckIndex;
        }

        private Transform GetContentParent()
        {
            Transform content = transform.Find("Content");
            return content != null ? content : transform;
        }

        protected override void OnAppInit()
        {
            base.OnAppInit();
            EnsureDecks();
        }

        // Builds deck 1, and deck 2 when the second screen is enabled
        private void EnsureDecks()
        {
            Transform parent = GetContentParent();

            if (_deck1 == null)
            {
                _deck1 = new GbaDeck(this, 0);
                _deck1.BuildInterface(parent);
            }

            if (Plugin.EnableSecondScreen.Value && _deck2 == null)
            {
                _deck2 = new GbaDeck(this, 1);
                _deck2.BuildInterface(parent);
            }
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();

            _appOpen = true;
            _activeApp = this;

            EnsureDecks();
            _secondScreenActive = Plugin.EnableSecondScreen.Value && _deck2 != null;
            _inputTarget = Plugin.StartInEmulatorInputMode.Value ? InputTargetGba1 : InputTargetBrc;

            if (_deck2 != null)
                _deck2.SetRootActive(_secondScreenActive);

            // Only GBA 1 starts with input
            _deck1.OnAppEnable();
            if (_secondScreenActive)
                _deck2.OnAppEnable();

            RefreshClipping();
            GbaDeck.FlushCurrentPlayerInput();
        }

        public override void OnAppUpdate()
        {
            base.OnAppUpdate();

            if (!_appOpen)
                return;

            if (Plugin.EnableSecondScreen.Value != _secondScreenActive)
                ApplySecondScreenSettingChange();

            if (Input.GetKeyDown(Plugin.InputModeToggleKey.Value))
                CycleInputTarget();

            _deck1.UpdateEmulator();
            if (_secondScreenActive && _deck2 != null)
                _deck2.UpdateEmulator();

            RefreshClipping();
        }

        public override void OnAppDisable()
        {
            base.OnAppDisable();

            _appOpen = false;
            if (_activeApp == this)
                _activeApp = null;

            GbaDeck.FlushCurrentPlayerInput();

            if (_deck1 != null)
                _deck1.OnAppDisable();
            if (_deck2 != null)
                _deck2.OnAppDisable();

            RestoreClipping();
        }

        private void OnDestroy()
        {
            RestoreClipping();

            if (_deck1 != null)
                _deck1.Dispose();
            if (_deck2 != null)
                _deck2.Dispose();
        }

        // GBA 1 -> GBA 2 -> BRC, or GBA 1 <-> BRC with one screen
        private void CycleInputTarget()
        {
            bool deck2Running = _secondScreenActive && _deck2 != null;
            bool wasRunning1 = _deck1.ShouldRun();
            bool wasRunning2 = deck2Running && _deck2.ShouldRun();

            int next;
            if (_secondScreenActive)
                next = (_inputTarget + 1) % 3;
            else
                next = _inputTarget == InputTargetBrc ? InputTargetGba1 : InputTargetBrc;

            _inputTarget = next;

            _deck1.OnInputTargetChanged(wasRunning1);
            if (deck2Running)
                _deck2.OnInputTargetChanged(wasRunning2);

            GbaDeck.FlushCurrentPlayerInput();
        }

        // Second screen toggled in the config while the app is open
        private void ApplySecondScreenSettingChange()
        {
            if (Plugin.EnableSecondScreen.Value)
            {
                EnsureDecks();
                _secondScreenActive = _deck2 != null;
                if (_secondScreenActive)
                {
                    _deck2.SetRootActive(true);
                    _deck2.OnAppEnable();
                }
            }
            else
            {
                _secondScreenActive = false;
                if (_inputTarget == InputTargetGba2)
                    _inputTarget = InputTargetGba1;

                if (_deck2 != null)
                    _deck2.Suspend();

                RestoreClipping();
            }

            _deck1.OnInputTargetChanged(true);
            GbaDeck.FlushCurrentPlayerInput();
        }

        // Widens the phone's RectMask2D clipping to the right so GBA 2 is visible
        private void RefreshClipping()
        {
            bool want = _appOpen && _secondScreenActive && _deck2 != null &&
                        Plugin.SecondScreenUnclipMasks != null && Plugin.SecondScreenUnclipMasks.Value;

            if (!want)
            {
                if (_expandedClippers.Count > 0 || _clippersDiscovered)
                    RestoreClipping();
                return;
            }

            RectTransform deckRect = _deck2.RootRect;
            if (deckRect == null)
                return;

            if (!_clippersDiscovered)
            {
                _clippersDiscovered = true;
                string chain = string.Empty;
                for (Transform t = GetContentParent(); t != null; t = t.parent)
                {
                    RectMask2D clipper = t.GetComponent<RectMask2D>();
                    bool stencil = t.GetComponent<Mask>() != null;
                    if (clipper != null)
                    {
                        ClipperState state = new ClipperState();
                        state.Mask = clipper;
                        state.OriginalPadding = clipper.padding;
                        _expandedClippers.Add(state);
                    }
                    if (clipper != null || stencil)
                        chain += (chain.Length > 0 ? ", " : string.Empty) + t.name + (clipper != null ? " [RectMask2D]" : " [Mask]");
                }

                Plugin.Instance.LogSource.LogInfo(_expandedClippers.Count > 0
                    ? "Second screen: widening " + _expandedClippers.Count + " phone clipper(s) to the right: " + chain
                    : "Second screen: no RectMask2D found above the app content" + (chain.Length > 0 ? " (other masks: " + chain + ")" : string.Empty) + ".");
            }

            deckRect.GetWorldCorners(_deckCorners);
            float deckRightWorld = Mathf.Max(_deckCorners[2].x, _deckCorners[3].x);

            for (int i = 0; i < _expandedClippers.Count; i++)
            {
                RectMask2D mask = _expandedClippers[i].Mask;
                if (mask == null)
                    continue;

                RectTransform maskRect = mask.transform as RectTransform;
                if (maskRect == null)
                    continue;

                float scale = Mathf.Abs(maskRect.lossyScale.x);
                if (scale < 0.000001f)
                    continue;

                maskRect.GetWorldCorners(_maskCorners);
                float maskRightWorld = Mathf.Max(_maskCorners[2].x, _maskCorners[3].x);
                float extra = Mathf.Max(0f, (deckRightWorld - maskRightWorld) / scale);

                // Padding is an inset (x left, y bottom, z right, w top); negative z grows the area
                Vector4 padding = _expandedClippers[i].OriginalPadding;
                padding.z -= extra + 2f;

                if (mask.padding != padding)
                    mask.padding = padding;
            }
        }

        private void RestoreClipping()
        {
            for (int i = 0; i < _expandedClippers.Count; i++)
            {
                if (_expandedClippers[i].Mask != null)
                    _expandedClippers[i].Mask.padding = _expandedClippers[i].OriginalPadding;
            }
            _expandedClippers.Clear();
            _clippersDiscovered = false;
        }

        internal sealed class AudioRingBuffer
        {
            // Latency tuning in milliseconds of core audio
            private const int StartupBufferMilliseconds = 50;
            private const int MaxLatencyMilliseconds = 120;
            private const int TrimTargetMilliseconds = 60;

            private readonly float[] _buffer;
            private readonly int _mask;

            // Lock-free single producer / single consumer counters
            private long _readSequence;
            private long _writeSequence;
            private long _underrunSamples;
            private long _droppedSamples;
            private int _clearVersion;

            private volatile int _sourceSampleRate = 32768;
            private volatile bool _primed;
            // Fractional read position in source frames, audio thread only
            private double _phase;

            public AudioRingBuffer(int capacity)
            {
                if (capacity < 2 || (capacity & (capacity - 1)) != 0)
                    throw new ArgumentOutOfRangeException("capacity", "Audio buffer capacity must be a power of two.");

                _buffer = new float[capacity];
                _mask = capacity - 1;
            }

            public int BufferedSamples
            {
                get
                {
                    long read = Interlocked.Read(ref _readSequence);
                    long write = Interlocked.Read(ref _writeSequence);
                    long buffered = write - read;
                    if (buffered <= 0)
                        return 0;
                    if (buffered > _buffer.Length)
                        return _buffer.Length;
                    return (int)buffered;
                }
            }

            public long UnderrunSamples => Interlocked.Read(ref _underrunSamples);
            public long DroppedSamples => Interlocked.Read(ref _droppedSamples);

            public void SetSourceSampleRate(int sampleRate)
            {
                _sourceSampleRate = Math.Max(8000, sampleRate);
            }

            // Called by the core on the emulation thread
            public void Write(short[] input, int sampleCount)
            {
                if (input == null || sampleCount <= 0)
                    return;

                sampleCount = Math.Min(sampleCount, input.Length);
                // Keep left/right pairs aligned
                sampleCount &= ~1;
                if (sampleCount == 0)
                    return;

                long write = Interlocked.Read(ref _writeSequence);
                long read = Interlocked.Read(ref _readSequence);
                long used = write - read;
                if (used < 0)
                    used = 0;
                if (used > _buffer.Length)
                    used = _buffer.Length;

                int freeSamples = _buffer.Length - (int)used;
                int samplesToWrite = Math.Min(sampleCount, freeSamples);
                samplesToWrite &= ~1;

                if (samplesToWrite < sampleCount)
                    Interlocked.Add(ref _droppedSamples, sampleCount - samplesToWrite);

                for (int i = 0; i < samplesToWrite; i++)
                {
                    int index = (int)((write + i) & _mask);
                    _buffer[index] = input[i] / 32768f;
                }

                // Publish after the samples are written
                if (samplesToWrite > 0)
                    Interlocked.Exchange(ref _writeSequence, write + samplesToWrite);
            }

            // Called on Unity's audio thread. Resamples with linear interpolation, trims latency, outputs silence on underrun
            public void Read(float[] output, int channels, int outputSampleRate)
            {
                if (output == null || output.Length == 0 || channels <= 0)
                    return;

                int outputFrames = output.Length / channels;
                if (outputFrames <= 0 || outputSampleRate <= 0)
                {
                    Array.Clear(output, 0, output.Length);
                    return;
                }

                int versionAtStart = Interlocked.CompareExchange(ref _clearVersion, 0, 0);
                long read = Interlocked.Read(ref _readSequence);
                long write = Interlocked.Read(ref _writeSequence);
                long availableSamples = write - read;
                if (availableSamples < 0)
                    availableSamples = 0;
                if (availableSamples > _buffer.Length)
                    availableSamples = _buffer.Length;
                availableSamples &= ~1L;

                long availableFrames = availableSamples / 2;
                int sourceRate = _sourceSampleRate;

                // Wait for the startup cushion, also after underruns
                if (!_primed)
                {
                    long needed = (long)sourceRate * StartupBufferMilliseconds / 1000;
                    if (availableFrames < needed)
                    {
                        Array.Clear(output, 0, output.Length);
                        return;
                    }

                    _primed = true;
                    _phase = 0.0;
                }

                // Drop the oldest audio to keep sync with the picture
                long maxFrames = (long)sourceRate * MaxLatencyMilliseconds / 1000;
                if (availableFrames > maxFrames)
                {
                    long targetFrames = (long)sourceRate * TrimTargetMilliseconds / 1000;
                    long dropFrames = availableFrames - targetFrames;
                    read += dropFrames * 2;
                    availableFrames = targetFrames;
                    _phase = 0.0;
                    Interlocked.Add(ref _droppedSamples, dropFrames * 2);
                }

                double ratio = (double)sourceRate / outputSampleRate;
                double position = _phase;
                int producedFrames = 0;

                for (; producedFrames < outputFrames; producedFrames++)
                {
                    int i0 = (int)position;
                    if ((long)i0 + 1 >= availableFrames)
                        break;

                    float fraction = (float)(position - i0);
                    long baseIndex = read + (long)i0 * 2;
                    int a = (int)(baseIndex & _mask);
                    int a1 = (int)((baseIndex + 1) & _mask);
                    int b = (int)((baseIndex + 2) & _mask);
                    int b1 = (int)((baseIndex + 3) & _mask);

                    float left = _buffer[a] + (_buffer[b] - _buffer[a]) * fraction;
                    float right = _buffer[a1] + (_buffer[b1] - _buffer[a1]) * fraction;

                    int o = producedFrames * channels;
                    if (channels == 1)
                    {
                        output[o] = (left + right) * 0.5f;
                    }
                    else
                    {
                        output[o] = left;
                        output[o + 1] = right;
                        for (int c = 2; c < channels; c++)
                            output[o + c] = 0f;
                    }

                    position += ratio;
                }

                bool underrun = producedFrames < outputFrames;
                if (underrun)
                {
                    int startSample = producedFrames * channels;
                    Array.Clear(output, startSample, output.Length - startSample);
                    Interlocked.Add(ref _underrunSamples, (long)(outputFrames - producedFrames) * channels);
                }

                // Clear leftover samples when the block is not a multiple of channels
                int usedSamples = outputFrames * channels;
                if (usedSamples < output.Length)
                    Array.Clear(output, usedSamples, output.Length - usedSamples);

                long consumedFrames;
                if (underrun)
                {
                    // Rebuffer before resuming
                    consumedFrames = availableFrames;
                    position = 0.0;
                    _primed = false;
                }
                else
                {
                    consumedFrames = (long)position;
                    position -= consumedFrames;
                    if (consumedFrames > availableFrames)
                    {
                        consumedFrames = availableFrames;
                        position = 0.0;
                    }
                }

                // A Clear during this callback invalidates the block
                int versionAtEnd = Interlocked.CompareExchange(ref _clearVersion, 0, 0);
                if (versionAtEnd != versionAtStart)
                {
                    Array.Clear(output, 0, output.Length);
                    _phase = 0.0;
                    _primed = false;
                    Interlocked.Exchange(ref _readSequence, Interlocked.Read(ref _writeSequence));
                    return;
                }

                _phase = position;
                Interlocked.Exchange(ref _readSequence, read + consumedFrames * 2);
            }

            // Called from the main thread on stop, pause or reset
            public void Clear()
            {
                Interlocked.Increment(ref _clearVersion);
                _primed = false;
                Interlocked.Exchange(ref _readSequence, Interlocked.Read(ref _writeSequence));
            }
        }
    }

    // One GBA screen with its own UI, core, audio and save
    internal sealed class GbaDeck
    {
        private const int ScreenWidth = 240;
        private const int ScreenHeight = 160;
        private const float DefaultScreenDisplayWidth = 900f;
        private const float DefaultScreenDisplayHeight = 600f;
        private const float ZoomedScreenMaximumWidth = 1064f;
        private const float ZoomedScreenSideMargin = 8f;
        private const float ScreenDisplayY = 150f;
        private const float GbaFrameDuration = 1f / 59.7275f;
        private const float BatterySaveInterval = 5f;
        // Ring buffer size in samples (power of two, interleaved stereo)
        private const int AudioBufferCapacity = 65536;

        // False keeps the plain backdrop behind the ROM menu
        private const bool ApplySkinInMenu = true;

        // ROM menu layout
        private const int MenuVisibleRows = 5;
        private const float MenuRowWidth = 980f;
        private const float MenuRowHeight = 150f;
        private const float MenuRowSpacing = 160f;
        private const float MenuFirstRowY = 390f;
        private const float MenuIconSize = 128f;
        private const float MenuIconPadding = 20f;
        private const float MenuRepeatDelay = 0.35f;
        private const float MenuRepeatInterval = 0.08f;
        private static readonly string[] RomExtensions = new string[] { ".gba", ".gbc", ".gb" };
        private static readonly Color32 MenuNormalColor = new Color32(24, 29, 34, 150);
        private static readonly Color32 MenuSelectedColor = new Color32(46, 96, 160, 170);
        private const int ActionMoveX = 5;
        private const int ActionMoveY = 6;
        private const int ActionSlide = 8;
        private const int ActionSpray = 10;
        private const int ActionSwitchStyle = 11;
        private const int ActionTrick2 = 12;
        private const int ActionTrick1 = 15;
        private const int ActionBoost = 18;
        private const int ActionPhoneMoveUp = 21;
        private const int ActionPhoneMoveRight = 29;
        private const int ActionPhoneMoveDown = 56;
        private const int ActionPhoneMoveLeft = 57;

        private sealed class RomEntry
        {
            public string FilePath;
            public string Name;
            public string IconPath;
        }

        private sealed class MenuRow
        {
            public GameObject Root;
            public Image Background;
            public RawImage Icon;
            public Text Label;
        }

        private readonly BRCGBAApp _host;
        private readonly int _index;
        private GameObject _root;
        private RectTransform _rootRect;
        private GameObject _audioObject;
        private float _lastPlacementOffset = float.NaN;

        internal RectTransform RootRect { get { return _rootRect; } }

        private bool _uiBuilt;
        private bool _coreReady;
        private float _frameAccumulator;
        private float _saveAccumulator;
        private RawImage _screenImage;
        private RectTransform _screenRect;
        private Texture2D _screenTexture;
        private string _lastAppliedScreenSizeMode;
        private float _lastScreenParentWidth = -1f;
        private Text _statusText;
        private Text _modeText;
        private AudioSource _audioSource;
        private AudioClip _audioClip;
        private GbaAudioFilter _audioFilter;
        private byte[] _videoPixels;
        private int _displayVideoWidth = ScreenWidth;
        private int _displayVideoHeight = ScreenHeight;
        private int _audioSampleRate = 32768;
        private BRCGBAApp.AudioRingBuffer _audioQueue;
        private LibretroBridge _libretro;
        private Player _cachedInputPlayer;
        private GameInput _cachedGameInput;
        private string _lastStatus = "Starting GBA emulator...";

        // Backdrop
        private Image _solidBackdropImage;
        private RawImage _skinImage;
        private Texture2D _skinTexture;
        private bool _skinLoadAttempted;

        // ROM menu
        private bool _menuActive;
        private GameObject _menuRoot;
        private MenuRow[] _menuRows;
        private readonly List<RomEntry> _romEntries = new List<RomEntry>();
        private readonly Dictionary<string, Texture2D> _iconCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private string _romFolder = string.Empty;
        private string _menuMessage;
        private int _menuSelected;
        private int _menuScroll;
        private uint _menuPrevMask = uint.MaxValue;
        private int _menuHeldDir;
        private float _menuRepeatAt;

        internal GbaDeck(BRCGBAApp host, int index)
        {
            _host = host;
            _index = index;
        }

        private bool IsInputActive
        {
            get { return _host.IsDeckInputActive(_index); }
        }

        internal bool ShouldRun()
        {
            return IsInputActive || _host.IsAnyGbaInputActive || Plugin.KeepEmulatingUnfocused.Value;
        }

        internal void SetRootActive(bool active)
        {
            if (_root != null && _root.activeSelf != active)
                _root.SetActive(active);
        }

        internal void OnAppEnable()
        {
            _frameAccumulator = 0f;
            _saveAccumulator = 0f;
            _menuPrevMask = uint.MaxValue;
            _menuHeldDir = 0;

            // Recheck the skin file on every open
            if (_skinTexture == null)
                _skinLoadAttempted = false;

            if (!_coreReady)
            {
                EnterMenu(null);
            }
            else
            {
                ShowGameViews();
            }

            UpdatePlacement();
            UpdateBackdrop();
            UpdateScreenPresentation();
            UpdateModeLabel();
            ApplyAudioVolume();
            if (_coreReady && ShouldRun())
                TryStartAudioPlayback();
        }

        internal void OnAppDisable()
        {
            if (_libretro != null)
            {
                _libretro.SetInputMask(0);
                _libretro.SaveBattery();
            }
            StopAudio();
        }

        // Used when the second screen is switched off while the app is open
        internal void Suspend()
        {
            if (_libretro != null)
                _libretro.SetInputMask(0);

            ShutdownCore();
            StopAudio();
            SetRootActive(false);
        }

        internal void Dispose()
        {
            if (_libretro != null)
                _libretro.SaveBattery();
            ShutdownCore();
            ClearIconCache();
            if (_screenTexture != null)
                UnityEngine.Object.Destroy(_screenTexture);
            if (_audioClip != null)
                UnityEngine.Object.Destroy(_audioClip);
            if (_skinTexture != null)
                UnityEngine.Object.Destroy(_skinTexture);
            if (_audioObject != null)
                UnityEngine.Object.Destroy(_audioObject);
        }

        internal void OnInputTargetChanged(bool wasRunning)
        {
            if (_libretro != null)
                _libretro.SetInputMask(0);

            // Menu waits for button release so a held key does not trigger anything
            _menuPrevMask = uint.MaxValue;
            _menuHeldDir = 0;

            if (ShouldRun())
            {
                if (!wasRunning)
                    _frameAccumulator = 0f;
                TryStartAudioPlayback();
            }
            else
            {
                if (_audioSource != null)
                    _audioSource.Pause();
                if (_audioQueue != null)
                    _audioQueue.Clear();
            }

            UpdateModeLabel();
        }

        internal void UpdateEmulator()
        {
            UpdatePlacement();
            UpdateBackdrop();
            UpdateScreenPresentation();
            ApplyAudioVolume();

            if (_menuActive)
            {
                UpdateMenu();
                return;
            }

            // Reset closes the core and returns to the ROM menu
            if (IsInputActive && Input.GetKeyDown(Plugin.HardResetKey.Value))
            {
                EnterMenu("Game reset. Back to the ROM menu; the battery save was kept.");
                return;
            }

            if (!_coreReady || _libretro == null)
            {
                EnterMenu(null);
                return;
            }

            bool keepRunning = ShouldRun();

            if (!keepRunning)
            {
                _libretro.SetInputMask(0);
                if (_audioSource != null && _audioSource.isPlaying)
                    _audioSource.Pause();
                if (_audioQueue != null)
                    _audioQueue.Clear();
                UpdateModeLabel();
                return;
            }

            // Only the deck with input reads the keyboard / controller
            _libretro.SetInputMask(IsInputActive ? ReadGbaInput() : 0u);

            _frameAccumulator += Time.unscaledDeltaTime;
            _saveAccumulator += Time.unscaledDeltaTime;

            int framesRun = 0;
            // Frame timing comes from the loaded system
            float frameDuration = _libretro.FramesPerSecond > 1.0
                ? (float)(1.0 / _libretro.FramesPerSecond)
                : GbaFrameDuration;

            while (_frameAccumulator >= frameDuration && framesRun < 4)
            {
                try
                {
                    _libretro.RunFrame();
                }
                catch (Exception ex)
                {
                    Plugin.Instance.LogSource.LogError(ex);
                    EnterMenu("The Libretro core stopped while running a frame:\n" + ex.Message);
                    return;
                }

                _frameAccumulator -= frameDuration;
                framesRun++;
            }

            // Drop the backlog after a hitch instead of fast-forwarding
            if (_frameAccumulator > frameDuration * 4f)
                _frameAccumulator = 0f;

            if (framesRun > 0)
                UpdateScreen();

            TryStartAudioPlayback();

            if (_saveAccumulator >= BatterySaveInterval)
            {
                _saveAccumulator = 0f;
                _libretro.SaveBattery();
            }

            UpdateModeLabel();
        }

        // Deck 2 sits one phone-content width to the right of deck 1, plus the configured gap
        private void UpdatePlacement()
        {
            if (_index == 0 || _rootRect == null)
                return;

            RectTransform parentRect = _rootRect.parent as RectTransform;
            float width = parentRect != null ? parentRect.rect.width : 0f;
            if (width <= 0f)
                width = DefaultScreenDisplayWidth + 180f;

            float gap = Plugin.SecondScreenGapX != null ? Plugin.SecondScreenGapX.Value : 0f;
            float offset = width + gap;

            if (Mathf.Abs(offset - _lastPlacementOffset) < 0.01f)
                return;

            _rootRect.offsetMin = new Vector2(offset, 0f);
            _rootRect.offsetMax = new Vector2(offset, 0f);
            _lastPlacementOffset = offset;
        }

        internal void BuildInterface(Transform parent)
        {
            if (_uiBuilt)
                return;

            GameObject root = new GameObject(_index == 0 ? "BRCGBAEmu_Interface" : "BRCGBAEmu_Interface_Deck" + (_index + 1), typeof(RectTransform));
            root.layer = Layers.Phone;
            root.transform.SetParent(parent, false);
            _root = root;

            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            _rootRect = rootRect;

            GameObject background = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            background.layer = Layers.Phone;
            background.transform.SetParent(root.transform, false);
            RectTransform backgroundRect = background.GetComponent<RectTransform>();
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            _solidBackdropImage = background.GetComponent<Image>();
            _solidBackdropImage.color = new Color32(12, 15, 18, 255);
            _solidBackdropImage.raycastTarget = false;
            // Hidden until UpdateBackdrop needs it
            background.SetActive(false);

            GameObject skin = new GameObject("Backdrop_Skin", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            skin.layer = Layers.Phone;
            skin.transform.SetParent(root.transform, false);
            RectTransform skinRect = skin.GetComponent<RectTransform>();
            skinRect.anchorMin = Vector2.zero;
            skinRect.anchorMax = Vector2.one;
            skinRect.offsetMin = Vector2.zero;
            skinRect.offsetMax = Vector2.zero;
            _skinImage = skin.GetComponent<RawImage>();
            _skinImage.raycastTarget = false;
            skin.SetActive(false);

            GameObject screen = new GameObject("GBA_Screen", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            screen.layer = Layers.Phone;
            screen.transform.SetParent(root.transform, false);
            _screenRect = screen.GetComponent<RectTransform>();
            _screenRect.anchorMin = new Vector2(0.5f, 0.5f);
            _screenRect.anchorMax = new Vector2(0.5f, 0.5f);
            _screenRect.anchoredPosition = new Vector2(0f, ScreenDisplayY);
            _screenRect.sizeDelta = new Vector2(DefaultScreenDisplayWidth, DefaultScreenDisplayHeight);

            _screenImage = screen.GetComponent<RawImage>();
            _screenImage.raycastTarget = false;
            _screenTexture = new Texture2D(ScreenWidth, ScreenHeight, TextureFormat.RGBA32, false, false);
            _screenTexture.wrapMode = TextureWrapMode.Clamp;
            _screenImage.texture = _screenTexture;
            UpdateScreenPresentation();

            BuildMenu(root.transform);

            GameObject mode = CreateText("InputMode", root.transform, new Vector2(0f, -370f), new Vector2(980f, 90f), 34, FontStyle.Bold);
            _modeText = mode.GetComponent<Text>();

            GameObject status = CreateText("Status", root.transform, new Vector2(0f, -580f), new Vector2(980f, 300f), 44, FontStyle.Normal);
            _statusText = status.GetComponent<Text>();
            SetStatus("Loading the ROM list...");
            UpdateModeLabel();

            _videoPixels = new byte[ScreenWidth * ScreenHeight * 4];
            _audioQueue = new BRCGBAApp.AudioRingBuffer(AudioBufferCapacity);

            _uiBuilt = true;
            UpdateBackdrop();
        }

        // Backdrop off: nothing drawn (only the deck 2 solid option can force one)
        // Backdrop on with skin: skin only, so transparent areas stay transparent
        // Backdrop on without skin: solid fallback
        private void UpdateBackdrop()
        {
            bool enabled = Plugin.BackdropEnabled != null && Plugin.BackdropEnabled.Value;

            if (enabled && _skinTexture == null && !_skinLoadAttempted)
                LoadSkinTexture();

            bool showSkin = enabled && _skinTexture != null && (!_menuActive || ApplySkinInMenu);

            bool forceSolidDeck2 = _index != 0 &&
                                   Plugin.SecondScreenSolidBackdrop != null &&
                                   Plugin.SecondScreenSolidBackdrop.Value;
            bool solidOn = !showSkin && (enabled || forceSolidDeck2);

            if (_solidBackdropImage != null && _solidBackdropImage.gameObject.activeSelf != solidOn)
                _solidBackdropImage.gameObject.SetActive(solidOn);

            if (_skinImage != null && _skinImage.gameObject.activeSelf != showSkin)
                _skinImage.gameObject.SetActive(showSkin);
        }

        private void LoadSkinTexture()
        {
            _skinLoadAttempted = true;

            try
            {
                string skinPath = Plugin.Instance.SkinFilePath;
                if (!File.Exists(skinPath))
                    return;

                Texture2D texture = CustomApp.LoadTexture(skinPath);
                if (texture == null)
                    return;

                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;

                _skinTexture = texture;
                if (_skinImage != null)
                {
                    _skinImage.texture = _skinTexture;
                    _skinImage.color = Color.white;
                }

                Plugin.Instance.LogSource.LogInfo("Loaded backdrop skin: " + skinPath);
            }
            catch (Exception ex)
            {
                Plugin.Instance.LogSource.LogWarning("Could not load the backdrop skin: " + ex.Message);
                _skinTexture = null;
            }
        }

        private void BuildMenu(Transform parent)
        {
            _menuRoot = new GameObject("RomMenu", typeof(RectTransform));
            _menuRoot.layer = Layers.Phone;
            _menuRoot.transform.SetParent(parent, false);

            RectTransform menuRect = _menuRoot.GetComponent<RectTransform>();
            menuRect.anchorMin = Vector2.zero;
            menuRect.anchorMax = Vector2.one;
            menuRect.offsetMin = Vector2.zero;
            menuRect.offsetMax = Vector2.zero;

            _menuRows = new MenuRow[MenuVisibleRows];
            for (int i = 0; i < MenuVisibleRows; i++)
            {
                GameObject rowObject = new GameObject("RomRow" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                rowObject.layer = Layers.Phone;
                rowObject.transform.SetParent(_menuRoot.transform, false);

                RectTransform rowRect = rowObject.GetComponent<RectTransform>();
                rowRect.anchorMin = new Vector2(0.5f, 0.5f);
                rowRect.anchorMax = new Vector2(0.5f, 0.5f);
                rowRect.anchoredPosition = new Vector2(0f, MenuFirstRowY - i * MenuRowSpacing);
                rowRect.sizeDelta = new Vector2(MenuRowWidth, MenuRowHeight);

                Image rowBackground = rowObject.GetComponent<Image>();
                rowBackground.color = MenuNormalColor;
                rowBackground.raycastTarget = false;

                GameObject iconObject = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                iconObject.layer = Layers.Phone;
                iconObject.transform.SetParent(rowObject.transform, false);
                RectTransform iconRect = iconObject.GetComponent<RectTransform>();
                iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = new Vector2(-MenuRowWidth * 0.5f + MenuIconPadding + MenuIconSize * 0.5f, 0f);
                iconRect.sizeDelta = new Vector2(MenuIconSize, MenuIconSize);
                RawImage iconImage = iconObject.GetComponent<RawImage>();
                iconImage.raycastTarget = false;

                float labelLeft = -MenuRowWidth * 0.5f + MenuIconPadding * 2f + MenuIconSize;
                float labelWidth = MenuRowWidth * 0.5f - MenuIconPadding - labelLeft;
                GameObject labelObject = CreateText("Label", rowObject.transform, new Vector2(labelLeft + labelWidth * 0.5f, 0f), new Vector2(labelWidth, MenuRowHeight - 10f), 40, FontStyle.Bold);
                Text label = labelObject.GetComponent<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 22;
                label.resizeTextMaxSize = 40;

                MenuRow row = new MenuRow();
                row.Root = rowObject;
                row.Background = rowBackground;
                row.Icon = iconImage;
                row.Label = label;
                _menuRows[i] = row;
            }

            _menuRoot.SetActive(false);
        }

        private void UpdateScreenPresentation()
        {
            if (_screenRect == null)
                return;

            GbaScreenSizeMode configuredMode = Plugin.ScreenSizeMode != null
                ? Plugin.ScreenSizeMode.Value
                : GbaScreenSizeMode.Zoomed;
            bool zoomed = configuredMode == GbaScreenSizeMode.Zoomed;
            string normalizedMode = zoomed ? "Zoomed" : "Default";

            RectTransform parentRect = _screenRect.parent as RectTransform;
            float parentWidth = parentRect != null ? parentRect.rect.width : 0f;
            bool modeChanged = !string.Equals(_lastAppliedScreenSizeMode, normalizedMode, StringComparison.Ordinal);
            bool canvasWidthChanged = Mathf.Abs(parentWidth - _lastScreenParentWidth) > 0.5f;

            if (modeChanged || canvasWidthChanged)
            {
                Canvas.ForceUpdateCanvases();
                parentWidth = parentRect != null ? parentRect.rect.width : 0f;

                // Keep the native aspect ratio (GBA 3:2, GB/GBC 10:9)
                float nativeAspectHeightPerWidth = _displayVideoHeight / (float)Mathf.Max(1, _displayVideoWidth);
                float displayWidth = DefaultScreenDisplayWidth;
                float displayHeight = displayWidth * nativeAspectHeightPerWidth;

                if (zoomed)
                {
                    float availableWidth = parentWidth > 0f
                        ? parentWidth - (ZoomedScreenSideMargin * 2f)
                        : ZoomedScreenMaximumWidth;

                    if (availableWidth <= 0f)
                        availableWidth = ZoomedScreenMaximumWidth;

                    displayWidth = Mathf.Min(ZoomedScreenMaximumWidth, availableWidth);
                    displayHeight = displayWidth * nativeAspectHeightPerWidth;
                }

                _screenRect.anchoredPosition = new Vector2(0f, ScreenDisplayY);
                _screenRect.sizeDelta = new Vector2(displayWidth, displayHeight);
                _lastAppliedScreenSizeMode = normalizedMode;
                _lastScreenParentWidth = parentWidth;
            }

            UpdateScreenSamplingMode();
        }

        private void UpdateScreenSamplingMode()
        {
            if (_screenTexture == null || _screenRect == null)
                return;

            Canvas canvas = _screenImage != null ? _screenImage.canvas : null;
            float canvasScale = canvas != null && canvas.rootCanvas != null
                ? canvas.rootCanvas.scaleFactor
                : 1f;
            float displayPixelWidth = _screenRect.rect.width * Mathf.Abs(_screenRect.lossyScale.x) * canvasScale;

            // Bilinear when downscaling, point when at native size or larger
            FilterMode desiredMode = displayPixelWidth < _displayVideoWidth
                ? FilterMode.Bilinear
                : FilterMode.Point;

            if (_screenTexture.filterMode != desiredMode)
                _screenTexture.filterMode = desiredMode;
        }

        private GameObject CreateText(string objectName, Transform parent, Vector2 position, Vector2 size, int fontSize, FontStyle style)
        {
            GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.layer = Layers.Phone;
            textObject.transform.SetParent(parent, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Text text = textObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return textObject;
        }

        private string ResolveRomFolder()
        {
            string folder = Plugin.RomFolder.Value;
            if (string.IsNullOrWhiteSpace(folder))
                folder = "ROMs";

            if (!Path.IsPathRooted(folder))
                folder = Path.Combine(Plugin.Instance.ModFolderPath, folder);

            return Path.GetFullPath(folder);
        }

        private void RefreshRomList()
        {
            string previousPath = null;
            if (_menuSelected >= 0 && _menuSelected < _romEntries.Count)
                previousPath = _romEntries[_menuSelected].FilePath;

            ClearIconCache();
            _romEntries.Clear();
            _romFolder = ResolveRomFolder();

            try
            {
                if (Directory.Exists(_romFolder))
                {
                    string[] files = Directory.GetFiles(_romFolder);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < files.Length; i++)
                    {
                        string extension = Path.GetExtension(files[i]);
                        bool isRom = false;
                        for (int e = 0; e < RomExtensions.Length; e++)
                        {
                            if (string.Equals(extension, RomExtensions[e], StringComparison.OrdinalIgnoreCase))
                            {
                                isRom = true;
                                break;
                            }
                        }

                        if (!isRom)
                            continue;

                        RomEntry entry = new RomEntry();
                        entry.FilePath = files[i];
                        entry.Name = Path.GetFileNameWithoutExtension(files[i]);
                        entry.IconPath = Path.ChangeExtension(files[i], ".png");
                        _romEntries.Add(entry);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Instance.LogSource.LogWarning("Could not scan the ROM folder: " + ex.Message);
            }

            _menuSelected = 0;
            if (previousPath != null)
            {
                for (int i = 0; i < _romEntries.Count; i++)
                {
                    if (string.Equals(_romEntries[i].FilePath, previousPath, StringComparison.OrdinalIgnoreCase))
                    {
                        _menuSelected = i;
                        break;
                    }
                }
            }

            EnsureSelectionVisible();
        }

        private Texture2D GetRomIcon(RomEntry entry)
        {
            Texture2D texture;
            if (!_iconCache.TryGetValue(entry.FilePath, out texture))
            {
                texture = null;
                if (File.Exists(entry.IconPath))
                {
                    try
                    {
                        texture = CustomApp.LoadTexture(entry.IconPath);
                    }
                    catch (Exception ex)
                    {
                        Plugin.Instance.LogSource.LogWarning("Could not load ROM icon " + entry.IconPath + ": " + ex.Message);
                        texture = null;
                    }
                }

                _iconCache[entry.FilePath] = texture;
            }

            // Falls back to the app icon
            return texture != null ? texture : Plugin.Instance.GetAppIcon();
        }

        private void ClearIconCache()
        {
            foreach (KeyValuePair<string, Texture2D> pair in _iconCache)
            {
                if (pair.Value != null)
                    UnityEngine.Object.Destroy(pair.Value);
            }
            _iconCache.Clear();
        }

        private void EnterMenu(string message)
        {
            if (_libretro != null)
                _libretro.SetInputMask(0);

            // Shutdown saves the battery file and unloads the core
            ShutdownCore();

            _menuActive = true;
            _menuMessage = message;
            _menuPrevMask = uint.MaxValue;
            _menuHeldDir = 0;
            _frameAccumulator = 0f;

            RefreshRomList();
            ShowMenuViews();
            UpdateMenuRows();
            UpdateModeLabel();
        }

        private void ShowMenuViews()
        {
            _menuActive = true;
            if (_menuRoot != null)
                _menuRoot.SetActive(true);
            if (_screenRect != null)
                _screenRect.gameObject.SetActive(false);
            UpdateBackdrop();
        }

        private void ShowGameViews()
        {
            _menuActive = false;
            if (_menuRoot != null)
                _menuRoot.SetActive(false);
            if (_screenRect != null)
                _screenRect.gameObject.SetActive(true);
            UpdateBackdrop();
        }

        private void EnsureSelectionVisible()
        {
            int count = _romEntries.Count;
            if (count == 0)
            {
                _menuSelected = 0;
                _menuScroll = 0;
                return;
            }

            _menuSelected = Mathf.Clamp(_menuSelected, 0, count - 1);

            if (_menuSelected < _menuScroll)
                _menuScroll = _menuSelected;
            else if (_menuSelected >= _menuScroll + MenuVisibleRows)
                _menuScroll = _menuSelected - MenuVisibleRows + 1;

            int maxScroll = Mathf.Max(0, count - MenuVisibleRows);
            _menuScroll = Mathf.Clamp(_menuScroll, 0, maxScroll);
        }

        private void MoveSelection(int delta, bool wrap)
        {
            int count = _romEntries.Count;
            if (count == 0)
                return;

            int next = _menuSelected + delta;
            if (wrap)
            {
                next %= count;
                if (next < 0)
                    next += count;
            }
            else
            {
                next = Mathf.Clamp(next, 0, count - 1);
            }

            if (next == _menuSelected)
                return;

            _menuSelected = next;
            EnsureSelectionVisible();
            UpdateMenuRows();
        }

        private void UpdateMenuRows()
        {
            if (_menuRows == null)
                return;

            for (int i = 0; i < _menuRows.Length; i++)
            {
                MenuRow row = _menuRows[i];
                int index = _menuScroll + i;

                if (index >= _romEntries.Count)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                RomEntry entry = _romEntries[index];
                row.Root.SetActive(true);
                row.Label.text = entry.Name;
                row.Icon.texture = GetRomIcon(entry);
                row.Background.color = index == _menuSelected ? MenuSelectedColor : MenuNormalColor;
            }

            string hint;
            if (_romEntries.Count == 0)
            {
                hint = "No ROMs (.gba, .gbc, .gb) found in:\n" + _romFolder +
                       "\nAdd ROMs there, with optional same-name .png icons, then press " + Plugin.HardResetKey.Value + " to rescan.";
            }
            else
            {
                hint = "Game " + (_menuSelected + 1) + " / " + _romEntries.Count +
                       "\nUp/Down: select | Left/Right: page | A or Start: play";
            }

            SetStatus(string.IsNullOrEmpty(_menuMessage) ? hint : _menuMessage + "\n" + hint);
        }

        private void UpdateMenu()
        {
            if (!IsInputActive)
            {
                _menuPrevMask = uint.MaxValue;
                _menuHeldDir = 0;
                return;
            }

            if (Input.GetKeyDown(Plugin.HardResetKey.Value))
            {
                _menuMessage = null;
                RefreshRomList();
                UpdateMenuRows();
                return;
            }

            uint mask = ReadGbaInput();

            // Wait for all buttons to be released before accepting input
            if (_menuPrevMask == uint.MaxValue && mask != 0)
                return;

            uint pressed = mask & ~_menuPrevMask;
            _menuPrevMask = mask;

            // Libretro bits: Start 3, Up 4, Down 5, Left 6, Right 7, A 8
            int heldDir = 0;
            if ((mask & (1u << 5)) != 0)
                heldDir = 1;
            else if ((mask & (1u << 4)) != 0)
                heldDir = -1;

            if (heldDir != 0)
            {
                if (heldDir != _menuHeldDir)
                {
                    _menuHeldDir = heldDir;
                    MoveSelection(heldDir, true);
                    _menuRepeatAt = Time.unscaledTime + MenuRepeatDelay;
                }
                else if (Time.unscaledTime >= _menuRepeatAt)
                {
                    MoveSelection(heldDir, true);
                    _menuRepeatAt = Time.unscaledTime + MenuRepeatInterval;
                }
            }
            else
            {
                _menuHeldDir = 0;
            }

            if ((pressed & (1u << 6)) != 0)
                MoveSelection(-MenuVisibleRows, false);
            if ((pressed & (1u << 7)) != 0)
                MoveSelection(MenuVisibleRows, false);

            if ((pressed & ((1u << 8) | (1u << 3))) != 0)
                LaunchSelectedRom();
        }

        private void LaunchSelectedRom()
        {
            if (_menuSelected < 0 || _menuSelected >= _romEntries.Count)
                return;

            _menuMessage = null;
            RomEntry entry = _romEntries[_menuSelected];

            if (TryStartEmulator(entry.FilePath))
            {
                ShowGameViews();
                _frameAccumulator = 0f;
                _saveAccumulator = 0f;
                UpdateScreenPresentation();
                UpdateModeLabel();
                FlushCurrentPlayerInput();
            }
        }

        private bool FailStart(string message)
        {
            ShutdownCore();
            _menuMessage = message;
            UpdateMenuRows();
            return false;
        }

        private static string ResolveCorePath(int deckIndex)
        {
            string corePath = deckIndex == 0 ? Plugin.LibretroCorePath.Value : Plugin.LibretroCorePath2.Value;
            if (string.IsNullOrWhiteSpace(corePath))
                corePath = deckIndex == 0 ? "mGBA_libretro.dll" : "mGBA_libretro_2.dll";

            if (!Path.IsPathRooted(corePath))
                corePath = Path.Combine(Plugin.Instance.ModFolderPath, corePath);

            return Path.GetFullPath(corePath);
        }

        private bool TryStartEmulator(string romPath)
        {
            string corePath = ResolveCorePath(_index);

            // Each deck needs its own DLL copy, one DLL image shares static data
            if (_index != 0 && !File.Exists(corePath))
            {
                try
                {
                    string firstCorePath = ResolveCorePath(0);
                    if (File.Exists(firstCorePath) && !string.Equals(firstCorePath, corePath, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(firstCorePath, corePath, false);
                        Plugin.Instance.LogSource.LogInfo("Created the second core copy: " + corePath);
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Instance.LogSource.LogWarning("Could not create the second core copy: " + ex.Message);
                }
            }

            if (!File.Exists(corePath))
                return FailStart("mGBA Libretro core not found:\n" + corePath + "\nPlace a 64-bit mGBA_libretro.dll beside BRCGBAEmu.dll or change Emulator / LibretroCorePath." +
                                 (_index != 0 ? "\nGBA 2 needs its own copy of the DLL (Second Screen / LibretroCorePath2)." : string.Empty));

            if (_index != 0 && string.Equals(corePath, ResolveCorePath(0), StringComparison.OrdinalIgnoreCase))
                Plugin.Instance.LogSource.LogWarning("GBA 1 and GBA 2 point to the same core DLL. They share one DLL image and can interfere with each other; use a separate copy for LibretroCorePath2.");

            if (string.IsNullOrEmpty(romPath) || !File.Exists(romPath))
                return FailStart("ROM not found:\n" + romPath + "\nPress " + Plugin.HardResetKey.Value + " to rescan the ROM folder.");

            string biosFolder = Path.Combine(Plugin.Instance.ModFolderPath, "BIOS");
            string saveFolder = Path.Combine(Plugin.Instance.ModFolderPath, "Saves");
            Directory.CreateDirectory(biosFolder);
            Directory.CreateDirectory(saveFolder);

            // Save name is <Rom>_1.sav / <Rom>_2.sav with two screens, <Rom>.sav otherwise
            string romName = Path.GetFileNameWithoutExtension(romPath);
            bool dualSaves = Plugin.EnableSecondScreen.Value;
            string savePath = Path.Combine(saveFolder, romName + (dualSaves ? "_" + (_index + 1) : string.Empty) + ".sav");

            // GBA 1 migrates an existing <Rom>.sav to its _1 save
            if (dualSaves && _index == 0 && !File.Exists(savePath))
            {
                try
                {
                    string legacySavePath = Path.Combine(saveFolder, romName + ".sav");
                    if (File.Exists(legacySavePath))
                        File.Copy(legacySavePath, savePath, false);
                }
                catch (Exception ex)
                {
                    Plugin.Instance.LogSource.LogWarning("Could not migrate the existing save file: " + ex.Message);
                }
            }

            try
            {
                _libretro = new LibretroBridge(Plugin.Instance.LogSource, _audioQueue);
                _libretro.Initialize(corePath, romPath, savePath, biosFolder, saveFolder);
                _audioSampleRate = Mathf.Clamp(_libretro.SampleRate, 8000, 192000);
                CreateAudioOutput();
                UpdateScreen();
                _coreReady = true;
                SetStatus("Loaded ROM: " + Path.GetFileName(romPath));
                Plugin.Instance.LogSource.LogInfo("Loaded GBA ROM (deck " + (_index + 1) + ") through mGBA Libretro: " + romPath);
                return true;
            }
            catch (DllNotFoundException ex)
            {
                return FailStart("A dependency of the Libretro core could not be loaded:\n" + ex.Message + "\nKeep the core's required DLL dependencies beside the core DLL.");
            }
            catch (EntryPointNotFoundException ex)
            {
                return FailStart("This DLL does not expose the expected Libretro API:\n" + ex.Message + "\nUse an mGBA Libretro core, not the standalone mGBA application.");
            }
            catch (BadImageFormatException)
            {
                return FailStart("The Libretro core has the wrong architecture. BRC and this plugin require a 64-bit core DLL.");
            }
            catch (Exception ex)
            {
                Plugin.Instance.LogSource.LogError(ex);
                return FailStart("Emulator startup error:\n" + ex.Message);
            }
        }

        private void ApplyAudioVolume()
        {
            if (_audioSource == null)
                return;

            // Lower volume with two screens to avoid clipping
            float volume = _host.SecondScreenActive
                ? Mathf.Clamp01(Plugin.SecondScreenDeckVolume.Value)
                : 1f;

            if (Mathf.Abs(_audioSource.volume - volume) > 0.001f)
                _audioSource.volume = volume;
        }

        private void CreateAudioOutput()
        {
            // Separate audio object per deck
            if (_audioObject == null)
            {
                _audioObject = new GameObject("BRCGBAEmu_Audio_Deck" + (_index + 1));
                _audioObject.transform.SetParent(_host.transform, false);
            }

            if (_audioSource == null)
                _audioSource = _audioObject.AddComponent<AudioSource>();

            _audioSource.playOnAwake = false;
            _audioSource.loop = true;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 1f;
            ApplyAudioVolume();

            // Looping silent clip keeps OnAudioFilterRead running
            if (_audioClip != null)
                UnityEngine.Object.Destroy(_audioClip);

            int outputRate = Mathf.Max(8000, UnityEngine.AudioSettings.outputSampleRate);
            const int silenceFrames = 1024;
            _audioClip = AudioClip.Create("BRCGBAEmu_Silence_Deck" + (_index + 1), silenceFrames, 1, outputRate, false);
            _audioClip.SetData(new float[silenceFrames], 0);
            _audioSource.clip = _audioClip;
            _audioSource.Stop();

            if (_audioFilter == null)
                _audioFilter = _audioObject.AddComponent<GbaAudioFilter>();

            if (_audioQueue != null)
            {
                _audioQueue.SetSourceSampleRate(_audioSampleRate);
                _audioQueue.Clear();
            }
            _audioFilter.Configure(_audioQueue);

            Plugin.Instance.LogSource.LogInfo(
                "Audio output configured (deck " + (_index + 1) + "). Core rate: " + _audioSampleRate +
                " Hz, Unity output rate: " + outputRate + " Hz.");
        }

        private void TryStartAudioPlayback()
        {
            if (!_host.AppOpen || _audioSource == null || _audioClip == null ||
                _audioQueue == null || _audioSource.isPlaying)
                return;

            _audioSource.Play();
        }

        private void UpdateScreen()
        {
            if (_libretro == null || _videoPixels == null)
                return;

            int frameWidth;
            int frameHeight;
            if (!_libretro.CopyVideo(ref _videoPixels, out frameWidth, out frameHeight))
                return;

            if (frameWidth <= 0 || frameHeight <= 0)
                return;

            // Recreate the texture when the core geometry changes (GB/GBC is 160x144)
            if (_screenTexture == null ||
                _screenTexture.width != frameWidth ||
                _screenTexture.height != frameHeight)
            {
                if (_screenTexture != null)
                    UnityEngine.Object.Destroy(_screenTexture);

                _screenTexture = new Texture2D(frameWidth, frameHeight, TextureFormat.RGBA32, false, false);
                _screenTexture.wrapMode = TextureWrapMode.Clamp;
                if (_screenImage != null)
                    _screenImage.texture = _screenTexture;

                _displayVideoWidth = frameWidth;
                _displayVideoHeight = frameHeight;
                _lastAppliedScreenSizeMode = null;
                _lastScreenParentWidth = -1f;
            }

            _screenTexture.LoadRawTextureData(_videoPixels);
            _screenTexture.Apply(false, false);
            UpdateScreenPresentation();
        }

        internal static void FlushCurrentPlayerInput()
        {
            Player player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player != null)
                player.FlushInput();
        }

        private uint ReadGbaInput()
        {
            uint keys = 0;
            GameInput brcInput = GetBrcGameInput();
            bool useUnityControllerFallback = brcInput == null;

            float horizontal = GetBrcAxis(brcInput, ActionMoveX);
            float vertical = GetBrcAxis(brcInput, ActionMoveY);

            if (Mathf.Abs(horizontal) < 0.1f)
                horizontal = Input.GetAxisRaw("Horizontal");
            if (Mathf.Abs(vertical) < 0.1f)
                vertical = Input.GetAxisRaw("Vertical");

            bool left;
            bool right;
            bool down;
            bool up;

            bool leftPressed = Input.GetKey(Plugin.LeftKey.Value) || GetBrcButton(brcInput, ActionPhoneMoveLeft);
            bool rightPressed = Input.GetKey(Plugin.RightKey.Value) || GetBrcButton(brcInput, ActionPhoneMoveRight);
            bool upPressed = Input.GetKey(Plugin.UpKey.Value) || GetBrcButton(brcInput, ActionPhoneMoveUp);
            bool downPressed = Input.GetKey(Plugin.DownKey.Value) || GetBrcButton(brcInput, ActionPhoneMoveDown);

            ResolveDirection(leftPressed, rightPressed, horizontal, out left, out right);
            ResolveDirection(downPressed, upPressed, vertical, out down, out up);

            // Libretro IDs: B 0, Y 1, Select 2, Start 3, Up 4, Down 5, Left 6, Right 7, A 8, X 9, L 10, R 11
            if (up) keys |= 1u << 4;
            if (down) keys |= 1u << 5;
            if (left) keys |= 1u << 6;
            if (right) keys |= 1u << 7;

            // Trick 1 = A, Trick 2 = B
            if (Input.GetKey(Plugin.AKey.Value) || GetBrcButton(brcInput, ActionTrick1) || (useUnityControllerFallback && Input.GetKey(KeyCode.JoystickButton0)))
                keys |= 1u << 8;
            if (Input.GetKey(Plugin.BKey.Value) || GetBrcButton(brcInput, ActionTrick2) || (useUnityControllerFallback && Input.GetKey(KeyCode.JoystickButton1)))
                keys |= 1u << 0;

            // Boost = Start, Slide = Select
            if (Input.GetKey(Plugin.StartKey.Value) || GetBrcButton(brcInput, ActionBoost) || (useUnityControllerFallback && Input.GetKey(KeyCode.JoystickButton7)))
                keys |= 1u << 3;
            if (Input.GetKey(Plugin.SelectKey.Value) || GetBrcButton(brcInput, ActionSlide) || (useUnityControllerFallback && Input.GetKey(KeyCode.JoystickButton6)))
                keys |= 1u << 2;

            // Switch Style = L, Spray = R
            if (Input.GetKey(Plugin.LKey.Value) || GetBrcButton(brcInput, ActionSwitchStyle) || (useUnityControllerFallback && Input.GetKey(KeyCode.JoystickButton4)))
                keys |= 1u << 10;
            if (Input.GetKey(Plugin.RKey.Value) || GetBrcButton(brcInput, ActionSpray) || (useUnityControllerFallback && Input.GetKey(KeyCode.JoystickButton5)))
                keys |= 1u << 11;

            return keys;
        }

        private GameInput GetBrcGameInput()
        {
            Player player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player == null)
            {
                _cachedInputPlayer = null;
                _cachedGameInput = null;
                return null;
            }

            if (_cachedInputPlayer == player && _cachedGameInput != null)
                return _cachedGameInput;

            _cachedInputPlayer = player;
            _cachedGameInput = FindGameInputInObject(player);

            if (_cachedGameInput == null)
            {
                Component[] components = player.GetComponentsInChildren<Component>(true);
                for (int i = 0; i < components.Length; i++)
                {
                    if (components[i] == null)
                        continue;

                    _cachedGameInput = FindGameInputInObject(components[i]);
                    if (_cachedGameInput != null)
                        break;
                }
            }

            return _cachedGameInput;
        }

        private static GameInput FindGameInputInObject(object instance)
        {
            if (instance == null)
                return null;

            Type type = instance.GetType();
            while (type != null)
            {
                FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (fields[i].FieldType != typeof(GameInput))
                        continue;

                    try
                    {
                        return fields[i].GetValue(instance) as GameInput;
                    }
                    catch
                    {
                    }
                }

                type = type.BaseType;
            }

            return null;
        }

        private static bool GetBrcButton(GameInput gameInput, int actionId)
        {
            if (gameInput == null)
                return false;

            try
            {
                return gameInput.GetButtonHeld(actionId, 0);
            }
            catch
            {
                return false;
            }
        }

        private static float GetBrcAxis(GameInput gameInput, int actionId)
        {
            if (gameInput == null)
                return 0f;

            try
            {
                return gameInput.GetAxis(actionId, 0);
            }
            catch
            {
                return 0f;
            }
        }

        private static void ResolveDirection(bool negativeKey, bool positiveKey, float axis, out bool negative, out bool positive)
        {
            if (negativeKey && positiveKey)
            {
                negative = false;
                positive = false;
                return;
            }

            if (negativeKey)
            {
                negative = true;
                positive = false;
                return;
            }

            if (positiveKey)
            {
                negative = false;
                positive = true;
                return;
            }

            negative = axis < -0.5f;
            positive = axis > 0.5f;
        }

        private void UpdateModeLabel()
        {
            if (_modeText == null)
                return;

            bool dual = _host.SecondScreenActive;
            string deckName = dual ? "GBA " + (_index + 1) : "GBA";
            bool active = IsInputActive;
            bool brc = _host.IsBrcInputTarget;

            string mode;
            if (active)
                mode = deckName + " INPUT ACTIVE";
            else if (brc)
                mode = "BRC GAMEPLAY INPUT ACTIVE";
            else
                mode = deckName + " IDLE (input on GBA " + (_host.InputTarget + 1) + ")";

            string resetLabel = _menuActive ? "Rescan" : "Reset to menu";
            _modeText.text = mode + "\nToggle: " + Plugin.InputModeToggleKey.Value + " | " + resetLabel + ": " + Plugin.HardResetKey.Value;

            Color color = (!active && !brc) ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
            if (_modeText.color != color)
                _modeText.color = color;
        }

        private void SetStatus(string message)
        {
            _lastStatus = message;
            if (_statusText != null)
                _statusText.text = message;
        }

        private void StopAudio()
        {
            if (_audioSource != null)
                _audioSource.Stop();
            if (_audioQueue != null)
                _audioQueue.Clear();
        }

        private void ShutdownCore()
        {
            if (_libretro != null)
            {
                try
                {
                    _libretro.Dispose();
                }
                catch (Exception ex)
                {
                    if (Plugin.Instance != null)
                        Plugin.Instance.LogSource.LogWarning("Error shutting down the GBA Libretro core: " + ex.Message);
                }

                _libretro = null;
            }

            _coreReady = false;
            _frameAccumulator = 0f;
            _saveAccumulator = 0f;

            if (_audioSource != null)
                _audioSource.Stop();
            if (_audioFilter != null)
                _audioFilter.Configure(null);
            if (_audioClip != null)
            {
                if (_audioSource != null)
                    _audioSource.clip = null;
                UnityEngine.Object.Destroy(_audioClip);
                _audioClip = null;
            }
            if (_audioQueue != null)
                _audioQueue.Clear();
        }
    }


    [HarmonyPatch(typeof(Player), "SetInputs")]
    internal static class PlayerSetInputsPatch
    {
        private static bool Prefix(Player __instance)
        {
            if (!BRCGBAApp.ShouldCaptureBrcInput)
                return true;

            __instance.FlushInput();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class PhoneBackInputPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            Type[] parameters = new Type[] { typeof(int), typeof(int) };
            string[] methodNames = new string[]
            {
                "GetButtonHeld",
                "GetButtonNew",
                "GetButtonUp",
                // Aliases exposed by some game builds
                "GetButtonDown",
                "GetButton"
            };

            for (int i = 0; i < methodNames.Length; i++)
            {
                MethodBase method = AccessTools.Method(typeof(GameInput), methodNames[i], parameters);
                if (method != null)
                    yield return method;
            }
        }

        private static bool Prefix(object[] __args, ref bool __result)
        {
            // Blocks only PhoneReturn (20), PhoneMoveLeft (57) stays usable as D-pad Left
            if (!BRCGBAApp.ShouldBlockPhoneBack || __args == null || __args.Length == 0)
                return true;

            int actionId;
            try
            {
                actionId = Convert.ToInt32(__args[0]);
            }
            catch
            {
                return true;
            }

            if (actionId != BRCGBAApp.ActionPhoneReturn)
                return true;

            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class PhoneCloseCurrentAppPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            // Covers every close/exit/hide method on Phone, including the hold-left shortcut path
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                                 BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo[] methods = typeof(Phone).GetMethods(flags);

            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method == null || method.DeclaringType != typeof(Phone))
                    continue;

                string methodName = method.Name;
                bool isCloseMethod = methodName.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isExitMethod = methodName.IndexOf("Exit", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isPhoneHideMethod = methodName.IndexOf("HidePhone", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isCloseMethod || isExitMethod || isPhoneHideMethod)
                    yield return method;
            }
        }

        private static bool Prefix()
        {
            return !BRCGBAApp.ShouldBlockPhoneBack;
        }
    }

    internal sealed class LibretroBridge : IDisposable
    {
        private const uint RetroApiVersion = 1;
        private const uint RetroDeviceJoypad = 1;
        private const uint RetroDeviceMask = 0xFF;
        private const uint RetroDeviceIdJoypadMask = 256;
        private const uint RetroEnvironmentGetCanDupe = 3;
        private const uint RetroEnvironmentGetSystemDirectory = 9;
        private const uint RetroEnvironmentSetPixelFormat = 10;
        private const uint RetroEnvironmentGetVariable = 15;
        private const uint RetroEnvironmentSetVariables = 16;
        private const uint RetroEnvironmentGetVariableUpdate = 17;
        private const uint RetroEnvironmentGetSaveDirectory = 31;
        private const uint RetroEnvironmentGetInputBitmasks = 51;
        private const uint RetroPixelFormat0Rgb1555 = 0;
        private const uint RetroPixelFormatXrgb8888 = 1;
        private const uint RetroPixelFormatRgb565 = 2;
        private const uint RetroPixelFormat0Rgb4444 = 3;
        private const uint RetroMemorySaveRam = 0;

        private readonly ManualLogSource _log;
        private readonly BRCGBAApp.AudioRingBuffer _audioQueue;
        private readonly Dictionary<string, IntPtr> _variableValues = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        private readonly List<IntPtr> _allocatedStrings = new List<IntPtr>();
        private byte[] _videoPixels = new byte[240 * 160 * 4];
        private int _videoWidth = 240;
        private int _videoHeight = 160;

        private IntPtr _libraryHandle = IntPtr.Zero;
        private IntPtr _systemDirectoryPointer = IntPtr.Zero;
        private IntPtr _saveDirectoryPointer = IntPtr.Zero;
        private IntPtr _romPointer = IntPtr.Zero;
        private IntPtr _saveDataPointer = IntPtr.Zero;
        private ulong _saveDataSize;
        private string _savePath;
        private string _callbackError;
        private uint _inputMask;
        private uint _pixelFormat = RetroPixelFormatXrgb8888;
        private bool _videoDirty;
        private bool _initialized;
        private bool _loadedGame;
        private short[] _audioScratch = new short[4096 * 2];

        private RetroApiVersionDelegate _retroApiVersion;
        private RetroSetEnvironmentDelegate _retroSetEnvironment;
        private RetroSetVideoRefreshDelegate _retroSetVideoRefresh;
        private RetroSetAudioSampleDelegate _retroSetAudioSample;
        private RetroSetAudioSampleBatchDelegate _retroSetAudioSampleBatch;
        private RetroSetInputPollDelegate _retroSetInputPoll;
        private RetroSetInputStateDelegate _retroSetInputState;
        private RetroInitDelegate _retroInit;
        private RetroDeinitDelegate _retroDeinit;
        private RetroLoadGameDelegate _retroLoadGame;
        private RetroUnloadGameDelegate _retroUnloadGame;
        private RetroRunDelegate _retroRun;
        private RetroResetDelegate _retroReset;
        private RetroGetSystemAvInfoDelegate _retroGetSystemAvInfo;
        private RetroGetMemoryDataDelegate _retroGetMemoryData;
        private RetroGetMemorySizeDelegate _retroGetMemorySize;

        private RetroEnvironmentCallback _environmentCallback;
        private RetroVideoRefreshCallback _videoCallback;
        private RetroAudioSampleCallback _audioSampleCallback;
        private RetroAudioSampleBatchCallback _audioBatchCallback;
        private RetroInputPollCallback _inputPollCallback;
        private RetroInputStateCallback _inputStateCallback;

        public int SampleRate { get; private set; } = 32768;
        public double FramesPerSecond { get; private set; } = 59.7275;

        public LibretroBridge(ManualLogSource log, BRCGBAApp.AudioRingBuffer audioQueue)
        {
            _log = log;
            _audioQueue = audioQueue;
        }

        public void Initialize(string corePath, string romPath, string savePath, string systemDirectory, string saveDirectory)
        {
            if (_libraryHandle != IntPtr.Zero)
                throw new InvalidOperationException("A Libretro core is already loaded in this bridge instance.");

            _savePath = savePath;
            Directory.CreateDirectory(systemDirectory);
            Directory.CreateDirectory(saveDirectory);

            _libraryHandle = LoadLibraryW(corePath);
            if (_libraryHandle == IntPtr.Zero)
                throw new DllNotFoundException("LoadLibrary failed for " + corePath + ". Win32 error: " + Marshal.GetLastWin32Error());

            try
            {
                LoadExports();

                uint apiVersion = _retroApiVersion();
                if (apiVersion != RetroApiVersion)
                    throw new InvalidOperationException("Unsupported Libretro API version " + apiVersion + ". Expected version " + RetroApiVersion + ".");

                _systemDirectoryPointer = AllocUtf8(systemDirectory);
                _saveDirectoryPointer = AllocUtf8(saveDirectory);

                PrepareVariables();
                PrepareCallbacks();

                _retroSetEnvironment(_environmentCallback);
                _retroSetVideoRefresh(_videoCallback);
                _retroSetAudioSample(_audioSampleCallback);
                _retroSetAudioSampleBatch(_audioBatchCallback);
                _retroSetInputPoll(_inputPollCallback);
                _retroSetInputState(_inputStateCallback);

                _retroInit();
                _initialized = true;
                ThrowCallbackErrorIfAny();

                LoadRom(romPath);
                ReadAvInfo();
                LoadBatterySave();

                _log.LogInfo("Initialized mGBA Libretro core. Audio sample rate: " + SampleRate + " Hz.");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void LoadExports()
        {
            _retroApiVersion = GetExport<RetroApiVersionDelegate>("retro_api_version");
            _retroSetEnvironment = GetExport<RetroSetEnvironmentDelegate>("retro_set_environment");
            _retroSetVideoRefresh = GetExport<RetroSetVideoRefreshDelegate>("retro_set_video_refresh");
            _retroSetAudioSample = GetExport<RetroSetAudioSampleDelegate>("retro_set_audio_sample");
            _retroSetAudioSampleBatch = GetExport<RetroSetAudioSampleBatchDelegate>("retro_set_audio_sample_batch");
            _retroSetInputPoll = GetExport<RetroSetInputPollDelegate>("retro_set_input_poll");
            _retroSetInputState = GetExport<RetroSetInputStateDelegate>("retro_set_input_state");
            _retroInit = GetExport<RetroInitDelegate>("retro_init");
            _retroDeinit = GetExport<RetroDeinitDelegate>("retro_deinit");
            _retroLoadGame = GetExport<RetroLoadGameDelegate>("retro_load_game");
            _retroUnloadGame = GetExport<RetroUnloadGameDelegate>("retro_unload_game");
            _retroRun = GetExport<RetroRunDelegate>("retro_run");
            _retroReset = GetExport<RetroResetDelegate>("retro_reset");
            _retroGetSystemAvInfo = GetExport<RetroGetSystemAvInfoDelegate>("retro_get_system_av_info");
            _retroGetMemoryData = GetExport<RetroGetMemoryDataDelegate>("retro_get_memory_data");
            _retroGetMemorySize = GetExport<RetroGetMemorySizeDelegate>("retro_get_memory_size");
        }

        private T GetExport<T>(string name) where T : class
        {
            IntPtr address = GetProcAddress(_libraryHandle, name);
            if (address == IntPtr.Zero)
                throw new EntryPointNotFoundException("The Libretro core is missing export " + name + ".");

            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        private void PrepareVariables()
        {
            AddVariable("mgba_use_bios", "OFF");
            AddVariable("mgba_skip_bios", "ON");
            AddVariable("mgba_frameskip", "0");
            AddVariable("mgba_idle_optimization", "Detect and Remove");
            AddVariable("mgba_audio_low_pass_filter", "disabled");
            AddVariable("mgba_audio_low_pass_range", "60");
            AddVariable("mgba_force_gbp", "OFF");
        }

        private void AddVariable(string key, string value)
        {
            _variableValues[key] = AllocUtf8(value);
        }

        private void PrepareCallbacks()
        {
            _environmentCallback = EnvironmentCallback;
            _videoCallback = VideoRefreshCallback;
            _audioSampleCallback = AudioSampleCallback;
            _audioBatchCallback = AudioBatchCallback;
            _inputPollCallback = InputPollCallback;
            _inputStateCallback = InputStateCallback;
        }

        private void LoadRom(string romPath)
        {
            byte[] romBytes = File.ReadAllBytes(romPath);
            if (romBytes.Length == 0)
                throw new InvalidDataException("The selected ROM is empty.");
            if (romBytes.Length > 64 * 1024 * 1024)
                throw new InvalidDataException("The selected file is larger than 64 MB and was not loaded as a GBA ROM.");

            _romPointer = Marshal.AllocHGlobal(romBytes.Length);
            Marshal.Copy(romBytes, 0, _romPointer, romBytes.Length);

            RetroGameInfo gameInfo = new RetroGameInfo
            {
                Path = IntPtr.Zero,
                Data = _romPointer,
                Size = new UIntPtr((uint)romBytes.Length),
                Meta = IntPtr.Zero
            };

            IntPtr gameInfoPointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RetroGameInfo)));
            try
            {
                Marshal.StructureToPtr(gameInfo, gameInfoPointer, false);
                if (!_retroLoadGame(gameInfoPointer))
                    throw new InvalidDataException("mGBA Libretro rejected the ROM. Check that this is a supported GBA ROM.");
            }
            finally
            {
                Marshal.FreeHGlobal(gameInfoPointer);
            }

            _loadedGame = true;
            ThrowCallbackErrorIfAny();
        }

        private void ReadAvInfo()
        {
            int size = Marshal.SizeOf(typeof(RetroSystemAvInfo));
            IntPtr infoPointer = Marshal.AllocHGlobal(size);
            try
            {
                _retroGetSystemAvInfo(infoPointer);
                RetroSystemAvInfo info = (RetroSystemAvInfo)Marshal.PtrToStructure(infoPointer, typeof(RetroSystemAvInfo));
                if (info.Timing.SampleRate >= 8000.0 && info.Timing.SampleRate <= 192000.0)
                    SampleRate = (int)Math.Round(info.Timing.SampleRate);
                if (info.Timing.Fps >= 1.0 && info.Timing.Fps <= 1000.0)
                    FramesPerSecond = info.Timing.Fps;
            }
            finally
            {
                Marshal.FreeHGlobal(infoPointer);
            }
        }

        private void LoadBatterySave()
        {
            _saveDataPointer = _retroGetMemoryData(RetroMemorySaveRam);
            _saveDataSize = _retroGetMemorySize(RetroMemorySaveRam).ToUInt64();

            if (_saveDataPointer == IntPtr.Zero || _saveDataSize == 0 || _saveDataSize > 4UL * 1024UL * 1024UL)
            {
                _log.LogWarning("The Libretro core did not expose a usable GBA save-memory buffer. Battery saves will be unavailable for this core build.");
                _saveDataPointer = IntPtr.Zero;
                _saveDataSize = 0;
                return;
            }

            if (!File.Exists(_savePath))
                return;

            byte[] existing = File.ReadAllBytes(_savePath);
            byte[] saveBuffer = new byte[(int)_saveDataSize];
            for (int i = 0; i < saveBuffer.Length; i++)
                saveBuffer[i] = 0xFF;

            Buffer.BlockCopy(existing, 0, saveBuffer, 0, Math.Min(existing.Length, saveBuffer.Length));
            Marshal.Copy(saveBuffer, 0, _saveDataPointer, saveBuffer.Length);
            _log.LogInfo("Loaded battery save data: " + _savePath);
        }

        public void SaveBattery()
        {
            if (!_loadedGame || _saveDataPointer == IntPtr.Zero || _saveDataSize == 0 || string.IsNullOrEmpty(_savePath))
                return;

            try
            {
                int length = (int)_saveDataSize;
                byte[] data = new byte[length];
                Marshal.Copy(_saveDataPointer, data, 0, length);

                string directory = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                string temporaryPath = _savePath + ".tmp";
                File.WriteAllBytes(temporaryPath, data);

                if (File.Exists(_savePath))
                {
                    try
                    {
                        File.Replace(temporaryPath, _savePath, null);
                    }
                    catch
                    {
                        File.Delete(_savePath);
                        File.Move(temporaryPath, _savePath);
                    }
                }
                else
                {
                    File.Move(temporaryPath, _savePath);
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning("Could not write the GBA battery save: " + ex.Message);
            }
        }

        public void SetInputMask(uint mask)
        {
            _inputMask = mask;
        }

        public void Reset()
        {
            if (!_loadedGame || _retroReset == null)
                return;

            _retroReset();
            ThrowCallbackErrorIfAny();
        }

        public void RunFrame()
        {
            if (!_loadedGame)
                return;

            _retroRun();
            ThrowCallbackErrorIfAny();
        }

        public bool CopyVideo(ref byte[] destination, out int width, out int height)
        {
            width = _videoWidth;
            height = _videoHeight;

            if (!_videoDirty || _videoPixels == null)
                return false;

            if (destination == null || destination.Length != _videoPixels.Length)
                destination = new byte[_videoPixels.Length];

            Buffer.BlockCopy(_videoPixels, 0, destination, 0, _videoPixels.Length);
            _videoDirty = false;
            return true;
        }

        private bool EnvironmentCallback(uint command, IntPtr data)
        {
            try
            {
                switch (command)
                {
                    case RetroEnvironmentGetCanDupe:
                        if (data != IntPtr.Zero)
                            Marshal.WriteByte(data, 0, 1);
                        return true;

                    case RetroEnvironmentGetSystemDirectory:
                        if (data == IntPtr.Zero)
                            return false;
                        Marshal.WriteIntPtr(data, _systemDirectoryPointer);
                        return true;

                    case RetroEnvironmentSetPixelFormat:
                        if (data == IntPtr.Zero)
                            return false;
                        uint requestedFormat = unchecked((uint)Marshal.ReadInt32(data));
                        if (requestedFormat != RetroPixelFormatXrgb8888 &&
                            requestedFormat != RetroPixelFormatRgb565 &&
                            requestedFormat != RetroPixelFormat0Rgb1555 &&
                            requestedFormat != RetroPixelFormat0Rgb4444)
                            return false;
                        _pixelFormat = requestedFormat;
                        return true;

                    case RetroEnvironmentGetVariable:
                        if (data == IntPtr.Zero)
                            return false;
                        IntPtr keyPointer = Marshal.ReadIntPtr(data);
                        string key = Marshal.PtrToStringAnsi(keyPointer);
                        IntPtr valuePointer;
                        if (key == null || !_variableValues.TryGetValue(key, out valuePointer))
                        {
                            Marshal.WriteIntPtr(data, IntPtr.Size, IntPtr.Zero);
                            return false;
                        }
                        Marshal.WriteIntPtr(data, IntPtr.Size, valuePointer);
                        return true;

                    case RetroEnvironmentSetVariables:
                        return true;

                    case RetroEnvironmentGetVariableUpdate:
                        if (data != IntPtr.Zero)
                            Marshal.WriteByte(data, 0, 0);
                        return true;

                    case RetroEnvironmentGetSaveDirectory:
                        if (data == IntPtr.Zero)
                            return false;
                        Marshal.WriteIntPtr(data, _saveDirectoryPointer);
                        return true;

                    case RetroEnvironmentGetInputBitmasks:
                        return true;

                    default:
                        return false;
                }
            }
            catch (Exception ex)
            {
                _callbackError = "Libretro environment callback failed: " + ex.Message;
                return false;
            }
        }

        private void VideoRefreshCallback(IntPtr data, uint width, uint height, UIntPtr pitchValue)
        {
            try
            {
                if (data == IntPtr.Zero)
                    return;

                // Size and pitch come from the core (GBA 240x160, GB/GBC 160x144)
                if (width == 0 || height == 0 || width > 4096u || height > 4096u)
                    return;

                int sourceWidth = (int)width;
                int sourceHeight = (int)height;
                ulong pitch = pitchValue.ToUInt64();
                int bytesPerPixel = _pixelFormat == RetroPixelFormatXrgb8888 ? 4 : 2;
                int sourceRowBytes = checked(sourceWidth * bytesPerPixel);
                if (pitch < (ulong)sourceRowBytes || pitch > int.MaxValue)
                    return;

                // IntPtr.Add takes a signed 32-bit offset
                ulong lastRowOffset = (ulong)(sourceHeight - 1) * pitch;
                if (lastRowOffset > (ulong)(int.MaxValue - sourceRowBytes))
                    return;

                int outputLength = checked(sourceWidth * sourceHeight * 4);
                byte[] framePixels = _videoPixels != null &&
                                     _videoWidth == sourceWidth &&
                                     _videoHeight == sourceHeight &&
                                     _videoPixels.Length == outputLength
                    ? _videoPixels
                    : new byte[outputLength];

                byte[] row = new byte[sourceRowBytes];

                for (int y = 0; y < sourceHeight; y++)
                {
                    IntPtr rowPointer = IntPtr.Add(data, checked((int)((ulong)y * pitch)));
                    Marshal.Copy(rowPointer, row, 0, sourceRowBytes);

                    // Unity texture data is bottom-up, so flip rows
                    int targetY = sourceHeight - 1 - y;
                    int targetRowOffset = targetY * sourceWidth * 4;

                    for (int x = 0; x < sourceWidth; x++)
                    {
                        int destination = targetRowOffset + x * 4;
                        if (_pixelFormat == RetroPixelFormatXrgb8888)
                        {
                            int source = x * 4;
                            framePixels[destination] = row[source + 2];
                            framePixels[destination + 1] = row[source + 1];
                            framePixels[destination + 2] = row[source];
                            framePixels[destination + 3] = 255;
                        }
                        else
                        {
                            int source = x * 2;
                            ushort pixel = (ushort)(row[source] | (row[source + 1] << 8));
                            byte red;
                            byte green;
                            byte blue;

                            if (_pixelFormat == RetroPixelFormatRgb565)
                            {
                                red = (byte)(((pixel >> 11) & 0x1F) * 255 / 31);
                                green = (byte)(((pixel >> 5) & 0x3F) * 255 / 63);
                                blue = (byte)((pixel & 0x1F) * 255 / 31);
                            }
                            else if (_pixelFormat == RetroPixelFormat0Rgb4444)
                            {
                                red = (byte)(((pixel >> 8) & 0x0F) * 17);
                                green = (byte)(((pixel >> 4) & 0x0F) * 17);
                                blue = (byte)((pixel & 0x0F) * 17);
                            }
                            else
                            {
                                red = (byte)(((pixel >> 10) & 0x1F) * 255 / 31);
                                green = (byte)(((pixel >> 5) & 0x1F) * 255 / 31);
                                blue = (byte)((pixel & 0x1F) * 255 / 31);
                            }

                            framePixels[destination] = red;
                            framePixels[destination + 1] = green;
                            framePixels[destination + 2] = blue;
                            framePixels[destination + 3] = 255;
                        }
                    }
                }

                _videoPixels = framePixels;
                _videoWidth = sourceWidth;
                _videoHeight = sourceHeight;
                _videoDirty = true;
            }
            catch (Exception ex)
            {
                _callbackError = "Libretro video callback failed: " + ex.Message;
            }
        }

        private void AudioSampleCallback(short left, short right)
        {
            if (_audioQueue == null)
                return;

            if (_audioScratch.Length < 2)
                _audioScratch = new short[2];
            _audioScratch[0] = left;
            _audioScratch[1] = right;
            _audioQueue.Write(_audioScratch, 2);
        }

        private UIntPtr AudioBatchCallback(IntPtr data, UIntPtr frameCountValue)
        {
            try
            {
                if (data == IntPtr.Zero || _audioQueue == null)
                    return frameCountValue;

                ulong frames = frameCountValue.ToUInt64();
                if (frames == 0)
                    return UIntPtr.Zero;
                if (frames > 32768)
                    frames = 32768;

                int sampleCount = checked((int)(frames * 2));
                if (_audioScratch.Length < sampleCount)
                    _audioScratch = new short[sampleCount];

                Marshal.Copy(data, _audioScratch, 0, sampleCount);
                _audioQueue.Write(_audioScratch, sampleCount);
                return new UIntPtr((uint)frames);
            }
            catch (Exception ex)
            {
                _callbackError = "Libretro audio callback failed: " + ex.Message;
                return UIntPtr.Zero;
            }
        }

        private void InputPollCallback()
        {
        }

        private short InputStateCallback(uint port, uint device, uint index, uint id)
        {
            if (port != 0 || index != 0 || (device & RetroDeviceMask) != RetroDeviceJoypad)
                return 0;

            if (id == RetroDeviceIdJoypadMask)
                return unchecked((short)_inputMask);

            if (id < 16)
                return (_inputMask & (1u << (int)id)) != 0 ? (short)1 : (short)0;

            return 0;
        }

        private void ThrowCallbackErrorIfAny()
        {
            if (string.IsNullOrEmpty(_callbackError))
                return;

            string message = _callbackError;
            _callbackError = null;
            throw new InvalidOperationException(message);
        }

        public void Dispose()
        {
            try
            {
                SaveBattery();
            }
            catch
            {
            }

            if (_loadedGame && _retroUnloadGame != null)
            {
                try
                {
                    _retroUnloadGame();
                }
                catch (Exception ex)
                {
                    _log.LogWarning("Libretro unload_game failed: " + ex.Message);
                }
            }
            _loadedGame = false;
            _saveDataPointer = IntPtr.Zero;
            _saveDataSize = 0;

            if (_initialized && _retroDeinit != null)
            {
                try
                {
                    _retroDeinit();
                }
                catch (Exception ex)
                {
                    _log.LogWarning("Libretro deinit failed: " + ex.Message);
                }
            }
            _initialized = false;

            if (_romPointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_romPointer);
                _romPointer = IntPtr.Zero;
            }

            _systemDirectoryPointer = IntPtr.Zero;
            _saveDirectoryPointer = IntPtr.Zero;

            foreach (IntPtr pointer in _allocatedStrings)
            {
                if (pointer != IntPtr.Zero)
                    Marshal.FreeHGlobal(pointer);
            }
            _allocatedStrings.Clear();
            _variableValues.Clear();

            if (_libraryHandle != IntPtr.Zero)
            {
                FreeLibrary(_libraryHandle);
                _libraryHandle = IntPtr.Zero;
            }
        }

        private IntPtr AllocUtf8(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes((value ?? string.Empty) + "\0");
            IntPtr pointer = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            _allocatedStrings.Add(pointer);
            return pointer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroGameInfo
        {
            public IntPtr Path;
            public IntPtr Data;
            public UIntPtr Size;
            public IntPtr Meta;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroGameGeometry
        {
            public uint BaseWidth;
            public uint BaseHeight;
            public uint MaxWidth;
            public uint MaxHeight;
            public float AspectRatio;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroSystemTiming
        {
            public double Fps;
            public double SampleRate;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroSystemAvInfo
        {
            public RetroGameGeometry Geometry;
            public RetroSystemTiming Timing;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint RetroApiVersionDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroSetEnvironmentDelegate(RetroEnvironmentCallback callback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroSetVideoRefreshDelegate(RetroVideoRefreshCallback callback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroSetAudioSampleDelegate(RetroAudioSampleCallback callback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroSetAudioSampleBatchDelegate(RetroAudioSampleBatchCallback callback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroSetInputPollDelegate(RetroInputPollCallback callback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroSetInputStateDelegate(RetroInputStateCallback callback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroInitDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroDeinitDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool RetroLoadGameDelegate(IntPtr gameInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroUnloadGameDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroRunDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroResetDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroGetSystemAvInfoDelegate(IntPtr info);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr RetroGetMemoryDataDelegate(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate UIntPtr RetroGetMemorySizeDelegate(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool RetroEnvironmentCallback(uint command, IntPtr data);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroVideoRefreshCallback(IntPtr data, uint width, uint height, UIntPtr pitch);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroAudioSampleCallback(short left, short right);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate UIntPtr RetroAudioSampleBatchCallback(IntPtr data, UIntPtr frames);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RetroInputPollCallback();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate short RetroInputStateCallback(uint port, uint device, uint index, uint id);

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string fileName);

        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procName);

        [DllImport("kernel32.dll", EntryPoint = "FreeLibrary", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);
    }
}