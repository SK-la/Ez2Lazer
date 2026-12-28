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
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using osu.Framework.Graphics.Sprites;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Input.Bindings;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Menu;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

public partial class MainMenuBeatmaniaIidx : CompositeDrawable, IKeyBindingHandler<GlobalAction>, ISerialisableDrawable, IMainMenuThemeDrawable
{
    public bool UsesFixedAnchor { get; set; } = true;

    private const float design_width = 1920;
    private const float design_height = 1080;

    [Resolved(canBeNull: true)]
    private IMainMenuThemeHost? themeHost { get; set; }

    private readonly IScriptedSkin skin;
    private readonly Dictionary<string, NativeMenuClip> clips = new Dictionary<string, NativeMenuClip>(StringComparer.OrdinalIgnoreCase);
    private NativeMenuPlayer[] players = Array.Empty<NativeMenuPlayer>();
    private NativeMenuPlayer[] modeIllustrations = Array.Empty<NativeMenuPlayer>();
    private readonly Dictionary<string, NativeMenuPlayer> illustrationsByMode = new Dictionary<string, NativeMenuPlayer>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> activeIllustrationHosts = new HashSet<int>();
    private NativeMenuPlayer? nativeModePlayer;
    private ShaderManager? shaderManager;
    private Container canvas = null!;
    private Vector2 lastDrawSize = new Vector2(-1);
    private int selectedModeIndex;

    public MainMenuBeatmaniaIidx(IScriptedSkin skin)
    {
        this.skin = skin;
        RelativeSizeAxes = Axes.Both;
        Alpha = 0;
    }

