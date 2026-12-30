// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Video;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Timing;
using osu.Game.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.UI;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets;
using osu.Game.Screens.Menu;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

public partial class MainMenuBeatmaniaIidx : CompositeDrawable, IKeyBindingHandler<GlobalAction>, ISerialisableDrawable, IMainMenuThemeDrawable
{
    public bool UsesFixedAnchor { get; set; } = true;

    private const float design_width = 1920;
    private const float design_height = 1080;
    private const string global_dlbg_overlay_tag = "iidx-dlbg";

    private static readonly RectangleF edit_window_rect = new RectangleF(100, 198, 810, 684);
    private static readonly RectangleF edit_option_beatmap_rect = new RectangleF(152, 271, 708, 152);
    private static readonly RectangleF edit_option_skin_rect = new RectangleF(152, 443, 708, 152);
    private static readonly RectangleF edit_option_back_rect = new RectangleF(152, 787, 708, 52);
    private static readonly RectangleF footer_effect_settings_rect = new RectangleF(815, 981, 292, 40);
    private static readonly RectangleF arrow_left_rect = new RectangleF(150, 500, 215, 165);
    private static readonly RectangleF arrow_right_rect = new RectangleF(785, 465, 185, 150);
    private static readonly RectangleF mode_card_rect = new RectangleF(230, 165, 680, 810);

    private static readonly BlendingParameters afp_reverse_subtract_blend = new BlendingParameters
    {
        Source = BlendingType.SrcAlpha,
        Destination = BlendingType.One,
        SourceAlpha = BlendingType.Zero,
        DestinationAlpha = BlendingType.One,
        RGBEquation = BlendingEquation.ReverseSubtract,
        AlphaEquation = BlendingEquation.Add,
    };

    private static readonly BlendingParameters afp_multiply_blend = new BlendingParameters
    {
        Source = BlendingType.Zero,
        Destination = BlendingType.SrcColor,
        SourceAlpha = BlendingType.Zero,
        DestinationAlpha = BlendingType.One,
        RGBEquation = BlendingEquation.Add,
        AlphaEquation = BlendingEquation.Add,
    };

    [Resolved(canBeNull: true)]
    private IMainMenuThemeHost? themeHost { get; set; }

    [Resolved(canBeNull: true)]
    private IEzScreenTransitionOverlayHost? transitionOverlayHost { get; set; }

    [Resolved(canBeNull: true)]
    private ScratchAxisDeviceTracker? scratchTracker { get; set; }

    [Resolved(canBeNull: true)]
    private EzConfigStore? ezConfigStore { get; set; }

    [Resolved(canBeNull: true)]
    private Ez2ConfigManager? ezConfig { get; set; }

    [Resolved(canBeNull: true)]
    private GameHost? gameHost { get; set; }

    private ManiaTurntableBindingStore? turntableBindings;
    private IBindable<SoloSongSelectSource>? soloSongSelectSource;
    private IBindable<bool>? songSelectEnabledConfig;
    private Bindable<bool>? skipEmptyEdgeColumns;
    private Bindable<bool>? scratchAxisEnabled;
    private Bindable<bool>? scratchAxisInvert;
    private Bindable<string>? scratchAxisL;
    private Bindable<string>? scratchAxisR;
    private readonly List<(ScratchAxisBinding Binding, ScratchAxisStepDetector Detector)> scratchAxisDetectors = new List<(ScratchAxisBinding, ScratchAxisStepDetector)>();
    private double scratchWheelAccumulator;

    private readonly IScriptedSkin skin;
    private readonly Dictionary<string, NativeMenuClip> clips = new Dictionary<string, NativeMenuClip>(StringComparer.OrdinalIgnoreCase);
    private NativeMenuPlayer[] ambientPlayers = Array.Empty<NativeMenuPlayer>();
    private NativeMenuPlayer[] modePlayers = Array.Empty<NativeMenuPlayer>();
    private NativeMenuPlayer[] modeIllustrations = Array.Empty<NativeMenuPlayer>();
    private readonly Dictionary<string, NativeMenuPlayer> illustrationsByMode = new Dictionary<string, NativeMenuPlayer>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> activeIllustrationHosts = new HashSet<int>();
    private readonly HashSet<int> nextActiveIllustrationHosts = new HashSet<int>();
    private readonly HashSet<NativeMenuPlayer> activeIllustrations = new HashSet<NativeMenuPlayer>();
    private readonly Dictionary<string, ISample?> sfxCache = new Dictionary<string, ISample?>(StringComparer.OrdinalIgnoreCase);
    private static readonly BindableDouble sfx_vol_turn = new BindableDouble(0.40);
    private static readonly BindableDouble sfx_vol_ui = new BindableDouble(0.60);
    private NativeMenuPlayer? activeModePlayer;
    private NativeMenuPlayer? editSubmenuTitlePlayer;
    private NativeMenuPlayer? editSubmenuWindowPlayer;
    private NativeDlbgPlayer? dlbgPlayer;
    private GlobalDlbgCurtainOverlay? activeGlobalCurtain;
    private ShaderManager? shaderManager;
    private string? shaderDirectory;
    private string? skinRootDirectory;
    private Container canvas = null!;
    private Container? backgroundVideoSlot;
    private Video? backgroundVideo;
    private Vector2 lastDrawSize = new Vector2(-1);
    private int selectedModeIndex;
    private bool isEditSubmenuOpen;
    private int editSubmenuIndex;
    private bool isClosingToSongSelect;
    private double closingTransitionElapsedMs;
    private bool pendingGlobalReturnReveal;
    private double pendingGlobalReturnElapsedMs;
    private int pendingGlobalReturnFrames;
    private bool speculativeSongSelectPreloadTriggered;
    private double modeSelectVisibleElapsedMs;

    internal bool IsBackgroundMediaReady => backgroundVideo == null || backgroundVideo.FramesProcessed > 0 || backgroundVideo.IsFaulted;

    public MainMenuBeatmaniaIidx(IScriptedSkin skin)
    {
        this.skin = skin;
        RelativeSizeAxes = Axes.Both;
        Masking = true;
        Alpha = 0;
    }

    [BackgroundDependencyLoader]
    private void load(IRenderer renderer, ShaderManager shaders)
    {
        byte[] data = readNativeMenu();
        parseNativeMenu(data);

        shaderDirectory = skin.GetConfig<string, string>("iidx/songselect/transition_directory")?.Value
                          ?? throw new DirectoryNotFoundException("Missing native AFP shader directory");
        skinRootDirectory = Path.GetDirectoryName(shaderDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        shaderManager = new ShaderManager(renderer, new MenuShaderStore(shaderDirectory, shaders));
        var shader = shaderManager.Load("Texture2D", "IidxAfp");

        // 按原生 x_merge_test 层序排列（由底到顶）：
        // 1. 不透明渐变底图 33frame_bg_01.png
        // 2. 原生循环背景视频槽位（music_sel_bg.mp4，无文件时静默回退底图）
        // 3. frame_layer3（depth 2，位于 frame_layer2 之下）
        // 4. frame_layer2（depth 3，橙黄/亮绿主框体与旋转水果六边形）
        // 5. 5 个模式卡 Clip（STANDARD / PLAYLISTS / CLASS / EDIT / BATTLE，仅 activeModePlayer 可见并更新）
        // 6. frame_layer1（depth 4，顶部亮绿斜边条与旋转星）
        // 7. time（depth 5）
        // 8. name_mode（depth 6）
        // 9. player
        // 10. qpro_mode
        // 11. common_ifs/info_mode_1p（原生 1P 底栏）
        // 12. paseli_ifs Edit 二级菜单（title + paseli_window_p01，关闭态 Alpha = 0）
        // 13. NativeDlbgPlayer（开幕 / 关幕两段式过场幕布）
        string[] lowerFrameClips =
        {
            "basic_frame_ifs/frame_layer3",
            "basic_frame_ifs/frame_layer2",
        };

        string[] modeClipNames =
        {
            "mode_ifs/mode_sel",
            "mode_ifs/mode_sel_stepup",
            "mode_ifs/mode_sel_dani",
            "mode_ifs/mode_sel_pfree",
            "mode_ifs/mode_sel_battle",
        };

        string[] upperFrameAndHudClips =
        {
            "basic_frame_ifs/frame_layer1",
            "basic_frame_ifs/time",
            "basic_frame_ifs/name_mode",
            "basic_frame_ifs/player",
            "basic_frame_ifs/qpro_mode",
            "common_ifs/info_mode_1p",
        };

        string[] illustrationNames =
        {
            "mode_illust_s_ifs/mode_illust_standard",
            "mode_illust_s_ifs/mode_illust_stepup",
            "mode_illust_s_ifs/mode_illust_dani",
            "mode_illust_s_ifs/mode_illust_pfree",
            "mode_illust_s_ifs/mode_illust_battle",
        };

        var backgroundGradient = new Sprite
        {
            Position = Vector2.Zero,
            Size = new Vector2(design_width, design_height),
            FillMode = FillMode.Stretch,
            Texture = skin.GetTexture("mainmenu/native/basic_frame_ifs/33frame_bg_01.png")
                      ?? skin.GetTexture("select/frame/33frame_bg_01.png"),
        };

        NativeMenuPlayer[] lowerPlayers = lowerFrameClips
            .Where(clips.ContainsKey)
            .Select(name => new NativeMenuPlayer(this, shader, clips[name], renderer))
            .ToArray();

        modePlayers = modeClipNames
            .Where(clips.ContainsKey)
            .Select(name => new NativeMenuPlayer(this, shader, clips[name], renderer, isModeCard: true) { Alpha = 0 })
            .ToArray();

        NativeMenuPlayer[] upperPlayers = upperFrameAndHudClips
            .Where(clips.ContainsKey)
            .Select(name => new NativeMenuPlayer(this, shader, clips[name], renderer))
            .ToArray();

        ambientPlayers = lowerPlayers.Concat(upperPlayers).ToArray();
        if (clips.TryGetValue("paseli_ifs/title", out NativeMenuClip? editTitleClip))
            editSubmenuTitlePlayer = new NativeMenuPlayer(this, shader, editTitleClip, renderer) { Alpha = 0 };
        if (clips.TryGetValue("paseli_ifs/paseli_window_p01", out NativeMenuClip? editWindowClip))
            editSubmenuWindowPlayer = new NativeMenuPlayer(this, shader, editWindowClip, renderer) { Alpha = 0 };
        dlbgPlayer = new NativeDlbgPlayer(this, shader, renderer);

        modeIllustrations = illustrationNames
            .Where(clips.ContainsKey)
            .Select(name => new NativeMenuPlayer(this, shader, clips[name], renderer, isIllustration: true) { Alpha = 0 })
            .ToArray();
        foreach (NativeMenuPlayer illustration in modeIllustrations)
            illustrationsByMode[illustration.Clip.Name.Split('/').Last().Replace("mode_illust_", string.Empty)] = illustration;

        backgroundVideoSlot = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(design_width, design_height),
        };

        var children = new List<Drawable> { backgroundGradient, backgroundVideoSlot };
        children.AddRange(lowerPlayers);
        children.AddRange(modePlayers);
        children.AddRange(upperPlayers);
        if (editSubmenuTitlePlayer != null)
            children.Add(editSubmenuTitlePlayer);
        if (editSubmenuWindowPlayer != null)
            children.Add(editSubmenuWindowPlayer);
        children.Add(dlbgPlayer);
        children.AddRange(modeIllustrations);

        canvas = new Container
        {
            Size = new Vector2(design_width, design_height),
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Masking = true,
            Children = children,
        };

        InternalChildren = new Drawable[]
        {
            new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = Color4.Black,
            },
            canvas,
        };

        if (modePlayers.Length > 0)
        {
            activeModePlayer = modePlayers[0];
            activeModePlayer.Alpha = 1;
        }

        if (themeHost != null)
            themeHost.ThemeMenuVisibilityChanged += onThemeVisibilityChanged;

        foreach (string sfx in new[] { "shutter", "turn", "cate_wipe", "opt_wipeout", "sub_select", "sub_home_back" })
            getSfx(sfx);

        onThemeVisibilityChanged(themeHost?.IsThemeMenuActive ?? false);
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();

        turntableBindings = ezConfigStore?.ManiaTurntableBindings;
        if (turntableBindings != null)
            turntableBindings.BindingsChanged += onTurntableBindingsChanged;

        songSelectEnabledConfig = skin.GetConfig<string, bool>("iidx/songselect/enabled");

        if (ezConfig != null)
        {
            soloSongSelectSource = ezConfig.GetBindable<SoloSongSelectSource>(Ez2Setting.SoloSongSelectSource).GetBoundCopy();
            skipEmptyEdgeColumns = ezConfig.GetBindable<bool>(Ez2Setting.ManiaSkipEmptyEdgeColumns).GetBoundCopy();
            scratchAxisEnabled = ezConfig.GetBindable<bool>(Ez2Setting.ScratchAxisEnabled).GetBoundCopy();
            scratchAxisInvert = ezConfig.GetBindable<bool>(Ez2Setting.ScratchAxisInvert).GetBoundCopy();
            scratchAxisL = ezConfig.GetBindable<string>(Ez2Setting.ScratchAxisL).GetBoundCopy();
            scratchAxisR = ezConfig.GetBindable<string>(Ez2Setting.ScratchAxisR).GetBoundCopy();

            scratchAxisEnabled.BindValueChanged(_ => rebuildScratchAxisDetectors());
            scratchAxisL.BindValueChanged(_ => rebuildScratchAxisDetectors());
            scratchAxisR.BindValueChanged(_ => rebuildScratchAxisDetectors());
        }