    [BackgroundDependencyLoader]
    private void load(IRenderer renderer, ShaderManager shaders)
    {
        byte[] data = readNativeMenu();
        parseNativeMenu(data);

        string shaderDirectory = skin.GetConfig<string, string>("iidx/songselect/transition_directory")?.Value
                                 ?? throw new DirectoryNotFoundException("Missing native AFP shader directory");
        shaderManager = new ShaderManager(renderer, new MenuShaderStore(shaderDirectory, shaders));
        var shader = shaderManager.Load("Texture2D", "IidxAfp");

        string[] activeClips =
        {
            "basic_frame_ifs/frame_layer1",
            // frame_layer2 是全屏待机装饰层，原生层序在卡片之下，须排在 mode_sel 之前。
            "basic_frame_ifs/frame_layer2",
            "basic_frame_ifs/frame_layer3",
            "basic_frame_ifs/name_mode",
            "basic_frame_ifs/player",
            "basic_frame_ifs/time",
            "mode_ifs/mode_sel",
            "basic_frame_ifs/qpro_mode",
        };

        var drawablePlayers = activeClips
            .Where(clips.ContainsKey)
            .Select(name => new NativeMenuPlayer(this, shader, clips[name], renderer))
            .ToList();
        var backgroundPlayer = new NativeDlbgPlayer(this, shader, renderer);
        nativeModePlayer = drawablePlayers.First(player => player.Clip.Name == "mode_ifs/mode_sel");

        // 原生 mode_sel 只有 standard/stepup/dani 三个 host 触发点，pfree/battle 无触发源、永不显示，不建代理。
        string[] illustrationNames =
        {
            "mode_illust_s_ifs/mode_illust_standard",
            "mode_illust_s_ifs/mode_illust_stepup",
            "mode_illust_s_ifs/mode_illust_dani",
        };
        modeIllustrations = illustrationNames
            .Where(clips.ContainsKey)
            .Select(name => new NativeMenuPlayer(this, shader, clips[name], renderer) { Alpha = 0 })
            .ToArray();
        foreach (NativeMenuPlayer illustration in modeIllustrations)
            illustrationsByMode.Add(illustration.Clip.Name.Split('/').Last().Replace("mode_illust_", string.Empty), illustration);
        drawablePlayers.AddRange(modeIllustrations);

        canvas = new Container
        {
            Size = new Vector2(design_width, design_height),
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Children = new Drawable[] { backgroundPlayer }.Concat(drawablePlayers).Append(buildModeFooterBar()).ToArray(),
        };

        players = canvas.ChildrenOfType<NativeMenuPlayer>().ToArray();
        InternalChild = canvas;
        themeHost?.ThemeMenuVisibilityChanged += onThemeVisibilityChanged;
        onThemeVisibilityChanged(themeHost?.IsThemeMenuActive ?? false);
        updateModeIllustration();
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

    private Texture? getNativeMenuTex(string package, string name) =>
        skin.GetTexture($"mainmenu/native/{package}/{name}.png");

    // 原生 MODE SELECT 底部硬件条：底板/信息/侧标与 SP/DP、EFFECT、右端 Confirm—键—转盘—Select 全部取自 common 系原生贴图。
    private Container buildModeFooterBar()
    {
        var footer = new Container
        {
            Position = new Vector2(0f, 952f),
            Size = new Vector2(design_width, 128f),
            Children = new Drawable[]
            {
                new Sprite
                {
                    Position = new Vector2(-1f, 0f),
                    Size = new Vector2(1922f, 128f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_base_waku"),
                },
                new Sprite
                {
                    Position = new Vector2(24f, 9f),
                    Size = new Vector2(870f, 4f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_line"),
                },
                new Sprite
                {
                    Position = new Vector2(904f, 5f),
                    Size = new Vector2(112f, 12f),
                    FillMode = FillMode.Fit,
                    Texture = getNativeMenuTex("common_ifs", "sousa_info"),
                },
                new Sprite
                {
                    Position = new Vector2(1026f, 9f),
                    Size = new Vector2(870f, 4f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_line"),
                },
                // 1P 侧标在条带顶端右端（原生 MODE SELECT 状态）
                new Sprite
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-14f, -13f),
                    Size = new Vector2(132f, 14f),
                    FillMode = FillMode.Fit,
                    Texture = getNativeMenuTex("common_ifs", "sousa_side_1p"),
                },
                // 左：SP/DP 十键框 + 状态文字
                new Sprite
                {
                    Position = new Vector2(612f, 36f),
                    Size = new Vector2(208f, 40f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_10key_waku_spdp"),
                },
                new OsuSpriteText
                {
                    Position = new Vector2(742f, 46f),
                    Text = "SP/DP Toggle",
                    Font = OsuFont.Default.With(size: 15f, weight: FontWeight.SemiBold),
                    Colour = Color4.White,
                },
                // 中：EFFECT ON/OFF 槽位 + 当前效果名
                new Sprite
                {
                    Position = new Vector2(851f, 36f),
                    Size = new Vector2(292f, 40f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_parts_effect"),
                },
                new OsuSpriteText
                {
                    Position = new Vector2(995f, 46f),
                    Text = "COMPRESSOR 1",
                    Font = OsuFont.Default.With(size: 15f, weight: FontWeight.Bold),
                    Colour = new Color4(199, 249, 70, 255),
                },
                // 右端：Confirm—键—转盘—Select（按原生参考约 0.6 比例排布）
                new Sprite
                {
                    Position = new Vector2(1604f, 30f),
                    Size = new Vector2(142f, 34f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_io_turn"),
                },
                new Sprite
                {
                    Position = new Vector2(1648f, 30f),
                    Size = new Vector2(55f, 34f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_io_key"),
                },
                new Sprite
                {
                    Position = new Vector2(1706f, 27f),
                    Size = new Vector2(58f, 40f),
                    Texture = getNativeMenuTex("common_ifs", "sousa_io_spin_arrow"),
                },
                new Sprite
                {
                    Position = new Vector2(1581f, 44f),
                    Size = new Vector2(85f, 14f),
                    FillMode = FillMode.Fit,
                    Texture = getNativeMenuTex("common_a_ifs", "txt_sousa_decide_1p"),
                },
                new Sprite
                {
                    Position = new Vector2(1790f, 44f),
                    Size = new Vector2(50f, 14f),
                    FillMode = FillMode.Fit,
                    Texture = getNativeMenuTex("common_a_ifs", "txt_sousa_select"),
                },
                new OsuSpriteText
                {
                    Position = new Vector2(1782f, 102f),
                    Text = "CREDIT: 1",
                    Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
            },
        };

        return footer;
    }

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
                hosts[host] = new NativeMenuHostDefinition(readString(reader), readString(reader), reader.ReadUInt16(), reader.ReadUInt16());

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
        System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));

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

    private void onThemeVisibilityChanged(bool active) => Alpha = active ? 1 : 0;

    protected override void Update()
    {
        base.Update();
        if (DrawSize.X > 1 && DrawSize.Y > 1 && DrawSize != lastDrawSize)
        {
            lastDrawSize = DrawSize;
            canvas.Scale = new Vector2(MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height));
        }
    }

    public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
    {
        if (Alpha <= 0 || e.Repeat)
            return false;

        if (e.Action == GlobalAction.Back)
        {
            themeHost?.ReturnToLogoFromTheme();
            return true;
        }

        if (e.Action == GlobalAction.SelectNext)
        {
            selectedModeIndex = (selectedModeIndex + 1) % 3;
            playNativeModeCard(selectedModeIndex);
            updateModeIllustration();
            return true;
        }

        if (e.Action == GlobalAction.SelectPrevious)
        {
            selectedModeIndex = (selectedModeIndex + 2) % 3;
            playNativeModeCard(selectedModeIndex);
            updateModeIllustration();
            return true;
        }

        if (e.Action == GlobalAction.Select)
        {
            themeHost?.OpenSoloFromTheme();
            return true;
        }

        // 原生 mode_sel 无 multi 卡位，multi 改经 F1（ToggleModSelection，主菜单主题态无其他消费者）显式进入。
        if (e.Action == GlobalAction.ToggleModSelection)
        {
            themeHost?.OpenMultiFromTheme();
            return true;
        }

        return false;
    }

    private void updateModeIllustration()
    {
        if (nativeModePlayer == null || nativeModePlayer.Frame < 0)
            return;

        NativeMenuHostTransform[] hosts = nativeModePlayer.Clip.HostFrames[nativeModePlayer.Frame];
        var nextActiveHosts = new HashSet<int>();
        foreach (NativeMenuHostTransform host in hosts)
        {
            nextActiveHosts.Add(host.HostIndex);
            if (activeIllustrationHosts.Contains(host.HostIndex))
                continue;

            NativeMenuHostDefinition definition = nativeModePlayer.Clip.HostDefinitions[host.HostIndex];
            string mode = definition.Name.Split('/')[0];
            if (illustrationsByMode.TryGetValue(mode, out NativeMenuPlayer? illustration))
            {
                illustration.RestartFromStart();
            }
        }

        activeIllustrationHosts.Clear();
        activeIllustrationHosts.UnionWith(nextActiveHosts);
    }

    private void playNativeModeSegment(string label)
    {
        foreach (NativeMenuPlayer player in players)
            if (player.Clip.Name == "mode_ifs/mode_sel")
                player.PlayNativeLabel(label);
    }

    // 原生 mode_sel 只有 standard/stepup/dani 三个卡片态：mode_left/mode_right 分别落到 stepup/dani，
    // 无 dani→standard 过渡段，回 standard 复用 mode_in 重建入口态；动画按目标卡片选取以免计数与画面发散。
    private void playNativeModeCard(int index)
    {
        switch (index)
        {
            case 1:
                playNativeModeSegment("mode_left");
                break;

            case 2:
                playNativeModeSegment("mode_right");
                break;

            default:
                playNativeModeSegment("mode_in");
                break;
        }
    }

    public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
    {
    }

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing)
            themeHost?.ThemeMenuVisibilityChanged -= onThemeVisibilityChanged;
        shaderManager?.Dispose();
        base.Dispose(isDisposing);
    }

    // 伪透视布局：将组内元素按"bin 包络 → 原生参考包络"做仿射重排（bounds / 投影逆矩阵 / 裁剪面三者同步）
    private static NativeMenuParameters RemapCard(in NativeMenuParameters source, float ax, float ay, float tx, float ty, float sx, float sy)
    {
        NativeMenuParameters p = source;
        Vector4 b = p.Bounds;
        float x0 = tx + sx * (b.X - ax), y0 = ty + sy * (b.Y - ay);
        float x1 = tx + sx * (b.X + b.Z - ax), y1 = ty + sy * (b.Y + b.W - ay);
        p.Bounds = new Vector4(MathF.Min(x0, x1), MathF.Min(y0, y1), MathF.Abs(x1 - x0), MathF.Abs(y1 - y0));

        // K' = K · Minv（Minv = M⁻¹ 的齐次形式），保持贴图 UV 随四边形仿射一致
        float ix = 1f / sx, iy = 1f / sy;
        float dx = ax - tx * ix, dy = ay - ty * iy;
        Vector4 i0 = p.Inverse0, i1 = p.Inverse1, i2 = p.Inverse2;
        p.Inverse0 = new Vector4(i0.X * ix, i0.Y * iy, i0.X * dx + i0.Y * dy + i0.Z, 0);
        p.Inverse1 = new Vector4(i1.X * ix, i1.Y * iy, i1.X * dx + i1.Y * dy + i1.Z, 0);
        p.Inverse2 = new Vector4(i2.X * ix, i2.Y * iy, i2.X * dx + i2.Y * dy + i2.Z, 0);

        // 裁剪面同步：直线 n·p + c = 0 经 M 变换后的像
        int count = Math.Min(16, (int)p.Hsl.W);
        Span<UniformVector4> planes = MemoryMarshal.CreateSpan(ref p.Plane0, 16);
        for (int i = 0; i < count; i++)
        {
            Vector4 plane = planes[i];
            planes[i] = new Vector4(plane.X * ix, plane.Y * iy, plane.X * ax + plane.Y * ay - (plane.X * tx * ix + plane.Y * ty * iy) + plane.Z, 0);
        }

        return p;
    }

    private sealed class NativeDlbgPlayer : Sprite
    {
        private const double open_frame_ms = 80 * 1000.0 / 60;
        private const double final_frame_ms = 149 * 1000.0 / 60;

        private readonly IScriptedSkin skin;
        private readonly IShader shader;
        private readonly string[] textureNames;
        private readonly NativeMenuCommand[][] frames;
        private Texture[] textures = Array.Empty<Texture>();
        private double elapsedMs = open_frame_ms;
        private int frame = 80;

        public NativeDlbgPlayer(MainMenuBeatmaniaIidx owner, IShader shader, IRenderer renderer)
        {
            skin = owner.skin;
            this.shader = shader;
            Size = new Vector2(design_width, design_height);
            Texture = renderer.WhitePixel;
            TextureShader = shader;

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

        [BackgroundDependencyLoader]
        private void load()
        {
            textures = textureNames
                       .Select(name => skin.GetTexture($"transition/dlbg_ifs/{name}.png")
                                           ?? throw new FileNotFoundException(name))
                       .ToArray();
        }

        protected override void Update()
        {
            base.Update();
            if (elapsedMs >= final_frame_ms)
                return;

            elapsedMs = Math.Min(final_frame_ms, elapsedMs + Math.Clamp(Time.Elapsed, 0, 50));
            int nextFrame = Math.Min(149, (int)(elapsedMs * 60 / 1000));
            if (frame == nextFrame)
                return;

            frame = nextFrame;
            Invalidate(Invalidation.DrawNode);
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
                commands = source.frame < 0 ? Array.Empty<NativeMenuCommand>() : source.frames[source.frame];
                textures = source.textures;
            }

            protected override void Blit(IRenderer renderer)
            {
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
                    renderer.SetBlend(command.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Mixture);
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
        private readonly List<IUniformBuffer<NativeMenuParameters>> nativeHostBuffers = new List<IUniformBuffer<NativeMenuParameters>>();
        private readonly HashSet<int> skippedCommandIds = new HashSet<int>();
        private Texture[] textures = Array.Empty<Texture>();
        private double elapsedMs;
        private int frame = -1;
        private int segmentStart;
        private int segmentJumpIndex;

        public NativeMenuPlayer(MainMenuBeatmaniaIidx owner, IShader shader, NativeMenuClip clip, IRenderer renderer,
                                NativeMenuPlayer? hostParent = null)
        {
            this.owner = owner;
            this.shader = shader;
            this.clip = clip;
            Size = new Vector2(clip.Width, clip.Height);
            Texture = renderer.WhitePixel;
            TextureShader = shader;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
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
        }

        protected override DrawNode CreateDrawNode() => new NativeMenuDrawNode(this);

        protected override void Update()
        {
            base.Update();
            elapsedMs += Math.Clamp(Time.Elapsed, 0, 50);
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
            if (illustrationFrame < 0)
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
                // 立绘宿主槽位仿射重排到原生参考位置 (350,225,460,415)
                parameters = RemapCard(parameters, 555.2f, 432.15f, 580f, 432.5f, 0.905f, 0.818f);
                RectangleF atlas = texture.GetTextureRect();
                parameters.Atlas = new Vector4(atlas.X, atlas.Y, atlas.Width, atlas.Height);
                renderer.SetBlend(command.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Mixture);
                nativeHostBuffers[i].Data = parameters;
                shader.BindUniformBlock("m_AfpParameters", nativeHostBuffers[i]);
                Vector4 bounds = parameters.Bounds;
                renderer.DrawQuad(texture, new Quad(bounds.X, bounds.Y, bounds.Z, bounds.W) * hostDrawMatrix, drawColour);
            }
        }

        public void RestartFromStart()
        {
            elapsedMs = 0;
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
            if (clip.Name == "mode_ifs/mode_sel")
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

            public NativeMenuDrawNode(NativeMenuPlayer source) : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();
                textures = source.textures;
                frame = source.frame;
                commands = frame < 0 ? Array.Empty<int>() : source.clip.Frames[frame];
                modeSelBigStart = -1;
                if (frame >= 0 && source.clip.Name == "mode_ifs/mode_sel")
                {
                    // 大卡段起点：帧内最后一个宽度超过 300px 的 Standard/Step Up/Class 开卡；其后命令属于选中大卡组
                    for (int i = commands.Length - 1; i >= 0; i--)
                    {
                        NativeMenuCommand candidate = source.clip.Commands[commands[i]];
                        if (candidate.TextureIndex < 0)
                            continue;
                        string name = source.clip.Textures[candidate.TextureIndex];
                        // 右侧小卡最宽约 248px；超过 300px 的开卡是当前选中大卡
                        if (!name.EndsWith("mode1_open_standard", StringComparison.OrdinalIgnoreCase) &&
                            !name.EndsWith("mode2_open_stepup", StringComparison.OrdinalIgnoreCase) &&
                            !name.EndsWith("mode3_open_dan", StringComparison.OrdinalIgnoreCase))
                            continue;
                        Vector4 b = candidate.Parameters.Bounds;
                        if (b.Z > 300f)
                        {
                            modeSelBigStart = i;
                            break;
                        }
                    }
                }

                hosts = frame < 0 ? Array.Empty<NativeMenuHostTransform>() : source.clip.HostFrames[frame];
                hostRenders.Clear();
                foreach (NativeMenuHostTransform host in hosts)
                {
                    NativeMenuCommand command = source.clip.Commands[host.CommandIndex];
                    NativeMenuHostDefinition definition = source.clip.HostDefinitions[host.HostIndex];
                    string mode = definition.Name.Split('/')[0];
                    source.owner.illustrationsByMode.TryGetValue(mode, out NativeMenuPlayer? illustration);
                hostRenders.Add(new NativeMenuHostRender(host, command, illustration, illustration?.Frame ?? -1));
                }
            }

            private int modeSelBigStart = -1;

            // 原生参考运行态重排：4 模式环（去 BATTLE）、右列三卡放大重排、左槽改 Pfree、箭头缩小。
            // 仅在静止段（standard<60 / stepup 96-179 / dan 216-299）生效，过渡段保持素材包原始滑动。
            private static bool IsModeSelSettledFrame(int frame) =>
                frame < 60 || (frame >= 96 && frame < 180) || (frame >= 216 && frame < 300);

            private static bool IsArenaTexture(string baseName) =>
                baseName is "mode5_open_arena" or "mode5_txt_arena" or "mode_close_battle" or "modedot_5_close"
                    or "modeicon_5" or "battle_rules_nrpick" or "battle_convene_ok" or "date_num_00";

            protected override void Blit(IRenderer renderer)
            {
                if (frame < 0)
                    return;

                for (int i = 0; i < commands.Length; i++)
                {
                    if (source.skippedCommandIds.Contains(commands[i]))
                        continue;

                    while (buffers.Count <= i)
                        buffers.Add(renderer.CreateUniformBuffer<NativeMenuParameters>());

                    int commandId = commands[i];
                    NativeMenuCommand command = source.clip.Commands[commandId];
                    Texture? texture = command.TextureIndex < 0
                        ? renderer.WhitePixel
                        : textures[command.TextureIndex];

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

                    NativeMenuParameters parameters = command.Parameters;

                    bool drawLeftDuplicate = false;
                    string texName = command.TextureIndex >= 0 ? source.clip.Textures[command.TextureIndex] : string.Empty;
                    string baseName = texName[(texName.LastIndexOf('/') + 1)..];
                    Vector4 bounds0 = parameters.Bounds;
                    float cx = bounds0.X + bounds0.Z * 0.5f;
                    if (modeSelBigStart >= 0 && IsModeSelSettledFrame(frame))
                    {
                    if (baseName.StartsWith("coina", StringComparison.OrdinalIgnoreCase) ||
                        baseName.StartsWith("coinb", StringComparison.OrdinalIgnoreCase))
                        continue; // 硬币数字为运行时数值，烘焙占位不参与布局

                    if (IsArenaTexture(baseName) || cx >= 1080f)
                        continue;

                    if (baseName == "mode_waku_l")
                        parameters = RemapCard(parameters, 313f, 578f, 292.5f, 582.5f, 0.80f, 0.92f);
                    else if (baseName == "mode_waku_r")
                        parameters = RemapCard(parameters, 832.35f, 531.55f, 895f, 520f, 0.99f, 0.95f);
                    else if (i >= modeSelBigStart)
                    {
                        if (cx < 150f && frame < 60)
                                continue; // 标准焦点左槽原生显示 PREMIUM FREE（由下方 pfree 左复制提供）
                        if (baseName is "mode1_txt_stamdard" or "mode2_txt_stepup" or "mode3_txt_dan")
                            parameters = RemapCard(parameters, 579.2f, 657.85f, 590f, 775f, 1.068f, 0.907f);
                        else if (baseName == "vipcard_black")
                            parameters = RemapCard(parameters, 734.8f, 639.35f, 740f, 665f, 1.196f, 1.232f);
                        else if (baseName is "modedot_1_open" or "modedot_2_open" or "modedot_3_open")
                            parameters = RemapCard(parameters, 578.2f, 616.45f, 620f, 625f, 0.938f, 1.022f);
                        else
                            parameters = RemapCard(parameters, 554.15f, 599.65f, 587.5f, 563.5f, 0.857f, 0.839f);
                    }
                    else if (cx < 800f)
                        parameters = RemapCard(parameters, 706.2f, 472.5f, 1109f, 537.5f, 1.282f, 1.372f);
                    else if (cx < 950f)
                        parameters = RemapCard(parameters, 879.3f, 440.35f, 1465f, 487.5f, 1.371f, 1.349f);
                    else
                    {
                        parameters = RemapCard(parameters, 1013.6f, 415.65f, 1772.5f, 483.5f, 1.698f, 1.611f);
                        if (frame < 60)
                            drawLeftDuplicate = true; // 标准焦点左槽补 PREMIUM FREE
                    }
                    }
                    else if (cx < 800f)
                        parameters = RemapCard(parameters, 706.2f, 472.5f, 1109f, 537.5f, 1.282f, 1.372f);
                    else if (cx < 950f)
                        parameters = RemapCard(parameters, 879.3f, 440.35f, 1465f, 487.5f, 1.371f, 1.349f);
                    else
                    {
                        parameters = RemapCard(parameters, 1013.6f, 415.65f, 1772.5f, 483.5f, 1.698f, 1.611f);
                        if (frame < 60)
                            drawLeftDuplicate = true; // 标准焦点左槽补 PREMIUM FREE
                    }

                    RectangleF atlas = texture.GetTextureRect();
                    parameters.Atlas = new Vector4(atlas.X, atlas.Y, atlas.Width, atlas.Height);
                    renderer.SetBlend(command.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Mixture);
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

                    if (drawLeftDuplicate)
                    {
                        parameters = RemapCard(command.Parameters, 1013.6f, 415.65f, 31.5f, 570f, 2.145f, 2.042f);
                        bounds = parameters.Bounds;
                        buffers[i].Data = parameters;
                        source.shader.BindUniformBlock("m_AfpParameters", buffers[i]);
                        renderer.DrawQuad(texture, new Quad(bounds.X, bounds.Y, bounds.Z, bounds.W) * DrawInfo.Matrix, colour);
                    }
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
    private readonly record struct NativeMenuHostDefinition(string Name, string NativeTree, int Width, int Height);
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