        rebuildScratchAxisDetectors();
    }

    private void onTurntableBindingsChanged() => Schedule(() =>
    {
        if (!IsDisposed)
            rebuildScratchAxisDetectors();
    });

    private void rebuildScratchAxisDetectors()
    {
        scratchAxisDetectors.Clear();

        var unique = new HashSet<ScratchAxisBinding>();

        void addBinding(ScratchAxisBinding binding)
        {
            if (binding.IsEmpty || string.IsNullOrEmpty(binding.DeviceGuid) || binding.AxisIndex < 0)
                return;

            if (unique.Add(binding))
                scratchAxisDetectors.Add((binding, new ScratchAxisStepDetector()));
        }

        if (scratchAxisL != null)
            addBinding(ScratchAxisBinding.Parse(scratchAxisL.Value));
        if (scratchAxisR != null)
            addBinding(ScratchAxisBinding.Parse(scratchAxisR.Value));

        if (turntableBindings != null)
        {
            foreach (ScratchAxisBinding binding in turntableBindings.GetAllAxisBindings())
                addBinding(binding);
        }
    }

    private void resetScratchAxisDetectors()
    {
        for (int i = 0; i < scratchAxisDetectors.Count; i++)
            scratchAxisDetectors[i].Detector.Reset();
    }

    private void pollScratchAxes()
    {
        if (Alpha <= 0
            || isClosingToSongSelect
            || pendingGlobalReturnReveal
            || themeHost?.IsThemeMenuActive != true
            || scratchAxisEnabled?.Value != true
            || scratchTracker == null
            || scratchAxisDetectors.Count == 0
            || gameHost?.IsActive.Value == false)
        {
            resetScratchAxisDetectors();
            return;
        }

        double now = Time.Current;
        bool invert = scratchAxisInvert?.Value == true;

        for (int i = 0; i < scratchAxisDetectors.Count; i++)
        {
            var entry = scratchAxisDetectors[i];
            if (!scratchTracker.TryGetValue(entry.Binding, out float value))
            {
                entry.Detector.Reset();
                continue;
            }

            int step = entry.Detector.Update(value, now);
            if (step == 0)
                continue;

            if (invert)
                step = -step;

            stepMenuNavigation(step > 0 ? 1 : -1);
            break;
        }
    }

    private void stepMenuNavigation(int delta)
    {
        if (isEditSubmenuOpen)
        {
            setEditSubmenuIndex((editSubmenuIndex + (delta > 0 ? 1 : 2)) % 3);
            return;
        }

        if (delta > 0)
            selectNextMode();
        else
            selectPreviousMode();
    }

    private ISample? getSfx(string name)
    {
        if (sfxCache.TryGetValue(name, out ISample? cached))
            return cached;

        ISample? sample = null;
        try
        {
            sample = skin.GetSample(new SampleInfo($"select/sound/{name}"));
        }
        catch
        {
        }

        sfxCache[name] = sample;
        return sample;
    }

    private static BindableDouble getSfxVolumeBindable(string name) => name switch
    {
        "turn" => sfx_vol_turn,
        "cate_wipe" or "opt_wipeout" or "shutter" or "sub_home_back" or "sub_select" => sfx_vol_ui,
        _ => sfx_vol_ui,
    };

    private void playSfx(string name)
    {
        try
        {
            if (getSfx(name)?.GetChannel() is { } channel)
            {
                if (channel is IAdjustableAudioComponent adjustable)
                    adjustable.AddAdjustment(AdjustableProperty.Volume, getSfxVolumeBindable(name));
                channel.Play();
            }
        }
        catch
        {
        }
    }

    private byte[] readNativeMenu()
    {
        string? directory = skin.GetConfig<string, string>("iidx/songselect/transition_directory")?.Value;
        if (string.IsNullOrEmpty(directory))
            throw new DirectoryNotFoundException("Missing IIDX transition resource directory");

        string path = Path.Combine(Path.GetDirectoryName(directory)!, "mainmenu", "native_menu.bin");
        if (!File.Exists(path))
            throw new FileNotFoundException(path);

        return File.ReadAllBytes(path);
    }

    private static BlendingParameters getAfpBlend(byte blend) => blend switch
    {
        8 => BlendingParameters.Additive,
        9 or 70 => afp_reverse_subtract_blend,
        3 => afp_multiply_blend,
        _ => BlendingParameters.Mixture,
    };

    private void parseNativeMenu(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        using var reader = new BinaryReader(stream);
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "NAMP" || reader.ReadUInt16() != 5)
            throw new InvalidDataException("Unsupported native menu timeline");

        int textureCount = reader.ReadUInt16();
        var textures = new string[textureCount];
        for (int i = 0; i < textureCount; i++)
            textures[i] = readString(reader);

        int commandCount = reader.ReadInt32();
        var commands = new NativeMenuCommand[commandCount];
        for (int i = 0; i < commandCount; i++)
            commands[i] = readCommand(reader);

        int clipCount = reader.ReadUInt16();
        for (int i = 0; i < clipCount; i++)
        {
            string name = readString(reader);
            ushort width = reader.ReadUInt16();
            ushort height = reader.ReadUInt16();
            ushort fps = reader.ReadUInt16();
            int frameCount = reader.ReadInt32();
            int loop = reader.ReadInt32();
            int labelCount = reader.ReadUInt16();
            var labels = new Dictionary<string, int>(labelCount, StringComparer.OrdinalIgnoreCase);
            for (int label = 0; label < labelCount; label++)
                labels.Add(readString(reader), (int)reader.ReadUInt32());

            int rootJumpCount = reader.ReadUInt16();
            var rootJumps = new NativeMenuRootJump[rootJumpCount];
            for (int jump = 0; jump < rootJumpCount; jump++)
                rootJumps[jump] = new NativeMenuRootJump((int)reader.ReadUInt32(), (int)reader.ReadUInt32(), readString(reader));

            int hostCount = reader.ReadUInt16();
            var hosts = new NativeMenuHostDefinition[hostCount];
            for (int host = 0; host < hostCount; host++)
            {
                string hostName = readString(reader);
                int slashIndex = hostName.IndexOf('/');
                string modeName = slashIndex >= 0 ? hostName.Substring(0, slashIndex) : hostName;
                hosts[host] = new NativeMenuHostDefinition(hostName, readString(reader), reader.ReadUInt16(), reader.ReadUInt16(), modeName);
            }

            var frames = new int[frameCount][];
            var hostFrames = new NativeMenuHostTransform[frameCount][];
            for (int frame = 0; frame < frameCount; frame++)
            {
                int transformCount = reader.ReadUInt16();
                hostFrames[frame] = new NativeMenuHostTransform[transformCount];
                for (int host = 0; host < transformCount; host++)
                {
                    ushort hostIndex = reader.ReadUInt16();
                    int commandIndex = reader.ReadInt32();
                    int drawIndex = reader.ReadInt32();
                    var matrix = new NativeHomography(
                        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    hostFrames[frame][host] = new NativeMenuHostTransform(hostIndex, commandIndex, drawIndex, matrix);
                }

                int drawCount = reader.ReadUInt16();
                frames[frame] = new int[drawCount];
                for (int draw = 0; draw < drawCount; draw++)
                    frames[frame][draw] = reader.ReadInt32();
            }

            clips[name] = new NativeMenuClip(name, width, height, fps, loop, labels, rootJumps, hosts, hostFrames, frames, commands, textures);
        }

        if (stream.Position != stream.Length)
            throw new InvalidDataException("Trailing native menu timeline data");
    }

    private static string readString(BinaryReader reader) =>
        Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));

    private static NativeMenuCommand readCommand(BinaryReader reader)
    {
        short texture = reader.ReadInt16();
        byte blend = reader.ReadByte();
        var parameters = new NativeMenuParameters
        {
            Bounds = readVector(reader),
            Inverse0 = readVector(reader),
            Inverse1 = readVector(reader),
            Inverse2 = readVector(reader),
            Multiply = readVector(reader),
            Add = readVector(reader),
            Hsl = readVector(reader),
            Solid = readVector(reader),
        };
        int planes = reader.ReadUInt16();
        if (planes > 16)
            throw new InvalidDataException("Native menu polygon exceeds shader capacity");

        Span<UniformVector4> destination = MemoryMarshal.CreateSpan(ref parameters.Plane0, 16);
        for (int i = 0; i < planes; i++)
            destination[i] = readVector(reader);

        return new NativeMenuCommand(texture, blend, parameters, planes);
    }

    private static Vector4 readVector(BinaryReader reader) =>
        new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private string? resolveBackgroundVideoPath()
    {
        if (string.IsNullOrEmpty(skinRootDirectory))
            return null;

        string primary = Path.Combine(skinRootDirectory, "select", "frame", "music_sel_bg.mp4");
        if (File.Exists(primary))
            return primary;

        string fallback = Path.Combine(skinRootDirectory, "mainmenu", "native", "basic_frame_ifs", "music_sel_bg.mp4");
        return File.Exists(fallback) ? fallback : null;
    }

    private void mountBackgroundVideo()
    {
        unmountBackgroundVideo();

        if (backgroundVideoSlot == null)
            return;

        string? path = resolveBackgroundVideoPath();
        if (string.IsNullOrEmpty(path))
            return;

        FileStream? stream = null;
        Video? video = null;
        try
        {
            stream = File.OpenRead(path);
            video = new Video(stream, startAtCurrentTime: true)
            {
                RelativeSizeAxes = Axes.Both,
                FillMode = FillMode.Stretch,
                Loop = true,
                Clock = new FramedClock(new StopwatchClock(true)),
                Alpha = 0f,
            };
            backgroundVideoSlot.Add(video);
            backgroundVideo = video;
        }
        catch
        {
            if (video != null)
                video.Dispose();
            else
                stream?.Dispose();
            backgroundVideo = null;
        }
    }

    private void unmountBackgroundVideo()
    {
        backgroundVideo = null;
        backgroundVideoSlot?.Clear(disposeChildren: true);
    }

    private void onThemeVisibilityChanged(bool active)
    {
        isClosingToSongSelect = false;
        closingTransitionElapsedMs = 0;
        pendingGlobalReturnReveal = false;
        pendingGlobalReturnElapsedMs = 0;
        pendingGlobalReturnFrames = 0;
        speculativeSongSelectPreloadTriggered = false;
        modeSelectVisibleElapsedMs = 0;
        activeGlobalCurtain = null;
        closeEditSubmenu();
        Alpha = active ? 1 : 0;
        if (!active)
        {
            resetScratchAxisDetectors();
            scratchWheelAccumulator = 0;
            unmountBackgroundVideo();
            dlbgPlayer?.HideImmediate();
            return;
        }

        mountBackgroundVideo();

        bool fromSongSelect = themeHost?.LastThemeActivationFromSongSelect == true;
        if (fromSongSelect)
        {
            if (transitionOverlayHost?.HasActiveOverlay == true && transitionOverlayHost.ActiveOverlayTag == global_dlbg_overlay_tag)
            {
                dlbgPlayer?.HideImmediate();
                pendingGlobalReturnReveal = true;
                pendingGlobalReturnElapsedMs = 0;
                pendingGlobalReturnFrames = 0;
            }
            else if (themeHost?.LastThemeActivationDlbgClosedByCaller == true)
            {
                dlbgPlayer?.StartOpeningFromCloseLoop();
            }
            else
            {
                dlbgPlayer?.HideImmediate();
            }

            if (modePlayers.Length > 0)
            {
                int safeIndex = Math.Clamp(selectedModeIndex, 0, modePlayers.Length - 1);
                if (activeModePlayer == null)
                {
                    selectedModeIndex = safeIndex;
                    activateModeClip(safeIndex, "mode_wait");
                }
                else
                {
                    for (int i = 0; i < modePlayers.Length; i++)
                        modePlayers[i].Alpha = ReferenceEquals(modePlayers[i], activeModePlayer) ? 1 : 0;
                }
            }

            return;
        }

        foreach (NativeMenuPlayer player in ambientPlayers)
            player.RestartFromStart();

        foreach (NativeMenuPlayer illustration in modeIllustrations)
            illustration.RestartFromStart();

        dlbgPlayer?.ResetForEntrance();

        selectedModeIndex = 0;
        if (modePlayers.Length > 0)
            activateModeClip(0, "mode_in");
    }

    protected override void Update()
    {
        base.Update();
        if (DrawSize.X > 1 && DrawSize.Y > 1 && DrawSize != lastDrawSize)
        {
            lastDrawSize = DrawSize;
            canvas.Scale = new Vector2(MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height));
        }

        if (Alpha > 0)
        {
            if (isClosingToSongSelect)
            {
                closingTransitionElapsedMs += Math.Clamp(Time.Elapsed, 0, 50);
                bool dlbgReady = activeGlobalCurtain?.HasReachedCloseLoop ?? dlbgPlayer?.HasReachedCloseLoop ?? true;
                bool preloadReady = themeHost?.IsSongSelectPreloadedForTheme == true || closingTransitionElapsedMs >= 1400;
                if (dlbgReady && preloadReady)
                {
                    isClosingToSongSelect = false;
                    activeGlobalCurtain = null;
                    unmountBackgroundVideo();
                    themeHost?.OpenSoloFromTheme(dlbgClosedByCaller: true);
                }
            }

            if (pendingGlobalReturnReveal)
            {
                pendingGlobalReturnFrames++;
                pendingGlobalReturnElapsedMs += Math.Clamp(Time.Elapsed, 0, 50);
                if (pendingGlobalReturnFrames >= 2 &&
                    (pendingGlobalReturnElapsedMs >= 550 || (pendingGlobalReturnElapsedMs >= 200 && IsBackgroundMediaReady)))
                {
                    pendingGlobalReturnReveal = false;
                    transitionOverlayHost?.RequestOpenOverlay(global_dlbg_overlay_tag);
                }
            }

            if (!isClosingToSongSelect && !pendingGlobalReturnReveal && !isEditSubmenuOpen && themeHost?.IsThemeMenuActive == true)
            {
                modeSelectVisibleElapsedMs += Math.Clamp(Time.Elapsed, 0, 50);
                if (!speculativeSongSelectPreloadTriggered && modeSelectVisibleElapsedMs >= 400.0)
                {
                    speculativeSongSelectPreloadTriggered = true;
                    themeHost?.PreloadSongSelectFromTheme();
                }
            }

            foreach (NativeMenuPlayer illustration in activeIllustrations)
                illustration.Advance(Time.Elapsed);

            if (backgroundVideo != null)
            {
                if (backgroundVideo.IsFaulted)
                    unmountBackgroundVideo();
                else if (backgroundVideo.FramesProcessed > 0 && backgroundVideo.Alpha < 1f)
                    backgroundVideo.Alpha = 1f;
            }

            pollScratchAxes();
        }
    }

    protected override bool OnMouseMove(MouseMoveEvent e)
    {
        if (Alpha <= 0 || isClosingToSongSelect || !isEditSubmenuOpen)
            return base.OnMouseMove(e);

        Vector2 p = canvas.ToLocalSpace(e.ScreenSpaceMousePosition);
        if (edit_option_beatmap_rect.Contains(p))
        {
            setEditSubmenuIndex(0);
            return true;
        }

        if (edit_option_skin_rect.Contains(p))
        {
            setEditSubmenuIndex(1);
            return true;
        }

        if (edit_option_back_rect.Contains(p))
        {
            setEditSubmenuIndex(2);
            return true;
        }

        return base.OnMouseMove(e);
    }

    protected override bool OnMouseDown(MouseDownEvent e)
    {
        if (Alpha <= 0)
            return false;

        if (isClosingToSongSelect)
            return true;

        Vector2 p = canvas.ToLocalSpace(e.ScreenSpaceMousePosition);
        if (isEditSubmenuOpen)
        {
            if (edit_option_beatmap_rect.Contains(p))
            {
                setEditSubmenuIndex(0);
                confirmEditSubmenuSelection();
            }
            else if (edit_option_skin_rect.Contains(p))
            {
                setEditSubmenuIndex(1);
                confirmEditSubmenuSelection();
            }
            else if (edit_option_back_rect.Contains(p))
            {
                setEditSubmenuIndex(2);
                confirmEditSubmenuSelection();
            }
            else if (!edit_window_rect.Contains(p))
            {
                closeEditSubmenu(playSound: true);
            }

            return true;
        }

        if (footer_effect_settings_rect.Contains(p))
        {
            playSfx("sub_select");
            themeHost?.OpenSettingsFromTheme();
        }
        else if (arrow_left_rect.Contains(p))
            selectPreviousMode();
        else if (arrow_right_rect.Contains(p))
            selectNextMode();
        else if (mode_card_rect.Contains(p))
            confirmSelectedMode();

        return true;
    }

    public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
    {
        if (Alpha <= 0 || e.Repeat)
            return false;

        if (isClosingToSongSelect)
            return true;

        if (isEditSubmenuOpen)
        {
            switch (e.Action)
            {
                case GlobalAction.Back:
                    closeEditSubmenu(playSound: true);
                    return true;

                case GlobalAction.SelectNext:
                case GlobalAction.ActivateNextSet:
                    setEditSubmenuIndex((editSubmenuIndex + 1) % 3);
                    return true;

                case GlobalAction.SelectPrevious:
                case GlobalAction.ActivatePreviousSet:
                    setEditSubmenuIndex((editSubmenuIndex + 2) % 3);
                    return true;

                case GlobalAction.Select:
                    confirmEditSubmenuSelection();
                    return true;

                default:
                    return false;
            }
        }

        if (e.Action == GlobalAction.Back)
        {
            playSfx("sub_home_back");
            themeHost?.ReturnToLogoFromTheme();
            return true;
        }

        if (e.Action == GlobalAction.SelectNext || e.Action == GlobalAction.ActivateNextSet)
        {
            selectNextMode();
            return true;
        }

        if (e.Action == GlobalAction.SelectPrevious || e.Action == GlobalAction.ActivatePreviousSet)
        {
            selectPreviousMode();
            return true;
        }

        if (e.Action == GlobalAction.Select)
        {
            confirmSelectedMode();
            return true;
        }

        if (e.Action == GlobalAction.ToggleModSelection)
        {
            themeHost?.OpenMultiFromTheme();
            return true;
        }

        return false;
    }

    private void selectNextMode()
    {
        if (modePlayers.Length == 0)
            return;

        int previousIndex = selectedModeIndex;
        selectedModeIndex = (selectedModeIndex + 1) % modePlayers.Length;
        playSfx("turn");
        activateModeClip(previousIndex, "mode_left");
    }

    private void selectPreviousMode()
    {
        if (modePlayers.Length == 0)
            return;

        int previousIndex = selectedModeIndex;
        selectedModeIndex = (selectedModeIndex + modePlayers.Length - 1) % modePlayers.Length;
        playSfx("turn");
        activateModeClip(previousIndex, "mode_right");
    }

    private void confirmSelectedMode()
    {
        switch (selectedModeIndex)
        {
            case 0: // STANDARD
                beginSongSelectTransition();
                break;

            case 1: // PLAYLISTS
                playSfx("sub_select");
                themeHost?.OpenPlaylistsFromTheme();
                break;

            case 2: // CLASS
                playSfx("sub_select");
                themeHost?.OpenCourseFromTheme();
                break;

            case 3: // EDIT
                openEditSubmenu();
                break;

            case 4: // BATTLE
                playSfx("sub_select");
                themeHost?.OpenMultiFromTheme();
                break;

            default:
                beginSongSelectTransition();
                break;
        }
    }

    private bool willSongSelectUseIidxTheme()
    {
        bool sourceAllowsScript = soloSongSelectSource == null || soloSongSelectSource.Value == SoloSongSelectSource.Script;
        bool skinConfigAllows = songSelectEnabledConfig?.Value ?? true;
        return sourceAllowsScript && skinConfigAllows;
    }

    private void beginSongSelectTransition()
    {
        if (isClosingToSongSelect)
            return;

        if (!willSongSelectUseIidxTheme())
        {
            isClosingToSongSelect = false;
            closingTransitionElapsedMs = 0;
            pendingGlobalReturnReveal = false;
            pendingGlobalReturnElapsedMs = 0;
            pendingGlobalReturnFrames = 0;
            activeGlobalCurtain = null;
            closeEditSubmenu();
            playSfx("sub_select");
            unmountBackgroundVideo();
            themeHost?.OpenSoloFromTheme(dlbgClosedByCaller: false);
            return;
        }

        isClosingToSongSelect = true;
        closingTransitionElapsedMs = 0;
        pendingGlobalReturnReveal = false;
        pendingGlobalReturnElapsedMs = 0;
        pendingGlobalReturnFrames = 0;
        closeEditSubmenu();
        playSfx("shutter");

        if (transitionOverlayHost != null && shaderDirectory != null && dlbgPlayer != null)
        {
            dlbgPlayer.HideImmediate();
            var curtain = new GlobalDlbgCurtainOverlay(
                skin,
                shaderDirectory,
                dlbgPlayer.TextureNames,
                dlbgPlayer.Frames,
                transitionOverlayHost);
            activeGlobalCurtain = curtain;
            transitionOverlayHost.ShowOverlay(
                global_dlbg_overlay_tag,
                curtain,
                () => curtain.HasReachedCloseLoop,
                curtain.RequestOpen);
        }
        else
        {
            activeGlobalCurtain = null;
            dlbgPlayer?.StartClosing();
        }

        themeHost?.PreloadSongSelectFromTheme();
    }

    private void openEditSubmenu()
    {
        if (editSubmenuTitlePlayer == null && editSubmenuWindowPlayer == null)
            return;

        isEditSubmenuOpen = true;
        editSubmenuIndex = 0;
        playSfx("cate_wipe");

        if (editSubmenuTitlePlayer != null)
        {
            editSubmenuTitlePlayer.Alpha = 1;
            editSubmenuTitlePlayer.RestartFromStart();
        }

        if (editSubmenuWindowPlayer != null)
        {
            editSubmenuWindowPlayer.Alpha = 1;
            editSubmenuWindowPlayer.RestartFromStart();
            editSubmenuWindowPlayer.Invalidate(Invalidation.DrawNode);
        }
    }

    private void closeEditSubmenu(bool playSound = false)
    {
        bool wasOpen = isEditSubmenuOpen;
        isEditSubmenuOpen = false;
        if (editSubmenuTitlePlayer != null)
            editSubmenuTitlePlayer.Alpha = 0;
        if (editSubmenuWindowPlayer != null)
            editSubmenuWindowPlayer.Alpha = 0;
        if (playSound && wasOpen)
            playSfx("opt_wipeout");
    }

    private void setEditSubmenuIndex(int index)
    {
        if (editSubmenuIndex == index)
            return;

        editSubmenuIndex = index;
        playSfx("turn");
        editSubmenuWindowPlayer?.Invalidate(Invalidation.DrawNode);
    }

    private void confirmEditSubmenuSelection()
    {
        switch (editSubmenuIndex)
        {
            case 0:
                closeEditSubmenu();
                playSfx("sub_select");
                themeHost?.OpenBeatmapEditorFromTheme();
                break;

            case 1:
                closeEditSubmenu();
                playSfx("sub_select");
                themeHost?.OpenSkinEditorFromTheme();
                break;

            case 2:
            default:
                closeEditSubmenu(playSound: true);
                break;
        }
    }

    private void activateModeClip(int clipIndex, string label)
    {
        activeModePlayer = modePlayers[clipIndex];
        for (int i = 0; i < modePlayers.Length; i++)
            modePlayers[i].Alpha = i == clipIndex ? 1 : 0;

        activeIllustrationHosts.Clear();
        activeIllustrations.Clear();
        activeModePlayer.PlayNativeLabel(label);
        updateModeIllustration();
    }

    private void updateModeIllustration()
    {
        if (activeModePlayer == null || activeModePlayer.Frame < 0)
        {
            activeIllustrations.Clear();
            return;
        }

        NativeMenuHostTransform[] hosts = activeModePlayer.Clip.HostFrames[activeModePlayer.Frame];
        nextActiveIllustrationHosts.Clear();
        activeIllustrations.Clear();
        foreach (NativeMenuHostTransform host in hosts)
        {
            bool firstInFrame = nextActiveIllustrationHosts.Add(host.HostIndex);
            bool isNewHost = firstInFrame && !activeIllustrationHosts.Contains(host.HostIndex);

            NativeMenuHostDefinition definition = activeModePlayer.Clip.HostDefinitions[host.HostIndex];
            if (illustrationsByMode.TryGetValue(definition.ModeName, out NativeMenuPlayer? illustration))
            {
                activeIllustrations.Add(illustration);
                if (isNewHost)
                    illustration.RestartFromStart();
            }
        }

        activeIllustrationHosts.Clear();
        activeIllustrationHosts.UnionWith(nextActiveIllustrationHosts);
    }

    protected override bool OnScroll(ScrollEvent e)
    {
        if (Alpha <= 0 || themeHost?.IsThemeMenuActive != true)
            return false;

        if (isClosingToSongSelect || pendingGlobalReturnReveal)
            return true;

        scratchWheelAccumulator += e.ScrollDelta.Y;
        const double threshold = 0.65;

        while (scratchWheelAccumulator >= threshold)
        {
            scratchWheelAccumulator -= threshold;
            stepMenuNavigation(-1);
        }

        while (scratchWheelAccumulator <= -threshold)
        {
            scratchWheelAccumulator += threshold;
            stepMenuNavigation(1);
        }

        return true;
    }

    protected override bool OnKeyDown(KeyDownEvent e)
    {
        if (Alpha <= 0)
            return false;

        if (isClosingToSongSelect)
            return true;

        if (e.Key == Key.Left)
        {
            stepMenuNavigation(-1);
            return true;
        }

        if (e.Key == Key.Right)
        {
            stepMenuNavigation(1);
            return true;
        }

        return base.OnKeyDown(e);
    }

    public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
    {
    }

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing)
        {
            if (themeHost != null)
                themeHost.ThemeMenuVisibilityChanged -= onThemeVisibilityChanged;
            if (turntableBindings != null)
                turntableBindings.BindingsChanged -= onTurntableBindingsChanged;
            soloSongSelectSource?.UnbindAll();
            soloSongSelectSource = null;
            songSelectEnabledConfig?.UnbindAll();
            songSelectEnabledConfig = null;
            skipEmptyEdgeColumns?.UnbindAll();
            scratchAxisEnabled?.UnbindAll();
            scratchAxisInvert?.UnbindAll();
            scratchAxisL?.UnbindAll();
            scratchAxisR?.UnbindAll();
            scratchAxisDetectors.Clear();
            backgroundVideo = null;
            sfxCache.Clear();
        }

        shaderManager?.Dispose();
        base.Dispose(isDisposing);
    }

    private sealed class GlobalDlbgCurtainOverlay : CompositeDrawable
    {
        private const int open_pass_through_frame = 105;
        private const double max_hold_timeout_ms = 25000.0;

        private readonly IScriptedSkin skin;
        private readonly string shaderDirectory;
        private readonly string[] textureNames;
        private readonly NativeMenuCommand[][] frames;
        private readonly IEzScreenTransitionOverlayHost host;
        private ShaderManager? overlayShaderManager;
        private NativeDlbgPlayer? player;
        private Container canvas = null!;
        private Box topLetterbox = null!;
        private Box bottomLetterbox = null!;
        private Box leftLetterbox = null!;
        private Box rightLetterbox = null!;
        private Vector2 lastDrawSize = new Vector2(-1);
        private double totalElapsedMs;
        private bool openRequested;
        private bool openingStarted;
        private bool released;

        public bool HasReachedCloseLoop => player?.HasReachedCloseLoop ?? false;

        public GlobalDlbgCurtainOverlay(
            IScriptedSkin skin,
            string shaderDirectory,
            string[] textureNames,
            NativeMenuCommand[][] frames,
            IEzScreenTransitionOverlayHost host)
        {
            this.skin = skin;
            this.shaderDirectory = shaderDirectory;
            this.textureNames = textureNames;
            this.frames = frames;
            this.host = host;
            RelativeSizeAxes = Axes.Both;
            Masking = true;
        }

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            overlayShaderManager = new ShaderManager(renderer, new MenuShaderStore(shaderDirectory, shaders));
            var shader = overlayShaderManager.Load("Texture2D", "IidxAfp");
            player = new NativeDlbgPlayer(skin, shader, renderer, textureNames, frames);
            player.StartClosing();

            canvas = new Container
            {
                Size = new Vector2(design_width, design_height),
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Masking = true,
                Child = player,
            };

            topLetterbox = new Box
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                RelativeSizeAxes = Axes.X,
                Colour = Color4.Black,
                Alpha = 0f,
            };
            bottomLetterbox = new Box
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                RelativeSizeAxes = Axes.X,
                Colour = Color4.Black,
                Alpha = 0f,
            };
            leftLetterbox = new Box
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                RelativeSizeAxes = Axes.Y,
                Colour = Color4.Black,
                Alpha = 0f,
            };
            rightLetterbox = new Box
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                RelativeSizeAxes = Axes.Y,
                Colour = Color4.Black,
                Alpha = 0f,
            };

            InternalChildren = new Drawable[]
            {
                canvas,
                topLetterbox,
                bottomLetterbox,
                leftLetterbox,
                rightLetterbox,
            };
        }

        public void RequestOpen()
        {
            openRequested = true;
            if (!openingStarted && player != null && player.HasReachedCloseLoop)
            {
                openingStarted = true;
                player.StartOpeningImmediately();
            }
        }

        protected override void Update()
        {
            base.Update();
            if (DrawSize.X > 1 && DrawSize.Y > 1 && DrawSize != lastDrawSize)
            {
                lastDrawSize = DrawSize;
                float scale = MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height);
                canvas.Scale = new Vector2(scale);
                float padX = MathF.Max(0f, (DrawSize.X - design_width * scale) * 0.5f);
                float padY = MathF.Max(0f, (DrawSize.Y - design_height * scale) * 0.5f);
                float hBar = padY > 0.5f ? MathF.Ceiling(padY) + 1f : 0f;
                float vBar = padX > 0.5f ? MathF.Ceiling(padX) + 1f : 0f;
                topLetterbox.Height = hBar;
                bottomLetterbox.Height = hBar;
                leftLetterbox.Width = vBar;
                rightLetterbox.Width = vBar;
                topLetterbox.Alpha = bottomLetterbox.Alpha = hBar > 0f ? 1f : 0f;
                leftLetterbox.Alpha = rightLetterbox.Alpha = vBar > 0f ? 1f : 0f;
            }

            if (released || player == null)
                return;

            totalElapsedMs += Math.Clamp(Time.Elapsed, 0, 50);

            if (!openRequested && !openingStarted && totalElapsedMs >= max_hold_timeout_ms)
                RequestOpen();

            if (!openingStarted && openRequested && player.HasReachedCloseLoop)
            {
                openingStarted = true;
                player.StartOpeningImmediately();
            }
            else if (openingStarted && player.IsHidden)
            {
                released = true;
                host.ReleaseOverlay(this);
            }
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (openingStarted && (player?.CurrentFrame ?? 0) >= open_pass_through_frame)
                return false;

            return true;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            overlayShaderManager?.Dispose();
        }
    }

    private sealed class NativeDlbgPlayer : Sprite
    {
        private enum DlbgState
        {
            Hidden,
            Opening,
            OpeningFromCloseLoop,
            ClosingHold,
        }

        private const int close_loop_start_frame = 60;
        private const int close_loop_length = 20;
        private const int open_frame = 80;
        private const int exit_frame = 130;
        private const double close_loop_start_ms = close_loop_start_frame * 1000.0 / 60;
        private const double open_frame_ms = open_frame * 1000.0 / 60;
        private const double exit_frame_ms = exit_frame * 1000.0 / 60;

        private readonly MainMenuBeatmaniaIidx? owner;
        private readonly IScriptedSkin skin;
        private readonly IShader shader;
        private readonly string[] textureNames;
        private readonly NativeMenuCommand[][] frames;
        private Texture[] textures = Array.Empty<Texture>();
        private DlbgState state = DlbgState.Hidden;
        private double elapsedMs = exit_frame_ms;
        private double openHoldMinMs = 260.0;
        private double openHoldMaxMs = 550.0;
        private int frame = exit_frame;

        internal string[] TextureNames => textureNames;
        internal NativeMenuCommand[][] Frames => frames;
        public bool HasReachedCloseLoop => state == DlbgState.ClosingHold && elapsedMs >= close_loop_start_ms;
        public bool IsHidden => state == DlbgState.Hidden;
        public int CurrentFrame => frame;

        public NativeDlbgPlayer(MainMenuBeatmaniaIidx owner, IShader shader, IRenderer renderer)
        {
            this.owner = owner;
            skin = owner.skin;
            this.shader = shader;
            Size = new Vector2(design_width, design_height);
            Texture = renderer.WhitePixel;

            byte[] data = skin.GetConfig<string, byte[]>("iidx/songselect/transition_anim_bin")?.Value
                          ?? throw new FileNotFoundException("Missing native dlbg timeline");
            using var stream = new MemoryStream(data, writable: false);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "DLBG" || reader.ReadUInt16() != 1)
                throw new InvalidDataException("Unsupported native dlbg timeline");

            int textureCount = reader.ReadUInt16();
            int frameCount = reader.ReadUInt16();
            int fps = reader.ReadUInt16();
            if (frameCount != 150 || fps != 60)
                throw new InvalidDataException("Expected 150 native dlbg frames at 60fps");

            textureNames = new string[textureCount];
            for (int i = 0; i < textureCount; i++)
                textureNames[i] = readString(reader);

            frames = new NativeMenuCommand[frameCount][];
            for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                int commandCount = reader.ReadUInt16();
                var commands = new NativeMenuCommand[commandCount];
                for (int commandIndex = 0; commandIndex < commandCount; commandIndex++)
                {
                    short textureIndex = reader.ReadInt16();
                    byte blend = reader.ReadByte();
                    var parameters = new NativeMenuParameters
                    {
                        Bounds = readVector(reader),
                        Inverse0 = readVector(reader),
                        Inverse1 = readVector(reader),
                        Inverse2 = readVector(reader),
                        Multiply = readVector(reader),
                        Add = readVector(reader),
                        Hsl = readVector(reader),
                        Solid = readVector(reader),
                    };
                    int planeCount = reader.ReadUInt16();
                    if (textureIndex < -1 || textureIndex >= textureCount || (blend != 0 && blend != 8) || planeCount > 16)
                        throw new InvalidDataException($"Invalid native dlbg draw command at frame {frameIndex}, command {commandIndex}");

                    Span<UniformVector4> planes = MemoryMarshal.CreateSpan(ref parameters.Plane0, 16);
                    for (int plane = 0; plane < planeCount; plane++)
                        planes[plane] = readVector(reader);

                    commands[commandIndex] = new NativeMenuCommand(textureIndex, blend, parameters, planeCount);
                }

                frames[frameIndex] = commands;
            }

            if (stream.Position != stream.Length)
                throw new InvalidDataException("Trailing native dlbg timeline data");
        }

        public NativeDlbgPlayer(
            IScriptedSkin skin,
            IShader shader,
            IRenderer renderer,
            string[] textureNames,
            NativeMenuCommand[][] frames)
        {
            owner = null;
            this.skin = skin;
            this.shader = shader;
            this.textureNames = textureNames;
            this.frames = frames;
            Size = new Vector2(design_width, design_height);
            Texture = renderer.WhitePixel;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            TextureShader = shader;
            textures = textureNames
                       .Select(name => skin.GetTexture($"transition/dlbg_ifs/{name}.png")
                                           ?? throw new FileNotFoundException(name))
                       .ToArray();
            Invalidate(Invalidation.DrawNode);
        }

        public void ResetForEntrance()
        {
            state = DlbgState.Opening;
            elapsedMs = open_frame_ms;
            frame = open_frame;
            Alpha = 1;
            Invalidate(Invalidation.DrawNode);
        }

        public void StartOpeningImmediately()
        {
            state = DlbgState.Opening;
            elapsedMs = open_frame_ms;
            frame = open_frame;
            Alpha = 1;
            Invalidate(Invalidation.DrawNode);
        }

        public void StartOpeningFromCloseLoop(double minHoldMs = 260.0, double maxHoldMs = 550.0)
        {
            openHoldMinMs = Math.Max(0, minHoldMs);
            openHoldMaxMs = Math.Max(openHoldMinMs, maxHoldMs);
            state = DlbgState.OpeningFromCloseLoop;
            elapsedMs = 0;
            frame = close_loop_start_frame;
            Alpha = 1;
            Invalidate(Invalidation.DrawNode);
        }

        public void StartClosing()
        {
            state = DlbgState.ClosingHold;
            elapsedMs = 0;
            frame = 0;
            Alpha = 1;
            Invalidate(Invalidation.DrawNode);
        }

        public void HideImmediate()
        {
            state = DlbgState.Hidden;
            frame = exit_frame;
            Alpha = 0;
            Invalidate(Invalidation.DrawNode);
        }

        protected override void Update()
        {
            base.Update();
            if ((owner != null && owner.Alpha <= 0) || Alpha <= 0 || state == DlbgState.Hidden)
                return;

            elapsedMs += Math.Clamp(Time.Elapsed, 0, 50);

            if (state == DlbgState.Opening)
            {
                if (elapsedMs >= exit_frame_ms)
                {
                    HideImmediate();
                    return;
                }

                int nextFrame = (int)(elapsedMs * 60 / 1000.0);
                if (frame == nextFrame)
                    return;

                frame = nextFrame;
                Invalidate(Invalidation.DrawNode);
                return;
            }

            if (state == DlbgState.OpeningFromCloseLoop)
            {
                bool readyToOpen = elapsedMs >= openHoldMaxMs || (elapsedMs >= openHoldMinMs && (owner?.IsBackgroundMediaReady ?? true));
                if (readyToOpen)
                {
                    state = DlbgState.Opening;
                    elapsedMs = open_frame_ms;
                    frame = open_frame;
                    Invalidate(Invalidation.DrawNode);
                    return;
                }

                int nextFrame = close_loop_start_frame + ((int)(elapsedMs * 60 / 1000.0)) % close_loop_length;
                if (frame == nextFrame)
                    return;

                frame = nextFrame;
                Invalidate(Invalidation.DrawNode);
                return;
            }

            if (state == DlbgState.ClosingHold)
            {
                int nextFrame = elapsedMs < close_loop_start_ms
                    ? (int)(elapsedMs * 60 / 1000.0)
                    : close_loop_start_frame + ((int)((elapsedMs - close_loop_start_ms) * 60 / 1000.0)) % close_loop_length;
                if (frame == nextFrame)
                    return;

                frame = nextFrame;
                Invalidate(Invalidation.DrawNode);
            }
        }

        protected override DrawNode CreateDrawNode() => new NativeDlbgDrawNode(this);

        protected override void Dispose(bool isDisposing)
        {
            foreach (IUniformBuffer<NativeMenuParameters> buffer in buffers)
                buffer.Dispose();
            base.Dispose(isDisposing);
        }

        private readonly List<IUniformBuffer<NativeMenuParameters>> buffers = new List<IUniformBuffer<NativeMenuParameters>>();

        private sealed class NativeDlbgDrawNode : SpriteDrawNode
        {
            private readonly NativeDlbgPlayer source;
            private NativeMenuCommand[] commands = Array.Empty<NativeMenuCommand>();
            private Texture[] textures = Array.Empty<Texture>();

            public NativeDlbgDrawNode(NativeDlbgPlayer source) : base(source)
            {
                this.source = source;
            }

            public override void ApplyState()
            {
                base.ApplyState();
                commands = source.Alpha > 0 && source.state != DlbgState.Hidden && source.frame >= 0 && source.frame < exit_frame
                    ? source.frames[source.frame]
                    : Array.Empty<NativeMenuCommand>();
                textures = source.textures;
            }

            protected override void Blit(IRenderer renderer)
            {
                if (textures.Length < source.textureNames.Length)
                    return;

                for (int i = 0; i < commands.Length; i++)
                {
                    NativeMenuCommand command = commands[i];
                    Texture texture = command.TextureIndex < 0 ? renderer.WhitePixel : textures[command.TextureIndex];
                    NativeMenuParameters parameters = command.Parameters;
                    RectangleF atlas = texture.GetTextureRect();
                    parameters.Atlas = new Vector4(atlas.X, atlas.Y, atlas.Width, atlas.Height);
                    while (source.buffers.Count <= i)
                        source.buffers.Add(renderer.CreateUniformBuffer<NativeMenuParameters>());

                    source.buffers[i].Data = parameters;
                    source.shader.BindUniformBlock("m_AfpParameters", source.buffers[i]);
                    renderer.SetBlend(getAfpBlend(command.Blend));
                    Vector4 bounds = parameters.Bounds;
                    renderer.DrawQuad(texture, new Quad(bounds.X, bounds.Y, bounds.Z, bounds.W) * DrawInfo.Matrix, DrawColourInfo.Colour);
                }
            }

            protected override bool CanDrawOpaqueInterior => false;
        }
    }

    private sealed class NativeMenuPlayer : Sprite
    {
        private readonly MainMenuBeatmaniaIidx owner;
        private readonly NativeMenuClip clip;
        private readonly IShader shader;
        private readonly bool isModeCard;
        private readonly bool isIllustration;
        private readonly List<IUniformBuffer<NativeMenuParameters>> nativeHostBuffers = new List<IUniformBuffer<NativeMenuParameters>>();
        private readonly HashSet<int> skippedCommandIds = new HashSet<int>();
        private Texture[] textures = Array.Empty<Texture>();
        private double elapsedMs;
        private int frame = -1;
        private int segmentStart;
        private int segmentJumpIndex;

        public NativeMenuPlayer(MainMenuBeatmaniaIidx owner, IShader shader, NativeMenuClip clip, IRenderer renderer,
                                bool isModeCard = false, bool isIllustration = false)
        {
            this.owner = owner;
            this.shader = shader;
            this.clip = clip;
            this.isModeCard = isModeCard;
            this.isIllustration = isIllustration;
            Size = new Vector2(clip.Width, clip.Height);
            Texture = renderer.WhitePixel;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            TextureShader = shader;
            textures = clip.Textures.Select(path => owner.skin.GetTexture(path + ".png")
                                                   ?? throw new FileNotFoundException(path))
                            .ToArray();
            if (clip.Name == "basic_frame_ifs/time")
            {
                // 原生 MODE SELECT 不显示 STAGE 槽位文字（该槽位属选歌侧宿主状态）
                for (int i = 0; i < clip.Commands.Length; i++)
                {
                    int textureIndex = clip.Commands[i].TextureIndex;
                    if (textureIndex >= 0 && clip.Textures[textureIndex].EndsWith("stage_extra", StringComparison.OrdinalIgnoreCase))
                        skippedCommandIds.Add(i);
                }
            }

            elapsedMs = 0;
            updateFrame();
            Invalidate(Invalidation.DrawNode);
        }

        protected override DrawNode CreateDrawNode() => new NativeMenuDrawNode(this);

        protected override void Update()
        {
            base.Update();
            if (owner.Alpha <= 0 || Alpha <= 0 || isIllustration)
                return;

            if (isModeCard && !ReferenceEquals(this, owner.activeModePlayer))
                return;

            Advance(Time.Elapsed);
        }

        public void Advance(double deltaMs)
        {
            elapsedMs += Math.Clamp(deltaMs, 0, 50);
            updateFrame();
        }

        public NativeMenuClip Clip => clip;
        public int Frame => frame;

        public void DrawAtNativeHost(
            IRenderer renderer,
            int illustrationFrame,
            NativeMenuCommand hostCommand,
            NativeHomography hostTransform,
            Matrix3 hostDrawMatrix,
            ColourInfo drawColour)
        {
            if (illustrationFrame < 0 || textures.Length < clip.Textures.Length)
                return;

            int[] illustrationCommands = clip.Frames[illustrationFrame];
            for (int i = 0; i < illustrationCommands.Length; i++)
            {
                while (nativeHostBuffers.Count <= i)
                    nativeHostBuffers.Add(renderer.CreateUniformBuffer<NativeMenuParameters>());

                NativeMenuCommand command = clip.Commands[illustrationCommands[i]];
                Texture texture = command.TextureIndex < 0 ? renderer.WhitePixel : textures[command.TextureIndex];
                NativeMenuParameters parameters = NativeMenuDrawNode.ApplyIllustrationHost(
                    command.Parameters,
                    command.PlaneCount,
                    hostTransform,
                    hostCommand);
                RectangleF atlas = texture.GetTextureRect();
                parameters.Atlas = new Vector4(atlas.X, atlas.Y, atlas.Width, atlas.Height);
                renderer.SetBlend(getAfpBlend(command.Blend));
                nativeHostBuffers[i].Data = parameters;
                shader.BindUniformBlock("m_AfpParameters", nativeHostBuffers[i]);
                Vector4 bounds = parameters.Bounds;
                renderer.DrawQuad(texture, new Quad(bounds.X, bounds.Y, bounds.Z, bounds.W) * hostDrawMatrix, drawColour);
            }
        }

        public void RestartFromStart()
        {
            elapsedMs = 0;
            segmentStart = 0;
            segmentJumpIndex = 0;
            frame = -1;
            updateFrame();
        }

        public void PlayNativeLabel(string label)
        {
            if (!clip.Labels.TryGetValue(label, out int startFrame))
                return;

            int jumpIndex = Array.FindIndex(clip.RootJumps, jump => jump.SourceFrame > startFrame);
            if (jumpIndex < 0)
                return;

            elapsedMs = 0;
            segmentStart = startFrame;
            segmentJumpIndex = jumpIndex;
            frame = -1;
            updateFrame();
        }

        private void updateFrame()
        {
            int next = (int)(elapsedMs * clip.Fps / 1000.0);
            if (clip.RootJumps.Length > 0)
            {
                NativeMenuRootJump jump = clip.RootJumps[Math.Min(segmentJumpIndex, clip.RootJumps.Length - 1)];
                int rawFrame = segmentStart + next;
                if (rawFrame > jump.SourceFrame)
                    rawFrame = jump.TargetFrame + (rawFrame - jump.SourceFrame - 1) % (jump.SourceFrame - jump.TargetFrame + 1);
                next = rawFrame;
            }
            else if (next >= clip.Frames.Length)
            {
                if (clip.Loop >= 0 && clip.Loop < clip.Frames.Length)
                    next = clip.Loop + (next - clip.Loop) % (clip.Frames.Length - clip.Loop);
                else
                    next = clip.Frames.Length - 1;
            }

            if (frame == next)
                return;

            frame = next;
            Invalidate(Invalidation.DrawNode);
            if (isIllustration)
                owner.activeModePlayer?.Invalidate(Invalidation.DrawNode);
            else if (ReferenceEquals(this, owner.activeModePlayer))
                owner.updateModeIllustration();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                foreach (IUniformBuffer<NativeMenuParameters> buffer in nativeHostBuffers)
                    buffer.Dispose();
            }

            base.Dispose(isDisposing);
        }

        private sealed class NativeMenuDrawNode : SpriteDrawNode
        {
            private NativeMenuPlayer source => (NativeMenuPlayer)Source;
            private readonly List<IUniformBuffer<NativeMenuParameters>> buffers = new List<IUniformBuffer<NativeMenuParameters>>();
            private Texture[] textures = Array.Empty<Texture>();
            private int[] commands = Array.Empty<int>();
            private NativeMenuHostTransform[] hosts = Array.Empty<NativeMenuHostTransform>();
            private readonly List<NativeMenuHostRender> hostRenders = new List<NativeMenuHostRender>();
            private int frame = -1;
            private int editSubmenuIndex;

            public NativeMenuDrawNode(NativeMenuPlayer source) : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();
                editSubmenuIndex = source.owner.editSubmenuIndex;
                if (source.isIllustration)
                {
                    frame = -1;
                    commands = Array.Empty<int>();
                    hosts = Array.Empty<NativeMenuHostTransform>();
                    hostRenders.Clear();
                    return;
                }

                textures = source.textures;
                frame = source.frame;
                commands = frame < 0 ? Array.Empty<int>() : source.clip.Frames[frame];
                hosts = frame < 0 ? Array.Empty<NativeMenuHostTransform>() : source.clip.HostFrames[frame];
                hostRenders.Clear();
                foreach (NativeMenuHostTransform host in hosts)
                {
                    NativeMenuCommand command = source.clip.Commands[host.CommandIndex];
                    NativeMenuHostDefinition definition = source.clip.HostDefinitions[host.HostIndex];
                    source.owner.illustrationsByMode.TryGetValue(definition.ModeName, out NativeMenuPlayer? illustration);
                    hostRenders.Add(new NativeMenuHostRender(host, command, illustration, illustration?.Frame ?? -1));
                }
            }

            protected override void Blit(IRenderer renderer)
            {
                if (source.isIllustration || frame < 0 || textures.Length < source.clip.Textures.Length)
                    return;

                for (int i = 0; i < commands.Length; i++)
                {
                    int commandId = commands[i];
                    if (source.skippedCommandIds.Contains(commandId))
                        continue;

                    NativeMenuHostRender? host = null;
                    foreach (NativeMenuHostRender candidate in hostRenders)
                    {
                        if (candidate.Host.DrawIndex == i)
                        {
                            host = candidate;
                            break;
                        }
                    }

                    if (host.HasValue)
                    {
                        NativeMenuHostRender selectedHost = host.Value;
                        if (selectedHost.Host.CommandIndex != commandId)
                            throw new InvalidDataException("Native illustration host no longer matches its draw slot");

                        if (selectedHost.Illustration != null)
                        {
                            selectedHost.Illustration.DrawAtNativeHost(
                                renderer,
                                selectedHost.IllustrationFrame,
                                selectedHost.Command,
                                selectedHost.Host.Transform,
                                DrawInfo.Matrix,
                                DrawColourInfo.Colour);
                        }

                        continue;
                    }

                    while (buffers.Count <= i)
                        buffers.Add(renderer.CreateUniformBuffer<NativeMenuParameters>());

                    NativeMenuCommand command = source.clip.Commands[commandId];
                    Texture texture = command.TextureIndex < 0
                        ? renderer.WhitePixel
                        : textures[command.TextureIndex];

                    NativeMenuParameters parameters = command.Parameters;
                    if (command.TextureIndex >= 0 &&
                        source.clip.Name.Equals("paseli_ifs/paseli_window_p01", StringComparison.OrdinalIgnoreCase))
                    {
                        string textureName = source.clip.Textures[command.TextureIndex];
                        int optionIndex = -1;
                        if (textureName.EndsWith("panel_paseli", StringComparison.OrdinalIgnoreCase))
                            optionIndex = 0;
                        else if (textureName.EndsWith("panel_paseli2", StringComparison.OrdinalIgnoreCase))
                            optionIndex = 1;
                        else if (textureName.EndsWith("panel_no_entry", StringComparison.OrdinalIgnoreCase))
                            optionIndex = 2;

                        if (optionIndex >= 0 && optionIndex != editSubmenuIndex)
                        {
                            const float dim = 0.52f;
                            parameters.Multiply = new Vector4(
                                parameters.Multiply.X * dim,
                                parameters.Multiply.Y * dim,
                                parameters.Multiply.Z * dim,
                                parameters.Multiply.W);
                        }
                    }

                    RectangleF atlas = texture.GetTextureRect();
                    parameters.Atlas = new Vector4(atlas.X, atlas.Y, atlas.Width, atlas.Height);
                    renderer.SetBlend(getAfpBlend(command.Blend));
                    Vector4 bounds = parameters.Bounds;
                    ColourInfo colour = DrawColourInfo.Colour;
                    if (command.TextureIndex < 0)
                    {
                        float red = Math.Clamp(parameters.Solid.X * parameters.Multiply.X + parameters.Add.X, 0, 1);
                        float green = Math.Clamp(parameters.Solid.Y * parameters.Multiply.Y + parameters.Add.Y, 0, 1);
                        float blue = Math.Clamp(parameters.Solid.Z * parameters.Multiply.Z + parameters.Add.Z, 0, 1);
                        float alpha = Math.Clamp(parameters.Solid.W * parameters.Multiply.W + parameters.Add.W, 0, 1);
                        colour = ColourInfo.SingleColour(new Color4(red, green, blue, alpha));
                        parameters.Solid = Vector4.One;
                        parameters.Multiply = Vector4.One;
                        parameters.Add = Vector4.Zero;
                    }

                    buffers[i].Data = parameters;
                    source.shader.BindUniformBlock("m_AfpParameters", buffers[i]);
                    renderer.DrawQuad(texture, new Quad(bounds.X, bounds.Y, bounds.Z, bounds.W) * DrawInfo.Matrix, colour);
                }
            }

            private readonly record struct NativeMenuHostRender(
                NativeMenuHostTransform Host,
                NativeMenuCommand Command,
                NativeMenuPlayer? Illustration,
                int IllustrationFrame);

            public static NativeMenuParameters ApplyIllustrationHost(
                NativeMenuParameters parameters,
                int childPlaneCount,
                NativeHomography hostTransform,
                NativeMenuCommand host)
            {
                Span<float> hostMatrix = stackalloc float[9]
                {
                    hostTransform.M00, hostTransform.M01, hostTransform.M02,
                    hostTransform.M10, hostTransform.M11, hostTransform.M12,
                    hostTransform.M20, hostTransform.M21, hostTransform.M22,
                };
                NativeMenuParameters hostParameters = host.Parameters;
                Span<float> hostInverse = stackalloc float[9];
                invert3x3(hostMatrix, hostInverse);
                Span<float> childInverse = stackalloc float[9]
                {
                    parameters.Inverse0.X, parameters.Inverse0.Y, parameters.Inverse0.Z,
                    parameters.Inverse1.X, parameters.Inverse1.Y, parameters.Inverse1.Z,
                    parameters.Inverse2.X, parameters.Inverse2.Y, parameters.Inverse2.Z,
                };
                Span<float> composedInverse = stackalloc float[9];
                multiply3x3(childInverse, hostInverse, composedInverse);

                Vector4 bounds = parameters.Bounds;
                Span<Vector2> corners = stackalloc Vector2[4]
                {
                    project(hostMatrix, bounds.X, bounds.Y),
                    project(hostMatrix, bounds.X + bounds.Z, bounds.Y),
                    project(hostMatrix, bounds.X + bounds.Z, bounds.Y + bounds.W),
                    project(hostMatrix, bounds.X, bounds.Y + bounds.W),
                };
                float left = corners[0].X;
                float right = left;
                float top = corners[0].Y;
                float bottom = top;
                for (int i = 1; i < corners.Length; i++)
                {
                    left = MathF.Min(left, corners[i].X);
                    right = MathF.Max(right, corners[i].X);
                    top = MathF.Min(top, corners[i].Y);
                    bottom = MathF.Max(bottom, corners[i].Y);
                }

                parameters.Bounds = new Vector4(left, top, right - left, bottom - top);
                parameters.Inverse0 = new Vector4(composedInverse[0], composedInverse[1], composedInverse[2], 0);
                parameters.Inverse1 = new Vector4(composedInverse[3], composedInverse[4], composedInverse[5], 0);
                parameters.Inverse2 = new Vector4(composedInverse[6], composedInverse[7], composedInverse[8], 0);

                int hostPlaneCount = host.PlaneCount;
                if (hostPlaneCount + childPlaneCount > 16)
                    throw new InvalidDataException("Native mode illustration host exceeds the native clip-plane capacity");

                Span<UniformVector4> resultPlanes = MemoryMarshal.CreateSpan(ref parameters.Plane0, 16);
                Span<Vector4> childPlanes = stackalloc Vector4[16];
                ReadOnlySpan<UniformVector4> sourcePlanes = MemoryMarshal.CreateReadOnlySpan(ref parameters.Plane0, 16);
                for (int i = 0; i < childPlaneCount; i++)
                    childPlanes[i] = sourcePlanes[i];

                Vector4 childMultiply = parameters.Multiply;
                Vector4 childAdd = parameters.Add;
                parameters.Multiply = childMultiply * hostParameters.Multiply;
                parameters.Add = childAdd * hostParameters.Multiply + hostParameters.Add;
                parameters.Hsl = new Vector4(
                    parameters.Hsl.X + hostParameters.Hsl.X,
                    parameters.Hsl.Y + hostParameters.Hsl.Y,
                    parameters.Hsl.Z + hostParameters.Hsl.Z,
                    0);

                ReadOnlySpan<UniformVector4> hostPlanes = MemoryMarshal.CreateReadOnlySpan(ref hostParameters.Plane0, 16);
                for (int i = 0; i < hostPlaneCount; i++)
                    resultPlanes[i] = hostPlanes[i];

                for (int i = 0; i < childPlaneCount; i++)
                {
                    Vector4 plane = childPlanes[i];
                    float a = plane.X;
                    float b = plane.Y;
                    float c = plane.Z;
                    Vector4 transformed = new Vector4(
                        hostInverse[0] * a + hostInverse[3] * b + hostInverse[6] * c,
                        hostInverse[1] * a + hostInverse[4] * b + hostInverse[7] * c,
                        hostInverse[2] * a + hostInverse[5] * b + hostInverse[8] * c,
                        0);
                    float magnitude = MathF.Sqrt(transformed.X * transformed.X + transformed.Y * transformed.Y);
                    if (magnitude > 0.000001f)
                        transformed /= magnitude;
                    resultPlanes[hostPlaneCount + i] = transformed;
                }

                parameters.Hsl = new Vector4(parameters.Hsl.X, parameters.Hsl.Y, parameters.Hsl.Z, hostPlaneCount + childPlaneCount);
                return parameters;
            }

            private static Vector2 project(Span<float> matrix, float x, float y)
            {
                float w = matrix[6] * x + matrix[7] * y + matrix[8];
                if (w <= 0.000001f)
                    throw new InvalidDataException("Native illustration host crosses the AFP camera plane");
                return new Vector2(
                    (matrix[0] * x + matrix[1] * y + matrix[2]) / w,
                    (matrix[3] * x + matrix[4] * y + matrix[5]) / w);
            }

            private static void multiply3x3(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> output)
            {
                for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++)
                    output[row * 3 + column] = left[row * 3] * right[column]
                                               + left[row * 3 + 1] * right[3 + column]
                                               + left[row * 3 + 2] * right[6 + column];
            }

            private static void invert3x3(ReadOnlySpan<float> m, Span<float> output)
            {
                float determinant = m[0] * (m[4] * m[8] - m[5] * m[7])
                                    - m[1] * (m[3] * m[8] - m[5] * m[6])
                                    + m[2] * (m[3] * m[7] - m[4] * m[6]);
                if (MathF.Abs(determinant) < 0.000001f)
                    throw new InvalidDataException("Native mode illustration host transform is singular");

                float inverseDeterminant = 1 / determinant;
                output[0] = (m[4] * m[8] - m[5] * m[7]) * inverseDeterminant;
                output[1] = (m[2] * m[7] - m[1] * m[8]) * inverseDeterminant;
                output[2] = (m[1] * m[5] - m[2] * m[4]) * inverseDeterminant;
                output[3] = (m[5] * m[6] - m[3] * m[8]) * inverseDeterminant;
                output[4] = (m[0] * m[8] - m[2] * m[6]) * inverseDeterminant;
                output[5] = (m[2] * m[3] - m[0] * m[5]) * inverseDeterminant;
                output[6] = (m[3] * m[7] - m[4] * m[6]) * inverseDeterminant;
                output[7] = (m[1] * m[6] - m[0] * m[7]) * inverseDeterminant;
                output[8] = (m[0] * m[4] - m[1] * m[3]) * inverseDeterminant;
            }

            protected override bool CanDrawOpaqueInterior => false;

            protected override void Dispose(bool isDisposing)
            {
                foreach (var buffer in buffers)
                    buffer.Dispose();
                base.Dispose(isDisposing);
            }
        }
    }

    private readonly record struct NativeMenuCommand(short TextureIndex, byte Blend, NativeMenuParameters Parameters, int PlaneCount);
    private readonly record struct NativeMenuRootJump(int SourceFrame, int TargetFrame, string Label);
    private readonly record struct NativeHomography(
        float M00, float M01, float M02,
        float M10, float M11, float M12,
        float M20, float M21, float M22);
    private readonly record struct NativeMenuHostDefinition(string Name, string NativeTree, int Width, int Height, string ModeName);
    private readonly record struct NativeMenuHostTransform(int HostIndex, int CommandIndex, int DrawIndex, NativeHomography Transform);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private record struct NativeMenuParameters
    {
        public UniformVector4 Bounds;
        public UniformVector4 Inverse0;
        public UniformVector4 Inverse1;
        public UniformVector4 Inverse2;
        public UniformVector4 Multiply;
        public UniformVector4 Add;
        public UniformVector4 Hsl;
        public UniformVector4 Solid;
        public UniformVector4 Atlas;
        public UniformVector4 Plane0;
        public UniformVector4 Plane1;
        public UniformVector4 Plane2;
        public UniformVector4 Plane3;
        public UniformVector4 Plane4;
        public UniformVector4 Plane5;
        public UniformVector4 Plane6;
        public UniformVector4 Plane7;
        public UniformVector4 Plane8;
        public UniformVector4 Plane9;
        public UniformVector4 Plane10;
        public UniformVector4 Plane11;
        public UniformVector4 Plane12;
        public UniformVector4 Plane13;
        public UniformVector4 Plane14;
        public UniformVector4 Plane15;
    }

    private sealed class NativeMenuClip
    {
        public readonly string Name;
        public readonly int Width;
        public readonly int Height;
        public readonly int Fps;
        public readonly int Loop;
        public readonly Dictionary<string, int> Labels;
        public readonly NativeMenuRootJump[] RootJumps;
        public readonly NativeMenuHostDefinition[] HostDefinitions;
        public readonly NativeMenuHostTransform[][] HostFrames;
        public readonly int[][] Frames;
        public readonly NativeMenuCommand[] Commands;
        public readonly string[] Textures;

        public NativeMenuClip(string name, int width, int height, int fps, int loop, Dictionary<string, int> labels,
                              NativeMenuRootJump[] rootJumps, NativeMenuHostDefinition[] hostDefinitions,
                              NativeMenuHostTransform[][] hostFrames, int[][] frames, NativeMenuCommand[] commands,
                              string[] textures)
        {
            Name = name;
            Width = width;
            Height = height;
            Fps = fps;
            Loop = loop;
            Labels = labels;
            RootJumps = rootJumps;
            HostDefinitions = hostDefinitions;
            HostFrames = hostFrames;
            Frames = frames;
            Commands = commands;
            Textures = textures;
        }
    }

    private sealed class MenuShaderStore : ResourceStore<byte[]>
    {
        private readonly string directory;
        private readonly ShaderManager fallback;

        public MenuShaderStore(string directory, ShaderManager fallback)
        {
            this.directory = directory;
            this.fallback = fallback;
        }

        public override byte[] Get(string name)
        {
            string path = Path.Combine(directory, name);
            return File.Exists(path) ? File.ReadAllBytes(path) : fallback.GetRawData(name)!;
        }
    }
}
