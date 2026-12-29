// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.Video;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Platform;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.Skinning;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osu.Game.Storyboards.Drawables;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

public class ManiaBeatmaniaIidxSkinTransformer : SkinTransformer
{
    private const float stable_scale = LegacySkin.STABLE_MAGIC_SCALE_FACTOR; // 1.6f，对齐 LegacyManiaSkinDecoder
    private const float top_letterbox_height = 60f * 0.64f; // 38.4px：1920x1200 stage_dp1p 上下各 60px 黑边在 768 坐标系下的高度（= 10% 半屏）
    private const float iidx_lane_top_1200 = 60f;
    private const float iidx_lane_bottom_1200 = 783f;
    private const float iidx_lane_height_1200 = 723f; // IIBMS utils.lua: 1080 - 357
    private const float iidx_cover_w_1200 = 432f;
    private const float iidx_cover_h_1200 = 724f;

    private static readonly BlendingParameters additive_preserve_alpha = new BlendingParameters
    {
        Source = BlendingType.SrcAlpha,
        Destination = BlendingType.One,
        SourceAlpha = BlendingType.Zero,
        DestinationAlpha = BlendingType.One,
        RGBEquation = BlendingEquation.Add,
        AlphaEquation = BlendingEquation.Add,
    };

    // 原始 skin.ini 数值（x480 基准），输出时严格按 LegacyManiaSkinDecoder 乘 1.6f（HitPosition 为 (480 - clamp(v, 240, 480)) * 1.6f）。
    private static readonly float[] default_16k_widths =
        { 36f, 20.8f, 16f, 20.8f, 16f, 20.8f, 16f, 20.8f, 20.8f, 16f, 20.8f, 16f, 20.8f, 16f, 20.8f, 36f };

    private static readonly float[] default_16k_spacings =
        { 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 55.2f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f };

    private static readonly float[] default_8k_widths =
        { 36f, 20.8f, 16f, 20.8f, 16f, 20.8f, 16f, 20.8f };

    private static readonly float[] default_8k_2p_widths =
        { 20.8f, 16f, 20.8f, 16f, 20.8f, 16f, 20.8f, 36f };

    private static readonly float[] default_8k_wide_widths =
        { 48f, 27.2f, 20.8f, 27.2f, 20.8f, 27.2f, 20.8f, 27.2f };

    private static readonly float[] default_8k_wide_2p_widths =
        { 27.2f, 20.8f, 27.2f, 20.8f, 27.2f, 20.8f, 27.2f, 48f };

    private static readonly float[] default_8k_spacings =
        { 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f };

    private static readonly float[] default_8k_wide_spacings =
        { 1.6f, 1.6f, 1.6f, 1.6f, 1.6f, 1.6f, 1.6f };

    private const float default_raw_hit_position = 289.2f;

    private readonly ISkin sourceSkin;
    private readonly ManiaBeatmap maniaBeatmap;
    private readonly Dictionary<int, ParsedManiaIni> iniConfigs = new Dictionary<int, ParsedManiaIni>();
    private IidxAnimData? cachedAnimData;
    private bool animDataLoaded;

    public ManiaBeatmaniaIidxSkinTransformer(ISkin skin, IBeatmap beatmap)
        : base(skin)
    {
        sourceSkin = skin;
        maniaBeatmap = (ManiaBeatmap)beatmap;
        parseSkinIni();
    }

    public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
    {
        if (lookup is ManiaSkinConfigurationLookup maniaLookup)
        {
            int totalColumns = maniaBeatmap.TotalColumns;
            if (!IsSupportedKeyCount(totalColumns))
                return base.GetConfig<TLookup, TValue>(lookup);

            int col = maniaLookup.ColumnIndex ?? 0;
            iniConfigs.TryGetValue(totalColumns, out var parsed);

            switch (maniaLookup.Lookup)
            {
                case LegacyManiaSkinConfigurationLookups.ColumnWidth:
                {
                    var spCfg = IidxConfigSnapshot.Parse(sourceSkin);
                    bool isSp2P = spCfg.IsSp2P;
                    bool isWide = IsSpKeyCount(totalColumns) && spCfg.IsSpWide;
                    int[] slots = GetPhysicalSlots(totalColumns, isSp2P);
                    if (col >= 0 && col < slots.Length)
                        return SkinUtils.As<TValue>(new Bindable<float>(GetPhysicalSlotWidth1920(totalColumns, slots[col], isSp2P, isWide) * 0.64f));
                    break;
                }

                case LegacyManiaSkinConfigurationLookups.LeftColumnSpacing:
                {
                    var spCfg = IidxConfigSnapshot.Parse(sourceSkin);
                    bool isSp2P = spCfg.IsSp2P;
                    bool isWide = IsSpKeyCount(totalColumns) && spCfg.IsSpWide;
                    int[] slots = GetPhysicalSlots(totalColumns, isSp2P);
                    float val = 0f;
                    if (col > 0 && col < slots.Length)
                    {
                        float prevRight = GetPhysicalSlotLeft1920(totalColumns, slots[col - 1], isSp2P, isWide)
                                        + GetPhysicalSlotWidth1920(totalColumns, slots[col - 1], isSp2P, isWide);
                        float currLeft = GetPhysicalSlotLeft1920(totalColumns, slots[col], isSp2P, isWide);
                        val = (currLeft - prevRight) * 0.64f * 0.5f;
                    }
                    return SkinUtils.As<TValue>(new Bindable<float>(val));
                }

                case LegacyManiaSkinConfigurationLookups.RightColumnSpacing:
                {
                    var spCfg = IidxConfigSnapshot.Parse(sourceSkin);
                    bool isSp2P = spCfg.IsSp2P;
                    bool isWide = IsSpKeyCount(totalColumns) && spCfg.IsSpWide;
                    int[] slots = GetPhysicalSlots(totalColumns, isSp2P);
                    float val = 0f;
                    if (col >= 0 && col + 1 < slots.Length)
                    {
                        float currRight = GetPhysicalSlotLeft1920(totalColumns, slots[col], isSp2P, isWide)
                                        + GetPhysicalSlotWidth1920(totalColumns, slots[col], isSp2P, isWide);
                        float nextLeft = GetPhysicalSlotLeft1920(totalColumns, slots[col + 1], isSp2P, isWide);
                        val = (nextLeft - currRight) * 0.64f * 0.5f;
                    }
                    return SkinUtils.As<TValue>(new Bindable<float>(val));
                }

                case LegacyManiaSkinConfigurationLookups.LeftLineWidth:
                case LegacyManiaSkinConfigurationLookups.RightLineWidth:
                    return SkinUtils.As<TValue>(new Bindable<float>(0f));

                case LegacyManiaSkinConfigurationLookups.HitPosition:
                {
                    // skin.ini 的 HitPosition: 289.2（305.28px）原生按 Mania Stage 垂直位置 -10%（下落区下移 38.4px）标定，
                    // 对应屏幕 y = 806.4 - 305.28 = 501.12（实测红线 496.64..500.48）；Zero(0%) 模式下减 38.4px 落回同一红线。
                    // 真 LIFT：开启 LiftHeight (0..500 千分比) 时同步抬升真实 HitPosition（宿主开启全局覆盖时由宿主接管）。
                    float defaultHitPos = computeDefaultHitPosition768();
                    float laneHeight1200 = IsSpKeyCount(totalColumns) ? IidxConfigSnapshot.Parse(sourceSkin).SpLaneHeight1200 : iidx_lane_height_1200;
                    int liftPermille = IidxCoverConfig.Parse(sourceSkin).LiftHeight;
                    float liftPx768 = liftPermille > 0 ? (laneHeight1200 * (liftPermille / 1000f)) * 0.64f : 0f;
                    return SkinUtils.As<TValue>(new Bindable<float>(defaultHitPos + liftPx768));
                }

                case LegacyManiaSkinConfigurationLookups.StagePaddingTop:
                    return SkinUtils.As<TValue>(new Bindable<float>(isZeroOffsetMode() ? top_letterbox_height : 0f));

                case LegacyManiaSkinConfigurationLookups.StagePaddingBottom:
                    return SkinUtils.As<TValue>(new Bindable<float>(0f));

                case LegacyManiaSkinConfigurationLookups.ShowJudgementLine:
                    return SkinUtils.As<TValue>(new Bindable<bool>(parsed?.ShowJudgementLine ?? false));

                case LegacyManiaSkinConfigurationLookups.ColumnBackgroundColour:
                    return SkinUtils.As<TValue>(new Bindable<Color4>(Color4.Transparent));

                case LegacyManiaSkinConfigurationLookups.ColumnLineColour:
                    return SkinUtils.As<TValue>(new Bindable<Color4>(Color4.Transparent));
            }
        }

        return base.GetConfig<TLookup, TValue>(lookup);
    }

    public override Drawable? GetDrawableComponent(ISkinComponentLookup lookup)
    {
        if (!IsSupportedKeyCount(maniaBeatmap.TotalColumns))
            return base.GetDrawableComponent(lookup);

        switch (lookup)
        {
            // 清空默认规则集 HUD 组件，由用户通过皮肤编辑器按需摆放，避免与自定义布局冲突。
            case GlobalSkinnableContainerLookup containerLookup when containerLookup.Lookup == GlobalSkinnableContainers.MainHUDComponents:
                return new DefaultSkinComponentsContainer(_ => { });

            // 隐藏 osu! 默认判定字（如中间蓝色 GREAT），避免与 NeriHUDHitResultScore 重叠。
            case SkinComponentLookup<HitResult>:
                return Drawable.Empty();

            case ManiaSkinComponentLookup maniaComponent:
                switch (maniaComponent.Component)
                {
                    case ManiaSkinComponents.Note:
                        return new IidxNotePiece(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.HoldNoteHead:
                        return new IidxHoldHeadPiece(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.HoldNoteBody:
                        return new IidxHoldBodyPiece(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.HoldNoteTail:
                        return new IidxHoldTailPiece(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.HitExplosion:
                        return new IidxHitExplosion(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.ColumnBackground:
                        return new IidxLaserColumnBackground(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.StageBackground:
                        return new IidxStageBackground(sourceSkin, isZeroOffsetMode(), maniaBeatmap.TotalColumns, getOrLoadAnimData(), computeDefaultHitPosition768());

                    case ManiaSkinComponents.StageForeground:
                        return new IidxStageForeground(sourceSkin, isZeroOffsetMode(), maniaBeatmap.TotalColumns, getOrLoadAnimData(), computeDefaultHitPosition768());

                    case ManiaSkinComponents.KeyArea:
                        return new IidxKeyLightArea(sourceSkin, maniaBeatmap.TotalColumns);

                    case ManiaSkinComponents.HitTarget:
                        return Drawable.Empty();

                    case ManiaSkinComponents.BarLine:
                        return new IidxBarLine(sourceSkin);
                }

                break;
        }

        return base.GetDrawableComponent(lookup);
    }

    internal static bool IsSupportedKeyCount(int cols)
        => IsSpKeyCount(cols) || IsDpKeyCount(cols);

    internal static bool IsSpKeyCount(int cols)
        => cols is 4 or 5 or 6 or 7 or 8;

    internal static bool IsDpKeyCount(int cols)
        => cols is 10 or 12 or 14 or 16;

    internal static bool Has5KeyCover(int cols)
        => cols is 5 or 6 or 10 or 12;

    private static readonly int[] slots_4k_1p = { 1, 3, 5, 7 };
    private static readonly int[] slots_4k_2p = { 0, 2, 4, 6 };
    private static readonly int[] slots_5k_1p = { 1, 2, 3, 4, 5 };
    private static readonly int[] slots_5k_2p = { 2, 3, 4, 5, 6 };
    private static readonly int[] slots_6k_1p = { 0, 1, 2, 3, 4, 5 };
    private static readonly int[] slots_6k_2p = { 2, 3, 4, 5, 6, 7 };
    private static readonly int[] slots_7k_1p = { 1, 2, 3, 4, 5, 6, 7 };
    private static readonly int[] slots_7k_2p = { 0, 1, 2, 3, 4, 5, 6 };
    private static readonly int[] slots_8k = { 0, 1, 2, 3, 4, 5, 6, 7 };
    private static readonly int[] slots_10k = { 1, 2, 3, 4, 5, 10, 11, 12, 13, 14 };
    private static readonly int[] slots_12k = { 0, 1, 2, 3, 4, 5, 10, 11, 12, 13, 14, 15 };
    private static readonly int[] slots_14k = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 };
    private static readonly int[] slots_16k = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

    private static readonly float[] sp1p_ac_left_1920 = { 0f, 92f, 146f, 188f, 242f, 284f, 338f, 380f };
    private static readonly float[] sp1p_ac_w_1920 = { 90f, 52f, 40f, 52f, 40f, 52f, 40f, 52f };
    private static readonly float[] sp2p_ac_left_1920 = { 0f, 54f, 96f, 150f, 192f, 246f, 288f, 342f };
    private static readonly float[] sp2p_ac_w_1920 = { 52f, 40f, 52f, 40f, 52f, 40f, 52f, 90f };
    private static readonly float[] sp1p_wide_left_1920 = { 0f, 124f, 196f, 252f, 324f, 380f, 452f, 508f };
    private static readonly float[] sp1p_wide_w_1920 = { 120f, 68f, 52f, 68f, 52f, 68f, 52f, 68f };
    private static readonly float[] sp2p_wide_left_1920 = { 0f, 72f, 128f, 200f, 256f, 328f, 384f, 456f };
    private static readonly float[] sp2p_wide_w_1920 = { 68f, 52f, 68f, 52f, 68f, 52f, 68f, 120f };

    internal static int[] GetPhysicalSlots(int cols, bool isSp2P) => cols switch
    {
        4 => isSp2P ? slots_4k_2p : slots_4k_1p,
        5 => isSp2P ? slots_5k_2p : slots_5k_1p,
        6 => isSp2P ? slots_6k_2p : slots_6k_1p,
        7 => isSp2P ? slots_7k_2p : slots_7k_1p,
        8 => slots_8k,
        10 => slots_10k,
        12 => slots_12k,
        14 => slots_14k,
        16 => slots_16k,
        _ => Array.Empty<int>(),
    };

    internal static float GetPhysicalSlotLeft1920(int cols, int slot, bool isSp2P, bool isWide)
    {
        if (IsDpKeyCount(cols))
        {
            if (slot >= 0 && slot <= 7)
                return 459f + sp1p_ac_left_1920[slot];
            if (slot >= 8 && slot <= 15)
                return 1029f + sp2p_ac_left_1920[slot - 8];
            return 0f;
        }

        if (slot < 0 || slot > 7)
            return 0f;

        return isWide
            ? (isSp2P ? sp2p_wide_left_1920[slot] : sp1p_wide_left_1920[slot])
            : (isSp2P ? sp2p_ac_left_1920[slot] : sp1p_ac_left_1920[slot]);
    }

    internal static float GetPhysicalSlotWidth1920(int cols, int slot, bool isSp2P, bool isWide)
    {
        if (IsDpKeyCount(cols))
        {
            if (slot >= 0 && slot <= 7)
                return sp1p_ac_w_1920[slot];
            if (slot >= 8 && slot <= 15)
                return sp2p_ac_w_1920[slot - 8];
            return 0f;
        }

        if (slot < 0 || slot > 7)
            return 0f;

        return isWide
            ? (isSp2P ? sp2p_wide_w_1920[slot] : sp1p_wide_w_1920[slot])
            : (isSp2P ? sp2p_ac_w_1920[slot] : sp1p_ac_w_1920[slot]);
    }

    private static float ComputeStageOffsetXPx(int cols, IidxConfigSnapshot cfg)
    {
        if (!IsSpKeyCount(cols))
            return 0f;

        int[] slots = GetPhysicalSlots(cols, cfg.IsSp2P);
        if (slots.Length == 0)
            return 0f;

        float minLeft = GetPhysicalSlotLeft1920(cols, slots[0], cfg.IsSp2P, cfg.IsSpWide);
        int lastSlot = slots[slots.Length - 1];
        float maxRight = GetPhysicalSlotLeft1920(cols, lastSlot, cfg.IsSp2P, cfg.IsSpWide)
                       + GetPhysicalSlotWidth1920(cols, lastSlot, cfg.IsSp2P, cfg.IsSpWide);
        float midRel = (minLeft + maxRight) * 0.5f;
        return (cfg.SpLaneLeftX1200 + midRel - 960f) * 0.64f;
    }

    private static float resolveStageOffsetXPx(ISkin skin, int cols, IidxConfigSnapshot cfg)
    {
        if (!IsSpKeyCount(cols))
            return 0f;

        float? stageOffX = skin.GetConfig<string, float>($"ez/gameplay/stage_offset_x_px/{cols}")?.Value;
        if (stageOffX.HasValue && float.IsFinite(stageOffX.Value))
            return stageOffX.Value;

        return ComputeStageOffsetXPx(cols, cfg);
    }

    internal static bool IsScratchColumn(int columnIndex, int totalColumns, bool isSp2P = false)
    {
        int[] slots = GetPhysicalSlots(totalColumns, isSp2P);
        if (columnIndex < 0 || columnIndex >= slots.Length)
            return false;

        int physSlot = slots[columnIndex];
        if (IsDpKeyCount(totalColumns))
            return physSlot == 0 || physSlot == 15;
        if (IsSpKeyCount(totalColumns))
            return isSp2P ? physSlot == 7 : physSlot == 0;
        return false;
    }

    internal static string ResolveLaneSuffix(int columnIndex, int totalColumns, bool isSp2P = false)
    {
        int[] slots = GetPhysicalSlots(totalColumns, isSp2P);
        if (columnIndex < 0 || columnIndex >= slots.Length)
            return (columnIndex % 2) == 0 ? "w" : "b";

        int physSlot = slots[columnIndex];
        if (IsDpKeyCount(totalColumns))
        {
            if (physSlot == 0 || physSlot == 15)
                return "s";
            return physSlot <= 7
                ? (physSlot % 2 == 1 ? "w" : "b")
                : (physSlot % 2 == 0 ? "w" : "b");
        }

        if (IsSpKeyCount(totalColumns))
        {
            if (isSp2P)
                return physSlot == 7 ? "s" : (physSlot % 2 == 0 ? "w" : "b");
            return physSlot == 0 ? "s" : (physSlot % 2 == 1 ? "w" : "b");
        }

        return (columnIndex % 2) == 0 ? "w" : "b";
    }

    private bool isZeroOffsetMode()
        => string.Equals(sourceSkin.GetConfig<string, string>("iidx/stage/align")?.Value, "Zero", StringComparison.OrdinalIgnoreCase);

    private float computeDefaultHitPosition768()
    {
        iniConfigs.TryGetValue(maniaBeatmap.TotalColumns, out var parsed);
        float baseHitPos = parsed?.HitPosition ?? convertLegacyHitPosition(default_raw_hit_position);
        if (IsSpKeyCount(maniaBeatmap.TotalColumns) && IidxConfigSnapshot.Parse(sourceSkin).IsSpWide)
            baseHitPos -= 70f * 0.64f;
        return isZeroOffsetMode() ? baseHitPos - top_letterbox_height : baseHitPos;
    }

    private static float[] getLaneLeftXs1200(int totalColumns, IidxConfigSnapshot? cfg = null)
        => IsDpKeyCount(totalColumns) ? new[] { 459f, 1029f } : new[] { cfg?.SpLaneLeftX1200 ?? 75f };

    private static float applySpCenterShift(float x, int totalColumns, IidxConfigSnapshot cfg)
    {
        if (!IsSpKeyCount(totalColumns) || !cfg.SpLaneCentering || cfg.IsSpWide)
            return x;
        if (!cfg.IsSp2P && x < 542f)
            return x + 386f;
        if (cfg.IsSp2P && x > 1378f)
            return x - 386f;
        return x;
    }

    private static float computeSpCenterShiftDelta(int totalColumns, IidxConfigSnapshot cfg)
    {
        if (!IsSpKeyCount(totalColumns) || !cfg.SpLaneCentering || cfg.IsSpWide)
            return 0f;
        return cfg.IsSp2P ? -386f : 386f;
    }

    private static float computeEffectiveLift1200(ISkinSource? skinSource, Ez2ConfigManager? ezConfig, ISkin sourceSkin, float defaultHitPos768)
    {
        float actualHitPos768;
        if (skinSource != null && ezConfig != null)
        {
            actualHitPos768 = ManiaPlayfieldLayoutHelper.GetHitPosition(skinSource, ezConfig);
        }
        else
        {
            int liftPermille = IidxCoverConfig.Parse(sourceSkin).LiftHeight;
            actualHitPos768 = defaultHitPos768 + (iidx_lane_height_1200 * (liftPermille / 1000f)) * 0.64f;
        }

        return (actualHitPos768 - defaultHitPos768) / 0.64f;
    }

    private IidxAnimData? getOrLoadAnimData()
    {
        if (animDataLoaded)
            return cachedAnimData;

        animDataLoaded = true;
        string? mode = sourceSkin.GetConfig<string, string>("iidx/stage/mode")?.Value;
        if (!string.Equals(mode, "Animated", StringComparison.OrdinalIgnoreCase))
            return null;

        byte[]? bin = IsSpKeyCount(maniaBeatmap.TotalColumns)
            ? (sourceSkin.GetConfig<string, byte[]>("iidx/stage/sp_anim_bin")?.Value
               ?? sourceSkin.GetConfig<string, byte[]>("iidx/stage/anim_bin")?.Value)
            : sourceSkin.GetConfig<string, byte[]>("iidx/stage/anim_bin")?.Value;
        if (bin == null || bin.Length < 20)
            return null;

        cachedAnimData = IidxAnimData.Parse(bin, sourceSkin);
        return cachedAnimData;
    }

    private static float convertLegacyHitPosition(float raw)
        => (480f - Math.Clamp(raw, 240f, 480f)) * stable_scale;

    private static float[] scaleArray(float[] raw)
    {
        var result = new float[raw.Length];
        for (int i = 0; i < raw.Length; i++)
            result[i] = raw[i] * stable_scale;
        return result;
    }

    private void parseSkinIni()
    {
        string? iniText = sourceSkin.GetConfig<string, string>("iidx/skin_ini")?.Value;
        if (string.IsNullOrEmpty(iniText))
            return;

        bool inMania = false;
        ParsedManiaIni? current = null;

        foreach (string rawLine in iniText.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
            {
                inMania = line.Equals("[Mania]", StringComparison.OrdinalIgnoreCase);
                current = inMania ? new ParsedManiaIni() : null;
                continue;
            }

            if (!inMania || current == null)
                continue;

            int colon = line.IndexOf(':');
            if (colon <= 0)
                continue;

            string key = line.Substring(0, colon).Trim();
            string val = line.Substring(colon + 1).Trim();

            if (key.Equals("Keys", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out int keys))
            {
                current.Keys = keys;
                iniConfigs[keys] = current;
            }
            else if (key.Equals("ColumnWidth", StringComparison.OrdinalIgnoreCase))
            {
                current.ColumnWidths = parseScaledFloatList(val);
            }
            else if (key.Equals("ColumnSpacing", StringComparison.OrdinalIgnoreCase))
            {
                current.ColumnSpacings = parseScaledFloatList(val);
            }
            else if (key.Equals("HitPosition", StringComparison.OrdinalIgnoreCase)
                     && float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float hp))
            {
                current.HitPosition = convertLegacyHitPosition(hp);
            }
            else if (key.Equals("JudgementLine", StringComparison.OrdinalIgnoreCase)
                     && int.TryParse(val, out int jl))
            {
                current.ShowJudgementLine = jl != 0;
            }
        }
    }

    private static float[] parseScaledFloatList(string csv)
        => csv.Split(',')
              .Select(s => float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f * stable_scale : 0f)
              .ToArray();

    private sealed class ParsedManiaIni
    {
        public int Keys;
        public float[]? ColumnWidths;
        public float[]? ColumnSpacings;
        public float? HitPosition;
        public bool? ShowJudgementLine;
    }

    private partial class IidxNotePiece : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly int totalColumns;

        [Resolved]
        private Column column { get; set; } = null!;

        public IidxNotePiece(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            string suffix = ResolveLaneSuffix(column.Index, totalColumns, IidxConfigSnapshot.ReadIsSp2P(skin));
            Texture? tex = skin.GetTexture($"iidx/note/{suffix}");
            if (tex == null)
                return;

            float lo = IidxConfigSnapshot.Parse(skin).LaneObjectsBrightness;

            InternalChild = new Sprite
            {
                RelativeSizeAxes = Axes.X,
                Height = tex.DisplayHeight * 0.64f,
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Texture = tex,
                Colour = new Color4(lo, lo, lo, 1f),
            };
        }
    }

    private partial class IidxHoldHeadPiece : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly int totalColumns;

        [Resolved]
        private Column column { get; set; } = null!;

        public IidxHoldHeadPiece(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            string suffix = ResolveLaneSuffix(column.Index, totalColumns, IidxConfigSnapshot.ReadIsSp2P(skin));
            Texture? tex = skin.GetTexture($"iidx/hold/head/{suffix}") ?? skin.GetTexture($"iidx/note/{suffix}");
            if (tex == null)
                return;

            float lo = IidxConfigSnapshot.Parse(skin).LaneObjectsBrightness;

            InternalChild = new Sprite
            {
                RelativeSizeAxes = Axes.X,
                Height = tex.DisplayHeight * 0.64f,
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Texture = tex,
                Colour = new Color4(lo, lo, lo, 1f),
            };
        }
    }

    private partial class IidxHoldBodyPiece : CompositeDrawable
    {
        private const int hold_body_frames = 26;
        private const double hold_body_frame_ms = 10.0; // IIBMS notes.lua: divy = 26, cycle = 260ms

        private readonly ISkin skin;
        private readonly int totalColumns;
        private readonly IBindable<bool> isHolding = new Bindable<bool>();
        private readonly IBindable<double?> missingStartTime = new Bindable<double?>();
        private readonly IBindable<ScrollingDirection> direction = new Bindable<ScrollingDirection>();

        private Sprite? inactiveSprite;
        private TextureAnimation? activeAnim;
        private TextureAnimation? damageAnim;
        private TextureAnimation? cnBombAnim;
        private float cnBombMaxAlpha = 1f;
        private float cnBombDx;
        private float cnBombDy;
        private DrawableHoldNote? holdNote;

        [Resolved]
        private Column column { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private DrawableHitObject? drawableObject { get; set; }

        public IidxHoldBodyPiece(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(IScrollingInfo scrollingInfo)
        {
            string suffix = ResolveLaneSuffix(column.Index, totalColumns, IidxConfigSnapshot.ReadIsSp2P(skin));
            float lo = IidxConfigSnapshot.Parse(skin).LaneObjectsBrightness;
            var loCol = new Color4(lo, lo, lo, 1f);
            Texture? inactiveTex = skin.GetTexture($"iidx/hold/body/{suffix}");

            var activeFrames = new List<Texture>(hold_body_frames);
            for (int i = 0; i < hold_body_frames; i++)
            {
                Texture? f = skin.GetTexture($"iidx/hold/body/active/{suffix}/{i}");
                if (f != null)
                    activeFrames.Add(f);
            }

            var damageFrames = new List<Texture>(hold_body_frames);
            for (int i = 0; i < hold_body_frames; i++)
            {
                Texture? f = skin.GetTexture($"iidx/hold/body/damage/{suffix}/{i}");
                if (f != null)
                    damageFrames.Add(f);
            }

            if (inactiveTex != null)
            {
                AddInternal(inactiveSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = inactiveTex,
                    Colour = loCol,
                    Alpha = 1,
                });
            }

            if (activeFrames.Count > 0)
            {
                activeAnim = new TextureAnimation
                {
                    RelativeSizeAxes = Axes.Both,
                    FillMode = FillMode.Stretch,
                    Loop = true,
                    DefaultFrameLength = hold_body_frame_ms,
                    Colour = loCol,
                    Alpha = 0,
                };
                activeAnim.AddFrames(activeFrames);
                AddInternal(activeAnim);
            }

            if (damageFrames.Count > 0)
            {
                damageAnim = new TextureAnimation
                {
                    RelativeSizeAxes = Axes.Both,
                    FillMode = FillMode.Stretch,
                    Loop = true,
                    DefaultFrameLength = hold_body_frame_ms,
                    Colour = loCol,
                    Alpha = 0,
                };
                damageAnim.AddFrames(damageFrames);
                AddInternal(damageAnim);
            }

            // CN/HCN Bomb 长条按住持续循环光效（60Hz, additive_preserve_alpha，不随 BombScale 缩放，遵循 ox/oy/sw/sh 精确舞台居中与 BombAlpha/BombOffsetY）
            string? cnMeta = skin.GetConfig<string, string>($"iidx/cnbomb/meta/{suffix}")?.Value;
            if (!string.IsNullOrEmpty(cnMeta))
            {
                string[] parts = cnMeta.Split('|');
                if (parts.Length >= 3 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int fc) && fc > 0)
                {
                    float fw = float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float vfw) ? vfw : 190f;
                    float fh = float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float vfh) ? vfh : 160f;
                    float ox = parts.Length >= 7 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float vox) ? vox : 0f;
                    float oy = parts.Length >= 7 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float voy) ? voy : 0f;
                    float sw = parts.Length >= 7 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float vsw) && vsw > 0 ? vsw : fw;
                    float sh = parts.Length >= 7 && float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float vsh) && vsh > 0 ? vsh : fh;
                    int bAlpha = parts.Length >= 8 && int.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int vba) ? Math.Clamp(vba, 0, 99) : 0;
                    float bOffY = parts.Length >= 9 && float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float vboy) ? vboy : 0f;

                    cnBombMaxAlpha = 1f - bAlpha / 100f;
                    cnBombDx = ((ox + fw * 0.5f) - sw * 0.5f) * 0.64f;
                    cnBombDy = (((oy + fh * 0.5f) - sh * 0.5f) - (5f + bOffY)) * 0.64f;

                    var cbFrames = new List<Texture>(fc);
                    for (int i = 0; i < fc; i++)
                    {
                        Texture? f = skin.GetTexture($"iidx/cnbomb/frame/{suffix}/{i}");
                        if (f != null)
                            cbFrames.Add(f);
                    }

                    if (cbFrames.Count > 0)
                    {
                        cnBombAnim = new TextureAnimation
                        {
                            Origin = Anchor.Centre,
                            Size = new Vector2(fw * 0.64f, fh * 0.64f),
                            Loop = true,
                            DefaultFrameLength = 1000.0 / 60.0,
                            Blending = additive_preserve_alpha,
                            Colour = loCol,
                            BypassAutoSizeAxes = Axes.Both,
                            Alpha = 0,
                            IsPlaying = false,
                        };
                        cnBombAnim.AddFrames(cbFrames);
                        AddInternal(cnBombAnim);
                    }
                }
            }

            direction.BindTo(scrollingInfo.Direction);
            direction.BindValueChanged(d =>
            {
                if (cnBombAnim != null)
                {
                    bool isUp = d.NewValue == ScrollingDirection.Up;
                    cnBombAnim.Anchor = isUp ? Anchor.TopCentre : Anchor.BottomCentre;
                    cnBombAnim.Position = new Vector2(cnBombDx, isUp ? -cnBombDy : cnBombDy);
                }
            }, true);

            holdNote = drawableObject as DrawableHoldNote;
            if (holdNote != null)
            {
                isHolding.BindTo(holdNote.IsHolding);
                missingStartTime.BindTo(holdNote.MissingStartTime);
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (holdNote != null)
            {
                isHolding.BindValueChanged(_ => updateVisualState());
                missingStartTime.BindValueChanged(_ => updateVisualState(), true);
            }
            else
            {
                if (inactiveSprite != null) inactiveSprite.Alpha = 0;
                if (activeAnim != null)
                {
                    activeAnim.Alpha = 1;
                    activeAnim.IsPlaying = true;
                }
            }
        }

        private void updateVisualState()
        {
            bool holding = isHolding.Value;
            bool missing = !holding && missingStartTime.Value != null;

            if (holding && activeAnim != null)
            {
                if (inactiveSprite != null) inactiveSprite.Alpha = 0;
                if (damageAnim != null) { damageAnim.Alpha = 0; damageAnim.IsPlaying = false; }
                activeAnim.Alpha = 1;
                activeAnim.IsPlaying = true;

                if (cnBombAnim != null)
                {
                    cnBombAnim.Alpha = cnBombMaxAlpha;
                    cnBombAnim.IsPlaying = true;
                }
            }
            else if (missing && damageAnim != null)
            {
                if (inactiveSprite != null) inactiveSprite.Alpha = 0;
                if (activeAnim != null) { activeAnim.Alpha = 0; activeAnim.IsPlaying = false; }
                if (cnBombAnim != null) { cnBombAnim.Alpha = 0; cnBombAnim.IsPlaying = false; }
                damageAnim.Alpha = 1;
                damageAnim.IsPlaying = true;
            }
            else
            {
                if (activeAnim != null) { activeAnim.Alpha = 0; activeAnim.IsPlaying = false; }
                if (damageAnim != null) { damageAnim.Alpha = 0; damageAnim.IsPlaying = false; }
                if (cnBombAnim != null) { cnBombAnim.Alpha = 0; cnBombAnim.IsPlaying = false; }
                if (inactiveSprite != null) inactiveSprite.Alpha = 1;
            }
        }
    }

    private partial class IidxHoldTailPiece : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly int totalColumns;

        [Resolved]
        private Column column { get; set; } = null!;

        public IidxHoldTailPiece(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            string suffix = ResolveLaneSuffix(column.Index, totalColumns, IidxConfigSnapshot.ReadIsSp2P(skin));
            Texture? tex = skin.GetTexture($"iidx/hold/tail/{suffix}") ?? skin.GetTexture($"iidx/note/{suffix}");
            if (tex == null)
                return;

            float lo = IidxConfigSnapshot.Parse(skin).LaneObjectsBrightness;

            InternalChild = new Sprite
            {
                RelativeSizeAxes = Axes.X,
                Height = tex.DisplayHeight * 0.64f,
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Texture = tex,
                Colour = new Color4(lo, lo, lo, 1f),
            };
        }
    }

    private partial class IidxHitExplosion : CompositeDrawable, IHitExplosion
    {
        // IIBMS bomb.lua BOMB_DX（keys 1..7 + scratch）
        private static readonly float[] bomb_dx_dp1 = { -1f, -1f, -1f, 0f, -1f, 0f, 0f, 0f };
        private static readonly float[] bomb_dx_dp2 = { 1f, 1f, 1f, 2f, 1f, 2f, 2f, 1f };
        private static readonly float[] bomb_dx_sp1 = { 2f, 2f, 2f, 2f, 2f, 0f, 3f, 0f };
        private static readonly float[] bomb_dx_sp2 = { -2f, 1f, 1f, 1f, 2f, 1f, 1f, 1f };

        private readonly ISkin skin;
        private readonly int totalColumns;
        private readonly IBindable<ScrollingDirection> direction = new Bindable<ScrollingDirection>();
        private TextureAnimation? animation;
        private float maxAlpha = 1f;
        private float offsetX;
        private float offsetY;

        [Resolved(canBeNull: true)]
        private Column? column { get; set; }

        public IidxHitExplosion(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.Both;
            Blending = additive_preserve_alpha;
        }

        [BackgroundDependencyLoader]
        private void load(IScrollingInfo scrollingInfo)
        {
            var cfg = IidxConfigSnapshot.Parse(skin);
            float lo = cfg.LaneObjectsBrightness;
            float spWidthScale = IsSpKeyCount(totalColumns) ? (cfg.SpLanesW1200 / 432f) : 1f;
            float dxPx = resolveBombDxPx(cfg.IsSp2P) * spWidthScale;

            string? meta = skin.GetConfig<string, string>("iidx/bomb/meta")?.Value;
            if (!string.IsNullOrEmpty(meta))
            {
                string[] parts = meta.Split('|');
                if (parts.Length >= 5 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int frameCount) && frameCount > 0)
                {
                    double frameLength = double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double fl) ? fl : 16.67;
                    float frameW = float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float fw) ? fw : 400f;
                    float frameH = float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float fh) ? fh : 400f;
                    float bombScale = float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float bs) ? bs : 1f;
                    int bombAlpha = parts.Length >= 6 && int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ba) ? Math.Clamp(ba, 0, 99) : 0;
                    float bombOffY = parts.Length >= 7 && float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float boy) ? boy : 0f;

                    maxAlpha = 1f - bombAlpha / 100f;
                    offsetX = dxPx * 0.64f;
                    offsetY = -(5f + bombOffY) * 0.64f;

                    var frames = new List<Texture>(frameCount);
                    for (int i = 0; i < frameCount; i++)
                    {
                        Texture? f = skin.GetTexture($"iidx/bomb/frame/{i}");
                        if (f != null)
                            frames.Add(f);
                    }

                    if (frames.Count > 0)
                    {
                        float scale = 0.64f * bombScale * spWidthScale;
                        animation = new TextureAnimation
                        {
                            Origin = Anchor.Centre,
                            Size = new Vector2(frameW * scale, frameH * scale),
                            Loop = false,
                            DefaultFrameLength = frameLength,
                            Blending = additive_preserve_alpha,
                            Colour = new Color4(lo, lo, lo, 1f),
                            Alpha = 0,
                        };

                        animation.AddFrames(frames);
                        InternalChild = animation;
                    }
                }
            }

            direction.BindTo(scrollingInfo.Direction);
            direction.BindValueChanged(d =>
            {
                if (animation != null)
                {
                    bool isUp = d.NewValue == ScrollingDirection.Up;
                    animation.Anchor = isUp ? Anchor.TopCentre : Anchor.BottomCentre;
                    animation.Position = new Vector2(offsetX, isUp ? -offsetY : offsetY);
                }
            }, true);
        }

        private float resolveBombDxPx(bool isSp2P)
        {
            if (column == null)
                return 0f;

            int[] slots = GetPhysicalSlots(totalColumns, isSp2P);
            if (column.Index < 0 || column.Index >= slots.Length)
                return 0f;

            int physSlot = slots[column.Index];
            if (IsDpKeyCount(totalColumns))
            {
                if (physSlot == 0) return bomb_dx_dp1[7];
                if (physSlot >= 1 && physSlot <= 7) return bomb_dx_dp1[physSlot - 1];
                if (physSlot >= 8 && physSlot <= 14) return bomb_dx_dp2[physSlot - 8];
                if (physSlot == 15) return bomb_dx_dp2[7];
            }
            else if (IsSpKeyCount(totalColumns))
            {
                if (isSp2P)
                {
                    if (physSlot == 7) return bomb_dx_sp2[7];
                    if (physSlot >= 0 && physSlot <= 6) return bomb_dx_sp2[physSlot];
                }
                else
                {
                    if (physSlot == 0) return bomb_dx_sp1[7];
                    if (physSlot >= 1 && physSlot <= 7) return bomb_dx_sp1[physSlot - 1];
                }
            }

            return 0f;
        }

        public void Animate(JudgementResult result)
        {
            if (animation == null || !result.IsHit)
                return;

            animation.ClearTransforms();
            animation.Alpha = maxAlpha;
            animation.Restart();
            animation.Delay(animation.Duration).FadeOut(16);
        }
    }

    private partial class IidxLaserColumnBackground : CompositeDrawable, IKeyBindingHandler<ManiaAction>
    {
        private readonly ISkin skin;
        private readonly int totalColumns;
        private readonly IBindable<ScrollingDirection> direction = new Bindable<ScrollingDirection>();
        private Container lightContainer = null!;
        private Sprite? beamSprite;
        private TextureAnimation? oneshotAnim;

        [Resolved]
        private Column column { get; set; } = null!;

        [Resolved]
        private ISkinSource skinSource { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        public IidxLaserColumnBackground(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(IScrollingInfo scrollingInfo)
        {
            string suffix = ResolveLaneSuffix(column.Index, totalColumns, IidxConfigSnapshot.ReadIsSp2P(skin));
            float hitPos = ManiaPlayfieldLayoutHelper.GetHitPosition(skinSource, ezConfig);
            float lo = IidxConfigSnapshot.Parse(skin).LaneObjectsBrightness;
            var loCol = new Color4(lo, lo, lo, 1f);

            lightContainer = new Container
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Bottom = hitPos },
            };

            // 特例：Lightning (beam04) 一次性 16 帧闪电光柱
            string? oneshotMeta = skin.GetConfig<string, string>($"iidx/laser/oneshot/meta/{suffix}")?.Value;
            if (!string.IsNullOrEmpty(oneshotMeta))
            {
                string[] parts = oneshotMeta.Split('|');
                if (parts.Length >= 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int fc) && fc > 0)
                {
                    float widthRatio = float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float wr) && wr > 0 ? wr : 1f;
                    var frames = new List<Texture>(fc);
                    for (int i = 0; i < fc; i++)
                    {
                        Texture? f = skin.GetTexture($"iidx/laser/oneshot/frame/{suffix}/{i}");
                        if (f != null)
                            frames.Add(f);
                    }

                    if (frames.Count > 0)
                    {
                        oneshotAnim = new TextureAnimation
                        {
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            RelativeSizeAxes = Axes.X,
                            Width = widthRatio,
                            Height = frames[0].DisplayHeight * 0.64f,
                            FillMode = FillMode.Stretch,
                            Loop = false,
                            DefaultFrameLength = 1000.0 / 60.0,
                            Blending = additive_preserve_alpha,
                            Colour = loCol,
                            BypassAutoSizeAxes = Axes.Both,
                            Alpha = 0,
                        };
                        oneshotAnim.AddFrames(frames);
                        lightContainer.Add(oneshotAnim);
                    }
                }
            }

            if (oneshotAnim == null)
            {
                Texture? beamTex = skin.GetTexture($"iidx/laser/{suffix}");
                if (beamTex != null)
                {
                    string? blendStr = skin.GetConfig<string, string>($"iidx/laser/meta/{suffix}")?.Value;
                    bool isAdditive = string.Equals(blendStr, "2", StringComparison.Ordinal);

                    beamSprite = new Sprite
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        RelativeSizeAxes = Axes.X,
                        Width = 1f,
                        Height = beamTex.DisplayHeight * 0.64f,
                        Texture = beamTex,
                        Blending = isAdditive ? additive_preserve_alpha : BlendingParameters.Inherit,
                        Colour = loCol,
                        Alpha = 0,
                    };
                    lightContainer.Add(beamSprite);
                }
            }

            InternalChild = lightContainer;

            direction.BindTo(scrollingInfo.Direction);
            direction.BindValueChanged(d =>
            {
                bool isUp = d.NewValue == ScrollingDirection.Up;
                lightContainer.Anchor = isUp ? Anchor.TopCentre : Anchor.BottomCentre;
                lightContainer.Scale = isUp ? new Vector2(1, -1) : Vector2.One;
            }, true);
        }

        public bool OnPressed(KeyBindingPressEvent<ManiaAction> e)
        {
            if (e.Action != column.Action.Value)
                return false;

            if (oneshotAnim != null)
            {
                oneshotAnim.ClearTransforms();
                oneshotAnim.Alpha = 1f;
                oneshotAnim.Restart();
                oneshotAnim.Delay(oneshotAnim.Duration).FadeOut(16);
                return false;
            }

            if (beamSprite != null)
            {
                // 还原街机 IIDX 60Hz laser 曲线（IIBMS laser.lua arcade_frames）：
                // 按下首帧 (16.7ms) 高度 1/3，随后直接满高 (1.0, 1.0)，绝不与松手收窄叠加。
                beamSprite.ClearTransforms();
                beamSprite.Alpha = 1f;
                beamSprite.Scale = new Vector2(1f, 0.333f);
                beamSprite.Delay(16.7).ScaleTo(Vector2.One);
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<ManiaAction> e)
        {
            if (e.Action != column.Action.Value)
                return;

            if (oneshotAnim != null)
                return;

            if (beamSprite != null)
            {
                // 松手先锁定满高 (1.0, 1.0) 停留 1 帧 (16.7ms)，再 5 帧 (83.3ms) 纯水平向中线收窄并线性淡出。
                beamSprite.ClearTransforms();
                beamSprite.Scale = Vector2.One;
                beamSprite.Alpha = 1f;

                using (beamSprite.BeginDelayedSequence(16.7))
                {
                    beamSprite.ScaleTo(new Vector2(0f, 1f), 83.3);
                    beamSprite.FadeOut(83.3);
                }
            }
        }
    }

    /// <summary>
    /// 14 键实体台面按键灯（读取 layout.ini 的 key1_2p / key2_1p 纵坐标与原生 light_white/black_key.png）。
    /// </summary>
    private partial class IidxKeyLightArea : CompositeDrawable, IKeyBindingHandler<ManiaAction>
    {
        private readonly ISkin skin;
        private readonly int totalColumns;
        private Sprite? keyLight;

        [Resolved]
        private Column column { get; set; } = null!;

        public IidxKeyLightArea(ISkin skin, int totalColumns)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var cfg = IidxConfigSnapshot.Parse(skin);
            if (!cfg.ShowCabinetHud)
                return;

            string suffix = ResolveLaneSuffix(column.Index, totalColumns, IidxConfigSnapshot.ReadIsSp2P(skin));
            if (suffix == "s")
                return;

            bool isBlack = suffix == "b";
            Texture? tex = skin.GetTexture(isBlack ? "iidx/keylight/b" : "iidx/keylight/w");
            if (tex == null)
                return;

            var layout = IidxStageLayout.Parse(skin);
            var anchor = layout.TryGet(isBlack ? "key2_1p" : "key1_2p",
                isBlack ? new AnchorRect(601f, 783f, 48f, 74f, 0f) : new AnchorRect(1025f, 788f, 60f, 90f, 0f));

            // 两种垂直对齐模式下 stageContainer 顶缘相对 Column 顶缘恒为 -38.4px。
            float yInColumn = (anchor.Y + anchor.H * 0.5f) * 0.64f - top_letterbox_height;

            InternalChild = keyLight = new Sprite
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.Centre,
                Y = yInColumn,
                Size = new Vector2(anchor.W * 0.64f, anchor.H * 0.64f),
                Texture = tex,
                Blending = additive_preserve_alpha,
                BypassAutoSizeAxes = Axes.Both,
                Alpha = 0,
            };
        }

        public bool OnPressed(KeyBindingPressEvent<ManiaAction> e)
        {
            if (e.Action == column.Action.Value && keyLight != null)
            {
                keyLight.ClearTransforms();
                keyLight.Alpha = 1f;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<ManiaAction> e)
        {
            if (e.Action == column.Action.Value && keyLight != null)
                keyLight.FadeOut(50, Easing.OutQuad);
        }
    }

    private readonly struct AnchorRect
    {
        public readonly float X;
        public readonly float Y;
        public readonly float W;
        public readonly float H;
        public readonly float Range;

        public AnchorRect(float x, float y, float w, float h, float range)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
            Range = range;
        }
    }

    private sealed class IidxStageLayout
    {
        private readonly Dictionary<string, AnchorRect> map = new Dictionary<string, AnchorRect>(StringComparer.OrdinalIgnoreCase);

        public static IidxStageLayout Parse(ISkin skin)
        {
            var layout = new IidxStageLayout();
            string? text = skin.GetConfig<string, string>("iidx/stage/layout")?.Value;
            if (string.IsNullOrEmpty(text))
                return layout;

            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;

                string key = line.Substring(0, eq).Trim();
                string[] parts = line.Substring(eq + 1).Split(',');
                if (parts.Length < 4)
                    continue;

                if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                    && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float w)
                    && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float h))
                {
                    float range = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ? r : 616f;
                    layout.map[key] = new AnchorRect(x, y, w, h, range);
                }
            }

            return layout;
        }

        public bool Has(string key) => map.ContainsKey(key);

        public AnchorRect TryGet(string key, AnchorRect fallback)
            => map.TryGetValue(key, out var rect) ? rect : fallback;
    }

    private sealed class IidxConfigSnapshot
    {
        public float JudgeScale = 1f;
        public float JudgePositionDy = 0f;
        public string FastSlowMode = "Type A";
        public bool ShowTimingBar = false;
        public string GhostTarget = "My Best -> AAA";
        public bool ShowCabinetHud = true;
        public string ScoreGraphMode = "ON - Right";
        public bool ShowJudgeStats = true;
        public float LaneBrightness = 1f;
        public float LaneObjectsBrightness = 1f;
        public string GrooveGaugeDisplay = "Type A";
        public bool GaugeEvenOnly = true;
        public bool JudgeComboOnly = false;
        public bool JudgeFlicker = true;
        public string JudgeTheme = "default";
        public bool ScratchFastSlow = true;
        public string GhostPosition = "Type A";
        public bool GhostWhiteOnly = false;
        public float IntroSpeed = 1f; // <=0 表示 Instant（跳过进场）
        public string BgaMode = "BG + Storyboard + Video";
        public string BgaAspect = "4:3 (Arcade Default)";
        public string BgaScaling = "Fill & Crop (No Black Bars)";
        public float BgaDarkness = 0f;

        // IIBMS SP 8K 配置桥接
        public string SpPlayerSide = "1P";
        public string SpLaneWidth = "Arcade";
        public bool SpLaneCentering = false;
        public string SpScoreGraph = "ON - Lane";
        public float SpStageOffsetXPx = 0f;

        public bool IsSp2P => string.Equals(SpPlayerSide, "2P", StringComparison.OrdinalIgnoreCase);
        public bool IsSpWide => string.Equals(SpLaneWidth, "Wide", StringComparison.OrdinalIgnoreCase);
        public string SpSideTag => IsSp2P ? "2p" : "1p";
        public float SpLanesW1200 => IsSpWide ? 576f : 432f;
        public float SpLaneLeftX1200 => !IsSpWide
            ? (!IsSp2P ? (SpLaneCentering ? 461f : 75f) : (SpLaneCentering ? 1027f : 1413f))
            : (!IsSp2P ? (SpLaneCentering ? 460f : 75f) : (SpLaneCentering ? 885f : 1270f));
        public float SpLaneBottom1200 => IsSpWide ? 853f : 783f;
        public float SpLaneHeight1200 => IsSpWide ? 793f : 723f;

        public static bool ReadIsSp2P(ISkin skin)
            => string.Equals(skin.GetConfig<string, string>("iidx/sp/player_side")?.Value, "2P", StringComparison.OrdinalIgnoreCase);

        public bool ShowScoreGraph => !string.Equals(ScoreGraphMode, "OFF", StringComparison.OrdinalIgnoreCase);
        public bool IsScoreGraphLeft => string.Equals(ScoreGraphMode, "ON - Left", StringComparison.OrdinalIgnoreCase);
        public bool IsBgaOff => BgaMode.StartsWith("OFF", StringComparison.OrdinalIgnoreCase);
        public bool IsBgaBlackOnly => BgaMode.StartsWith("Black", StringComparison.OrdinalIgnoreCase);
        public bool BgaIncludesStoryboard => BgaMode.Contains("Storyboard", StringComparison.OrdinalIgnoreCase);
        public bool BgaIncludesVideo => BgaMode.Contains("Video", StringComparison.OrdinalIgnoreCase);
        public bool IsBgaSquare => BgaAspect.StartsWith("1:1", StringComparison.OrdinalIgnoreCase);
        public bool IsBgaFullStage => BgaAspect.StartsWith("Full", StringComparison.OrdinalIgnoreCase);

        public FillMode BgaFillMode
        {
            get
            {
                if (BgaScaling.StartsWith("Fit", StringComparison.OrdinalIgnoreCase))
                    return FillMode.Fit;
                if (BgaScaling.StartsWith("Stretch", StringComparison.OrdinalIgnoreCase))
                    return FillMode.Stretch;
                return FillMode.Fill;
            }
        }

        public int FastSlowType => FastSlowMode.ToUpperInvariant() switch
        {
            "TYPE A" => 1,
            "TYPE B" => 2,
            "TYPE C" => 3,
            "1" => 1,
            _ => 0,
        };

        public int GhostPosType => GhostPosition.ToUpperInvariant() switch
        {
            "TYPE A" => 1,
            "TYPE B" => 2,
            "TYPE C" => 3,
            _ => 0,
        };

        public static IidxConfigSnapshot Parse(ISkin skin)
        {
            var cfg = new IidxConfigSnapshot();
            string? meta = skin.GetConfig<string, string>("iidx/judge/meta")?.Value;
            if (string.IsNullOrEmpty(meta))
                return cfg;

            string[] p = meta.Split('|');
            if (p.Length >= 1 && float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float sc))
                cfg.JudgeScale = Math.Clamp(sc, 0.1f, 3.0f);
            if (p.Length >= 2 && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float dy))
                cfg.JudgePositionDy = Math.Clamp(dy, -250f, 500f);
            if (p.Length >= 3 && !string.IsNullOrWhiteSpace(p[2]))
                cfg.FastSlowMode = p[2] == "1" ? "Type A" : p[2] == "0" ? "OFF" : p[2];
            if (p.Length >= 4) cfg.ShowTimingBar = p[3] == "1";
            if (p.Length >= 5 && !string.IsNullOrWhiteSpace(p[4])) cfg.GhostTarget = p[4];
            if (p.Length >= 6) cfg.ShowCabinetHud = p[5] == "1";
            if (p.Length >= 7 && !string.IsNullOrWhiteSpace(p[6]))
                cfg.ScoreGraphMode = p[6] == "1" ? "ON - Right" : p[6] == "0" ? "OFF" : p[6];
            if (p.Length >= 8) cfg.ShowJudgeStats = p[7] == "1";
            if (p.Length >= 9 && float.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float lb))
                cfg.LaneBrightness = Math.Clamp(lb, 0.5f, 1.0f);
            if (p.Length >= 10 && float.TryParse(p[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float lob))
                cfg.LaneObjectsBrightness = Math.Clamp(lob, 0.85f, 1.0f);
            if (p.Length >= 11 && !string.IsNullOrWhiteSpace(p[10])) cfg.GrooveGaugeDisplay = p[10];
            if (p.Length >= 12) cfg.GaugeEvenOnly = p[11] == "1";
            if (p.Length >= 13) cfg.JudgeComboOnly = p[12] == "1";
            if (p.Length >= 14) cfg.JudgeFlicker = p[13] == "1";
            if (p.Length >= 15 && !string.IsNullOrWhiteSpace(p[14])) cfg.JudgeTheme = p[14];
            if (p.Length >= 16) cfg.ScratchFastSlow = p[15] == "1";
            if (p.Length >= 17 && !string.IsNullOrWhiteSpace(p[16])) cfg.GhostPosition = p[16];
            if (p.Length >= 18) cfg.GhostWhiteOnly = p[17] == "1";
            if (p.Length >= 19 && float.TryParse(p[18], NumberStyles.Float, CultureInfo.InvariantCulture, out float isp))
                cfg.IntroSpeed = isp <= 0f ? 0f : Math.Clamp(isp, 1f, 4f);
            if (p.Length >= 20 && !string.IsNullOrWhiteSpace(p[19])) cfg.BgaMode = p[19];
            if (p.Length >= 21 && !string.IsNullOrWhiteSpace(p[20])) cfg.BgaAspect = p[20];
            if (p.Length >= 22 && !string.IsNullOrWhiteSpace(p[21])) cfg.BgaScaling = p[21];
            if (p.Length >= 23 && float.TryParse(p[22], NumberStyles.Float, CultureInfo.InvariantCulture, out float bd))
                cfg.BgaDarkness = Math.Clamp(bd, 0f, 1f);

            string? spSide = skin.GetConfig<string, string>("iidx/sp/player_side")?.Value;
            if (!string.IsNullOrWhiteSpace(spSide))
                cfg.SpPlayerSide = spSide;
            string? spWidth = skin.GetConfig<string, string>("iidx/sp/lane_width")?.Value;
            if (!string.IsNullOrWhiteSpace(spWidth))
                cfg.SpLaneWidth = spWidth;
            cfg.SpLaneCentering = skin.GetConfig<string, bool>("iidx/sp/lane_centering")?.Value ?? false;
            string? spGraph = skin.GetConfig<string, string>("iidx/sp/score_graph")?.Value;
            if (!string.IsNullOrWhiteSpace(spGraph))
                cfg.SpScoreGraph = spGraph;

            float? stageOffX = skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value;
            if (stageOffX.HasValue && float.IsFinite(stageOffX.Value))
                cfg.SpStageOffsetXPx = stageOffX.Value;
            else
                cfg.SpStageOffsetXPx = (cfg.SpLaneLeftX1200 + cfg.SpLanesW1200 * 0.5f - 960f) * 0.64f;

            return cfg;
        }
    }

    #region Native Animation Engine (anim_dp1p.bin + Atlas Cropping + Timeline + Beat Pulse)

    private readonly struct IidxAnimKeyframe
    {
        public readonly float TimeMs;
        public readonly float Cx;
        public readonly float Cy;
        public readonly float W;
        public readonly float H;
        public readonly float RotDeg;
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;
        public readonly byte A;

        public IidxAnimKeyframe(float timeMs, float cx, float cy, float w, float h, float rotDeg, byte r, byte g, byte b, byte a)
        {
            TimeMs = timeMs;
            Cx = cx;
            Cy = cy;
            W = w;
            H = h;
            RotDeg = rotDeg;
            R = r;
            G = g;
            B = b;
            A = a;
        }
    }

    private readonly struct IidxAnimRegion
    {
        public readonly string Name;
        public readonly int PageIdx;
        public readonly int X;
        public readonly int Y;
        public readonly int W;
        public readonly int H;

        public IidxAnimRegion(string name, int pageIdx, int x, int y, int w, int h)
        {
            Name = name;
            PageIdx = pageIdx;
            X = x;
            Y = y;
            W = w;
            H = h;
        }
    }

    private sealed class IidxAnimTrack
    {
        public readonly int RegionIdx;
        public readonly float LoopMs;
        public readonly byte BlendMode;
        public readonly byte Flags;
        public readonly IidxAnimKeyframe[] Keyframes;

        public IidxAnimTrack(int regionIdx, float loopMs, byte blendMode, byte flags, IidxAnimKeyframe[] keyframes)
        {
            RegionIdx = regionIdx;
            LoopMs = loopMs;
            BlendMode = blendMode;
            Flags = flags;
            Keyframes = keyframes;
        }
    }

    private sealed class IidxAnimAnchor
    {
        public readonly string Name;
        public readonly float Tw;
        public readonly float Th;
        public readonly float LoopMs;
        public readonly float Range;
        public readonly int ZOrder;
        public readonly byte BlendMode;
        public readonly IidxAnimKeyframe[] Keyframes;

        public IidxAnimAnchor(string name, float tw, float th, float loopMs, float range, int zOrder, byte blendMode, IidxAnimKeyframe[] keyframes)
        {
            Name = name;
            Tw = tw;
            Th = th;
            LoopMs = loopMs;
            Range = range;
            ZOrder = zOrder;
            BlendMode = blendMode;
            Keyframes = keyframes;
        }
    }

    private sealed class IidxAnimData
    {
        public readonly int BgTrackCount;
        public readonly int EffectorInsertTrackIndex;
        public readonly float MaxIntroMs;
        public readonly string[] Pages;
        public readonly IidxAnimRegion[] Regions;
        public readonly int GaugeNodeCell;
        public readonly int GaugeNodeStride;
        public readonly IidxAnimTrack[] Tracks;
        public readonly Dictionary<string, IidxAnimAnchor> Anchors;

        private readonly Dictionary<string, int> regionIndexByName;
        private readonly ISkin skin;
        private readonly Texture?[] pageTextures;
        private readonly Texture?[] regionTextures;
        private readonly Dictionary<string, Texture?[]> digitStripCache = new Dictionary<string, Texture?[]>(StringComparer.OrdinalIgnoreCase);

        private IidxAnimData(
            ISkin skin,
            int bgTrackCount,
            int effectorInsertTrackIndex,
            float maxIntroMs,
            string[] pages,
            IidxAnimRegion[] regions,
            int gaugeNodeCell,
            int gaugeNodeStride,
            IidxAnimTrack[] tracks,
            Dictionary<string, IidxAnimAnchor> anchors)
        {
            this.skin = skin;
            BgTrackCount = bgTrackCount;
            EffectorInsertTrackIndex = effectorInsertTrackIndex;
            MaxIntroMs = maxIntroMs;
            Pages = pages;
            Regions = regions;
            GaugeNodeCell = gaugeNodeCell;
            GaugeNodeStride = gaugeNodeStride;
            Tracks = tracks;
            Anchors = anchors;

            regionIndexByName = new Dictionary<string, int>(regions.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < regions.Length; i++)
                regionIndexByName[regions[i].Name] = i;

            pageTextures = new Texture?[pages.Length];
            regionTextures = new Texture?[regions.Length];
        }

        public static IidxAnimData? Parse(byte[] bin, ISkin skin)
        {
            try
            {
                using var ms = new MemoryStream(bin, writable: false);
                using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);

                byte[] magic = br.ReadBytes(4);
                if (magic.Length < 4 || magic[0] != (byte)'I' || magic[1] != (byte)'I' || magic[2] != (byte)'D' || magic[3] != (byte)'X')
                    return null;

                ushort version = br.ReadUInt16();
                if (version != 1)
                    return null;

                br.ReadUInt16(); // flags
                int bgTrackCount = br.ReadInt32();
                int efInsertIdx = br.ReadInt32();
                float maxIntroMs = br.ReadSingle();

                int pageCount = br.ReadUInt16();
                var pages = new string[pageCount];
                for (int i = 0; i < pageCount; i++)
                    pages[i] = readStr(br);

                int regionCount = br.ReadUInt16();
                var regions = new IidxAnimRegion[regionCount];
                for (int i = 0; i < regionCount; i++)
                {
                    string name = readStr(br);
                    int p = br.ReadByte();
                    int x = br.ReadInt16();
                    int y = br.ReadInt16();
                    int w = br.ReadInt16();
                    int h = br.ReadInt16();
                    regions[i] = new IidxAnimRegion(name, p, x, y, w, h);
                }

                int gnCell = br.ReadUInt16();
                int gnStride = br.ReadUInt16();

                int trackCount = br.ReadUInt16();
                var tracks = new IidxAnimTrack[trackCount];
                for (int i = 0; i < trackCount; i++)
                {
                    int regIdx = br.ReadInt16();
                    float loopMs = br.ReadSingle();
                    byte blend = br.ReadByte();
                    byte flags = br.ReadByte();
                    int kfCount = br.ReadUInt16();
                    var kfs = readKeyframes(br, kfCount);
                    tracks[i] = new IidxAnimTrack(regIdx, loopMs, blend, flags, kfs);
                }

                int anchorCount = br.ReadUInt16();
                var anchors = new Dictionary<string, IidxAnimAnchor>(anchorCount, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < anchorCount; i++)
                {
                    string name = readStr(br);
                    float tw = br.ReadSingle();
                    float th = br.ReadSingle();
                    float loopMs = br.ReadSingle();
                    float range = br.ReadSingle();
                    int z = br.ReadInt32();
                    byte blend = br.ReadByte();
                    int kfCount = br.ReadUInt16();
                    var kfs = readKeyframes(br, kfCount);
                    anchors[name] = new IidxAnimAnchor(name, tw, th, loopMs, range, z, blend, kfs);
                }

                return new IidxAnimData(skin, bgTrackCount, efInsertIdx, maxIntroMs, pages, regions, gnCell, gnStride, tracks, anchors);
            }
            catch
            {
                return null;
            }
        }

        public Texture? GetRegionTexture(int regionIdx)
        {
            if (regionIdx < 0 || regionIdx >= Regions.Length)
                return null;

            Texture? cached = regionTextures[regionIdx];
            if (cached != null)
                return cached;

            var r = Regions[regionIdx];
            Texture? page = getPageTexture(r.PageIdx);
            if (page == null || r.W <= 0 || r.H <= 0)
                return null;

            int cx = Math.Clamp(r.X, 0, Math.Max(0, page.Width - 1));
            int cy = Math.Clamp(r.Y, 0, Math.Max(0, page.Height - 1));
            int cw = Math.Min(r.W, page.Width - cx);
            int ch = Math.Min(r.H, page.Height - cy);
            if (cw <= 0 || ch <= 0)
                return null;

            Texture cropped = page.Crop(new RectangleF(cx, cy, cw, ch), Axes.None, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            regionTextures[regionIdx] = cropped;
            return cropped;
        }

        public Texture? GetRegionTextureByName(string name)
            => regionIndexByName.TryGetValue(name, out int idx) ? GetRegionTexture(idx) : null;

        public Texture?[]? GetDigitStrip(string regionName)
        {
            if (digitStripCache.TryGetValue(regionName, out var cached))
                return cached;

            if (!regionIndexByName.TryGetValue(regionName, out int idx))
                return null;

            var r = Regions[idx];
            Texture? page = getPageTexture(r.PageIdx);
            if (page == null || r.W < 10 || r.H <= 0)
                return null;

            int cellW = r.W / 10;
            if (cellW <= 0)
                return null;

            var strip = new Texture?[10];
            for (int d = 0; d < 10; d++)
                strip[d] = cropRegionSafe(page, r.X + d * cellW, r.Y, cellW, r.H);

            digitStripCache[regionName] = strip;
            return strip;
        }

        public (Texture? LitRed, Texture? DarkRed) GetGaugeNodeTextures()
        {
            if (!regionIndexByName.TryGetValue("g_gauge_nodes", out int idx))
                return (null, null);

            var r = Regions[idx];
            Texture? page = getPageTexture(r.PageIdx);
            if (page == null)
                return (null, null);

            int cell = Math.Max(1, GaugeNodeCell);
            int stride = Math.Max(cell, GaugeNodeStride);
            // IIBMS GAUGE_COLOR: cyan=0, red=1, orange=2, purple=3; dark = color + 4 (dark red = 5)
            Texture? lit = cropRegionSafe(page, r.X + 1 * stride, r.Y, cell, r.H);
            Texture? dark = cropRegionSafe(page, r.X + 5 * stride, r.Y, cell, r.H);
            return (lit, dark);
        }

        public bool TryGetAnchor(string name, out IidxAnimAnchor anchor)
            => Anchors.TryGetValue(name, out anchor!);

        private Texture? getPageTexture(int pageIdx)
        {
            if (pageIdx < 0 || pageIdx >= Pages.Length)
                return null;

            Texture? tex = pageTextures[pageIdx];
            if (tex != null)
                return tex;

            string pagePath = Pages[pageIdx];
            tex = pagePath.Contains('/') ? skin.GetTexture(pagePath) : skin.GetTexture($"iidx/stage/atlas/{pagePath}");
            pageTextures[pageIdx] = tex;
            return tex;
        }

        private static Texture? cropRegionSafe(Texture page, int x, int y, int w, int h)
        {
            if (page.Width <= 0 || page.Height <= 0 || w <= 0 || h <= 0)
                return null;

            int cx = Math.Clamp(x, 0, page.Width - 1);
            int cy = Math.Clamp(y, 0, page.Height - 1);
            int cw = Math.Min(w, page.Width - cx);
            int ch = Math.Min(h, page.Height - cy);
            if (cw <= 0 || ch <= 0)
                return null;

            return page.Crop(new RectangleF(cx, cy, cw, ch), Axes.None, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
        }

        private static string readStr(BinaryReader br)
        {
            int len = br.ReadUInt16();
            if (len == 0)
                return string.Empty;
            return Encoding.UTF8.GetString(br.ReadBytes(len));
        }

        private static IidxAnimKeyframe[] readKeyframes(BinaryReader br, int count)
        {
            var kfs = new IidxAnimKeyframe[count];
            for (int i = 0; i < count; i++)
            {
                float t = br.ReadSingle();
                float cx = br.ReadSingle();
                float cy = br.ReadSingle();
                float w = br.ReadSingle();
                float h = br.ReadSingle();
                float rot = br.ReadSingle();
                byte r = br.ReadByte();
                byte g = br.ReadByte();
                byte b = br.ReadByte();
                byte a = br.ReadByte();
                kfs[i] = new IidxAnimKeyframe(t, cx, cy, w, h, rot, r, g, b, a);
            }
            return kfs;
        }

        /// <summary>
        /// 按 beatoraja/IIBMS 语义对关键帧时间轴求值：
        /// timeMs &lt; first.TimeMs -> 隐藏；
        /// timeMs &gt; last.TimeMs: loop &lt; 0 -> 隐藏且结束；loop &gt;= last -> 定格且结束；0 &lt;= loop &lt; last -> 永续循环。
        /// </summary>
        public static bool Evaluate(IidxAnimKeyframe[] kfs, float loopMs, double timeMs, ref int cursor, out IidxAnimKeyframe result, out bool settled)
        {
            settled = false;
            int n = kfs.Length;
            if (n == 0)
            {
                result = default;
                settled = true;
                return false;
            }

            if (timeMs < kfs[0].TimeMs)
            {
                result = default;
                return false;
            }

            float lastT = kfs[n - 1].TimeMs;
            double evalT = timeMs;

            if (timeMs >= lastT)
            {
                if (loopMs < 0f)
                {
                    result = default;
                    settled = true;
                    return false;
                }

                if (n == 1 || loopMs >= lastT - 0.5f)
                {
                    result = kfs[n - 1];
                    settled = true;
                    return result.A > 0;
                }

                double period = Math.Max(1.0, lastT - loopMs);
                evalT = loopMs + ((timeMs - loopMs) % period);
                cursor = 0;
            }

            if (n == 1)
            {
                result = kfs[0];
                return result.A > 0;
            }

            if (cursor < 0 || cursor >= n - 1 || evalT < kfs[cursor].TimeMs)
                cursor = 0;

            while (cursor < n - 2 && kfs[cursor + 1].TimeMs <= evalT)
                cursor++;

            var k0 = kfs[cursor];
            var k1 = kfs[cursor + 1];
            float dt = k1.TimeMs - k0.TimeMs;
            if (dt <= 0.0001f)
            {
                result = k1;
                return result.A > 0;
            }

            float u = Math.Clamp((float)((evalT - k0.TimeMs) / dt), 0f, 1f);
            result = new IidxAnimKeyframe(
                (float)evalT,
                k0.Cx + (k1.Cx - k0.Cx) * u,
                k0.Cy + (k1.Cy - k0.Cy) * u,
                k0.W + (k1.W - k0.W) * u,
                k0.H + (k1.H - k0.H) * u,
                k0.RotDeg + (k1.RotDeg - k0.RotDeg) * u,
                (byte)Math.Clamp((int)Math.Round(k0.R + (k1.R - k0.R) * u), 0, 255),
                (byte)Math.Clamp((int)Math.Round(k0.G + (k1.G - k0.G) * u), 0, 255),
                (byte)Math.Clamp((int)Math.Round(k0.B + (k1.B - k0.B) * u), 0, 255),
                (byte)Math.Clamp((int)Math.Round(k0.A + (k1.A - k0.A) * u), 0, 255));

            return result.A > 0;
        }

        /// <summary>
        /// 按 IntroSpeed 映射进场时间轴：
        /// 一次性/定格轨整个进场按 introSpeed 加速（&lt;=0 瞬间定格）；
        /// 永续循环轨仅在进场段（&lt; loopMs）加速，进入循环段后保持 1.0x 原速。
        /// </summary>
        public static double MapIntroTime(double rawMs, float introSpeed, float loopMs, float lastT)
        {
            if (rawMs < 0.0)
                rawMs = 0.0;

            bool isContinuousLoop = loopMs >= 0f && loopMs < lastT - 0.5f;

            if (introSpeed <= 0f)
                return isContinuousLoop ? loopMs + rawMs : Math.Max(lastT + 1.0, 100000.0);

            if (Math.Abs(introSpeed - 1f) < 0.001f)
                return rawMs;

            if (!isContinuousLoop)
                return rawMs * introSpeed;

            double introDuration = loopMs / introSpeed;
            return rawMs < introDuration ? rawMs * introSpeed : loopMs + (rawMs - introDuration);
        }

        public static double ComputeBeatElapsedMs(GameplayState? gs, double nowMs)
        {
            var tp = gs?.Beatmap?.ControlPointInfo?.TimingPointAt(nowMs);
            if (tp == null || tp.BeatLength <= 1.0)
                return 1000.0;

            double diff = nowMs - tp.Time;
            double mod = diff % tp.BeatLength;
            if (mod < 0)
                mod += tp.BeatLength;
            return mod;
        }

        public static (string Mode, int PresetRow) ParseEffectorMeta(ISkin skin)
        {
            string? meta = skin.GetConfig<string, string>("iidx/effector/meta")?.Value;
            if (string.IsNullOrEmpty(meta))
                return ("Beat Pulse", 1);

            string[] parts = meta.Split('|');
            string mode = parts.Length >= 1 && !string.IsNullOrWhiteSpace(parts[0]) ? parts[0] : "Beat Pulse";
            int row = parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? Math.Clamp(r, 0, 26) : 1;
            return (mode, row);
        }
    }

    /// <summary>
    /// 抗负时间 StartTime / 帧卡顿 / Mod 变速 / 跳过开局的实机虚拟进场计时器（对齐 IIBMS options.lua Smooth Anti-Skip）：
    /// - 在 GameplayClockContainer.Reset(startClock: true) 之前保持 0ms，绝不因 0 -> 负 StartTime 跳变而卡死；
    /// - 除以 GameplayClock.Rate（DT/HT）折算为真实毫秒，与宿主 ez/gameplay/intro_lead_in_ms 严格同频；
    /// - 暂停时自动停表；单帧最大步进钳位 50ms 吸收首帧纹理上传卡顿；
    /// - 回放中途快进越过首颗 Note 时立即快进结清进场，避免中途重播进场或弹出 Get Ready。
    /// </summary>
    private struct IidxIntroClock
    {
        private bool initialized;
        private bool hasStarted;
        private double lastClockTime;
        private double elapsedRealMs;

        public double Update(IFrameBasedClock clock, IGameplayClock? gameplayClock, GameplayState? gameplayState)
        {
            double now = clock.CurrentTime;

            if (!initialized)
            {
                initialized = true;
                lastClockTime = now;
                hasStarted = gameplayClock == null || !gameplayClock.IsPaused.Value;
                return elapsedRealMs;
            }

            if (!hasStarted)
            {
                lastClockTime = now;
                if (gameplayClock == null || !gameplayClock.IsPaused.Value)
                    hasStarted = true;
                return elapsedRealMs;
            }

            double dt = now - lastClockTime;
            lastClockTime = now;

            if (gameplayClock != null && gameplayClock.IsPaused.Value)
                return elapsedRealMs;

            if (dt <= 0.0)
                return elapsedRealMs;

            double rate = Math.Abs(gameplayClock?.Rate ?? clock.Rate);
            if (!double.IsFinite(rate) || rate < 0.05)
                rate = 1.0;

            double realDt = dt / rate;

            if (realDt > 500.0)
            {
                double? firstObjTime = gameplayState?.Beatmap?.HitObjects.Count > 0
                    ? gameplayState.Beatmap.HitObjects[0].StartTime
                    : null;

                if (firstObjTime.HasValue && now >= firstObjTime.Value)
                    elapsedRealMs = 100000.0;

                return elapsedRealMs;
            }

            elapsedRealMs += Math.Min(realDt, 50.0);
            return elapsedRealMs;
        }
    }

    private static bool isComboBreakingResult(JudgementResult result)
    {
        if (!result.Type.AffectsCombo())
            return false;

        bool isComboHit = result.IsComboHit ?? result.Type.IsHit();
        return !isComboHit || result.Type.BreaksCombo();
    }

    private static int countComboBreaksFromStatistics(IReadOnlyDictionary<HitResult, int> statistics)
    {
        int breaks = 0;

        foreach (var (hitResult, count) in statistics)
        {
            if (count > 0 && hitResult.BreaksCombo())
                breaks += count;
        }

        return breaks;
    }

    private static bool isFullCombo(ScoreProcessor? scoreProcessor, int recordedComboBreaks)
    {
        if (scoreProcessor == null || recordedComboBreaks > 0)
            return false;

        if (scoreProcessor.Combo.Value <= 0)
            return false;

        if (scoreProcessor.Combo.Value < scoreProcessor.HighestCombo.Value)
            return false;

        foreach (var (hitResult, count) in scoreProcessor.Statistics)
        {
            if (count > 0 && hitResult.BreaksCombo())
                return false;
        }

        return true;
    }

    /// <summary>
    /// 高性能时间轴轨道播放器（BG / FG 共用），基于游标 O(1) 线性插值，一次性/定格轨道播完后立即休眠。
    /// </summary>
    private partial class IidxTimelineTrackLayer : CompositeDrawable
    {
        private readonly IidxAnimData animData;
        private readonly int startIndex;
        private readonly int endIndex;
        private readonly int effectorInsertIndex;
        private readonly IidxEffectorOverlay? effectorOverlay;
        private readonly bool useRealTimeClock;
        private readonly float laneBrightness;
        private readonly float introSpeed;
        private readonly float spCenterShiftX;
        private readonly bool spCenterIs2P;

        private TrackNode[] nodes = Array.Empty<TrackNode>();
        private IidxIntroClock introClock;
        private long lastRealTimestamp;
        private double realTimeElapsedMs;
        private bool realTimeInitialized;
        private int activeCount;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public IidxTimelineTrackLayer(IidxAnimData animData, int startIndex, int endIndex, int effectorInsertIndex, IidxEffectorOverlay? effectorOverlay, bool useRealTimeClock = false, float laneBrightness = 1f, float introSpeed = 1f, float spCenterShiftX = 0f, bool spCenterIs2P = false)
        {
            this.animData = animData;
            this.startIndex = Math.Clamp(startIndex, 0, animData.Tracks.Length);
            this.endIndex = Math.Clamp(endIndex, this.startIndex, animData.Tracks.Length);
            this.effectorInsertIndex = effectorInsertIndex;
            this.effectorOverlay = effectorOverlay;
            this.useRealTimeClock = useRealTimeClock;
            this.laneBrightness = Math.Clamp(laneBrightness, 0.5f, 1f);
            this.introSpeed = useRealTimeClock ? 1f : introSpeed;
            this.spCenterShiftX = spCenterShiftX;
            this.spCenterIs2P = spCenterIs2P;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            int count = endIndex - startIndex;
            var list = new List<TrackNode>(count);
            bool efInserted = false;

            for (int i = startIndex; i < endIndex; i++)
            {
                if (!efInserted && effectorOverlay != null && i == effectorInsertIndex)
                {
                    AddInternal(effectorOverlay);
                    efInserted = true;
                }

                var tr = animData.Tracks[i];
                Texture? tex = animData.GetRegionTexture(tr.RegionIdx);
                if (tex == null || tr.Keyframes.Length == 0)
                    continue;

                var sprite = new Sprite
                {
                    Origin = Anchor.Centre,
                    Texture = tex,
                    Blending = tr.BlendMode == 2 ? additive_preserve_alpha : BlendingParameters.Inherit,
                    Alpha = 0f,
                };
                float trackShiftX = 0f;
                if (spCenterShiftX != 0f)
                {
                    float finCx = tr.Keyframes[tr.Keyframes.Length - 1].Cx;
                    if ((!spCenterIs2P && finCx < 542f) || (spCenterIs2P && finCx > 1378f))
                        trackShiftX = spCenterShiftX;
                }

                AddInternal(sprite);
                list.Add(new TrackNode(tr, sprite, trackShiftX));
            }

            if (!efInserted && effectorOverlay != null)
                AddInternal(effectorOverlay);

            nodes = list.ToArray();
            activeCount = nodes.Length;
        }

        protected override void Update()
        {
            base.Update();

            if (activeCount <= 0)
                return;

            double rawIntroMs;
            if (useRealTimeClock)
            {
                long nowTs = Stopwatch.GetTimestamp();
                if (!realTimeInitialized)
                {
                    lastRealTimestamp = nowTs;
                    realTimeElapsedMs = 0.0;
                    realTimeInitialized = true;
                }
                else
                {
                    double dtMs = (nowTs - lastRealTimestamp) * 1000.0 / Stopwatch.Frequency;
                    lastRealTimestamp = nowTs;
                    if (dtMs > 0.0)
                        realTimeElapsedMs += Math.Min(dtMs, 50.0);
                }

                rawIntroMs = realTimeElapsedMs;
            }
            else
            {
                rawIntroMs = introClock.Update(Clock, gameplayClock, gameplayState);
            }

            for (int i = 0; i < nodes.Length; i++)
            {
                ref var node = ref nodes[i];
                if (node.Settled)
                    continue;

                var kfs = node.Track.Keyframes;
                float lastT = kfs.Length > 0 ? kfs[kfs.Length - 1].TimeMs : 0f;
                double evalMs = IidxAnimData.MapIntroTime(rawIntroMs, introSpeed, node.Track.LoopMs, lastT);
                bool visible = IidxAnimData.Evaluate(kfs, node.Track.LoopMs, evalMs, ref node.Cursor, out var kf, out bool settled);
                if (settled)
                {
                    node.Settled = true;
                    activeCount--;
                }

                if (!visible)
                {
                    if (node.Sprite.Alpha != 0f)
                        node.Sprite.Alpha = 0f;
                    continue;
                }

                float absW = Math.Abs(kf.W);
                float absH = Math.Abs(kf.H);
                if (absW < 0.01f || absH < 0.01f)
                {
                    if (node.Sprite.Alpha != 0f)
                        node.Sprite.Alpha = 0f;
                    continue;
                }

                node.Sprite.Position = new Vector2(kf.Cx + node.ShiftX, kf.Cy);
                node.Sprite.Size = new Vector2(absW, absH);
                node.Sprite.Scale = new Vector2(kf.W < 0f ? -1f : 1f, kf.H < 0f ? -1f : 1f);
                node.Sprite.Rotation = kf.RotDeg;
                bool isLaneSurf = (node.Track.Flags & 2) != 0;
                if (isLaneSurf && laneBrightness < 0.999f)
                {
                    byte lr = (byte)Math.Clamp((int)Math.Round(kf.R * laneBrightness), 0, 255);
                    byte lg = (byte)Math.Clamp((int)Math.Round(kf.G * laneBrightness), 0, 255);
                    byte lb = (byte)Math.Clamp((int)Math.Round(kf.B * laneBrightness), 0, 255);
                    node.Sprite.Colour = new Color4(lr, lg, lb, 255);
                }
                else
                {
                    node.Sprite.Colour = new Color4(kf.R, kf.G, kf.B, 255);
                }
                node.Sprite.Alpha = kf.A / 255f;
            }
        }

        private struct TrackNode
        {
            public readonly IidxAnimTrack Track;
            public readonly Sprite Sprite;
            public readonly float ShiftX;
            public int Cursor;
            public bool Settled;

            public TrackNode(IidxAnimTrack track, Sprite sprite, float shiftX = 0f)
            {
                Track = track;
                Sprite = sprite;
                ShiftX = shiftX;
                Cursor = 0;
                Settled = false;
            }
        }
    }

    /// <summary>
    /// 原生 IIBMS Effector 灯牌（遵循 effect 锚点进场 + RHYTHM 节拍脉冲，精确插入 BG/FG Z 序）。
    /// </summary>
    private partial class IidxEffectorOverlay : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly IidxAnimAnchor anchor;
        private readonly string mode;
        private readonly int presetRow;
        private readonly float introSpeed;

        private Sprite? baseSprite;
        private Sprite? pulseSprite;
        private int cursor;
        private bool introSettled;
        private IidxIntroClock introClock;
        private float anchorEndMs;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public IidxEffectorOverlay(ISkin skin, IidxAnimAnchor anchor, string mode, int presetRow, float introSpeed = 1f)
        {
            this.skin = skin;
            this.anchor = anchor;
            this.mode = mode;
            this.presetRow = presetRow;
            this.introSpeed = introSpeed;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (string.Equals(mode, "Off", StringComparison.OrdinalIgnoreCase) || anchor.Keyframes.Length == 0)
                return;

            Texture? tex = skin.GetTexture($"iidx/stage/effector/{presetRow}");
            if (tex == null)
                return;

            anchorEndMs = anchor.Keyframes[anchor.Keyframes.Length - 1].TimeMs;
            bool isOffPlate = presetRow == 0;

            baseSprite = new Sprite
            {
                Origin = Anchor.Centre,
                Texture = tex,
                Blending = isOffPlate ? BlendingParameters.Inherit : additive_preserve_alpha,
                Alpha = 0f,
            };
            AddInternal(baseSprite);

            if (string.Equals(mode, "Beat Pulse", StringComparison.OrdinalIgnoreCase) && !isOffPlate)
            {
                var fin = anchor.Keyframes[anchor.Keyframes.Length - 1];
                pulseSprite = new Sprite
                {
                    Origin = Anchor.Centre,
                    Texture = tex,
                    Position = new Vector2(fin.Cx, fin.Cy),
                    Size = new Vector2(Math.Abs(fin.W), Math.Abs(fin.H)),
                    Scale = new Vector2(fin.W < 0f ? -1f : 1f, fin.H < 0f ? -1f : 1f),
                    Rotation = fin.RotDeg,
                    Blending = additive_preserve_alpha,
                    Alpha = 0f,
                };
                AddInternal(pulseSprite);
            }
        }

        protected override void Update()
        {
            base.Update();

            if (baseSprite == null)
                return;

            double rawMs = introClock.Update(Clock, gameplayClock, gameplayState);
            double introMs = IidxAnimData.MapIntroTime(rawMs, introSpeed, anchor.LoopMs, anchorEndMs);

            if (!introSettled)
            {
                bool visible = IidxAnimData.Evaluate(anchor.Keyframes, anchor.LoopMs, introMs, ref cursor, out var kf, out bool settled);
                if (settled)
                    introSettled = true;

                if (!visible)
                {
                    baseSprite.Alpha = 0f;
                }
                else
                {
                    bool isOffPlate = presetRow == 0;
                    float alphaScale = string.Equals(mode, "Beat Pulse", StringComparison.OrdinalIgnoreCase) && !isOffPlate
                        ? 205f / 255f
                        : (isOffPlate ? 225f / 255f : 1f);

                    baseSprite.Position = new Vector2(kf.Cx, kf.Cy);
                    baseSprite.Size = new Vector2(Math.Abs(kf.W), Math.Abs(kf.H));
                    baseSprite.Scale = new Vector2(kf.W < 0f ? -1f : 1f, kf.H < 0f ? -1f : 1f);
                    baseSprite.Rotation = kf.RotDeg;
                    baseSprite.Alpha = (kf.A / 255f) * alphaScale;
                }
            }

            if (pulseSprite != null)
            {
                if (introMs < anchorEndMs)
                {
                    pulseSprite.Alpha = 0f;
                }
                else
                {
                    double beatMs = IidxAnimData.ComputeBeatElapsedMs(gameplayState, Clock.CurrentTime);
                    float a = beatMs <= 150.0
                        ? 65f / 255f
                        : beatMs >= 1000.0 ? 0f : (65f / 255f) * (1f - (float)((beatMs - 150.0) / 850.0));
                    pulseSprite.Alpha = a;
                }
            }
        }
    }

    /// <summary>
    /// Lanecover / Hidden+ / Lift / Song-End / Graph BG 配置快照（由 BeatmaniaIidxSkin.csx 的 iidx/cover/meta 透传）。
    /// </summary>
    private sealed class IidxCoverConfig
    {
        public int SuddenPlus = 0;
        public int HiddenPlus = 0;
        public int LiftHeight = 0;
        public bool LanecoverOnSongEnd = true;
        public int GraphBgTransparency = 0;
        public string LanecoverMp4Path = string.Empty;
        public string LiftMp4Path = string.Empty;
        public string GraphBgMp4Path = string.Empty;
        public bool GraphBgEnabled = false;

        public static IidxCoverConfig Parse(ISkin skin)
        {
            var cfg = new IidxCoverConfig();
            string? meta = skin.GetConfig<string, string>("iidx/cover/meta")?.Value;
            if (string.IsNullOrEmpty(meta))
                return cfg;

            string[] p = meta.Split('|');
            if (p.Length >= 1 && int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sp))
                cfg.SuddenPlus = Math.Clamp(sp, 0, 900);
            if (p.Length >= 2 && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp))
                cfg.HiddenPlus = Math.Clamp(hp, 0, 900);
            if (p.Length >= 3 && int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int lh))
                cfg.LiftHeight = Math.Clamp(lh, 0, 500);
            if (p.Length >= 4)
                cfg.LanecoverOnSongEnd = p[3] == "1";
            if (p.Length >= 5 && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gbt))
                cfg.GraphBgTransparency = Math.Clamp(gbt, -200, 55);
            if (p.Length >= 6)
                cfg.LanecoverMp4Path = p[5] ?? string.Empty;
            if (p.Length >= 7)
                cfg.LiftMp4Path = p[6] ?? string.Empty;
            if (p.Length >= 8)
                cfg.GraphBgMp4Path = p[7] ?? string.Empty;
            if (p.Length >= 9)
                cfg.GraphBgEnabled = p[8] == "1";

            return cfg;
        }
    }

    /// <summary>
    /// 静态 .png / 动态 *_anim.mp4（含 poster/ 无缝回退）拉帘媒体容器：
    /// 底层立即绘制静态贴图或 poster 预览图（首帧零黑屏），按需懒启动 Video 循环解码并在解码就绪后无闪烁覆盖；
    /// 若解码失败或文件异常自动回退 poster 静态图；暂停时同步暂停视频。
    /// </summary>
    private partial class IidxCoverMedia : CompositeDrawable
    {
        private readonly Texture? stillTex;
        private readonly string? mp4Path;
        private readonly FillMode fillMode;

        private Video? video;
        private bool videoAttempted;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        public IidxCoverMedia(Texture? stillTex, string? mp4Path, FillMode fillMode = FillMode.Fill)
        {
            this.stillTex = stillTex;
            this.mp4Path = string.IsNullOrWhiteSpace(mp4Path) ? null : mp4Path;
            this.fillMode = fillMode;
            Masking = true;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (stillTex != null)
            {
                AddInternal(new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    FillMode = fillMode,
                    Texture = stillTex,
                });
            }
        }

        public void EnsureVideoActive()
        {
            if (videoAttempted || string.IsNullOrEmpty(mp4Path))
                return;

            videoAttempted = true;

            if (!File.Exists(mp4Path))
                return;

            FileStream? stream = null;
            try
            {
                stream = File.OpenRead(mp4Path);
                var v = new Video(stream, startAtCurrentTime: true)
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    FillMode = fillMode,
                    Loop = true,
                    Clock = new FramedClock(new StopwatchClock(true)),
                    Alpha = 0f,
                };
                video = v;
                AddInternal(v);
            }
            catch
            {
                stream?.Dispose();
                video = null;
            }
        }

        protected override void Update()
        {
            base.Update();

            if (video == null)
                return;

            bool paused = gameplayClock?.IsPaused.Value ?? false;
            if (video.IsPlaying == paused)
                video.IsPlaying = !paused;

            if (video.IsFaulted)
            {
                if (video.Alpha != 0f)
                    video.Alpha = 0f;
            }
            else if (video.FramesProcessed > 0 && video.Alpha != 1f)
            {
                video.Alpha = 1f;
            }
        }
    }

    /// <summary>
    /// 承载轨道底面之上、Note/Laser 之下的 bpm_gra_bar 节拍呼吸光带与 redline_1p/2p 判定红线进场展开（同步跟随真 LIFT）。
    /// </summary>
    private partial class IidxBeatAndRedLineLayer : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly IidxAnimData animData;
        private readonly int totalColumns;
        private readonly float introSpeed;
        private readonly float defaultHitPos768;

        private readonly List<Sprite> graSprites = new List<Sprite>(2);
        private readonly List<RedLineNode> redLines = new List<RedLineNode>(2);
        private Container liftShiftContainer = null!;
        private IidxAnimAnchor? graIntroAnchor;
        private int graIntroCursor;
        private bool graIntroSettled;
        private Bindable<bool>? globalHitPosBindable;
        private Bindable<double>? hitPosBindable;

        private IidxIntroClock introClock;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private ISkinSource? skinSource { get; set; }

        [Resolved(canBeNull: true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        public IidxBeatAndRedLineLayer(ISkin skin, IidxAnimData animData, int totalColumns, float introSpeed, float defaultHitPos768)
        {
            this.skin = skin;
            this.animData = animData;
            this.totalColumns = totalColumns;
            this.introSpeed = introSpeed;
            this.defaultHitPos768 = defaultHitPos768;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(liftShiftContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
            });

            var cfg = IidxConfigSnapshot.Parse(skin);
            string[] sides = IsDpKeyCount(totalColumns) ? new[] { "1p", "2p" } : new[] { cfg.SpSideTag };
            Texture? graTex = animData.GetRegionTextureByName("g_playm_bpm_gra_bar");
            Texture? redTex = animData.GetRegionTextureByName("g_playm_red_line");
            float spBottomShiftY = IsSpKeyCount(totalColumns) ? (cfg.SpLaneBottom1200 - iidx_lane_bottom_1200) : 0f;

            foreach (string side in sides)
            {
                if (!animData.TryGetAnchor($"bpm_gra_{side}", out var graAn) || graAn.Keyframes.Length == 0)
                    continue;

                graIntroAnchor ??= graAn;
                var gFin = graAn.Keyframes[graAn.Keyframes.Length - 1];
                float gCx = applySpCenterShift(gFin.Cx, totalColumns, cfg);
                float gW = IsSpKeyCount(totalColumns) && cfg.IsSpWide ? cfg.SpLanesW1200 : Math.Abs(gFin.W);
                float gCy = gFin.Cy + spBottomShiftY;

                if (graTex != null)
                {
                    var sp = new Sprite
                    {
                        Origin = Anchor.Centre,
                        Position = new Vector2(gCx, gCy),
                        Size = new Vector2(gW, Math.Abs(gFin.H)),
                        Texture = graTex,
                        Blending = additive_preserve_alpha,
                        Alpha = 0f,
                    };
                    graSprites.Add(sp);
                    liftShiftContainer.Add(sp);
                }

                if (redTex != null && animData.TryGetAnchor($"redline_{side}", out var rlAn) && rlAn.Keyframes.Length > 0)
                {
                    var rlFin = rlAn.Keyframes[rlAn.Keyframes.Length - 1];
                    var sp = new Sprite
                    {
                        Origin = Anchor.Centre,
                        Texture = redTex,
                        Alpha = 0f,
                    };
                    redLines.Add(new RedLineNode(rlAn, sp, gCx, gW, Math.Abs(rlFin.W), spBottomShiftY));
                    liftShiftContainer.Add(sp);
                }
            }

            if (ezConfig != null)
            {
                globalHitPosBindable = ezConfig.GetBindable<bool>(Ez2Setting.HitPositionGlobalEnable);
                hitPosBindable = ezConfig.GetBindable<double>(Ez2Setting.HitPosition);
                globalHitPosBindable.BindValueChanged(_ => updateLiftShift());
                hitPosBindable.BindValueChanged(_ => updateLiftShift());
            }

            updateLiftShift();
        }

        private void updateLiftShift()
        {
            float effLift1200 = computeEffectiveLift1200(skinSource, ezConfig, skin, defaultHitPos768);
            liftShiftContainer.Y = -effLift1200;
        }

        protected override void Update()
        {
            base.Update();

            double rawIntroMs = introClock.Update(Clock, gameplayClock, gameplayState);

            // 1. bpm_gra_bar 先随本代 bpm_gra 锚点淡入，展开完成后立即进入节拍脉冲（0ms a=255 -> 700ms a=40）
            if (graSprites.Count > 0)
            {
                float alpha = 0f;
                if (graIntroAnchor != null && !graIntroSettled)
                {
                    float gLastT = graIntroAnchor.Keyframes.Length > 0 ? graIntroAnchor.Keyframes[graIntroAnchor.Keyframes.Length - 1].TimeMs : 0f;
                    double gMs = IidxAnimData.MapIntroTime(rawIntroMs, introSpeed, graIntroAnchor.LoopMs, gLastT);
                    bool visible = IidxAnimData.Evaluate(graIntroAnchor.Keyframes, graIntroAnchor.LoopMs, gMs, ref graIntroCursor, out var gkf, out bool done);
                    if (done)
                        graIntroSettled = true;
                    alpha = visible ? gkf.A / 255f : 0f;
                }
                else
                {
                    if (gameplayState?.Beatmap == null)
                    {
                        alpha = 0.55f;
                    }
                    else
                    {
                        double beatMs = IidxAnimData.ComputeBeatElapsedMs(gameplayState, Clock.CurrentTime);
                        alpha = beatMs >= 700.0
                            ? 40f / 255f
                            : 1f - (float)(beatMs / 700.0) * (215f / 255f);
                    }
                }

                for (int i = 0; i < graSprites.Count; i++)
                    graSprites[i].Alpha = alpha;
            }

            // 2. redline_1p/2p 进场居中拉开动画
            for (int i = 0; i < redLines.Count; i++)
            {
                var node = redLines[i];
                if (node.Settled)
                    continue;

                float rLastT = node.Anchor.Keyframes.Length > 0 ? node.Anchor.Keyframes[node.Anchor.Keyframes.Length - 1].TimeMs : 0f;
                double rMs = IidxAnimData.MapIntroTime(rawIntroMs, introSpeed, node.Anchor.LoopMs, rLastT);
                bool visible = IidxAnimData.Evaluate(node.Anchor.Keyframes, node.Anchor.LoopMs, rMs, ref node.Cursor, out var kf, out bool settled);
                if (settled)
                    node.Settled = true;

                if (!visible)
                {
                    node.Sprite.Alpha = 0f;
                    continue;
                }

                float ratio = node.RlFinalW > 0.01f ? Math.Abs(kf.W) / node.RlFinalW : 1f;
                float w = node.GraFinalW * ratio;
                float h = Math.Abs(kf.H);
                node.Sprite.Position = new Vector2(node.GraFinalCx, kf.Cy + node.OffsetY);
                node.Sprite.Size = new Vector2(w, h);
                node.Sprite.Alpha = kf.A / 255f;
            }
        }

        private sealed class RedLineNode
        {
            public readonly IidxAnimAnchor Anchor;
            public readonly Sprite Sprite;
            public readonly float GraFinalCx;
            public readonly float GraFinalW;
            public readonly float RlFinalW;
            public readonly float OffsetY;
            public int Cursor;
            public bool Settled;

            public RedLineNode(IidxAnimAnchor anchor, Sprite sprite, float graFinalCx, float graFinalW, float rlFinalW, float offsetY = 0f)
            {
                Anchor = anchor;
                Sprite = sprite;
                GraFinalCx = graFinalCx;
                GraFinalW = graFinalW;
                RlFinalW = rlFinalW;
                OffsetY = offsetY;
            }
        }
    }

    #endregion

    /// <summary>
    /// 舞台内置 IIDX BGA 视口层：
    /// 遵循 IIBMS frame.lua 的 movie/movie2/movie3/movie4 锚点（27/28单屏，29~34四屏）或 Full Stage 16:9，
    /// 独立渲染谱面 BG / Video / Storyboard；多屏通过单个 BufferedContainer + CreateView 复用，零重复视频解码。
    /// </summary>
    private partial class IidxBgaLayer : CompositeDrawable
    {
        private readonly IidxAnimData? animData;
        private readonly IidxConfigSnapshot cfg;
        private BufferedContainer? deferredSharedBuffer;
        private List<RectangleF>? deferredSlotRects;
        private int deferredUpdateCount;

        [Resolved(canBeNull: true)]
        private IBindable<WorkingBeatmap>? workingBeatmap { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private OsuConfigManager? osuConfig { get; set; }

        public IidxBgaLayer(IidxAnimData? animData, IidxConfigSnapshot cfg)
        {
            this.animData = animData;
            this.cfg = cfg;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (cfg.IsBgaBlackOnly)
            {
                AddInternal(new Box
                {
                    Position = new Vector2(0f, 60f),
                    Size = new Vector2(1920f, 1080f),
                    Colour = Color4.Black,
                });
                return;
            }

            var slots = resolveSlots();
            Texture? bgTex = null;
            try
            {
                bgTex = workingBeatmap?.Value?.GetBackground();
            }
            catch
            {
            }

            Storyboard? sbToRender = resolveStoryboardToRender();
            bool showBgSprite = bgTex != null && !(sbToRender != null && sbToRender.ReplacesBackground);

            if (!showBgSprite && sbToRender == null)
            {
                AddInternal(new Box
                {
                    Position = new Vector2(0f, 60f),
                    Size = new Vector2(1920f, 1080f),
                    Colour = Color4.Black,
                });
                return;
            }

            BufferedContainer? sharedBuffer = null;
            if (sbToRender != null && slots.Count > 1)
            {
                RectangleF sourceSlot = slots[0];
                sharedBuffer = new BufferedContainer(cachedFrameBuffer: false)
                {
                    Position = new Vector2(sourceSlot.X, sourceSlot.Y),
                    Size = new Vector2(sourceSlot.Width, sourceSlot.Height),
                    Depth = 1f,
                };
                populateSlotVisuals(sharedBuffer, sourceSlot.Width, sourceSlot.Height, bgTex, showBgSprite, sbToRender, cfg.BgaFillMode);

                AddInternal(sharedBuffer);
            }

            AddInternal(new Box
            {
                Position = new Vector2(0f, 60f),
                Size = new Vector2(1920f, 1080f),
                Colour = Color4.Black,
            });

            if (sharedBuffer != null)
            {
                deferredSharedBuffer = sharedBuffer;
                deferredSlotRects = slots;
                return;
            }

            addSlotHosts(slots, null, bgTex, showBgSprite, sbToRender);
        }

        protected override void Update()
        {
            base.Update();

            if (deferredSharedBuffer == null || deferredSlotRects == null)
                return;

            // 视图取样前，共享缓冲源必须先实际绘制至少一帧完成帧缓冲初始化。
            if (++deferredUpdateCount < 2)
                return;

            var slots = deferredSlotRects;
            var sharedBuffer = deferredSharedBuffer;
            deferredSlotRects = null;
            deferredSharedBuffer = null;
            addSlotHosts(slots, sharedBuffer, null, false, null);
        }

        private void addSlotHosts(List<RectangleF> slots, BufferedContainer? sharedBuffer, Texture? bgTex, bool showBgSprite, Storyboard? sbToRender)
        {
            FillMode fillMode = cfg.BgaFillMode;

            for (int i = 0; i < slots.Count; i++)
            {
                var rect = slots[i];
                var slotHost = new Container
                {
                    Position = new Vector2(rect.X, rect.Y),
                    Size = new Vector2(rect.Width, rect.Height),
                    Masking = true,
                };

                if (sharedBuffer != null)
                {
                    slotHost.Add(sharedBuffer.CreateView().With(v =>
                        {
                            v.RelativeSizeAxes = Axes.Both;
                            v.SynchronisedDrawQuad = false;
                        }));
                }
                else
                {
                    populateSlotVisuals(slotHost, rect.Width, rect.Height, bgTex, showBgSprite, sbToRender, fillMode);
                }

                if (cfg.BgaDarkness > 0.001f)
                {
                    slotHost.Add(new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Black,
                        Alpha = cfg.BgaDarkness,
                    });
                }

                AddInternal(slotHost);
            }
        }

        private List<RectangleF> resolveSlots()
        {
            var slots = new List<RectangleF>(4);

            if (cfg.IsBgaFullStage)
            {
                slots.Add(new RectangleF(0f, 60f, 1920f, 1080f));
                return slots;
            }

            if (animData != null)
            {
                foreach (string name in new[] { "movie", "movie2", "movie3", "movie4" })
                {
                    if (!animData.TryGetAnchor(name, out var an) || an.Keyframes.Length == 0)
                        continue;

                    var fin = an.Keyframes[an.Keyframes.Length - 1];
                    float w = Math.Abs(fin.W);
                    float h = Math.Abs(fin.H);
                    if (w <= 1f || h <= 1f)
                        continue;

                    if (cfg.IsBgaSquare)
                    {
                        float side = Math.Min(w, h);
                        w = side;
                        h = side;
                    }

                    slots.Add(new RectangleF(fin.Cx - w * 0.5f, fin.Cy - h * 0.5f, w, h));
                }
            }

            if (slots.Count == 0)
            {
                float w = cfg.IsBgaSquare ? 1080f : 1440f;
                float h = 1080f;
                slots.Add(new RectangleF((1920f - w) * 0.5f, 60f, w, h));
            }

            return slots;
        }

        private Storyboard? resolveStoryboardToRender()
        {
            if ((!cfg.BgaIncludesStoryboard && !cfg.BgaIncludesVideo) || gameplayState?.Storyboard == null)
                return null;

            Storyboard raw = gameplayState.Storyboard;

            if (cfg.BgaIncludesStoryboard)
            {
                if (!raw.HasDrawable)
                    return null;

                bool hostShowsStoryboard = osuConfig?.Get<bool>(OsuSetting.ShowStoryboard) ?? false;
                // 若玩家已在游戏设置中关闭故事板/视频，直接传原对象保留故事板自带音效；
                // 若系统故事板仍处于开启状态，仅剔除 StoryboardSampleInfo 避免音效重叠双响。
                if (!hostShowsStoryboard)
                    return raw;

                return cloneVisualOnly(raw);
            }

            // BG + Video 模式：仅提取 Video 图层的 StoryboardVideo 元素
            var videos = raw.GetLayer("Video").Elements.OfType<StoryboardVideo>().ToList();
            if (videos.Count == 0)
                return null;

            var videoOnly = new Storyboard
            {
                BeatmapInfo = raw.BeatmapInfo,
                Beatmap = raw.Beatmap,
                UseSkinSprites = false,
            };
            var vLayer = videoOnly.GetLayer("Video");
            foreach (var v in videos)
                vLayer.Add(v);
            return videoOnly;
        }

        private static Storyboard? cloneVisualOnly(Storyboard source)
        {
            var copy = new Storyboard
            {
                BeatmapInfo = source.BeatmapInfo,
                Beatmap = source.Beatmap,
                UseSkinSprites = source.UseSkinSprites,
                BackgroundOffset = source.BackgroundOffset,
            };

            bool any = false;
            foreach (var layer in source.Layers)
            {
                var dstLayer = copy.GetLayer(layer.Name);
                dstLayer.VisibleWhenPassing = layer.VisibleWhenPassing;
                dstLayer.VisibleWhenFailing = layer.VisibleWhenFailing;

                foreach (var el in layer.Elements)
                {
                    if (el is StoryboardSampleInfo)
                        continue;

                    dstLayer.Add(el);
                    if (el.IsDrawable)
                        any = true;
                }
            }

            return any ? copy : null;
        }

        private void populateSlotVisuals(Container<Drawable> target, float slotW, float slotH, Texture? bgTex, bool showBgSprite, Storyboard? sb, FillMode fillMode)
        {
            if (showBgSprite && bgTex != null)
            {
                target.Add(new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    FillMode = fillMode,
                    Texture = bgTex,
                });
            }

            if (sb == null)
                return;

            bool onlyVideos = sb.Layers.SelectMany(l => l.Elements).All(e => e is StoryboardVideo);
            float sbNativeW = 480f * (sb.Beatmap.WidescreenStoryboard || onlyVideos ? 16f / 9f : 4f / 3f);
            float sbNativeH = 480f;

            Vector2 sbScale = fillMode switch
            {
                FillMode.Fit => new Vector2(Math.Min(slotW / sbNativeW, slotH / sbNativeH)),
                FillMode.Stretch => new Vector2(slotW / sbNativeW, slotH / sbNativeH),
                _ => new Vector2(Math.Max(slotW / sbNativeW, slotH / sbNativeH)),
            };

            target.Add(new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(sbNativeW, sbNativeH),
                Scale = sbScale,
                Child = new DrawableStoryboard(sb, gameplayState?.Mods),
            });
        }
    }

    private partial class IidxStageBackground : CompositeDrawable
    {
        private const float stage_scale = 0.64f;

        private readonly ISkin skin;
        private readonly bool zeroOffsetMode;
        private readonly int totalColumns;
        private readonly IidxAnimData? animData;
        private readonly float defaultHitPos768;
        private Sprite? turntable1P;
        private Sprite? turntable2P;
        private IidxAnimAnchor? turnAnchor1P;
        private IidxAnimAnchor? turnAnchor2P;
        private int turnCursor1P;
        private int turnCursor2P;
        private bool turnSettled1P;
        private bool turnSettled2P;
        private float turnScaleMultiplier = 1f;
        private IidxIntroClock introClock;
        private bool showTurntable = true;
        private float turntableRpm = 33.3f;
        private float introSpeed = 1f;
        private bool showTurn1P = true;
        private bool showTurn2P = true;
        private float turnShiftX1P;
        private float turnShiftX2P;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public IidxStageBackground(ISkin skin, bool zeroOffsetMode, int totalColumns, IidxAnimData? animData, float defaultHitPos768)
        {
            this.skin = skin;
            this.zeroOffsetMode = zeroOffsetMode;
            this.totalColumns = totalColumns;
            this.animData = animData;
            this.defaultHitPos768 = defaultHitPos768;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Texture? turnTex = skin.GetTexture("iidx/turntable");
            var layout = IidxStageLayout.Parse(skin);
            var cfg = IidxConfigSnapshot.Parse(skin);
            introSpeed = cfg.IntroSpeed;

            float leftX = -474.76f;
            float leftY = 246.74f;
            float rightX = 474.74f;
            float rightY = 246.74f;
            float turnSize = 37.29f;

            string? meta = skin.GetConfig<string, string>("iidx/turntable/meta")?.Value;
            if (!string.IsNullOrEmpty(meta))
            {
                string[] parts = meta.Split('|');
                if (parts.Length >= 7)
                {
                    showTurntable = parts[0] == "1";
                    if (float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float rpm))
                        turntableRpm = rpm;
                    if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float lx))
                        leftX = lx;
                    if (float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float ly))
                        leftY = ly;
                    if (float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float rx))
                        rightX = rx;
                    if (float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float ry))
                        rightY = ry;
                    if (float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float sz) && sz > 0)
                        turnSize = sz;
                }
            }

            float stageOffsetY = zeroOffsetMode ? 0f : -top_letterbox_height;
            float stageOffsetX = IsSpKeyCount(totalColumns) ? -resolveStageOffsetXPx(skin, totalColumns, cfg) : 0f;
            float spCenterShiftX = computeSpCenterShiftDelta(totalColumns, cfg);
            showTurn1P = !IsSpKeyCount(totalColumns) || !cfg.IsSp2P;
            showTurn2P = !IsSpKeyCount(totalColumns) || cfg.IsSp2P;

            if (animData != null)
            {
                // 完整原生动画模式：1920x1200 容器，上下 60px 黑边 + 中间透明透出 BGA + BG 时间轴 + 节拍光带/判定红线 + 锚点联动转盘
                var stageContainer = new Container
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    X = stageOffsetX,
                    Y = stageOffsetY,
                    Size = new Vector2(1920f, 1200f),
                    Scale = new Vector2(stage_scale),
                    BypassAutoSizeAxes = Axes.Both,
                };

                // 上下 60px Letterbox 黑边（保持与 1920x1200 stage_dp1p.png 一致，中间 1920x1080 镂空留给 BGA）
                stageContainer.Add(new Box { Position = new Vector2(0f, 0f), Size = new Vector2(1920f, 60f), Colour = Color4.Black });
                stageContainer.Add(new Box { Position = new Vector2(0f, 1140f), Size = new Vector2(1920f, 60f), Colour = Color4.Black });

                if (!cfg.IsBgaOff)
                    stageContainer.Add(new IidxBgaLayer(animData, cfg));

                IidxEffectorOverlay? bgEffector = null;
                if (animData.EffectorInsertTrackIndex <= animData.BgTrackCount && animData.TryGetAnchor("effect", out var efAnchor))
                {
                    var (efMode, efRow) = IidxAnimData.ParseEffectorMeta(skin);
                    if (!string.Equals(efMode, "Off", StringComparison.OrdinalIgnoreCase))
                        bgEffector = new IidxEffectorOverlay(skin, efAnchor, efMode, efRow, cfg.IntroSpeed);
                }

                stageContainer.Add(new IidxTimelineTrackLayer(animData, 0, animData.BgTrackCount, animData.EffectorInsertTrackIndex, bgEffector, useRealTimeClock: false, laneBrightness: cfg.LaneBrightness, introSpeed: cfg.IntroSpeed, spCenterShiftX: spCenterShiftX, spCenterIs2P: cfg.IsSp2P));
                stageContainer.Add(new IidxBeatAndRedLineLayer(skin, animData, totalColumns, cfg.IntroSpeed, defaultHitPos768));

                if (showTurn1P && animData.TryGetAnchor("turn_1p", out var t1) && t1.Keyframes.Length > 0)
                {
                    turnAnchor1P = t1;
                    var t1Fin = t1.Keyframes[t1.Keyframes.Length - 1];
                    float baseDia = Math.Max(1f, Math.Abs(t1Fin.W));
                    turnScaleMultiplier = turnSize / baseDia;
                    turnShiftX1P = applySpCenterShift(t1Fin.Cx, totalColumns, cfg) - t1Fin.Cx;
                }

                if (showTurn2P && animData.TryGetAnchor("turn_2p", out var t2) && t2.Keyframes.Length > 0)
                {
                    turnAnchor2P = t2;
                    var t2Fin = t2.Keyframes[t2.Keyframes.Length - 1];
                    if (turnAnchor1P == null)
                    {
                        float baseDia = Math.Max(1f, Math.Abs(t2Fin.W));
                        turnScaleMultiplier = turnSize / baseDia;
                    }
                    turnShiftX2P = applySpCenterShift(t2Fin.Cx, totalColumns, cfg) - t2Fin.Cx;
                }

                stageContainer.Add(turntable1P = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(960f + leftX + turnShiftX1P, 600f + leftY),
                    Size = new Vector2(turnSize),
                    Texture = turnTex,
                    Alpha = 0f,
                });

                stageContainer.Add(turntable2P = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(960f + rightX + turnShiftX2P, 600f + rightY),
                    Size = new Vector2(turnSize),
                    Texture = turnTex,
                    Alpha = 0f,
                });

                InternalChild = stageContainer;
                return;
            }

            // 轻量化静态整图模式（保持原有逻辑 100% 不变）
            Texture? stageTex = skin.GetTexture("iidx/stage");
            Vector2 stageSize = stageTex != null
                ? new Vector2(stageTex.DisplayWidth, stageTex.DisplayHeight)
                : new Vector2(1920f, 1200f);

            var staticContainer = new Container
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                X = stageOffsetX,
                Y = stageOffsetY,
                Size = stageSize,
                Scale = new Vector2(stage_scale),
                BypassAutoSizeAxes = Axes.Both,
            };

            if (!cfg.IsBgaOff)
                staticContainer.Add(new IidxBgaLayer(animData: null, cfg));

            staticContainer.AddRange(new Drawable[]
            {
                new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Texture = stageTex,
                },
                turntable1P = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(leftX, leftY),
                    Size = new Vector2(turnSize),
                    Texture = turnTex,
                    Alpha = showTurntable && showTurn1P ? 1 : 0,
                },
                turntable2P = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(rightX, rightY),
                    Size = new Vector2(turnSize),
                    Texture = turnTex,
                    Alpha = showTurntable && showTurn2P ? 1 : 0,
                },
            });

            if (cfg.ShowCabinetHud || cfg.ShowScoreGraph || cfg.ShowJudgeStats)
                staticContainer.Add(new IidxCabinetTelemetryLayer(skin, layout, cfg, animData: null, totalColumns: totalColumns));

            InternalChild = staticContainer;
        }

        protected override void Update()
        {
            base.Update();

            if (animData != null)
            {
                double introMs = introClock.Update(Clock, gameplayClock, gameplayState);
                if (showTurn1P)
                    updateAnchoredTurntable(turntable1P, turnAnchor1P, introMs, ref turnCursor1P, ref turnSettled1P, turnShiftX1P);
                else if (turntable1P != null)
                    turntable1P.Alpha = 0f;

                if (showTurn2P)
                    updateAnchoredTurntable(turntable2P, turnAnchor2P, introMs, ref turnCursor2P, ref turnSettled2P, turnShiftX2P);
                else if (turntable2P != null)
                    turntable2P.Alpha = 0f;
            }

            if (!showTurntable || turntable1P == null || turntable2P == null || Math.Abs(turntableRpm) < 0.01f)
                return;

            double frameElapsed = Clock.ElapsedFrameTime;
            if (Math.Abs(frameElapsed) > 500.0)
                return;

            float deltaDeg = (float)(frameElapsed * turntableRpm * 0.006);
            if (showTurn1P)
                turntable1P.Rotation = (turntable1P.Rotation + deltaDeg) % 360f;
            if (showTurn2P)
                turntable2P.Rotation = (turntable2P.Rotation + deltaDeg) % 360f;
        }

        private void updateAnchoredTurntable(Sprite? sp, IidxAnimAnchor? anchor, double introMs, ref int cursor, ref bool settled, float shiftX = 0f)
        {
            if (sp == null)
                return;

            if (!showTurntable)
            {
                sp.Alpha = 0f;
                return;
            }

            if (anchor == null)
            {
                sp.Alpha = 1f;
                return;
            }

            if (settled)
                return;

            float lastT = anchor.Keyframes.Length > 0 ? anchor.Keyframes[anchor.Keyframes.Length - 1].TimeMs : 0f;
            double evalMs = IidxAnimData.MapIntroTime(introMs, introSpeed, anchor.LoopMs, lastT);
            bool visible = IidxAnimData.Evaluate(anchor.Keyframes, anchor.LoopMs, evalMs, ref cursor, out var kf, out bool done);
            if (done)
                settled = true;

            if (!visible)
            {
                sp.Alpha = 0f;
                return;
            }

            sp.Position = new Vector2(kf.Cx + shiftX, kf.Cy);
            sp.Size = new Vector2(Math.Abs(kf.W) * turnScaleMultiplier, Math.Abs(kf.H) * turnScaleMultiplier);
            sp.Alpha = kf.A / 255f;
        }
    }

    /// <summary>
    /// 承载不依赖开局动画的静态锚点机台实时元件（全部位于 1920x1200 舞台容器坐标系内）：
    /// Hard 50格红血槽、血量 %、EX Score、MaxCombo、BPM/Min/Max、Hi-Speed、左右进度游标、左上分数柱状图、左下判定统计。
    /// </summary>
    private partial class IidxCabinetTelemetryLayer : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly IidxStageLayout layout;
        private readonly IidxConfigSnapshot cfg;
        private readonly IidxAnimData? animData;
        private readonly int totalColumns;
        private bool isSp => IsSpKeyCount(totalColumns);
        private string sideTag => isSp ? cfg.SpSideTag : "1p";
        private bool gaugeReverse => isSp && cfg.IsSp2P;

        private readonly Texture?[] scoreDigits = new Texture?[10];
        private readonly Texture?[] bpmDigits = new Texture?[10];
        private readonly Texture?[] bpmsDigits = new Texture?[10];
        private readonly Texture?[] ggDigits = new Texture?[10];
        private readonly Texture?[] hsDigits = new Texture?[10];
        private readonly Texture?[] judgeDigits = new Texture?[10];
        private Texture? ggOneTex;

        private Container? gaugeLitClip;
        private Sprite[]? gaugeNodeSprites;
        private Texture? gaugeLitNodeTex;
        private Texture? gaugeDarkNodeTex;
        private int lastGaugeBlinkPhase = -1;
        private Sprite?[]? percentSprites;
        private Box? percentDashBox;
        private Sprite?[]? scoreSprites;
        private Sprite?[]? maxComboSprites;
        private Sprite?[]? bpmSprites;
        private Sprite?[]? bpmMinSprites;
        private Sprite?[]? bpmMaxSprites;
        private Sprite?[]? hsSprites;
        private Sprite? musicPoint1P;
        private Sprite? musicPoint2P;
        private AnchorRect musicRect1P;
        private AnchorRect musicRect2P;
        private IidxAnimAnchor? musicAnchor1P;
        private IidxAnimAnchor? musicAnchor2P;
        private int musicCursor1P;
        private int musicCursor2P;
        private bool musicIntroDone1P;
        private bool musicIntroDone2P;

        private Container? graphRootContainer;
        private bool graphIntroDone;
        private readonly List<AnchoredSlot> anchoredSlots = new List<AnchoredSlot>();
        private readonly Dictionary<Sprite, AnchoredSlot> digitSlots = new Dictionary<Sprite, AnchoredSlot>();
        private IidxIntroClock introClock;

        // 原生 IIBMS/IIDX 分数柱状图（graph_0.png，DP 左侧 386x1080；含灰底终局框 rog+waku 与亮色实时幽灵柱）
        private Container? graphNowBarClip;
        private Container? graphBestFrameClip;
        private Container? graphBestBarClip;
        private Container? graphTargetFrameClip;
        private Container? graphTargetBarClip;
        private Sprite? graphLineAaa;
        private Sprite? graphLineAa;
        private Sprite? graphLineA;
        private readonly Sprite?[] graphMyScoreDigits = new Sprite?[4];
        private readonly Sprite?[] graphTargetScoreDigits = new Sprite?[4];
        private readonly Texture?[] graphScoDigits = new Texture?[10];

        // 原生 IIBMS/IIDX 判定统计面板（judge_auto.png 280x142 + judge_num0..9）
        private Sprite?[][]? statRows;

        private double beatmapStartTime;
        private double beatmapEndTime = 1;
        private int totalJudgableMaxEx = 1;
        private int pbFinalEx;
        private int minBpm;
        private int maxBpm;

        private int lastHealthCells = -1;
        private int lastHealthPct = -1;
        private int lastExScore = -1;
        private int lastMaxCombo = -1;
        private int lastBpm = -1;
        private int lastHsCode = -1;
        private int fastCount;
        private int slowCount;
        private bool statsDirty = true;

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private HealthProcessor? healthProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private IScrollingInfo? scrollingInfo { get; set; }

        [Resolved(canBeNull: true)]
        private RealmAccess? realm { get; set; }

        public IidxCabinetTelemetryLayer(ISkin skin, IidxStageLayout layout, IidxConfigSnapshot cfg, IidxAnimData? animData = null, int totalColumns = 16)
        {
            this.skin = skin;
            this.layout = layout;
            this.cfg = cfg;
            this.animData = animData;
            this.totalColumns = totalColumns;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            string stageName = skin.GetConfig<string, string>("iidx/stage/name")?.Value ?? string.Empty;
            bool useHs27 = stageName.StartsWith("27 ", StringComparison.OrdinalIgnoreCase)
                           || stageName.StartsWith("29 ", StringComparison.OrdinalIgnoreCase)
                           || stageName.StartsWith("BPL S2", StringComparison.OrdinalIgnoreCase);

            Texture?[]? atlasScore = animData?.GetDigitStrip("g_num_score");
            Texture?[]? atlasBpm = animData?.GetDigitStrip("g_num_bpm");
            Texture?[]? atlasBpms = animData?.GetDigitStrip("g_num_bpms");
            Texture?[]? atlasGg = animData?.GetDigitStrip("g_num_gg");
            Texture?[]? atlasHs = animData?.GetDigitStrip(useHs27 ? "g_num_hs27" : "g_num_hs28")
                                  ?? animData?.GetDigitStrip("g_num_hs28")
                                  ?? animData?.GetDigitStrip("g_num_hs27");
            Texture?[]? atlasJudge = animData?.GetDigitStrip("g_num_judge");
            ggOneTex = animData?.GetRegionTextureByName("g_gg_one");

            for (int i = 0; i < 10; i++)
            {
                Texture? fbBpm = skin.GetTexture($"iidx/digit/bpm/{i}");
                Texture? fbBpms = skin.GetTexture($"iidx/digit/bpms/{i}");
                Texture? fbGg = skin.GetTexture($"iidx/digit/gg/{i}");
                Texture? fbJudge = skin.GetTexture($"iidx/digit/judge/{i}");

                bpmDigits[i] = atlasBpm?[i] ?? fbBpm;
                scoreDigits[i] = atlasScore?[i] ?? bpmDigits[i];
                bpmsDigits[i] = atlasBpms?[i] ?? fbBpms;
                ggDigits[i] = atlasGg?[i] ?? fbGg;
                hsDigits[i] = atlasHs?[i] ?? bpmsDigits[i];
                judgeDigits[i] = atlasJudge?[i] ?? fbJudge;
                graphScoDigits[i] = skin.GetTexture($"iidx/graph/sco/{i}");
            }

            if (cfg.ShowCabinetHud)
            {
                bool showGaugeBar = string.Equals(cfg.GrooveGaugeDisplay, "Type A", StringComparison.OrdinalIgnoreCase);
                bool showGaugeNum = !string.Equals(cfg.GrooveGaugeDisplay, "Type C", StringComparison.OrdinalIgnoreCase);

                // 1. 50 格纯红 Hard Groove Gauge（Animated 模式下优先使用图集原生 g_gauge_nodes 50 格+尾格闪烁；SP 2P 反向填充）
                string ggKey = $"gg_bar_{sideTag}";
                if (showGaugeBar && (layout.Has(ggKey) || (animData != null && animData.Anchors.ContainsKey(ggKey))))
                {
                    var r = layout.TryGet(ggKey, new AnchorRect(736, 944, 449, 30, 0));
                    float ggShiftX = applySpCenterShift(r.X + r.W * 0.5f, totalColumns, cfg) - (r.X + r.W * 0.5f);
                    Container? gaugeContainer = null;

                    if (animData != null)
                    {
                        var (litTex, darkTex) = animData.GetGaugeNodeTextures();
                        if (litTex != null && darkTex != null)
                        {
                            gaugeLitNodeTex = litTex;
                            gaugeDarkNodeTex = darkTex;
                            gaugeContainer = new Container
                            {
                                Position = new Vector2(r.X + ggShiftX, r.Y),
                                Size = new Vector2(r.W, r.H),
                                Alpha = 0f,
                            };
                            gaugeNodeSprites = new Sprite[50];
                            for (int i = 0; i < 50; i++)
                            {
                                int visualIdx = gaugeReverse ? (49 - i) : i;
                                var nodeSp = new Sprite
                                {
                                    RelativePositionAxes = Axes.X,
                                    RelativeSizeAxes = Axes.Both,
                                    X = visualIdx / 50f,
                                    Width = 1f / 50f,
                                    Texture = litTex,
                                };
                                gaugeNodeSprites[i] = nodeSp;
                                gaugeContainer.Add(nodeSp);
                            }

                            AddInternal(gaugeContainer);
                            registerAnchorTarget(gaugeContainer, ggKey, isDigit: false, offsetX: ggShiftX);
                        }
                    }

                    if (gaugeContainer == null)
                    {
                        Texture? gaugeTex = skin.GetTexture("iidx/gauge/hard");
                        if (gaugeTex != null)
                        {
                            gaugeContainer = new Container
                            {
                                Position = new Vector2(r.X + ggShiftX, r.Y),
                                Size = new Vector2(r.W, r.H),
                                Alpha = animData != null ? 0f : 1f,
                                Children = new Drawable[]
                                {
                                    new Sprite
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Texture = gaugeTex,
                                        Colour = new Color4(0.18f, 0.04f, 0.04f, 1f),
                                        Alpha = 0.55f,
                                    },
                                    gaugeLitClip = new Container
                                    {
                                        Anchor = gaugeReverse ? Anchor.TopRight : Anchor.TopLeft,
                                        Origin = gaugeReverse ? Anchor.TopRight : Anchor.TopLeft,
                                        RelativeSizeAxes = Axes.Both,
                                        Width = 1f,
                                        Masking = true,
                                        Child = new Sprite
                                        {
                                            Anchor = gaugeReverse ? Anchor.TopRight : Anchor.TopLeft,
                                            Origin = gaugeReverse ? Anchor.TopRight : Anchor.TopLeft,
                                            Size = new Vector2(r.W, r.H),
                                            Texture = gaugeTex,
                                        },
                                    },
                                },
                            };
                            AddInternal(gaugeContainer);
                            registerAnchorTarget(gaugeContainer, ggKey, isDigit: false, offsetX: ggShiftX);
                        }
                    }
                }

                // 2. 血量百分比 3 位数字（Type A/B 显示数字，Type C 在数字包围盒中央显示白色横杠）
                string pctKey0 = $"percent_{sideTag}_0";
                if (showGaugeNum)
                {
                    if (layout.Has(pctKey0) || (animData != null && animData.Anchors.ContainsKey(pctKey0)))
                        percentSprites = buildAnchoredDigits(new[] { $"percent_{sideTag}_2", $"percent_{sideTag}_1", pctKey0 }, ggDigits);
                }
                else
                {
                    buildGaugeTypeCDash();
                }

                // 3. EX Score 4 位数字 & MaxCombo 4 位数字（如 27 HEROIC VERSE）
                string scoreKey0 = $"score_{sideTag}_0001";
                if (layout.Has(scoreKey0) || (animData != null && animData.Anchors.ContainsKey(scoreKey0)))
                    scoreSprites = buildAnchoredDigits(new[] { $"score_{sideTag}_1000", $"score_{sideTag}_0100", $"score_{sideTag}_0010", scoreKey0 }, scoreDigits);

                string mcKey0 = $"maxcombo_{sideTag}_0001";
                if (layout.Has(mcKey0) || (animData != null && animData.Anchors.ContainsKey(mcKey0)))
                    maxComboSprites = buildAnchoredDigits(new[] { $"maxcombo_{sideTag}_1000", $"maxcombo_{sideTag}_0100", $"maxcombo_{sideTag}_0010", mcKey0 }, scoreDigits);

                // 4. 当前 BPM / Min BPM / Max BPM
                if (layout.Has("bpm_001") || (animData != null && animData.Anchors.ContainsKey("bpm_001")))
                    bpmSprites = buildAnchoredDigits(new[] { "bpm_100", "bpm_010", "bpm_001" }, bpmDigits);

                if (layout.Has("bpm_min_001") || (animData != null && animData.Anchors.ContainsKey("bpm_min_001")))
                    bpmMinSprites = buildAnchoredDigits(new[] { "bpm_min_100", "bpm_min_010", "bpm_min_001" }, bpmsDigits);

                if (layout.Has("bpm_max_001") || (animData != null && animData.Anchors.ContainsKey("bpm_max_001")))
                    bpmMaxSprites = buildAnchoredDigits(new[] { "bpm_max_100", "bpm_max_010", "bpm_max_001" }, bpmsDigits);

                // 5. Hi-Speed 4 位数字（hs_3, hs_2 . hs_1, hs_0）
                string hsKey0 = $"hs_{sideTag}_0";
                if (layout.Has(hsKey0) || (animData != null && animData.Anchors.ContainsKey(hsKey0)))
                    hsSprites = buildAnchoredDigits(new[] { $"hs_{sideTag}_3", $"hs_{sideTag}_2", $"hs_{sideTag}_1", hsKey0 }, hsDigits);

                // 6. 左右曲目进度游标（Animated 模式下先播锚点加速冲顶动画，完成后接管实时进度）
                Texture? mpTex = animData?.GetRegionTextureByName("g_playm_music_point") ?? skin.GetTexture("iidx/ui/music_point");
                if (mpTex != null)
                {
                    bool loadMp1 = !isSp || !cfg.IsSp2P;
                    bool loadMp2 = !isSp || cfg.IsSp2P;

                    if (loadMp1 && (layout.Has("music_point_1p") || (animData != null && animData.Anchors.ContainsKey("music_point_1p"))))
                    {
                        musicRect1P = layout.TryGet("music_point_1p", new AnchorRect(426, 109, 22, 30, 616));
                        if (animData != null && animData.TryGetAnchor("music_point_1p", out var mp1))
                        {
                            musicAnchor1P = mp1;
                            if (mp1.Keyframes.Length > 0)
                            {
                                var fin = mp1.Keyframes[mp1.Keyframes.Length - 1];
                                float aw = Math.Abs(fin.W);
                                float ah = Math.Abs(fin.H);
                                musicRect1P = new AnchorRect(fin.Cx - aw * 0.5f, fin.Cy - ah * 0.5f, aw, ah, mp1.Range > 0 ? mp1.Range : 616f);
                            }
                        }
                        float mp1Shift = applySpCenterShift(musicRect1P.X + musicRect1P.W * 0.5f, totalColumns, cfg) - (musicRect1P.X + musicRect1P.W * 0.5f);
                        musicRect1P = new AnchorRect(musicRect1P.X + mp1Shift, musicRect1P.Y, musicRect1P.W, musicRect1P.H, musicRect1P.Range);

                        AddInternal(musicPoint1P = new Sprite
                        {
                            Position = new Vector2(musicRect1P.X, musicRect1P.Y),
                            Size = new Vector2(musicRect1P.W, musicRect1P.H),
                            Texture = mpTex,
                            Alpha = musicAnchor1P != null ? 0f : 1f,
                        });
                    }

                    if (loadMp2 && (layout.Has("music_point_2p") || (animData != null && animData.Anchors.ContainsKey("music_point_2p"))))
                    {
                        musicRect2P = layout.TryGet("music_point_2p", new AnchorRect(1472, 109, 22, 30, 616));
                        if (animData != null && animData.TryGetAnchor("music_point_2p", out var mp2))
                        {
                            musicAnchor2P = mp2;
                            if (mp2.Keyframes.Length > 0)
                            {
                                var fin = mp2.Keyframes[mp2.Keyframes.Length - 1];
                                float aw = Math.Abs(fin.W);
                                float ah = Math.Abs(fin.H);
                                musicRect2P = new AnchorRect(fin.Cx - aw * 0.5f, fin.Cy - ah * 0.5f, aw, ah, mp2.Range > 0 ? mp2.Range : 616f);
                            }
                        }
                        float mp2Shift = applySpCenterShift(musicRect2P.X + musicRect2P.W * 0.5f, totalColumns, cfg) - (musicRect2P.X + musicRect2P.W * 0.5f);
                        musicRect2P = new AnchorRect(musicRect2P.X + mp2Shift, musicRect2P.Y, musicRect2P.W, musicRect2P.H, musicRect2P.Range);

                        AddInternal(musicPoint2P = new Sprite
                        {
                            Position = new Vector2(musicRect2P.X, musicRect2P.Y),
                            Size = new Vector2(musicRect2P.W, musicRect2P.H),
                            Texture = mpTex,
                            Alpha = musicAnchor2P != null ? 0f : 1f,
                        });
                    }
                }
            }

            // 7. 分数比较柱状图（DP 默认停靠右侧 1534,60；选 ON - Left 停靠左侧 0,60；SP 按 SpScoreGraph 规则）
            bool showGraph = isSp
                ? !string.Equals(cfg.SpScoreGraph, "OFF", StringComparison.OrdinalIgnoreCase)
                : cfg.ShowScoreGraph;
            if (showGraph)
                buildScoreGraphPanel();

            // 8. 判定统计面板（独立于 ShowCabinetHud）
            if (cfg.ShowJudgeStats)
                buildJudgeStatsPanel();

            // 预计算谱面 BPM 与时长
            var beatmap = gameplayState?.Beatmap;
            if (beatmap != null)
            {
                var tps = beatmap.ControlPointInfo.TimingPoints;
                if (tps.Count > 0)
                {
                    double lo = double.MaxValue;
                    double hi = double.MinValue;
                    foreach (var tp in tps)
                    {
                        if (tp.BPM < lo) lo = tp.BPM;
                        if (tp.BPM > hi) hi = tp.BPM;
                    }

                    minBpm = Math.Clamp((int)Math.Round(lo), 0, 999);
                    maxBpm = Math.Clamp((int)Math.Round(hi), 0, 999);
                }

                if (beatmap.HitObjects.Count > 0)
                {
                    beatmapStartTime = beatmap.HitObjects[0].StartTime;
                    double end = beatmapStartTime + 1;
                    int objCount = 0;
                    foreach (var h in beatmap.HitObjects)
                    {
                        double he = h.GetEndTime();
                        if (he > end) end = he;
                        objCount += h is HoldNote ? 2 : 1;
                    }

                    beatmapEndTime = end;
                    totalJudgableMaxEx = Math.Max(2, objCount * 2);
                }

                // 查询当前谱面本地个人最高 EX Score（供 自己ベスト 绿柱终局框与幽灵进度使用）
                if (realm != null && gameplayState != null)
                {
                    try
                    {
                        var localScores = EzLocalScoreQueries.GetLocalScoresWithReplay(realm, beatmap.BeatmapInfo, gameplayState.Ruleset.RulesetInfo);
                        int bestEx = 0;
                        foreach (var s in localScores)
                        {
                            int sPg = s.Statistics.TryGetValue(HitResult.Perfect, out int sp) ? sp : 0;
                            int sGr = s.Statistics.TryGetValue(HitResult.Great, out int sg) ? sg : 0;
                            int sEx = sPg * 2 + sGr;
                            if (sEx > bestEx)
                                bestEx = sEx;
                        }

                        pbFinalEx = bestEx;
                    }
                    catch
                    {
                        pbFinalEx = 0;
                    }
                }
            }

            // 街机实机在定速曲 (minBpm == maxBpm) 时 MIN / MAX 留空，仅变速曲显示
            if (minBpm < maxBpm)
            {
                setDigits(bpmMinSprites, bpmsDigits, minBpm, padZero: false);
                setDigits(bpmMaxSprites, bpmsDigits, maxBpm, padZero: false);
            }

            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement += onNewJudgement;
                scoreProcessor.JudgementReverted += onJudgementReverted;
            }
        }

        private Sprite?[] buildAnchoredDigits(string[] keys, Texture?[] digitTextures)
        {
            var sprites = new Sprite?[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                bool hasLayout = layout.Has(keys[i]);
                bool hasAnim = animData != null && animData.Anchors.ContainsKey(keys[i]);
                if (!hasLayout && !hasAnim)
                    continue;

                var r = layout.TryGet(keys[i], default);
                if (!hasLayout && animData != null && animData.TryGetAnchor(keys[i], out var an) && an.Keyframes.Length > 0)
                {
                    var fin = an.Keyframes[an.Keyframes.Length - 1];
                    float aw = Math.Abs(fin.W);
                    float ah = Math.Abs(fin.H);
                    r = new AnchorRect(fin.Cx - aw * 0.5f, fin.Cy - ah * 0.5f, aw, ah, 0f);
                }

                var sp = new Sprite
                {
                    Position = new Vector2(applySpCenterShift(r.X + r.W * 0.5f, totalColumns, cfg) - r.W * 0.5f, r.Y),
                    Size = new Vector2(r.W, r.H),
                    Texture = digitTextures[0],
                    Alpha = 0,
                };
                sprites[i] = sp;
                AddInternal(sp);
                float digitShiftX = applySpCenterShift(r.X + r.W * 0.5f, totalColumns, cfg) - (r.X + r.W * 0.5f);
                registerAnchorTarget(sp, keys[i], isDigit: true, offsetX: digitShiftX);
            }

            return sprites;
        }

        private void registerAnchorTarget(Drawable target, string anchorName, bool isDigit, float offsetX = 0f, float offsetY = 0f)
        {
            if (animData == null || !animData.TryGetAnchor(anchorName, out var anchor) || anchor.Keyframes.Length == 0)
                return;

            var slot = new AnchoredSlot(target, anchor, isDigit, offsetX, offsetY);
            anchoredSlots.Add(slot);
            if (isDigit && target is Sprite sp)
                digitSlots[sp] = slot;
        }

        private void buildGaugeTypeCDash()
        {
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            bool found = false;

            for (int i = 0; i <= 2; i++)
            {
                string key = $"percent_{sideTag}_{i}";
                AnchorRect r;
                if (animData != null && animData.TryGetAnchor(key, out var an) && an.Keyframes.Length > 0)
                {
                    var fin = an.Keyframes[an.Keyframes.Length - 1];
                    float aw = Math.Abs(fin.W);
                    float ah = Math.Abs(fin.H);
                    r = new AnchorRect(fin.Cx - aw * 0.5f, fin.Cy - ah * 0.5f, aw, ah, 0f);
                }
                else if (layout.Has(key))
                {
                    r = layout.TryGet(key, default);
                }
                else
                {
                    continue;
                }

                minX = Math.Min(minX, r.X);
                maxX = Math.Max(maxX, r.X + r.W);
                minY = Math.Min(minY, r.Y);
                maxY = Math.Max(maxY, r.Y + r.H);
                found = true;
            }

            if (!found)
                return;

            float dw = (maxX - minX) * 0.6f;
            float dh = Math.Max(3f, (maxY - minY) * 0.1f);
            float dashCx = applySpCenterShift((minX + maxX) * 0.5f, totalColumns, cfg);
            percentDashBox = new Box
            {
                Position = new Vector2(dashCx - dw * 0.5f, (minY + maxY - dh) * 0.5f),
                Size = new Vector2(dw, dh),
                Colour = Color4.White,
                Alpha = animData != null ? 0f : 1f,
            };
            AddInternal(percentDashBox);
        }

        private void buildScoreGraphPanel()
        {
            // 按 IIBMS frame.lua + graph.lua 原生 418x1080 面板按 DP 比例 386/418 贴右侧 (x=1534) 或左侧 (x=0)
            const float panelW = 418f;
            const float panelH = 1080f;
            const float top = 179f;
            const float gh = 688f;
            const float barW = 90f;
            const float wakuW = 94f;
            const float barAlpha = 0.8f;

            Texture? panelTex = skin.GetTexture("iidx/graph/panel");
            if (panelTex == null)
                return;

            float panelX;
            float panelScaleX;
            if (isSp)
            {
                float wideExtra = cfg.IsSpWide ? (cfg.IsSp2P ? 143f : 144f) : 0f;
                if (cfg.SpLaneCentering)
                {
                    panelScaleX = 386f / panelW;
                    panelX = cfg.IsSp2P ? (1920f - 386f) : 0f;
                }
                else if (string.Equals(cfg.SpScoreGraph, "ON - Edge", StringComparison.OrdinalIgnoreCase))
                {
                    panelScaleX = 1f;
                    panelX = cfg.IsSp2P ? 0f : 1502f;
                }
                else
                {
                    panelScaleX = 1f;
                    panelX = cfg.IsSp2P ? (960f - wideExtra) : (542f + wideExtra);
                }
            }
            else
            {
                panelScaleX = 386f / panelW;
                panelX = cfg.IsScoreGraphLeft ? 0f : (1920f - 386f);
            }

            var graphRoot = new Container
            {
                Position = new Vector2(panelX, 60f),
                Size = new Vector2(panelW, panelH),
                Scale = new Vector2(panelScaleX, 1f),
                Alpha = animData != null ? 0f : 1f,
            };
            graphRootContainer = graphRoot;

            graphRoot.Add(new Sprite { Size = new Vector2(panelW, panelH), Texture = panelTex });

            // IIBMS graph.lua: Graph BG (customize/lanecover 贴图/动态 MP4)，位于面板之上、等级线与柱状图之下；
            // 原生 (-8, 145) 432x724 居中裁切至 (1, 179)-(415, 867)，亮度/透明度公式 1:1 对齐 graph.lua。
            var coverCfg = IidxCoverConfig.Parse(skin);
            if (coverCfg.GraphBgEnabled)
            {
                int off = Math.Clamp(coverCfg.GraphBgTransparency, -200, 55);
                const float bgRgbDefault = 179f;
                float rgb = off >= 0
                    ? Math.Min(255f, bgRgbDefault + off * (255f - bgRgbDefault) / 55f) / 255f
                    : bgRgbDefault / 255f;
                float alpha = off >= 0
                    ? 1f
                    : Math.Max(0f, 255f + off * 255f / 200f) / 255f;

                if (alpha > 0.001f)
                {
                    Texture? gbgStill = skin.GetTexture("iidx/cover/graphbg");
                    if (gbgStill != null || !string.IsNullOrEmpty(coverCfg.GraphBgMp4Path))
                    {
                        // 抵消父级 graphRoot.Scale.X 的横向压缩，让 FillMode.Fill 按最终屏幕目标框保持严格 1:1 原图比例并等比裁切左右边缘（对齐 IIBMS graph.lua stretch=3 FIT_OUTER_TRIMMED）。
                        var bgMedia = new IidxCoverMedia(gbgStill, coverCfg.GraphBgMp4Path, FillMode.Fill)
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Y = 145f - top, // -34px：精确对齐 graph.lua (1,145,414,724) 被 TOP=179 裁切
                            Size = new Vector2(414f * panelScaleX, 724f),
                            Scale = new Vector2(1f / panelScaleX, 1f),
                            Colour = new Color4(rgb, rgb, rgb, 1f),
                            Alpha = alpha,
                        };
                        bgMedia.EnsureVideoActive();

                        graphRoot.Add(new Container
                        {
                            Position = new Vector2(1f, top),
                            Size = new Vector2(414f, gh),
                            Masking = true,
                            Child = bgMedia,
                        });
                    }
                }
            }

            // 等级刻度线（A / AA / AAA / MAX，未达蓝紫 135,135,255，达成亮黄 255,255,0）
            var lineIdle = new Color4(135, 135, 255, 255);
            Texture? lineMax = skin.GetTexture("iidx/graph/line_max");
            Texture? lineAaa = skin.GetTexture("iidx/graph/line_aaa");
            Texture? lineAa = skin.GetTexture("iidx/graph/line_aa");
            Texture? lineA = skin.GetTexture("iidx/graph/line_a");

            if (lineA != null)
                graphRoot.Add(graphLineA = new Sprite { Position = new Vector2(4f, 165f + (int)Math.Round((1.0 - 6.0 / 9.0) * 690.0)), Size = new Vector2(410f, 18f), Texture = lineA, Colour = lineIdle });
            if (lineAa != null)
                graphRoot.Add(graphLineAa = new Sprite { Position = new Vector2(4f, 165f + (int)Math.Round((1.0 - 7.0 / 9.0) * 690.0)), Size = new Vector2(410f, 18f), Texture = lineAa, Colour = lineIdle });
            if (lineAaa != null)
                graphRoot.Add(graphLineAaa = new Sprite { Position = new Vector2(4f, 165f + (int)Math.Round((1.0 - 8.0 / 9.0) * 690.0)), Size = new Vector2(410f, 18f), Texture = lineAaa, Colour = lineIdle });
            if (lineMax != null)
                graphRoot.Add(new Sprite { Position = new Vector2(0f, 163f), Size = new Vector2(panelW, 18f), Texture = lineMax });

            // 3 根原生双层竖柱（蓝=当前EX、绿=个人最高分PB幽灵、红=目标/满分幽灵）：
            // 外层灰底终局框 (rog + waku) 显示终局总高度，内层亮柱 (bar) 随已判定音符实时上涨。
            Texture? wakuTex = skin.GetTexture("iidx/graph/waku");
            (_, graphNowBarClip) = addDualGraphBar(graphRoot, 77f, top, gh, wakuW, barW, skin.GetTexture("iidx/graph/bar_now"), wakuTex, barAlpha, hasGreyFrame: false);
            (graphBestFrameClip, graphBestBarClip) = addDualGraphBar(graphRoot, 188f, top, gh, wakuW, barW, skin.GetTexture("iidx/graph/bar_best"), wakuTex, barAlpha, hasGreyFrame: true);
            (graphTargetFrameClip, graphTargetBarClip) = addDualGraphBar(graphRoot, 299f, top, gh, wakuW, barW, skin.GetTexture("iidx/graph/bar_target"), wakuTex, barAlpha, hasGreyFrame: true);

            Texture? lineUnder = skin.GetTexture("iidx/graph/line_under");
            if (lineUnder != null)
                graphRoot.Add(new Sprite { Position = new Vector2(7f, 867f), Size = new Vector2(404f, 4f), Texture = lineUnder });

            // 顶部 4 位当前 EX Score（245,50）、目标名称（16,112）与目标分（245,111）
            string targetLabel = cfg.GhostTarget.ToUpperInvariant() switch
            {
                "MAX" => "MAX SCORE",
                "AAA" => "DJ LEVEL AAA",
                "MY BEST -> AAA" => "DJ LEVEL AAA",
                "AA" => "DJ LEVEL AA",
                "A" => "DJ LEVEL A",
                _ => "TARGET",
            };
            graphRoot.Add(new OsuSpriteText
            {
                Position = new Vector2(16f, 113f),
                Text = targetLabel,
                Font = OsuFont.Numeric.With(size: 20, weight: FontWeight.Bold),
                Colour = new Color4(238, 238, 240, 255),
            });

            for (int i = 0; i < 4; i++)
            {
                graphMyScoreDigits[i] = new Sprite { Position = new Vector2(245f + i * 40f, 50f), Size = new Vector2(40f, 24f), Texture = graphScoDigits[0], Alpha = i == 3 ? 1f : 0.5f };
                graphTargetScoreDigits[i] = new Sprite { Position = new Vector2(245f + i * 40f, 111f), Size = new Vector2(40f, 24f), Texture = graphScoDigits[0], Alpha = i == 3 ? 1f : 0.5f };
                graphRoot.Add(graphMyScoreDigits[i]!);
                graphRoot.Add(graphTargetScoreDigits[i]!);
            }

            // 底部原生标签（現在のスコア / 自己ベスト / ターゲットスコア红底胶囊+文字）
            Texture? tagNow = skin.GetTexture("iidx/graph/tag_now");
            Texture? tagBest = skin.GetTexture("iidx/graph/tag_best");
            Texture? tagTarget = skin.GetTexture("iidx/graph/tag_target");
            if (tagNow != null) graphRoot.Add(new Sprite { Position = new Vector2(10f, 873f), Size = new Vector2(196f, 38f), Texture = tagNow });
            if (tagBest != null) graphRoot.Add(new Sprite { Position = new Vector2(211f, 873f), Size = new Vector2(196f, 38f), Texture = tagBest });
            if (tagTarget != null)
            {
                graphRoot.Add(new Container
                {
                    Position = new Vector2(10f, 949f),
                    Size = new Vector2(196f, 38f),
                    Children = new Drawable[]
                    {
                        new Sprite { RelativeSizeAxes = Axes.Both, Texture = tagTarget },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Position = new Vector2(1f, 1f),
                            Text = "ターゲットスコア",
                            Font = OsuFont.Default.With(size: 20, weight: FontWeight.Bold),
                            Colour = new Color4(60, 0, 0, 230),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Text = "ターゲットスコア",
                            Font = OsuFont.Default.With(size: 20, weight: FontWeight.Bold),
                            Colour = new Color4(248, 242, 240, 255),
                        },
                    },
                });
            }

            AddInternal(graphRoot);
        }

        private static (Container FrameClip, Container BarClip) addDualGraphBar(Container root, float x, float topY, float gh, float wakuW, float barW, Texture? barTex, Texture? wakuTex, float alpha, bool hasGreyFrame)
        {
            float bottomOffset = -(1080f - (topY + gh));

            var frameClip = new Container
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Position = new Vector2(x, bottomOffset),
                Size = new Vector2(wakuW, 0f),
                Masking = true,
                Alpha = alpha,
            };

            if (hasGreyFrame)
            {
                frameClip.Add(new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    X = 2f,
                    Size = new Vector2(barW, gh),
                    Colour = new Color4(76, 76, 76, 255), // IIBMS graph.lua ROG_GREY
                });
            }

            var barClip = new Container
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Position = new Vector2(x, bottomOffset),
                Size = new Vector2(wakuW, 0f),
                Masking = true,
                Alpha = alpha,
            };

            if (barTex != null)
            {
                barClip.Add(new Sprite
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    X = 2f,
                    Size = new Vector2(barW, gh),
                    Texture = barTex,
                });
            }

            if (wakuTex != null)
            {
                (hasGreyFrame ? frameClip : barClip).Add(new Sprite
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Size = new Vector2(wakuW, gh + 2f),
                    Texture = wakuTex,
                });
            }

            root.Add(frameClip);
            root.Add(barClip);
            return (frameClip, barClip);
        }

        private void buildJudgeStatsPanel()
        {
            bool wantRight = isSp ? cfg.IsSp2P : (cfg.ShowScoreGraph && cfg.IsScoreGraphLeft);
            string anchorKey;
            if (isSp)
            {
                anchorKey = $"judge_{sideTag}";
            }
            else
            {
                bool hasJ2 = layout.Has("judge_2p") || (animData != null && animData.Anchors.ContainsKey("judge_2p"));
                anchorKey = wantRight && hasJ2 ? "judge_2p" : "judge_1p";
            }

            AnchorRect rawRect = layout.TryGet(anchorKey, wantRight ? new AnchorRect(1588f, 874f, 280f, 142f, 0f) : new AnchorRect(52f, 874f, 280f, 142f, 0f));
            if (animData != null && animData.TryGetAnchor(anchorKey, out var jAn) && jAn.Keyframes.Length > 0)
            {
                var fin = jAn.Keyframes[jAn.Keyframes.Length - 1];
                float aw = Math.Abs(fin.W);
                float ah = Math.Abs(fin.H);
                rawRect = new AnchorRect(fin.Cx - aw * 0.5f, fin.Cy - ah * 0.5f, aw, ah, 0f);
            }

            float targetX;
            if (isSp)
            {
                targetX = applySpCenterShift(rawRect.X + 140f, totalColumns, cfg) - 140f;
            }
            else if (!wantRight)
            {
                // 左侧监控框内部安全右边界 x <= 380；若越界（27=459, 28=475）则居中回收到左框 x=52
                targetX = (rawRect.X + 280f > 380f) ? 52f : rawRect.X;
            }
            else if (layout.Has("judge_2p") || (animData != null && animData.Anchors.ContainsKey("judge_2p")))
            {
                // 右侧监控框内部安全左边界 x >= 1540；若越界（27=1461, 28=1445）则居中回收到右框 x=1588
                targetX = (rawRect.X < 1540f) ? 1588f : rawRect.X;
            }
            else
            {
                // BPL S2..S5 无 judge_2p：按 IIBMS judge_panel_pos 水平镜像到右侧
                float safeLeftX = (rawRect.X + 280f > 380f) ? 52f : rawRect.X;
                targetX = 1920f - safeLeftX - 280f;
            }

            float offsetX = targetX - rawRect.X;

            Texture? bgTex = (isSp && cfg.IsSp2P ? skin.GetTexture("iidx/stage/atlas/judge_auto_flip.png") : null)
                             ?? animData?.GetRegionTextureByName("g_judge_auto")
                             ?? skin.GetTexture("iidx/ui/judge_auto");
            var panel = new Container
            {
                Position = new Vector2(targetX, rawRect.Y),
                Size = new Vector2(280f, 142f),
                Alpha = animData != null ? 0f : 1f,
            };
            registerAnchorTarget(panel, anchorKey, isDigit: false, offsetX: offsetX);

            if (bgTex != null)
                panel.Add(new Sprite { RelativeSizeAxes = Axes.Both, Texture = bgTex });

            // IIBMS frame.lua JUDGE_COUNTS: pg(45,37), gr(45,53), gd(45,69), bd(45,85), pr(45,101), cb(45,117), fs(114,69), sl(114,117)
            var slots = new (float X, float Y)[]
            {
                (45f, 37f),   // 0: PG
                (45f, 53f),   // 1: GR
                (45f, 69f),   // 2: GD
                (45f, 85f),   // 3: BD
                (45f, 101f),  // 4: PR
                (45f, 117f),  // 5: CB (BD + PR)
                (114f, 69f),  // 6: FAST
                (114f, 117f), // 7: SLOW
            };

            statRows = new Sprite?[slots.Length][];

            for (int row = 0; row < slots.Length; row++)
            {
                statRows[row] = new Sprite?[4];
                for (int d = 0; d < 4; d++)
                {
                    var sp = new Sprite
                    {
                        Position = new Vector2(slots[row].X + d * 14f, slots[row].Y),
                        Size = new Vector2(14f, 14f),
                        Texture = judgeDigits[0],
                        Alpha = d == 3 ? 1f : 0f,
                    };
                    statRows[row][d] = sp;
                    panel.Add(sp);
                }
            }

            AddInternal(panel);
        }

        private void onNewJudgement(JudgementResult result)
        {
            if (result.Type.AffectsAccuracy() && result.IsHit && result.Type != HitResult.Perfect)
            {
                if (result.TimeOffset < 0) fastCount++;
                else if (result.TimeOffset > 0) slowCount++;
            }

            statsDirty = true;
        }

        private void onJudgementReverted(JudgementResult result)
        {
            if (result.Type.AffectsAccuracy() && result.IsHit && result.Type != HitResult.Perfect)
            {
                if (result.TimeOffset < 0 && fastCount > 0) fastCount--;
                else if (result.TimeOffset > 0 && slowCount > 0) slowCount--;
            }

            statsDirty = true;
        }

        protected override void Update()
        {
            base.Update();

            double rawIntroMs = introClock.Update(Clock, gameplayClock, gameplayState);
            double scaledIntroMs = cfg.IntroSpeed <= 0f ? 100000.0 : rawIntroMs * cfg.IntroSpeed;

            // 0. Animated 模式下推进各锚点进场轨迹
            if (animData != null)
            {
                updateAnchoredSlots(rawIntroMs);

                if (graphRootContainer != null && !graphIntroDone)
                {
                    if (scaledIntroMs < 400.0)
                        graphRootContainer.Alpha = 0f;
                    else if (scaledIntroMs >= 700.0)
                    {
                        graphRootContainer.Alpha = 1f;
                        graphIntroDone = true;
                    }
                    else
                    {
                        graphRootContainer.Alpha = (float)((scaledIntroMs - 400.0) / 300.0);
                    }
                }
                if (percentDashBox != null && percentDashBox.Alpha < 1f)
                    percentDashBox.Alpha = Math.Clamp((float)(scaledIntroMs / 900.0), 0f, 1f);
            }

            // 1. Hard 50 格红血槽 + 尾格闪烁 + % 数字（遵循 GaugePercentage Even Only/Normal 与 100% 专用 g_gg_one）
            double health = healthProcessor?.Health.Value ?? 1.0;
            int cells = Math.Clamp((int)Math.Round(health * 50.0), 0, 50);
            int pct = cfg.GaugeEvenOnly
                ? Math.Clamp((int)Math.Floor((health * 100.0 + 0.0001) / 2.0) * 2, 0, 100)
                : Math.Clamp((int)Math.Round(health * 100.0), 0, 100);
            int blinkPhase = (int)(Clock.CurrentTime / 33.3) & 1;

            if (cells != lastHealthCells)
            {
                lastHealthCells = cells;
                if (gaugeLitClip != null)
                    gaugeLitClip.Width = cells / 50f;

                lastGaugeBlinkPhase = -1; // 强制刷新 50 格节点贴图
            }

            if (pct != lastHealthPct)
            {
                lastHealthPct = pct;
                updateGaugePercentDigits(pct);
            }

            if (gaugeNodeSprites != null && gaugeLitNodeTex != null && gaugeDarkNodeTex != null && blinkPhase != lastGaugeBlinkPhase)
            {
                lastGaugeBlinkPhase = blinkPhase;
                for (int i = 0; i < 50; i++)
                {
                    bool lit = i < cells;
                    // 街机 Hard 血槽最末 1 格高频闪烁（满血 50 格全亮不闪）
                    if (lit && i == cells - 1 && cells > 0 && cells < 50 && blinkPhase == 1)
                        lit = false;
                    gaugeNodeSprites[i].Texture = lit ? gaugeLitNodeTex : gaugeDarkNodeTex;
                }
            }

            // 2. EX Score & MaxCombo & 统计 & 柱状图
            if (scoreProcessor != null)
            {
                var stats = scoreProcessor.Statistics;
                int pg = stats.TryGetValue(HitResult.Perfect, out int vPg) ? vPg : 0;
                int gr = stats.TryGetValue(HitResult.Great, out int vGr) ? vGr : 0;
                int gd = (stats.TryGetValue(HitResult.Good, out int vGood) ? vGood : 0)
                       + (stats.TryGetValue(HitResult.Ok, out int vOk) ? vOk : 0);
                int bd = stats.TryGetValue(HitResult.Meh, out int vBd) ? vBd : 0;
                int miss = stats.TryGetValue(HitResult.Miss, out int vMiss) ? vMiss : 0;
                int emptyPr = stats.TryGetValue(HitResult.Poor, out int vEpr) ? vEpr : 0;
                int pr = miss + emptyPr;
                int cb = bd + miss;

                int ex = pg * 2 + gr;
                if (ex != lastExScore)
                {
                    lastExScore = ex;
                    setDigits(scoreSprites, scoreDigits, Math.Clamp(ex, 0, 9999), padZero: true);
                }

                int mc = scoreProcessor.HighestCombo.Value;
                if (mc != lastMaxCombo)
                {
                    lastMaxCombo = mc;
                    setDigits(maxComboSprites, scoreDigits, Math.Clamp(mc, 0, 9999), padZero: false);
                }

                if (statsDirty)
                {
                    statsDirty = false;
                    if (statRows != null)
                    {
                        setDigits(statRows[0], judgeDigits, Math.Clamp(pg, 0, 9999), padZero: false);
                        setDigits(statRows[1], judgeDigits, Math.Clamp(gr, 0, 9999), padZero: false);
                        setDigits(statRows[2], judgeDigits, Math.Clamp(gd, 0, 9999), padZero: false);
                        setDigits(statRows[3], judgeDigits, Math.Clamp(bd, 0, 9999), padZero: false);
                        setDigits(statRows[4], judgeDigits, Math.Clamp(pr, 0, 9999), padZero: false);
                        setDigits(statRows[5], judgeDigits, Math.Clamp(cb, 0, 9999), padZero: false);
                        setDigits(statRows[6], judgeDigits, Math.Clamp(fastCount, 0, 9999), padZero: false);
                        setDigits(statRows[7], judgeDigits, Math.Clamp(slowCount, 0, 9999), padZero: false);
                    }

                    if (graphNowBarClip != null && graphBestFrameClip != null && graphBestBarClip != null && graphTargetFrameClip != null && graphTargetBarClip != null)
                    {
                        const double gh = 688.0;
                        int judged = pg + gr + gd + bd + miss;
                        double totalNotes = Math.Max(1.0, totalJudgableMaxEx / 2.0);
                        double progressRatio = Math.Clamp(judged / totalNotes, 0.0, 1.0);

                        // 1) 蓝柱：Current 实时 EX Score
                        double nowRatio = Math.Clamp((double)ex / totalJudgableMaxEx, 0.0, 1.0);
                        graphNowBarClip.Height = (float)(nowRatio * gh);

                        // 2) 绿柱：个人最高分 (自己ベスト) —— 灰框=本地最高 EX 终局分，亮绿柱=实时幽灵进度
                        double pbFinalRatio = Math.Clamp((double)pbFinalEx / totalJudgableMaxEx, 0.0, 1.0);
                        double pbPaceRatio = pbFinalRatio * progressRatio;
                        graphBestFrameClip.Height = (float)(pbFinalRatio * gh);
                        graphBestBarClip.Height = (float)(pbPaceRatio * gh);

                        // 3) 红柱：目标/满分 (ターゲットスコア，选 Max 即 100% 满分幽灵条) —— 灰框=目标终局分，亮红柱=实时幽灵进度
                        double targetMul = getTargetMultiplier(cfg.GhostTarget);
                        int fullTargetEx = (int)Math.Ceiling(totalJudgableMaxEx * targetMul);
                        double targetFinalRatio = Math.Clamp((double)fullTargetEx / totalJudgableMaxEx, 0.0, 1.0);
                        double targetPaceRatio = Math.Clamp((judged * 2.0 * targetMul) / totalJudgableMaxEx, 0.0, 1.0);
                        graphTargetFrameClip.Height = (float)(targetFinalRatio * gh);
                        graphTargetBarClip.Height = (float)(targetPaceRatio * gh);

                        var reachedCol = new Color4(255, 255, 0, 255);
                        var idleCol = new Color4(135, 135, 255, 255);
                        if (graphLineA != null) graphLineA.Colour = ex >= Math.Ceiling(totalJudgableMaxEx * 6.0 / 9.0) ? reachedCol : idleCol;
                        if (graphLineAa != null) graphLineAa.Colour = ex >= Math.Ceiling(totalJudgableMaxEx * 7.0 / 9.0) ? reachedCol : idleCol;
                        if (graphLineAaa != null) graphLineAaa.Colour = ex >= Math.Ceiling(totalJudgableMaxEx * 8.0 / 9.0) ? reachedCol : idleCol;

                        setGraphDigits(graphMyScoreDigits, Math.Clamp(ex, 0, 9999));
                        setGraphDigits(graphTargetScoreDigits, Math.Clamp(fullTargetEx, 0, 9999));
                    }
                }
            }

            // 3. 当前 BPM & 4. IIDX 等效 HI-SPEED 倍率（290000 / (TimeRange_ms * BPM)）
            var beatmap = gameplayState?.Beatmap;
            double nowBpm = 150.0;
            if (beatmap != null)
            {
                nowBpm = beatmap.ControlPointInfo.TimingPointAt(Clock.CurrentTime).BPM;
                if (nowBpm <= 0)
                    nowBpm = 150.0;

                if (bpmSprites != null)
                {
                    int bpmInt = Math.Clamp((int)Math.Round(nowBpm), 0, 999);
                    if (bpmInt != lastBpm)
                    {
                        lastBpm = bpmInt;
                        setDigits(bpmSprites, bpmDigits, bpmInt, padZero: false);
                    }
                }
            }

            if (scrollingInfo != null && hsSprites != null)
            {
                double tr = Math.Max(50.0, scrollingInfo.TimeRange.Value);
                double hs = Math.Clamp(290000.0 / (tr * nowBpm), 0.0, 99.99);
                int hsCode = (int)Math.Round(hs * 100.0);
                if (hsCode != lastHsCode)
                {
                    lastHsCode = hsCode;
                    int hsInt = hsCode / 100;
                    int hsDec = hsCode % 100;
                    // 按 IIBMS frame.lua：整数位十位不补零（如 " 3.22"），小数两位补零（如 ".05"）。
                    setSingleDigit(hsSprites[0], hsDigits, (hsInt / 10) % 10, hsInt >= 10);
                    setSingleDigit(hsSprites[1], hsDigits, hsInt % 10, true);
                    setSingleDigit(hsSprites[2], hsDigits, (hsDec / 10) % 10, true);
                    setSingleDigit(hsSprites[3], hsDigits, hsDec % 10, true);
                }
            }

            // 5. 左右曲目进度游标（Animated 模式下进场期间走锚点动画，完成后接管实时进度）
            float progress = beatmapEndTime > beatmapStartTime
                ? (float)Math.Clamp((Clock.CurrentTime - beatmapStartTime) / (beatmapEndTime - beatmapStartTime), 0.0, 1.0)
                : 0f;

            updateMusicPoint(musicPoint1P, musicRect1P, musicAnchor1P, rawIntroMs, cfg.IntroSpeed, progress, ref musicCursor1P, ref musicIntroDone1P);
            updateMusicPoint(musicPoint2P, musicRect2P, musicAnchor2P, rawIntroMs, cfg.IntroSpeed, progress, ref musicCursor2P, ref musicIntroDone2P);
        }

        private void updateAnchoredSlots(double rawIntroMs)
        {
            for (int i = 0; i < anchoredSlots.Count; i++)
            {
                var slot = anchoredSlots[i];
                if (slot.Settled)
                    continue;

                var kfs = slot.Anchor.Keyframes;
                float lastT = kfs.Length > 0 ? kfs[kfs.Length - 1].TimeMs : 0f;
                double evalMs = IidxAnimData.MapIntroTime(rawIntroMs, cfg.IntroSpeed, slot.Anchor.LoopMs, lastT);
                bool visible = IidxAnimData.Evaluate(kfs, slot.Anchor.LoopMs, evalMs, ref slot.Cursor, out var kf, out bool done);
                if (done)
                    slot.Settled = true;

                if (!visible)
                {
                    slot.LastAnchorAlpha = 0f;
                    slot.Target.Alpha = 0f;
                    continue;
                }

                float aw = Math.Abs(kf.W);
                float ah = Math.Abs(kf.H);
                slot.Target.Position = new Vector2(kf.Cx - aw * 0.5f + slot.OffsetX, kf.Cy - ah * 0.5f + slot.OffsetY);
                slot.Target.Size = new Vector2(aw, ah);
                slot.LastAnchorAlpha = kf.A / 255f;
                slot.Target.Alpha = slot.IsDigit ? (slot.DigitVisible ? slot.LastAnchorAlpha : 0f) : slot.LastAnchorAlpha;
            }
        }

        private static void updateMusicPoint(Sprite? sp, AnchorRect rect, IidxAnimAnchor? anchor, double rawIntroMs, float introSpeed, float progress, ref int cursor, ref bool introDone)
        {
            if (sp == null)
                return;

            if (anchor != null && !introDone)
            {
                float lastT = anchor.Keyframes.Length > 0 ? anchor.Keyframes[anchor.Keyframes.Length - 1].TimeMs : 0f;
                double evalMs = IidxAnimData.MapIntroTime(rawIntroMs, introSpeed, anchor.LoopMs, lastT);
                bool visible = IidxAnimData.Evaluate(anchor.Keyframes, anchor.LoopMs, evalMs, ref cursor, out var kf, out bool settled);
                if (settled)
                    introDone = true;

                if (!visible)
                {
                    sp.Alpha = 0f;
                    return;
                }

                float aw = Math.Abs(kf.W);
                float ah = Math.Abs(kf.H);
                sp.Position = new Vector2(kf.Cx - aw * 0.5f, kf.Cy - ah * 0.5f);
                sp.Size = new Vector2(aw, ah);
                sp.Alpha = kf.A / 255f;
                return;
            }

            sp.Alpha = 1f;
            sp.X = rect.X;
            sp.Y = rect.Y + progress * rect.Range;
        }

        private sealed class AnchoredSlot
        {
            public readonly Drawable Target;
            public readonly IidxAnimAnchor Anchor;
            public readonly bool IsDigit;
            public readonly float OffsetX;
            public readonly float OffsetY;
            public int Cursor;
            public bool Settled;
            public bool DigitVisible;
            public float LastAnchorAlpha;

            public AnchoredSlot(Drawable target, IidxAnimAnchor anchor, bool isDigit, float offsetX = 0f, float offsetY = 0f)
            {
                Target = target;
                Anchor = anchor;
                IsDigit = isDigit;
                OffsetX = offsetX;
                OffsetY = offsetY;
            }
        }

        private void updateGaugePercentDigits(int pct)
        {
            if (percentSprites == null || percentSprites.Length < 3)
                return;

            if (pct >= 100)
            {
                if (percentSprites[0] != null)
                {
                    percentSprites[0]!.Texture = ggOneTex ?? ggDigits[1];
                    setDigitVisibility(percentSprites[0]!, true);
                }
                setSingleDigit(percentSprites[1], ggDigits, 0, true);
                setSingleDigit(percentSprites[2], ggDigits, 0, true);
                return;
            }

            setDigits(percentSprites, ggDigits, pct, padZero: false);
        }

        private void setDigitVisibility(Sprite sprite, bool visible)
        {
            if (digitSlots.TryGetValue(sprite, out var slot))
            {
                slot.DigitVisible = visible;
                sprite.Alpha = visible ? slot.LastAnchorAlpha : 0f;
            }
            else
            {
                sprite.Alpha = visible ? 1f : 0f;
            }
        }

        private static double getTargetMultiplier(string target) => target.ToUpperInvariant() switch
        {
            "MAX" => 1.0,
            "AAA" => 8.0 / 9.0,
            "MY BEST -> AAA" => 8.0 / 9.0,
            "AA" => 7.0 / 9.0,
            "A" => 6.0 / 9.0,
            _ => 8.0 / 9.0,
        };

        private void setGraphDigits(Sprite?[] sprites, int value)
        {
            int v = Math.Max(0, value);
            for (int i = sprites.Length - 1; i >= 0; i--)
            {
                int d = v % 10;
                bool significant = i == sprites.Length - 1 || v > 0;
                v /= 10;

                var sp = sprites[i];
                if (sp == null)
                    continue;

                sp.Texture = graphScoDigits[d];
                sp.Alpha = significant ? 1f : 0.5f; // IIBMS graph.lua SCORE_ZERO_ALPHA = 128
            }
        }

        private void setSingleDigit(Sprite? sprite, Texture?[] textures, int digit, bool visible)
        {
            if (sprite == null)
                return;

            sprite.Texture = textures[Math.Clamp(digit, 0, 9)];
            if (digitSlots.TryGetValue(sprite, out var slot))
            {
                slot.DigitVisible = visible;
                sprite.Alpha = visible ? slot.LastAnchorAlpha : 0f;
            }
            else
            {
                sprite.Alpha = visible ? 1f : 0f;
            }
        }

        private void setDigits(Sprite?[]? sprites, Texture?[] textures, int value, bool padZero)
        {
            if (sprites == null || sprites.Length == 0)
                return;

            int v = Math.Max(0, value);
            for (int i = sprites.Length - 1; i >= 0; i--)
            {
                int d = v % 10;
                bool show = padZero || i == sprites.Length - 1 || v > 0;
                v /= 10;

                var sp = sprites[i];
                if (sp == null)
                    continue;

                sp.Texture = textures[d];
                if (digitSlots.TryGetValue(sp, out var slot))
                {
                    slot.DigitVisible = show;
                    sp.Alpha = show ? slot.LastAnchorAlpha : 0f;
                }
                else
                {
                    sp.Alpha = show ? 1f : 0f;
                }
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement -= onNewJudgement;
                scoreProcessor.JudgementReverted -= onJudgementReverted;
            }

            base.Dispose(isDisposing);
        }
    }

    /// <summary>
    /// 在 StageForeground（Note / Hold / Laser / 小节线之上、HitExplosion 炸裂之下）严格按 IIBMS playmain.lua Z-order 铺设：
    /// 1) 顶部纯黑遮罩（切掉上黑边露出的 Note / 长条）；
    /// 2) LIFT 底托层（位于 FG Console Lip 之下，精准裁切在抬升红线与原轨道底沿之间）；
    /// 3) FG 机台时间轴 / Console Lip / Effector；
    /// 4) HIDDEN+ / SUDDEN+ / 曲终合闸拉帘（含局内热键实时调帘）；
    /// 5) 机台遥测 HUD（含 Score Graph + Graph BG）与 Get Ready；
    /// 6) 街机位图白字 / 琥珀 IIDX 白字 / 绿字覆盖层；
    /// 7) 1:1 IIDX 实机判定区（跟随真 LIFT，绝不被拉帘遮挡）；
    /// 8) Full Combo / Failed / 500ms 黑幕收口。
    /// </summary>
    private partial class IidxStageForeground : CompositeDrawable
    {
        private const float stage_scale = 0.64f;

        private readonly ISkin skin;
        private readonly bool zeroOffsetMode;
        private readonly int totalColumns;
        private readonly IidxAnimData? animData;
        private readonly float defaultHitPos768;

        public IidxStageForeground(ISkin skin, bool zeroOffsetMode, int totalColumns, IidxAnimData? animData, float defaultHitPos768)
        {
            this.skin = skin;
            this.zeroOffsetMode = zeroOffsetMode;
            this.totalColumns = totalColumns;
            this.animData = animData;
            this.defaultHitPos768 = defaultHitPos768;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            float stageOffsetY = zeroOffsetMode ? 0f : -top_letterbox_height;
            var cfg = IidxConfigSnapshot.Parse(skin);
            var coverCfg = IidxCoverConfig.Parse(skin);
            float stageOffsetX = IsSpKeyCount(totalColumns) ? -resolveStageOffsetXPx(skin, totalColumns, cfg) : 0f;
            float spCenterShiftX = computeSpCenterShiftDelta(totalColumns, cfg);

            var fgStageContainer = new Container
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                X = stageOffsetX,
                Y = stageOffsetY,
                Size = new Vector2(1920f, 1200f),
                Scale = new Vector2(stage_scale),
                BypassAutoSizeAxes = Axes.Both,
            };

            // 1. LIFT 底托层（位于 FG Console Lip 之下，静态模式下若发生抬升同时补绘抬升红线）
            fgStageContainer.Add(new IidxLiftCoverLayer(skin, coverCfg, totalColumns, animData != null, cfg.IntroSpeed, defaultHitPos768));

            // 2. Animated FG 机台 Console Lip / Effector
            if (animData != null)
            {
                IidxEffectorOverlay? fgEffector = null;
                if (animData.EffectorInsertTrackIndex > animData.BgTrackCount && animData.TryGetAnchor("effect", out var efAnchor))
                {
                    var (efMode, efRow) = IidxAnimData.ParseEffectorMeta(skin);
                    if (!string.Equals(efMode, "Off", StringComparison.OrdinalIgnoreCase))
                        fgEffector = new IidxEffectorOverlay(skin, efAnchor, efMode, efRow, cfg.IntroSpeed);
                }

                fgStageContainer.Add(new IidxTimelineTrackLayer(animData, animData.BgTrackCount, animData.Tracks.Length, animData.EffectorInsertTrackIndex, fgEffector, useRealTimeClock: false, laneBrightness: cfg.LaneBrightness, introSpeed: cfg.IntroSpeed, spCenterShiftX: spCenterShiftX, spCenterIs2P: cfg.IsSp2P));
            }

            // 2.5. 原生 IIBMS 5K 挡板层（5K/6K/10K/12K，对齐 IIBMS cover.lua 滑入时序与坐标，位于拉帘与 HUD 之下）
            if (Has5KeyCover(totalColumns))
            {
                bool useWide = IsSpKeyCount(totalColumns) && cfg.IsSpWide;
                Texture? cover5Tex = skin.GetTexture(useWide ? "iidx/cover/5key_wide" : "iidx/cover/5key_ac");
                if (cover5Tex != null)
                {
                    float c5w = useWide ? 128f : 96f;
                    float c5h = useWide ? 921f : 851f;
                    float c5y = useWide ? 50f : 60f;
                    float startY = 60f - c5h;
                    float[] c5xs = IsDpKeyCount(totalColumns)
                        ? new[] { 459f + 432f - 96f, 1029f }
                        : new[] { cfg.IsSp2P ? cfg.SpLaneLeftX1200 : (cfg.SpLaneLeftX1200 + cfg.SpLanesW1200 - c5w) };

                    var c5Clip = new Container
                    {
                        Position = new Vector2(0f, 60f),
                        Size = new Vector2(1920f, 1080f),
                        Masking = true,
                    };

                    double speed = Math.Clamp(cfg.IntroSpeed, 0.25, 4.0);
                    double delayMs = (useWide ? 500.0 : 1000.0) / speed;
                    double durMs = (useWide ? 500.0 : 300.0) / speed;

                    foreach (float c5x in c5xs)
                    {
                        var shutter = new Sprite
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopLeft,
                            Position = new Vector2(c5x, animData != null ? (startY - 60f) : (c5y - 60f)),
                            Size = new Vector2(c5w, c5h),
                            Texture = cover5Tex,
                            Alpha = (animData != null && !useWide) ? 0f : 1f,
                        };

                        c5Clip.Add(shutter);

                        if (animData != null)
                        {
                            float endLocalY = c5y - 60f;
                            shutter.OnLoadComplete += d =>
                            {
                                var tr = d.Delay(delayMs).MoveToY(endLocalY, durMs, useWide ? Easing.OutQuad : Easing.None);
                                if (!useWide)
                                    tr.FadeIn(durMs);
                            };
                        }
                    }

                    fgStageContainer.Add(c5Clip);
                }
            }

            // 3. HIDDEN+ / SUDDEN+ / 曲终合闸拉帘 + 局内实时调帘控制器（位于 Note/Laser/Console Lip 之上，Judge/HUD/Bomb 之下）
            var laneCoverLayer = new IidxLaneCoverLayer(skin, coverCfg, totalColumns, animData != null, cfg.IntroSpeed, defaultHitPos768);
            fgStageContainer.Add(laneCoverLayer);

            // 4. Animated 机台遥测 HUD（含 Score Graph + Graph BG）与 Get Ready
            if (animData != null)
            {
                if (cfg.ShowCabinetHud || cfg.ShowScoreGraph || cfg.ShowJudgeStats)
                {
                    var layout = IidxStageLayout.Parse(skin);
                    fgStageContainer.Add(new IidxCabinetTelemetryLayer(skin, layout, cfg, animData, totalColumns));
                }

                double readyStartRealMs = skin.GetConfig<string, double>("iidx/intro/ready_start_real_ms")?.Value ?? 3000.0;
                double readyWindowRealMs = skin.GetConfig<string, double>("iidx/intro/ready_window_real_ms")?.Value ?? 1500.0;
                bool anchorBeforeZero = skin.GetConfig<string, bool>("iidx/intro/anchor_before_zero")?.Value ?? false;
                fgStageContainer.Add(new IidxGetReadyOverlay(skin, totalColumns, cfg.IntroSpeed, readyStartRealMs, readyWindowRealMs, anchorBeforeZero));
            }

            // 5. 白字 / 琥珀 IIDX 白字 / 绿字数字层（位于拉帘与机台之上，绝不被遮挡）
            fgStageContainer.Add(new IidxCoverNumbersOverlay(skin, laneCoverLayer, totalColumns));

            // 6. 实机判定区（跟随真 LIFT，位于拉帘与白绿字之上）
            fgStageContainer.Add(new IidxJudgeOverlay(skin, cfg, totalColumns, defaultHitPos768));

            // 7. Full Combo 与 Failed（最高游玩视觉层，仅低于 500ms 黑幕收口）
            if (animData != null)
            {
                fgStageContainer.Add(new IidxFullComboOverlay(skin, totalColumns));
                fgStageContainer.Add(new IidxFailedOverlay(skin));
            }

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.BottomCentre,
                    Size = new Vector2(2000f, 300f),
                    Colour = Color4.Black,
                    BypassAutoSizeAxes = Axes.Both,
                },
                fgStageContainer,
                new IidxOutroFadeOverlay(skin),
            };
        }
    }

    /// <summary>
    /// 真 LIFT 底托渲染层（严格对齐 IIBMS cover.lua：432x724 顶边紧贴抬升红线下方，向下铺满至原轨道底端 783 并裁切，
    /// 进场 1000..1800ms OutQuad 随 IntroSpeed 缩放；Static 模式下同时补绘抬升后的红判定线）。
    /// </summary>
    private partial class IidxLiftCoverLayer : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly IidxCoverConfig coverCfg;
        private readonly int totalColumns;
        private readonly bool animatedStage;
        private readonly float introSpeed;
        private readonly float defaultHitPos768;

        private readonly List<LiftLaneSlot> slots = new List<LiftLaneSlot>(2);
        private IidxIntroClock introClock;
        private Bindable<bool>? globalHitPosBindable;
        private Bindable<double>? hitPosBindable;
        private float effectiveLift1200;
        private float laneHeight1200 = iidx_lane_height_1200;
        private float laneBottom1200 = iidx_lane_bottom_1200;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private ISkinSource? skinSource { get; set; }

        [Resolved(canBeNull: true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        public IidxLiftCoverLayer(ISkin skin, IidxCoverConfig coverCfg, int totalColumns, bool animatedStage, float introSpeed, float defaultHitPos768)
        {
            this.skin = skin;
            this.coverCfg = coverCfg;
            this.totalColumns = totalColumns;
            this.animatedStage = animatedStage;
            this.introSpeed = introSpeed;
            this.defaultHitPos768 = defaultHitPos768;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var spCfg = IidxConfigSnapshot.Parse(skin);
            float lanesW = IsSpKeyCount(totalColumns) ? spCfg.SpLanesW1200 : iidx_cover_w_1200;
            float coverH = IsSpKeyCount(totalColumns) ? (iidx_cover_h_1200 * lanesW / iidx_cover_w_1200) : iidx_cover_h_1200;
            laneHeight1200 = IsSpKeyCount(totalColumns) ? spCfg.SpLaneHeight1200 : iidx_lane_height_1200;
            laneBottom1200 = IsSpKeyCount(totalColumns) ? spCfg.SpLaneBottom1200 : iidx_lane_bottom_1200;

            Texture? liftStill = skin.GetTexture("iidx/cover/lift");
            float[] laneXs = getLaneLeftXs1200(totalColumns, spCfg);

            foreach (float lx in laneXs)
            {
                var media = new IidxCoverMedia(liftStill, coverCfg.LiftMp4Path, FillMode.Fill)
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    Size = new Vector2(lanesW, coverH),
                };

                var clip = new Container
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Size = new Vector2(lanesW, 0f),
                    Masking = true,
                    Child = media,
                };

                var laneMask = new Container
                {
                    Position = new Vector2(lx, iidx_lane_top_1200),
                    Size = new Vector2(lanesW, laneHeight1200),
                    Masking = true,
                    Child = clip,
                };

                AddInternal(laneMask);

                Box? staticRedLine = null;
                if (!animatedStage)
                {
                    staticRedLine = new Box
                    {
                        Position = new Vector2(lx, laneBottom1200 - 2f),
                        Size = new Vector2(lanesW, 4f),
                        Colour = new Color4(255, 42, 42, 235),
                        Alpha = 0f,
                    };
                    AddInternal(staticRedLine);
                }

                slots.Add(new LiftLaneSlot(clip, media, staticRedLine));
            }

            if (ezConfig != null)
            {
                globalHitPosBindable = ezConfig.GetBindable<bool>(Ez2Setting.HitPositionGlobalEnable);
                hitPosBindable = ezConfig.GetBindable<double>(Ez2Setting.HitPosition);
                globalHitPosBindable.BindValueChanged(_ => refreshLiftMetric());
                hitPosBindable.BindValueChanged(_ => refreshLiftMetric());
            }

            refreshLiftMetric();
        }

        private void refreshLiftMetric()
        {
            effectiveLift1200 = computeEffectiveLift1200(skinSource, ezConfig, skin, defaultHitPos768);
        }

        protected override void Update()
        {
            base.Update();

            float liftClamped = Math.Clamp(effectiveLift1200, 0f, laneHeight1200 - 20f);
            bool showLift = coverCfg.LiftHeight > 0 && liftClamped > 0.5f;

            float introProgress = 1f;
            if (animatedStage && introSpeed > 0f)
            {
                double rawMs = introClock.Update(Clock, gameplayClock, gameplayState);
                double t = rawMs * introSpeed;
                if (t <= 1000.0)
                    introProgress = 0f;
                else if (t < 1800.0)
                {
                    float u = (float)((t - 1000.0) / 800.0);
                    introProgress = 1f - (1f - u) * (1f - u); // beatoraja acc = 2 (OutQuad)
                }
            }

            float visH = showLift ? liftClamped * introProgress : 0f;

            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                slot.Clip.Height = visH;
                if (visH > 0.5f)
                    slot.Media.EnsureVideoActive();

                if (slot.StaticRedLine != null)
                {
                    bool showStaticLine = effectiveLift1200 > 0.5f;
                    slot.StaticRedLine.Alpha = showStaticLine ? 1f : 0f;
                    if (showStaticLine)
                        slot.StaticRedLine.Y = Math.Clamp(laneBottom1200 - effectiveLift1200, iidx_lane_top_1200, laneBottom1200) - 2f;
                }
            }
        }

        private sealed class LiftLaneSlot
        {
            public readonly Container Clip;
            public readonly IidxCoverMedia Media;
            public readonly Box? StaticRedLine;

            public LiftLaneSlot(Container clip, IidxCoverMedia media, Box? staticRedLine)
            {
                Clip = clip;
                Media = media;
                StaticRedLine = staticRedLine;
            }
        }
    }

    /// <summary>
    /// 1:1 IIBMS SUDDEN+ / HIDDEN+ / 曲终合闸拉帘（Lanecover On Song End）与局内实时热键调帘控制器：
    /// - PageUp/PageDown：调 SUD+（向上开帘减白字 / 向下拉帘增白字）；
    /// - Shift + PageUp/PageDown：调 HID+（向上拉起 / 向下收起）；
    /// - Insert：一键开关 SUD+（临时收起/恢复）；
    /// - Ctrl：精细步进 1（默认步进 10），支持长按平滑连续滑动；
    /// - 停手 400ms 防抖自动回写 BeatmaniaIidxSkin 内存与 script-config.ini。
    /// </summary>
    private partial class IidxLaneCoverLayer : CompositeDrawable
    {
        private const double repeat_initial_delay_ms = 220.0;
        private const double repeat_interval_ms = 32.0;
        private const double save_debounce_ms = 400.0;
        private const double song_end_duration_ms = 1000.0;
        private const double numbers_hold_ms = 1500.0;
        private const double numbers_fade_ms = 250.0;

        private readonly ISkin skin;
        private readonly IidxCoverConfig coverCfg;
        private readonly int totalColumns;
        private readonly bool animatedStage;
        private readonly float introSpeed;
        private readonly float defaultHitPos768;

        private readonly List<CoverLaneSlot> slots = new List<CoverLaneSlot>(2);
        private IidxIntroClock introClock;
        private Bindable<bool>? globalHitPosBindable;
        private Bindable<double>? hitPosBindable;

        private int suddenValue;
        private int stowedSuddenValue;
        private bool suddenEnabled = true;
        private int hiddenValue;
        private float effectiveLift1200;
        private float laneHeight1200 = iidx_lane_height_1200;
        private float laneBottom1200 = iidx_lane_bottom_1200;
        private bool manualAdjusted;
        private bool adjustingHidden;

        // 长按连发状态
        private int heldDir;
        private Key heldKey = Key.Unknown;
        private bool heldIsHidden;
        private bool heldFine;
        private long heldNextRepeatTs;
        private bool introAdjustActiveSent;

        // 流速变动监听（F3/F4 调速自动点亮绿字）
        private IBindable<double>? timeRangeBindable;
        private double lastObservedTimeRange = double.NaN;
        private long loadCompleteTs;

        // 400ms 防抖持久化
        private bool dirtyForSave;
        private long lastChangeTs;

        // 白字/绿字显隐计时
        private long lastAdjustTs;
        private bool hasAdjustShown;
        private double firstNoteTime = double.NaN;
        private bool isAutoplay;

        // 曲终合闸拉帘状态
        private bool songEndActive;
        private long songEndStartTs;
        private float songEndStartSuddenH;

        public float LaneBottomY1200 => laneBottom1200;
        public int EffectiveSuddenPermille => suddenEnabled ? suddenValue : 0;
        public int HiddenPermille => hiddenValue;
        public float EffectiveLift1200 => effectiveLift1200;
        public int EffectiveLiftPermille => Math.Clamp((int)Math.Round(Math.Max(0f, effectiveLift1200) / laneHeight1200 * 1000.0), 0, 900);
        public float JudgeLineY1200 => Math.Clamp(laneBottom1200 - effectiveLift1200, iidx_lane_top_1200 + 20f, laneBottom1200);
        public float SuddenBottomY1200 { get; private set; } = iidx_lane_top_1200;
        public float HiddenTopY1200 { get; private set; } = iidx_lane_bottom_1200;
        public float NumbersOverlayAlpha { get; private set; }
        public bool ShowHiddenNumber => adjustingHidden || hiddenValue > 0;
        public bool IsSongEndActive => songEndActive;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private ISkinSource? skinSource { get; set; }

        [Resolved(canBeNull: true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        [Resolved(canBeNull: true)]
        private IScrollingInfo? scrollingInfo { get; set; }

        [Resolved(canBeNull: true)]
        private GameHost? gameHost { get; set; }

        public IidxLaneCoverLayer(ISkin skin, IidxCoverConfig coverCfg, int totalColumns, bool animatedStage, float introSpeed, float defaultHitPos768)
        {
            this.skin = skin;
            this.coverCfg = coverCfg;
            this.totalColumns = totalColumns;
            this.animatedStage = animatedStage;
            this.introSpeed = introSpeed;
            this.defaultHitPos768 = defaultHitPos768;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;

            suddenValue = Math.Clamp(coverCfg.SuddenPlus, 0, 900);
            stowedSuddenValue = suddenValue > 0 ? suddenValue : 200;
            hiddenValue = Math.Clamp(coverCfg.HiddenPlus, 0, 900);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            // 新局加载时清理上一局潜在残留的调帘挂起信号
            skin.GetConfig<string, bool>("iidx/intro/adjust_active/0");

            if (gameplayState != null)
            {
                isAutoplay = gameplayState.Mods?.Any(m => m is ModAutoplay) == true;
                var objs = gameplayState.Beatmap?.HitObjects;
                if (objs != null && objs.Count > 0)
                    firstNoteTime = objs[0].StartTime;
            }

            var spCfg = IidxConfigSnapshot.Parse(skin);
            float lanesW = IsSpKeyCount(totalColumns) ? spCfg.SpLanesW1200 : iidx_cover_w_1200;
            float coverH = IsSpKeyCount(totalColumns) ? (iidx_cover_h_1200 * lanesW / iidx_cover_w_1200) : iidx_cover_h_1200;
            laneHeight1200 = IsSpKeyCount(totalColumns) ? spCfg.SpLaneHeight1200 : iidx_lane_height_1200;
            laneBottom1200 = IsSpKeyCount(totalColumns) ? spCfg.SpLaneBottom1200 : iidx_lane_bottom_1200;
            HiddenTopY1200 = laneBottom1200;

            Texture? coverStill = skin.GetTexture("iidx/cover/lanecover");
            float[] laneXs = getLaneLeftXs1200(totalColumns, spCfg);

            foreach (float lx in laneXs)
            {
                // 1) HIDDEN+：复用 Lanecover 贴图（poster/静态）从判定线向上遮盖，顶边紧贴遮罩上沿
                var hidMedia = new IidxCoverMedia(coverStill, coverCfg.LanecoverMp4Path, FillMode.Fill)
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    Size = new Vector2(lanesW, coverH),
                };

                var hidClip = new Container
                {
                    Position = new Vector2(0f, laneHeight1200),
                    Size = new Vector2(lanesW, 0f),
                    Masking = true,
                    Child = hidMedia,
                };

                // 2) SUDDEN+（兼曲终合闸拉帘）：432x724 底边紧贴遮罩下沿，支持动态 *_anim.mp4 循环与 poster 回退
                var sudMedia = new IidxCoverMedia(coverStill, coverCfg.LanecoverMp4Path, FillMode.Fill)
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Size = new Vector2(lanesW, coverH),
                };

                var sudClip = new Container
                {
                    Position = Vector2.Zero,
                    Size = new Vector2(lanesW, 0f),
                    Masking = true,
                    Child = sudMedia,
                };

                var laneMask = new Container
                {
                    Position = new Vector2(lx, iidx_lane_top_1200),
                    Size = new Vector2(lanesW, laneHeight1200),
                    Masking = true,
                    Children = new Drawable[]
                    {
                        hidClip,
                        sudClip,
                    },
                };

                AddInternal(laneMask);
                slots.Add(new CoverLaneSlot(sudClip, sudMedia, hidClip, hidMedia));
            }

            if (ezConfig != null)
            {
                globalHitPosBindable = ezConfig.GetBindable<bool>(Ez2Setting.HitPositionGlobalEnable);
                hitPosBindable = ezConfig.GetBindable<double>(Ez2Setting.HitPosition);
                globalHitPosBindable.BindValueChanged(_ => refreshLiftMetric());
                hitPosBindable.BindValueChanged(_ => refreshLiftMetric());
            }

            refreshLiftMetric();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            loadCompleteTs = Stopwatch.GetTimestamp();

            if (!introAdjustActiveSent)
                skin.GetConfig<string, bool>("iidx/intro/adjust_active/0");

            if (scrollingInfo != null)
            {
                timeRangeBindable = scrollingInfo.TimeRange.GetBoundCopy();
                lastObservedTimeRange = timeRangeBindable.Value;
                timeRangeBindable.BindValueChanged(onTimeRangeChanged);
            }
        }

        private void onTimeRangeChanged(ValueChangedEvent<double> e)
        {
            if (!double.IsFinite(e.NewValue))
                return;

            double prev = lastObservedTimeRange;
            lastObservedTimeRange = e.NewValue;

            if (double.IsNaN(prev) || Math.Abs(e.NewValue - prev) <= 0.5)
                return;

            if ((gameplayClock?.IsPaused.Value ?? false) || songEndActive || gameplayState?.HasFailed == true)
                return;

            double sinceLoadMs = (Stopwatch.GetTimestamp() - loadCompleteTs) * 1000.0 / Stopwatch.Frequency;
            if (sinceLoadMs <= 200.0)
                return;

            markNumbersShown();
        }

        private void setIntroAdjustActive(bool active)
        {
            if (introAdjustActiveSent == active)
                return;

            introAdjustActiveSent = active;
            skin.GetConfig<string, bool>(active ? "iidx/intro/adjust_active/1" : "iidx/intro/adjust_active/0");
        }

        private void notifyIntroAdjustPulse()
        {
            skin.GetConfig<string, bool>("iidx/intro/adjust_pulse");
        }

        private void clearHeldCoverAdjust()
        {
            heldDir = 0;
            heldKey = Key.Unknown;
            setIntroAdjustActive(false);
        }

        private void refreshLiftMetric()
        {
            effectiveLift1200 = computeEffectiveLift1200(skinSource, ezConfig, skin, defaultHitPos768);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (gameplayState?.HasFailed == true || songEndActive || (gameplayClock?.IsPaused.Value ?? false))
                return false;

            if (e.Key == Key.Insert)
            {
                if (!e.Repeat)
                    toggleSudden();
                return true;
            }

            if (e.Key == Key.PageUp || e.Key == Key.PageDown)
            {
                if (e.Repeat)
                    return true;

                bool isHidden = e.ShiftPressed;
                bool fine = e.ControlPressed;
                // 视觉直观方向：PageUp 帘子上移（SUD+ 减 / HID+ 增），PageDown 帘子下移（SUD+ 增 / HID+ 减）
                int dir = e.Key == Key.PageUp ? (isHidden ? 1 : -1) : (isHidden ? -1 : 1);

                heldKey = e.Key;
                heldDir = dir;
                heldIsHidden = isHidden;
                heldFine = fine;
                heldNextRepeatTs = Stopwatch.GetTimestamp() + (long)(repeat_initial_delay_ms * Stopwatch.Frequency / 1000.0);

                setIntroAdjustActive(true);
                applyStep(isHidden, dir, fine);
                return true;
            }

            return base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyUpEvent e)
        {
            if ((e.Key == Key.PageUp || e.Key == Key.PageDown) && (heldKey == e.Key || heldKey == Key.Unknown))
                clearHeldCoverAdjust();

            base.OnKeyUp(e);
        }

        protected override void OnFocusLost(FocusLostEvent e)
        {
            clearHeldCoverAdjust();
            base.OnFocusLost(e);
        }

        private void toggleSudden()
        {
            manualAdjusted = true;
            adjustingHidden = false;

            if (suddenEnabled && suddenValue > 0)
            {
                stowedSuddenValue = suddenValue;
                suddenEnabled = false;
            }
            else
            {
                suddenEnabled = true;
                if (suddenValue <= 0)
                    suddenValue = stowedSuddenValue > 0 ? stowedSuddenValue : 200;
            }

            markAdjusted();
            notifyIntroAdjustPulse();
        }

        private void applyStep(bool isHidden, int dir, bool fine)
        {
            manualAdjusted = true;
            adjustingHidden = isHidden;
            int step = fine ? 1 : 10;

            if (isHidden)
            {
                hiddenValue = Math.Clamp(hiddenValue + dir * step, 0, 900);
            }
            else
            {
                if (!suddenEnabled)
                {
                    suddenEnabled = true;
                    suddenValue = dir > 0 ? Math.Clamp(step, 0, 900) : Math.Clamp(stowedSuddenValue + dir * step, 0, 900);
                }
                else
                {
                    suddenValue = Math.Clamp(suddenValue + dir * step, 0, 900);
                    if (suddenValue > 0)
                        stowedSuddenValue = suddenValue;
                }
            }

            markAdjusted();
            notifyIntroAdjustPulse();
        }

        private void markNumbersShown()
        {
            lastAdjustTs = Stopwatch.GetTimestamp();
            hasAdjustShown = true;
        }

        private void markAdjusted()
        {
            long nowTs = Stopwatch.GetTimestamp();
            lastAdjustTs = nowTs;
            hasAdjustShown = true;
            dirtyForSave = true;
            lastChangeTs = nowTs;
        }

        private void flushPersistIfDirty()
        {
            if (!dirtyForSave)
                return;

            dirtyForSave = false;
            skin.GetConfig<string, bool>($"iidx/cover/commit/{EffectiveSuddenPermille}/{hiddenValue}");
        }

        protected override void Update()
        {
            base.Update();

            long nowTs = Stopwatch.GetTimestamp();

            // 暂停、失焦、失败、曲终或底层键盘松开时立即停止连发并复位挂起态，杜绝卡住开局等待
            bool holdBlocked = (gameplayClock?.IsPaused.Value ?? false)
                               || songEndActive
                               || gameplayState?.HasFailed == true
                               || (gameHost != null && !gameHost.IsActive.Value);

            if (!holdBlocked && heldKey != Key.Unknown)
            {
                var input = GetContainingInputManager();
                if (input != null && !input.CurrentState.Keyboard.Keys.IsPressed(heldKey))
                    holdBlocked = true;
            }

            if (holdBlocked)
            {
                clearHeldCoverAdjust();
            }
            else if (heldDir != 0 && nowTs >= heldNextRepeatTs)
            {
                applyStep(heldIsHidden, heldDir, heldFine);
                heldNextRepeatTs = nowTs + (long)(repeat_interval_ms * Stopwatch.Frequency / 1000.0);
            }

            if (dirtyForSave)
            {
                double sinceChangeMs = (nowTs - lastChangeTs) * 1000.0 / Stopwatch.Frequency;
                if (sinceChangeMs >= save_debounce_ms)
                    flushPersistIfDirty();
            }

            // 进场动画（1000..1800ms OutQuad，随 IntroSpeed 缩放；Instant / Static / 手动微调后直接到位）
            double rawIntroMs = introClock.Update(Clock, gameplayClock, gameplayState);
            float introProgress = 1f;
            if (!manualAdjusted && animatedStage && introSpeed > 0f)
            {
                double t = rawIntroMs * introSpeed;
                if (t <= 1000.0)
                    introProgress = 0f;
                else if (t < 1800.0)
                {
                    float u = (float)((t - 1000.0) / 800.0);
                    introProgress = 1f - (1f - u) * (1f - u);
                }
            }

            float judgeY = JudgeLineY1200;
            float playableH = Math.Max(1f, judgeY - iidx_lane_top_1200);
            float baseSudH = playableH * (EffectiveSuddenPermille / 1000f) * introProgress;
            float baseHidH = playableH * (hiddenValue / 1000f) * introProgress;

            // 曲终合闸拉帘（Lanecover On Song End）：最后 Note 结束且非 Autoplay 且非失败 -> 1000ms OutQuad 合闸至全轨 723px
            bool completedPass = scoreProcessor != null
                                 && scoreProcessor.HasCompleted.Value
                                 && gameplayState?.HasFailed != true
                                 && !isAutoplay
                                 && coverCfg.LanecoverOnSongEnd;

            float finalSudH = baseSudH;
            if (completedPass)
            {
                if (!songEndActive)
                {
                    songEndActive = true;
                    songEndStartTs = nowTs;
                    songEndStartSuddenH = baseSudH;
                    clearHeldCoverAdjust();
                }

                double elapsedMs = Math.Max(0.0, (nowTs - songEndStartTs) * 1000.0 / Stopwatch.Frequency);
                float u = (float)Math.Clamp(elapsedMs / song_end_duration_ms, 0.0, 1.0);
                float ease = 1f - (1f - u) * (1f - u); // acc = 2 (OutQuad)
                finalSudH = songEndStartSuddenH + (laneHeight1200 - songEndStartSuddenH) * ease;
            }
            else
            {
                if (songEndActive)
                    songEndActive = false;
            }

            SuddenBottomY1200 = iidx_lane_top_1200 + finalSudH;
            HiddenTopY1200 = judgeY - baseHidH;

            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];

                slot.SudClip.Height = finalSudH;
                if (finalSudH > 0.5f)
                    slot.SudMedia.EnsureVideoActive();

                float hidLocalTop = (judgeY - iidx_lane_top_1200) - baseHidH;
                slot.HidClip.Y = Math.Max(0f, hidLocalTop);
                slot.HidClip.Height = Math.Max(0f, (judgeY - iidx_lane_top_1200) - slot.HidClip.Y);
                if (slot.HidClip.Height > 0.5f)
                    slot.HidMedia.EnsureVideoActive();
            }

            // 计算白字/绿字显隐透明度：调帘期间常亮 + 停手 1.5s 后 250ms 淡出；开局有遮罩/抬升时首键前短暂展示
            if (songEndActive || gameplayState?.HasFailed == true)
            {
                NumbersOverlayAlpha = 0f;
            }
            else
            {
                float alpha = 0f;

                if (hasAdjustShown)
                {
                    double sinceAdj = (nowTs - lastAdjustTs) * 1000.0 / Stopwatch.Frequency;
                    if (sinceAdj <= numbers_hold_ms)
                        alpha = 1f;
                    else if (sinceAdj < numbers_hold_ms + numbers_fade_ms)
                        alpha = (float)(1.0 - (sinceAdj - numbers_hold_ms) / numbers_fade_ms);
                    else
                        hasAdjustShown = false;
                }

                bool anyActiveCover = EffectiveSuddenPermille > 0 || hiddenValue > 0 || EffectiveLiftPermille > 0;
                if (anyActiveCover && introProgress >= 0.99f && !double.IsNaN(firstNoteTime))
                {
                    double msToFirst = firstNoteTime - Clock.CurrentTime;
                    if (msToFirst > 0.0)
                    {
                        float introAlpha = msToFirst >= 300.0 ? 1f : (float)Math.Clamp(msToFirst / 300.0, 0.0, 1.0);
                        alpha = Math.Max(alpha, introAlpha);
                    }
                }

                NumbersOverlayAlpha = alpha;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            clearHeldCoverAdjust();
            timeRangeBindable?.UnbindAll();
            flushPersistIfDirty();
            base.Dispose(isDisposing);
        }

        private sealed class CoverLaneSlot
        {
            public readonly Container SudClip;
            public readonly IidxCoverMedia SudMedia;
            public readonly Container HidClip;
            public readonly IidxCoverMedia HidMedia;

            public CoverLaneSlot(Container sudClip, IidxCoverMedia sudMedia, Container hidClip, IidxCoverMedia hidMedia)
            {
                SudClip = sudClip;
                SudMedia = sudMedia;
                HidClip = hidClip;
                HidMedia = hidMedia;
            }
        }
    }

    /// <summary>
    /// 1:1 IIBMS cover.lua 白字 / 琥珀色 IIDX 等效白字 / 绿字（含变速谱面 min-main-max SV 绿字）街机位图数字层：
    /// 复用皮肤原生 native/digits/bpms 位图数字，零宿主杂乱 UI。
    /// 绿字严格按 beatoraja IntegerPropertyFactory.java (ID 313): round(TimeRange_ms / nowSv * (1 - sudden) * 0.6)。
    /// </summary>
    private partial class IidxCoverNumbersOverlay : CompositeDrawable
    {
        private static readonly Color4 colour_white = Color4.White;
        private static readonly Color4 colour_amber = new Color4(255, 196, 80, 255);
        private static readonly Color4 colour_green = new Color4(90, 215, 93, 255);
        private static readonly Color4 colour_hidden = new Color4(180, 235, 255, 255);

        private readonly ISkin skin;
        private readonly IidxLaneCoverLayer coverLayer;
        private readonly int totalColumns;

        private readonly Texture?[] digits = new Texture?[10];
        private readonly List<SideNumberCluster> sides = new List<SideNumberCluster>(2);

        private bool hasSvVariation;
        private double minSv = 1.0;
        private double mainSv = 1.0;
        private double maxSv = 1.0;

        [Resolved(canBeNull: true)]
        private IScrollingInfo? scrollingInfo { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public IidxCoverNumbersOverlay(ISkin skin, IidxLaneCoverLayer coverLayer, int totalColumns)
        {
            this.skin = skin;
            this.coverLayer = coverLayer;
            this.totalColumns = totalColumns;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            for (int i = 0; i < 10; i++)
                digits[i] = skin.GetTexture($"iidx/digit/bpms/{i}") ?? skin.GetTexture($"iidx/digit/bpm/{i}");

            analyzeBeatmapSv();

            var spCfg = IidxConfigSnapshot.Parse(skin);
            float lanesW = IsSpKeyCount(totalColumns) ? spCfg.SpLanesW1200 : iidx_cover_w_1200;
            float[] laneXs = getLaneLeftXs1200(totalColumns, spCfg);
            foreach (float lx in laneXs)
            {
                var cluster = new SideNumberCluster(lx, lanesW, digits, hasSvVariation);
                sides.Add(cluster);
                AddInternal(cluster);
            }
        }

        private void analyzeBeatmapSv()
        {
            var beatmap = gameplayState?.Beatmap;
            var effPoints = beatmap?.ControlPointInfo?.EffectPoints;
            if (effPoints == null || effPoints.Count <= 1)
                return;

            double lo = double.MaxValue;
            double hi = double.MinValue;
            foreach (var ep in effPoints)
            {
                double s = Math.Clamp(ep.ScrollSpeed, 0.05, 20.0);
                if (s < lo) lo = s;
                if (s > hi) hi = s;
            }

            if (hi - lo > 0.01)
            {
                hasSvVariation = true;
                minSv = lo;
                maxSv = hi;
                mainSv = 1.0;
            }
        }

        protected override void Update()
        {
            base.Update();

            float overlayAlpha = coverLayer.NumbersOverlayAlpha;
            if (overlayAlpha <= 0.001f)
            {
                if (Alpha != 0f)
                    Alpha = 0f;
                return;
            }

            Alpha = overlayAlpha;

            int wn = coverLayer.EffectiveSuddenPermille;
            int hid = coverLayer.HiddenPermille;
            int lift = coverLayer.EffectiveLiftPermille;
            int iidxWn = (int)Math.Round(wn * (1000.0 - lift) / 1000.0);

            double timeRangeMs = Math.Max(1.0, scrollingInfo?.TimeRange.Value ?? 500.0);
            double nowSv = 1.0;
            if (hasSvVariation && gameplayState?.Beatmap != null)
            {
                var ep = gameplayState.Beatmap.ControlPointInfo.EffectPointAt(Clock.CurrentTime);
                if (ep != null && ep.ScrollSpeed > 0.01)
                    nowSv = Math.Clamp(ep.ScrollSpeed, 0.05, 20.0);
            }

            double visRatio = Math.Clamp(1.0 - wn / 1000.0, 0.01, 1.0);
            int greenNow = Math.Clamp((int)Math.Round((timeRangeMs / nowSv) * visRatio * 0.6), 0, 9999);
            int greenMin = hasSvVariation ? Math.Clamp((int)Math.Round((timeRangeMs / maxSv) * visRatio * 0.6), 0, 9999) : greenNow;
            int greenMain = hasSvVariation ? Math.Clamp((int)Math.Round((timeRangeMs / mainSv) * visRatio * 0.6), 0, 9999) : greenNow;
            int greenMax = hasSvVariation ? Math.Clamp((int)Math.Round((timeRangeMs / minSv) * visRatio * 0.6), 0, 9999) : greenNow;

            float sudRowY = Math.Clamp(coverLayer.SuddenBottomY1200 - 23f, iidx_lane_top_1200 + 4f, coverLayer.LaneBottomY1200 - 24f);
            float liftRowY = Math.Clamp(coverLayer.JudgeLineY1200 + 5f, iidx_lane_top_1200 + 28f, coverLayer.LaneBottomY1200 - 22f);
            float hidRowY = Math.Clamp(coverLayer.HiddenTopY1200 + 4f, iidx_lane_top_1200 + 28f, coverLayer.JudgeLineY1200 - 22f);

            for (int i = 0; i < sides.Count; i++)
            {
                sides[i].Refresh(
                    wn, iidxWn, greenNow,
                    hasSvVariation, greenMin, greenMain, greenMax,
                    lift, hid, coverLayer.ShowHiddenNumber,
                    sudRowY, liftRowY, hidRowY, coverLayer.JudgeLineY1200);
            }
        }

        private partial class SideNumberCluster : CompositeDrawable
        {
            private readonly float lx;
            private readonly float lanesW;
            private readonly Texture?[] digits;
            private readonly bool hasSv;

            // SUD+ 行：左中白字 (3位) + 琥珀 IIDX 白字 (3位) + 右中绿字 (4位)
            private readonly Sprite[] sudWhiteDigits;
            private readonly Sprite[] sudAmberDigits;
            private readonly Sprite[] sudGreenDigits;

            // 可选 SV 变速行：min - main - max 绿字
            private readonly Sprite[]? svMinDigits;
            private readonly Sprite[]? svMainDigits;
            private readonly Sprite[]? svMaxDigits;
            private readonly Box? svBarLeft;
            private readonly Box? svBarRight;

            // LIFT 行：左中白字 (3位) + 右中绿字 (4位)
            private readonly Sprite[] liftWhiteDigits;
            private readonly Sprite[] liftGreenDigits;

            // HID+ 行：青白字 (3位)
            private readonly Sprite[] hidDigits;

            public SideNumberCluster(float lx, float lanesW, Texture?[] digits, bool hasSv)
            {
                this.lx = lx;
                this.lanesW = lanesW;
                this.digits = digits;
                this.hasSv = hasSv;
                Size = new Vector2(1920f, 1200f);

                // 对齐 IIBMS cover.lua: val_x_off = -35, dig_x_off = -45
                float valX = lx + lanesW / 3f - 35f;
                float gx = lx + lanesW * 2f / 3f - 45f;

                sudWhiteDigits = createRow(3, valX, 0f, 21f, 20f, colour_white);
                sudAmberDigits = createRow(3, valX + 68f, 0f, 15f, 14f, colour_amber);
                sudGreenDigits = createRow(4, gx, 0f, 21f, 20f, colour_green);

                if (hasSv)
                {
                    svMinDigits = createRow(4, gx - 80f, 0f, 17f, 16f, colour_green);
                    svMainDigits = createRow(4, gx, 0f, 17f, 16f, colour_green);
                    svMaxDigits = createRow(4, gx + 80f, 0f, 17f, 16f, colour_green);
                    AddInternal(svBarLeft = new Box { X = gx - 10f, Size = new Vector2(10f, 4f), Colour = colour_green, Alpha = 0f });
                    AddInternal(svBarRight = new Box { X = gx + 70f, Size = new Vector2(10f, 4f), Colour = colour_green, Alpha = 0f });
                }

                liftWhiteDigits = createRow(3, valX, 0f, 21f, 20f, colour_white);
                liftGreenDigits = createRow(4, gx, 0f, 21f, 20f, colour_green);

                hidDigits = createRow(3, valX, 0f, 21f, 20f, colour_hidden);
            }

            private Sprite[] createRow(int count, float startX, float y, float w, float h, Color4 col)
            {
                var arr = new Sprite[count];
                for (int i = 0; i < count; i++)
                {
                    var sp = new Sprite
                    {
                        Position = new Vector2(startX + i * w, y),
                        Size = new Vector2(w, h),
                        Texture = digits[0],
                        Colour = col,
                        Alpha = 0f,
                    };
                    arr[i] = sp;
                    AddInternal(sp);
                }
                return arr;
            }

            public void Refresh(
                int wn, int iidxWn, int greenNow,
                bool showSv, int greenMin, int greenMain, int greenMax,
                int lift, int hid, bool showHid,
                float sudRowY, float liftRowY, float hidRowY, float judgeLineY1200)
            {
                setRow(sudWhiteDigits, wn, sudRowY, visible: true);
                setRow(sudAmberDigits, iidxWn, sudRowY + 6f, visible: lift > 0);
                setRow(sudGreenDigits, greenNow, sudRowY, visible: true);

                bool showHidRow = showHid && hid > 0 && Math.Abs(hidRowY - sudRowY) > 22f;

                if (hasSv && svMinDigits != null && svMainDigits != null && svMaxDigits != null && svBarLeft != null && svBarRight != null)
                {
                    bool aboveRoom = sudRowY >= iidx_lane_top_1200 + 28f;
                    float svY = aboveRoom ? sudRowY - 22f : sudRowY + 24f;
                    bool canShowSv = showSv
                                     && svY >= iidx_lane_top_1200 + 4f
                                     && svY + 16f < judgeLineY1200 - 4f
                                     && (!showHidRow || Math.Abs(svY - hidRowY) >= 20f);
                    setRow(svMinDigits, greenMin, svY, canShowSv);
                    setRow(svMainDigits, greenMain, svY, canShowSv);
                    setRow(svMaxDigits, greenMax, svY, canShowSv);
                    svBarLeft.Y = svY + 6f;
                    svBarRight.Y = svY + 6f;
                    svBarLeft.Alpha = canShowSv ? 1f : 0f;
                    svBarRight.Alpha = canShowSv ? 1f : 0f;
                }

                bool showLift = lift > 0;
                setRow(liftWhiteDigits, lift, liftRowY, showLift);
                setRow(liftGreenDigits, greenNow, liftRowY, showLift);

                setRow(hidDigits, hid, hidRowY, showHidRow);
            }

            private void setRow(Sprite[] row, int value, float y, bool visible)
            {
                if (!visible)
                {
                    for (int i = 0; i < row.Length; i++)
                        row[i].Alpha = 0f;
                    return;
                }

                int v = Math.Max(0, value);
                for (int i = row.Length - 1; i >= 0; i--)
                {
                    int d = v % 10;
                    bool showDigit = i == row.Length - 1 || v > 0;
                    v /= 10;

                    var sp = row[i];
                    sp.Y = y;
                    sp.Texture = digits[d];
                    sp.Alpha = showDigit ? 1f : 0f;
                }
            }
        }
    }

    /// <summary>
    /// 1:1 复原 IIBMS loading.lua 的 Get Ready 开局提示动画（1000ms 原速 + 500ms 缓冲衔接 t=0 开曲）：
    /// Normal 文字渐显停留淡出 + Additive 500..900ms 高光闪爆 + 居中展开 120ms 周期闪烁扫描条。
    /// - anchorBeforeZero == true 时与宿主零点前门控点 -(readyWindowRealMs * rate) 100% 同步：
    ///   仅当 prevClockTime >= holdGateTime 且 dt > 0（门控彻底放行向 t=0 推进）才累加 readyElapsedMs，
    ///   保证舞台展开、1200ms 空白期与调参挂起/松手冷却全程 100% 不可见、绝不抢跑；
    /// - anchorBeforeZero == false 时按 introClock 真实流逝时间 >= readyStartRealMs 触发，同样保留完整 1200ms 空白期并原速播放 1000ms。
    /// </summary>
    private partial class IidxGetReadyOverlay : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly int totalColumns;
        private readonly float introSpeed;
        private readonly double readyStartRealMs;
        private readonly double readyWindowRealMs;
        private readonly bool anchorBeforeZero;
        private readonly List<(Sprite BaseText, Sprite GlowText, Sprite Bar)> sides = new List<(Sprite, Sprite, Sprite)>(2);
        private IidxIntroClock introClock;
        private bool prevClockInitialized;
        private double prevClockTime;
        private double readyElapsedMs;
        private bool disabled;
        private bool finished;
        private bool spritesVisible;

        [Resolved(canBeNull: true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public IidxGetReadyOverlay(
            ISkin skin,
            int totalColumns,
            float introSpeed = 1f,
            double readyStartRealMs = 3000.0,
            double readyWindowRealMs = 1500.0,
            bool anchorBeforeZero = false)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            this.introSpeed = introSpeed;
            this.readyStartRealMs = double.IsFinite(readyStartRealMs) ? Math.Clamp(readyStartRealMs, 0.0, 15000.0) : 3000.0;
            this.readyWindowRealMs = double.IsFinite(readyWindowRealMs) ? Math.Clamp(readyWindowRealMs, 1000.0, 10000.0) : 1500.0;
            this.anchorBeforeZero = anchorBeforeZero;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (introSpeed <= 0f)
            {
                disabled = true;
                return;
            }
            Texture? readyTex = skin.GetTexture("iidx/ui/ready");
            Texture? barTex = skin.GetTexture("iidx/ui/readybar");
            if (readyTex == null && barTex == null)
            {
                disabled = true;
                return;
            }

            // DP: 1P 轨道中心 675, 2P 轨道中心 1245; SP: laneX + lanesW * 0.5
            // Y 坐标: loading.lua ly=519 (h=33) -> cy=604.5; lpy=503 (h=12) -> cy=631.0
            var spCfg = IidxConfigSnapshot.Parse(skin);
            float[] centers = IsDpKeyCount(totalColumns)
                ? new[] { 675f, 1245f }
                : new[] { spCfg.SpLaneLeftX1200 + spCfg.SpLanesW1200 * 0.5f };

            foreach (float cx in centers)
            {
                var baseText = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(cx, 604.5f),
                    Size = new Vector2(399f, 33f),
                    Texture = readyTex,
                    Alpha = 0f,
                };
                var glowText = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(cx, 604.5f),
                    Size = new Vector2(399f, 33f),
                    Texture = readyTex,
                    Blending = additive_preserve_alpha,
                    Alpha = 0f,
                };
                var bar = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(cx, 631.0f),
                    Size = new Vector2(0f, 12f),
                    Texture = barTex,
                    Alpha = 0f,
                };

                AddInternal(baseText);
                AddInternal(glowText);
                AddInternal(bar);
                sides.Add((baseText, glowText, bar));
            }
        }

        private void hideSprites()
        {
            if (!spritesVisible)
                return;

            spritesVisible = false;
            for (int i = 0; i < sides.Count; i++)
            {
                sides[i].BaseText.Alpha = 0f;
                sides[i].GlowText.Alpha = 0f;
                sides[i].Bar.Alpha = 0f;
            }
        }

        protected override void Update()
        {
            base.Update();

            if (disabled)
                return;

            double t;

            if (anchorBeforeZero)
            {
                double now = Clock.CurrentTime;
                double rate = Math.Abs(gameplayClock?.Rate ?? Clock.Rate);
                if (!double.IsFinite(rate) || rate < 0.05)
                    rate = 1.0;

                double holdGateTime = -(readyWindowRealMs * rate);

                if (!prevClockInitialized)
                {
                    prevClockInitialized = true;
                    prevClockTime = now;
                    return;
                }

                double prev = prevClockTime;
                double dt = now - prev;
                prevClockTime = now;

                // 兼容开局 Reset 跳负时间与回放倒退至门控点之前：彻底复位 Get Ready 状态
                if (now < holdGateTime)
                {
                    readyElapsedMs = 0.0;
                    finished = false;
                    hideSprites();
                    return;
                }

                if (gameplayClock != null && gameplayClock.IsPaused.Value)
                    return;

                if (dt < 0.0)
                {
                    // 兼容在 [-readyWindow, 0) 内小幅回放倒退
                    readyElapsedMs = Math.Max(0.0, readyElapsedMs + dt / rate);
                    if (readyElapsedMs < 1000.0)
                        finished = false;

                    if (readyElapsedMs <= 0.0)
                    {
                        hideSprites();
                        return;
                    }
                }
                else
                {
                    if (finished)
                        return;

                    // 若从未触发却已处于 t >= 0（如回放直跳曲中 / 跳过开局），直接结清，避免曲中误弹
                    if (readyElapsedMs <= 0.0 && prev >= 0.0)
                    {
                        finished = true;
                        hideSprites();
                        return;
                    }

                    // 只有 prevClockTime >= holdGateTime 且 dt > 0（门控已放行、正在向 t=0 推进）才累加
                    if (prev >= holdGateTime && dt > 0.0)
                        readyElapsedMs += dt / rate;

                    if (readyElapsedMs <= 0.0)
                        return;
                }

                t = readyElapsedMs;
            }
            else
            {
                if (finished)
                    return;

                // 用户关闭 IntroHoldOnAdjust 时：按真实流逝时间 >= readyStartRealMs 触发，原速 1.0x 播足 1000ms
                double elapsedRealMs = introClock.Update(Clock, gameplayClock, gameplayState);
                t = elapsedRealMs - readyStartRealMs;
                if (t < 0.0)
                    return;
            }

            if (t >= 1000.0)
            {
                finished = true;
                hideSprites();
                return;
            }

            // ready (Normal): 0..600 fade in, 600..900 hold, 900..1000 fade out
            float baseAlpha = t <= 600.0
                ? (float)(t / 600.0)
                : t <= 900.0 ? 1f : (float)((1000.0 - t) / 100.0);

            // ready (Additive flash): 500..600 burst in, 600..900 fade out
            float glowAlpha = t < 500.0 || t >= 900.0
                ? 0f
                : t <= 600.0 ? (float)((t - 500.0) / 100.0) : (float)((900.0 - t) / 300.0);

            // readybar: 0..600 width 0->399 & fade in, 600..900 hold, 900..1000 fade out, 120ms blink cycle
            float barW = t <= 600.0 ? (float)(399.0 * (t / 600.0)) : 399f;
            bool blinkOn = ((int)(t / 60.0) & 1) == 0;
            float barAlpha = blinkOn ? baseAlpha : 0f;

            spritesVisible = true;
            for (int i = 0; i < sides.Count; i++)
            {
                sides[i].BaseText.Alpha = baseAlpha;
                sides[i].GlowText.Alpha = glowAlpha;
                sides[i].Bar.Width = barW;
                sides[i].Bar.Alpha = barAlpha;
            }
        }
    }

    /// <summary>
    /// 达成 Full Combo 瞬间按需懒加载 fc_dp.bin 与图集并播放 26 套历代实机全连爆发演出。
    /// 平时零显存占用，纯只读监听 ScoreProcessor，并与宿主 Full Combo 语义对齐、支持回放倒退复原。
    /// </summary>
    private partial class IidxFullComboOverlay : CompositeDrawable
    {
        private readonly ISkin skin;
        private readonly int totalColumns;
        private int recordedComboBreaks;
        private bool triggered;

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public IidxFullComboOverlay(ISkin skin, int totalColumns = 16)
        {
            this.skin = skin;
            this.totalColumns = totalColumns;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (scoreProcessor != null)
            {
                recordedComboBreaks = countComboBreaksFromStatistics(scoreProcessor.Statistics);
                scoreProcessor.NewJudgement += onNewJudgement;
                scoreProcessor.JudgementReverted += onJudgementReverted;
            }
        }

        private void onNewJudgement(JudgementResult result)
        {
            if (scoreProcessor != null && isComboBreakingResult(result) && (!result.FailedAtJudgement || scoreProcessor.ApplyNewJudgementsWhenFailed))
                recordedComboBreaks++;
        }

        private void onJudgementReverted(JudgementResult result)
        {
            if (scoreProcessor != null && isComboBreakingResult(result) && (!result.FailedAtJudgement || scoreProcessor.ApplyNewJudgementsWhenFailed))
                recordedComboBreaks = Math.Max(0, recordedComboBreaks - 1);
        }

        protected override void Update()
        {
            base.Update();

            if (scoreProcessor == null)
                return;

            if (!scoreProcessor.HasCompleted.Value)
            {
                if (triggered)
                {
                    triggered = false;
                    ClearInternal();
                }
                return;
            }

            if (triggered)
                return;

            if (gameplayState?.HasFailed == true || !isFullCombo(scoreProcessor, recordedComboBreaks))
            {
                triggered = true;
                return;
            }

            triggered = true;

            byte[]? bin = skin.GetConfig<string, byte[]>("iidx/fullcombo/bin")?.Value;
            if (bin == null || bin.Length < 20)
                return;

            var fcData = IidxAnimData.Parse(bin, skin);
            if (fcData == null || fcData.Tracks.Length == 0)
                return;

            var fcTimeline = new IidxTimelineTrackLayer(fcData, 0, fcData.Tracks.Length, -1, null, useRealTimeClock: true);
            if (IsSpKeyCount(totalColumns))
            {
                var spCfg = IidxConfigSnapshot.Parse(skin);
                float sx = spCfg.SpLanesW1200 / 432f;
                float sy = spCfg.SpLaneHeight1200 / 723f;
                AddInternal(new Container
                {
                    Position = new Vector2(spCfg.SpLaneLeftX1200, iidx_lane_top_1200),
                    Size = new Vector2(432f, 723f),
                    Scale = new Vector2(sx, sy),
                    Child = new Container
                    {
                        Position = new Vector2(-459f, -iidx_lane_top_1200),
                        Size = new Vector2(1920f, 1200f),
                        Child = fcTimeline,
                    },
                });
            }
            else
            {
                AddInternal(fcTimeline);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement -= onNewJudgement;
                scoreProcessor.JudgementReverted -= onJudgementReverted;
            }

            base.Dispose(isDisposing);
        }
    }

    /// <summary>
    /// 1:1 复刻 IIBMS loading.lua 的曲末 500ms 全屏黑幕淡入过渡（通关后最后 500ms alpha 0 -> 1 丝滑衔接结算页）：
    /// - 仅作视觉呈现，不拦截任何输入，玩家提前手动跳过时直接切屏不阻塞；
    /// - 与宿主 ez/gameplay/outro_delay_ms / outro_fc_delay_ms 严格同频（真实时间计数）；
    /// - 回放倒退 HasCompleted 变回 false 或失败时立即复原 alpha = 0，绝不卡黑屏。
    /// </summary>
    private partial class IidxOutroFadeOverlay : CompositeDrawable
    {
        private const double fade_duration_ms = 500.0;

        private readonly ISkin skin;
        private Box fadeBox = null!;
        private double normalOutroDelayMs = 1500.0;
        private double fcOutroDelayMs = 1500.0;
        private int recordedComboBreaks;
        private bool outroActive;
        private bool activeFadeEnabled;
        private double activeFadeStartMs;
        private long outroStartTimestamp;

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        public override bool HandlePositionalInput => false;
        public override bool HandleNonPositionalInput => false;

        public IidxOutroFadeOverlay(ISkin skin)
        {
            this.skin = skin;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            double rawNormal = skin.GetConfig<string, double>("ez/gameplay/outro_delay_ms")?.Value ?? 1000.0;
            normalOutroDelayMs = double.IsFinite(rawNormal) ? Math.Clamp(rawNormal, 1000.0, 30000.0) : 1000.0;

            double rawFc = skin.GetConfig<string, double>("ez/gameplay/outro_fc_delay_ms")?.Value ?? normalOutroDelayMs;
            fcOutroDelayMs = double.IsFinite(rawFc) ? Math.Clamp(rawFc, 1000.0, 30000.0) : normalOutroDelayMs;

            InternalChild = fadeBox = new Box
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(4000f, 3000f),
                Colour = Color4.Black,
                Alpha = 0f,
                BypassAutoSizeAxes = Axes.Both,
            };

            if (scoreProcessor != null)
            {
                recordedComboBreaks = countComboBreaksFromStatistics(scoreProcessor.Statistics);
                scoreProcessor.NewJudgement += onNewJudgement;
                scoreProcessor.JudgementReverted += onJudgementReverted;
            }
        }

        private void onNewJudgement(JudgementResult result)
        {
            if (scoreProcessor != null && isComboBreakingResult(result) && (!result.FailedAtJudgement || scoreProcessor.ApplyNewJudgementsWhenFailed))
                recordedComboBreaks++;
        }

        private void onJudgementReverted(JudgementResult result)
        {
            if (scoreProcessor != null && isComboBreakingResult(result) && (!result.FailedAtJudgement || scoreProcessor.ApplyNewJudgementsWhenFailed))
                recordedComboBreaks = Math.Max(0, recordedComboBreaks - 1);
        }

        protected override void Update()
        {
            base.Update();

            if (scoreProcessor == null)
                return;

            bool completedPass = scoreProcessor.HasCompleted.Value && gameplayState?.HasFailed != true;
            if (!completedPass)
            {
                if (outroActive || fadeBox.Alpha > 0f)
                {
                    outroActive = false;
                    activeFadeEnabled = false;
                    fadeBox.Alpha = 0f;
                }
                return;
            }

            if (!outroActive)
            {
                outroActive = true;
                outroStartTimestamp = Stopwatch.GetTimestamp();
                bool fc = isFullCombo(scoreProcessor, recordedComboBreaks);
                double totalOutroMs = fc ? fcOutroDelayMs : normalOutroDelayMs;
                activeFadeEnabled = totalOutroMs > 1000.5;
                activeFadeStartMs = Math.Max(0.0, totalOutroMs - fade_duration_ms);
            }

            if (!activeFadeEnabled)
            {
                fadeBox.Alpha = 0f;
                return;
            }

            double elapsedMs = Math.Max(0.0, (Stopwatch.GetTimestamp() - outroStartTimestamp) * 1000.0 / Stopwatch.Frequency);
            if (elapsedMs <= activeFadeStartMs)
            {
                fadeBox.Alpha = 0f;
                return;
            }

            fadeBox.Alpha = Math.Clamp((float)((elapsedMs - activeFadeStartMs) / fade_duration_ms), 0f, 1f);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement -= onNewJudgement;
                scoreProcessor.JudgementReverted -= onJudgementReverted;
            }

            base.Dispose(isDisposing);
        }
    }

    /// <summary>
    /// 失败瞬间按需懒加载当前舞台专属 failed.bin 与 failed_0.png，以真实时间恒速原尺寸原色播放 2980ms 街机关门演出
    /// （配合 ez/gameplay/disable_fail_animation = true 与 fail_duration_ms = 3000 完整衔接 FailOverlay）。平时零显存占用。
    /// </summary>
    private partial class IidxFailedOverlay : CompositeDrawable
    {
        private readonly ISkin skin;
        private bool enabled;
        private bool triggered;

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private HealthProcessor? healthProcessor { get; set; }

        public IidxFailedOverlay(ISkin skin)
        {
            this.skin = skin;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            enabled = skin.GetConfig<string, bool>("ez/gameplay/disable_fail_animation")?.Value ?? true;
        }

        protected override void Update()
        {
            base.Update();

            if (!enabled)
                return;

            bool failed = (gameplayState?.HasFailed ?? false) || (healthProcessor?.HasFailed ?? false);
            if (!failed)
            {
                if (triggered)
                {
                    triggered = false;
                    ClearInternal();
                }
                return;
            }

            if (triggered)
                return;

            triggered = true;

            byte[]? bin = skin.GetConfig<string, byte[]>("iidx/stage/failed_bin")?.Value;
            if (bin == null || bin.Length < 20)
                return;

            var failedData = IidxAnimData.Parse(bin, skin);
            if (failedData == null || failedData.Tracks.Length == 0)
                return;

            AddInternal(new IidxTimelineTrackLayer(failedData, 0, failedData.Tracks.Length, -1, null, useRealTimeClock: true));
        }
    }

    private partial class IidxJudgeOverlay : CompositeDrawable
    {
        private static readonly char[] pg_seq = { 'w', 'b', 'b', 'b', 'b', 'p', 'p', 'p', 'p', 'w', 'w', 'w' };

        // IIBMS judge.lua DIGIT_CENTER（22 套判定字体数字视觉中心）
        private static readonly Dictionary<string, float> digit_center_map = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
        {
            ["abyss"] = 41f,
            ["ancient"] = 41.5f,
            ["bistrover"] = 42.5f,
            ["casthour"] = 45.5f,
            ["default"] = 37f,
            ["digital"] = 41.5f,
            ["dotmatrix"] = 45.5f,
            ["epolis"] = 37f,
            ["heroicverse"] = 43.25f,
            ["metallic"] = 42.5f,
            ["onlyone"] = 42.25f,
            ["pinkycrush"] = 36.5f,
            ["resident"] = 37.25f,
            ["rootage"] = 40.5f,
            ["segment"] = 42f,
            ["sinobuz"] = 42.5f,
            ["smart"] = 42.25f,
            ["spada"] = 41.5f,
            ["sparkleshower"] = 37f,
            ["techno"] = 41.75f,
            ["wire"] = 42f,
            ["zinrai"] = 31.5f,
        };

        private readonly ISkin skin;
        private readonly IidxConfigSnapshot cfg;
        private readonly int totalColumns;
        private readonly float defaultHitPos768;

        private IidxJudgeSide? side1P;
        private IidxJudgeSide? side2P;
        private Bindable<bool>? globalHitPosBindable;
        private Bindable<double>? hitPosBindable;
        private int exScore;
        private int judgedCount;
        private int totalJudgableMaxEx = 1;
        private int pbFinalEx;

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved(canBeNull: true)]
        private RealmAccess? realm { get; set; }

        [Resolved(canBeNull: true)]
        private ISkinSource? skinSource { get; set; }

        [Resolved(canBeNull: true)]
        private Ez2ConfigManager? ezConfig { get; set; }

        public IidxJudgeOverlay(ISkin skin, IidxConfigSnapshot cfg, int totalColumns, float defaultHitPos768)
        {
            this.skin = skin;
            this.cfg = cfg;
            this.totalColumns = totalColumns;
            this.defaultHitPos768 = defaultHitPos768;
            Size = new Vector2(1920f, 1200f);
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (ezConfig != null)
            {
                globalHitPosBindable = ezConfig.GetBindable<bool>(Ez2Setting.HitPositionGlobalEnable);
                hitPosBindable = ezConfig.GetBindable<double>(Ez2Setting.HitPosition);
                globalHitPosBindable.BindValueChanged(_ => updateLiftOffset());
                hitPosBindable.BindValueChanged(_ => updateLiftOffset());
            }

            updateLiftOffset();

            var beatmap = gameplayState?.Beatmap;
            if (beatmap != null)
            {
                int objCount = 0;
                foreach (var h in beatmap.HitObjects)
                    objCount += h is HoldNote ? 2 : 1;
                totalJudgableMaxEx = Math.Max(2, objCount * 2);

                if (realm != null && gameplayState != null)
                {
                    try
                    {
                        var localScores = EzLocalScoreQueries.GetLocalScoresWithReplay(realm, beatmap.BeatmapInfo, gameplayState.Ruleset.RulesetInfo);
                        int bestEx = 0;
                        foreach (var s in localScores)
                        {
                            int sPg = s.Statistics.TryGetValue(HitResult.Perfect, out int sp) ? sp : 0;
                            int sGr = s.Statistics.TryGetValue(HitResult.Great, out int sg) ? sg : 0;
                            int sEx = sPg * 2 + sGr;
                            if (sEx > bestEx)
                                bestEx = sEx;
                        }
                        pbFinalEx = bestEx;
                    }
                    catch
                    {
                        pbFinalEx = 0;
                    }
                }
            }

            if (IsDpKeyCount(totalColumns))
            {
                AddInternal(side1P = new IidxJudgeSide(skin, cfg, isDp: true, sideIndex: 0));
                AddInternal(side2P = new IidxJudgeSide(skin, cfg, isDp: true, sideIndex: 1));
            }
            else
            {
                AddInternal(side1P = new IidxJudgeSide(skin, cfg, isDp: false, sideIndex: 0));
            }

            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement += onNewJudgement;
                scoreProcessor.JudgementReverted += onJudgementReverted;
            }
        }

        private void updateLiftOffset()
        {
            float effLift1200 = computeEffectiveLift1200(skinSource, ezConfig, skin, defaultHitPos768);
            Y = -effLift1200;
        }

        private void onNewJudgement(JudgementResult result)
        {
            bool isEmptyPoor = result.Type == HitResult.Poor;
            if (!result.Type.AffectsAccuracy() && !isEmptyPoor)
                return;

            if (!isEmptyPoor)
            {
                judgedCount++;
                if (result.Type == HitResult.Perfect) exScore += 2;
                else if (result.Type == HitResult.Great) exScore += 1;
            }

            int col = (result.HitObject as ManiaHitObject)?.Column ?? 0;
            int[] slots = GetPhysicalSlots(totalColumns, cfg.IsSp2P);
            int physSlot = col >= 0 && col < slots.Length ? slots[col] : -1;
            bool is2P = IsDpKeyCount(totalColumns) && physSlot >= 8;
            bool isScratch = IsScratchColumn(col, totalColumns, cfg.IsSp2P);
            int combo = scoreProcessor?.Combo.Value ?? 0;

            int? ghostDelta = null;
            if (cfg.GhostPosType > 0)
            {
                double mul = resolveGhostMultiplier();
                int targetEx = (int)Math.Floor(judgedCount * 2.0 * mul);
                ghostDelta = Math.Clamp(exScore - targetEx, -9999, 9999);
            }

            var targetSide = is2P && side2P != null ? side2P : side1P;
            targetSide?.ShowResult(result.Type, combo, result.TimeOffset, isScratch, ghostDelta, Clock.CurrentTime);

            // Type B/C 常驻分差：两侧同时刷新，避免只打一侧时另一侧旧分差滞后
            if (ghostDelta.HasValue && cfg.GhostPosType >= 2)
            {
                if (targetSide != side1P) side1P?.UpdatePersistentGhost(ghostDelta.Value);
                if (targetSide != side2P) side2P?.UpdatePersistentGhost(ghostDelta.Value);
            }
        }

        private double resolveGhostMultiplier()
        {
            string target = cfg.GhostTarget.ToUpperInvariant();
            if (target == "MY BEST -> AAA")
            {
                if (pbFinalEx > 0 && totalJudgableMaxEx > 0)
                    return Math.Clamp((double)pbFinalEx / totalJudgableMaxEx, 0.0, 1.0);
                return 8.0 / 9.0;
            }

            return target switch
            {
                "MAX" => 1.0,
                "AAA" => 8.0 / 9.0,
                "AA" => 7.0 / 9.0,
                "A" => 6.0 / 9.0,
                _ => 8.0 / 9.0,
            };
        }

        private void onJudgementReverted(JudgementResult result)
        {
            if (result.Type == HitResult.Poor)
            {
                side1P?.Clear();
                side2P?.Clear();
                return;
            }

            if (!result.Type.AffectsAccuracy())
                return;

            if (judgedCount > 0) judgedCount--;
            if (result.Type == HitResult.Perfect && exScore >= 2) exScore -= 2;
            else if (result.Type == HitResult.Great && exScore >= 1) exScore -= 1;

            side1P?.Clear();
            side2P?.Clear();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (scoreProcessor != null)
            {
                scoreProcessor.NewJudgement -= onNewJudgement;
                scoreProcessor.JudgementReverted -= onJudgementReverted;
            }

            base.Dispose(isDisposing);
        }

        private partial class IidxJudgeSide : CompositeDrawable
        {
            // IIBMS judge.lua 精确坐标表（1920x1080 Y-down 左上角）
            private static readonly (float X, float Y)[,] fs_combined_dp =
            {
                { (628f, 496f), (1200f, 496f) }, // Type A
                { (318f, 520f), (1540f, 520f) }, // Type B
                { (896f, 637f), (961f, 637f) },  // Type C
            };
            private static readonly (float X, float Y)[] fs_separate_a_dp = { (681f, 496f), (1176f, 496f) };
            private static readonly (float X, float Y)[,] fs_scratch_dp =
            {
                { (606f, 496f), (1251f, 496f) }, // Type A
                { (318f, 495f), (1540f, 495f) }, // Type B
                { (896f, 612f), (961f, 612f) },  // Type C
            };
            private static readonly (float X, float Y)[,] ghost_dp =
            {
                { (622f, 490f), (1194f, 490f) }, // Type A
                { (282f, 568f), (1545f, 568f) }, // Type B
                { (912f, 685f), (912f, 685f) },  // Type C
            };

            private static readonly (float X, float Y)[] fs_combined_sp = { (246f, 496f), (532f, 520f), (532f, 652f) };
            private static readonly (float X, float Y) fs_separate_a_sp = (299f, 496f);
            private static readonly (float X, float Y)[] fs_scratch_sp = { (224f, 496f), (532f, 495f), (532f, 627f) };
            private static readonly (float X, float Y)[] ghost_sp = { (240f, 490f), (529f, 568f), (529f, 700f) };

            private static readonly (float X, float Y)[] fs_combined_sp2 = { (1584f, 496f), (1326f, 520f), (1326f, 652f) };
            private static readonly (float X, float Y) fs_separate_a_sp2 = (1560f, 496f);
            private static readonly (float X, float Y)[] fs_scratch_sp2 = { (1635f, 496f), (1326f, 495f), (1326f, 627f) };
            private static readonly (float X, float Y)[] ghost_sp2 = { (1578f, 490f), (1329f, 568f), (1329f, 700f) };

            private readonly ISkin skin;
            private readonly IidxConfigSnapshot cfg;
            private readonly bool isDp;
            private readonly int sideIndex; // 0 = 1P, 1 = 2P

            private readonly Dictionary<string, Texture?> wordTex = new Dictionary<string, Texture?>();
            private Texture? pgTexW, pgTexP, pgTexB;
            private Texture? wordTexGr, wordTexGd, wordTexBd, wordTexPr;
            private readonly Dictionary<char, Texture?[]> comboTex = new Dictionary<char, Texture?[]>();
            private readonly Texture?[] sabunWhite = new Texture?[10];
            private readonly Texture?[] sabunRed = new Texture?[10];
            private Texture? sabunPlusW, sabunMinusW, sabunMinusR;
            private Texture? fsFast, fsSlow, fsSFast, fsSSlow;

            private Container cluster = null!;
            private Sprite wordSprite = null!;
            private readonly Sprite[] comboSprites = new Sprite[4];
            private Sprite? fsKeySprite;
            private Sprite? fsScratchSprite;
            private Container? timingBarContainer;
            private Box? timingNeedle;
            private Container? ghostContainer;
            private Sprite? ghostSign;
            private readonly Sprite[] ghostDigits = new Sprite[4];

            private float digitCenter = 37f;
            private HitResult activeResult = HitResult.None;
            private int activeCombo;
            private readonly int[] comboDigits = new int[4];
            private int activeComboDigitCount;
            private double triggerTime = double.MinValue;
            private double keyFsTime = double.MinValue;
            private double scratchFsTime = double.MinValue;
            private bool hasActive;
            private bool hasKeyFs;
            private bool hasScratchFs;

            public IidxJudgeSide(ISkin skin, IidxConfigSnapshot cfg, bool isDp, int sideIndex)
            {
                this.skin = skin;
                this.cfg = cfg;
                this.isDp = isDp;
                this.sideIndex = sideIndex;
                Size = new Vector2(1920f, 1200f);
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                float lo = cfg.LaneObjectsBrightness;
                var loCol = new Color4(lo, lo, lo, 1f);

                if (!digit_center_map.TryGetValue(cfg.JudgeTheme, out digitCenter))
                    digitCenter = 37f;

                foreach (string k in new[] { "pg_b", "pg_p", "pg_w", "gr", "gd", "bd", "pr" })
                    wordTex[k] = skin.GetTexture($"iidx/judge/word/{k}");
                pgTexB = wordTex.TryGetValue("pg_b", out var pb) ? pb : null;
                pgTexP = wordTex.TryGetValue("pg_p", out var pp) ? pp : null;
                pgTexW = wordTex.TryGetValue("pg_w", out var pw) ? pw : null;
                wordTexGr = wordTex.TryGetValue("gr", out var gr) ? gr : null;
                wordTexGd = wordTex.TryGetValue("gd", out var gd) ? gd : null;
                wordTexBd = wordTex.TryGetValue("bd", out var bd) ? bd : null;
                wordTexPr = wordTex.TryGetValue("pr", out var pr) ? pr : null;

                foreach (char c in new[] { 'b', 'p', 'w', 'y' })
                {
                    var arr = new Texture?[10];
                    for (int d = 0; d < 10; d++)
                        arr[d] = skin.GetTexture($"iidx/judge/digit/{c}/{d}");
                    comboTex[c] = arr;
                }

                fsFast = skin.GetTexture("iidx/judge/fs/fast");
                fsSlow = skin.GetTexture("iidx/judge/fs/slow");
                fsSFast = skin.GetTexture("iidx/judge/fs/sfast");
                fsSSlow = skin.GetTexture("iidx/judge/fs/sslow");

                for (int d = 0; d < 10; d++)
                {
                    sabunWhite[d] = skin.GetTexture($"iidx/sabun/{d}");
                    sabunRed[d] = skin.GetTexture($"iidx/sabun/{d}r");
                }
                sabunPlusW = skin.GetTexture("iidx/sabun/plus");
                sabunMinusW = skin.GetTexture("iidx/sabun/minus");
                sabunMinusR = skin.GetTexture("iidx/sabun/minusr");

                // IIBMS judge.lua: AC y_1080 = 571 -> y_1200 = 631; Wide y_1080 = 590.3 -> y_1200 = 650.3; JudgePosition 正值上移
                float pd = cfg.JudgePositionDy;
                float centerY = (!isDp && cfg.IsSpWide ? 650.3f : 631f) - pd;
                float actualTop = centerY - 56f * cfg.JudgeScale;
                float judgeCenterX;
                if (isDp)
                {
                    judgeCenterX = cfg.JudgeComboOnly ? (sideIndex == 0 ? 720f : 1200f) : (sideIndex == 0 ? 675f : 1245f);
                }
                else
                {
                    float laneX = cfg.SpLaneLeftX1200;
                    float lanesW = cfg.SpLanesW1200;
                    if (cfg.JudgeComboOnly)
                    {
                        float sw = (cfg.IsSpWide ? 48f : 36f) * stable_scale;
                        float m = (cfg.IsSpWide ? 1.6f : 0.8f) * stable_scale;
                        judgeCenterX = cfg.IsSp2P
                            ? (laneX + (lanesW - sw - m) * 0.5f)
                            : (laneX + sw + m + (lanesW - sw - m) * 0.5f);
                    }
                    else
                    {
                        judgeCenterX = laneX + lanesW * 0.5f + 2f;
                    }
                }

                cluster = new Container
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(judgeCenterX, centerY),
                    Scale = new Vector2(cfg.JudgeScale),
                    Colour = loCol,
                    Alpha = 0,
                };

                wordSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(256f, 112f),
                    Alpha = cfg.JudgeComboOnly ? 0f : 1f,
                };
                cluster.Add(wordSprite);

                for (int i = 0; i < 4; i++)
                {
                    comboSprites[i] = new Sprite
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(110f, 112f),
                        Alpha = 0,
                    };
                    cluster.Add(comboSprites[i]);
                }

                if (cfg.ShowTimingBar)
                {
                    Texture? barTex = skin.GetTexture("iidx/ui/judge_bar");
                    timingBarContainer = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Position = new Vector2(0f, -96f),
                        Size = new Vector2(130f, 18f),
                        Alpha = 0,
                        Children = new Drawable[]
                        {
                            barTex != null
                                ? (Drawable)new Sprite { RelativeSizeAxes = Axes.Both, Texture = barTex }
                                : new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(20, 24, 34, 180) },
                            new Box { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new Vector2(2f, 14f), Colour = Color4.White },
                            timingNeedle = new Box { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new Vector2(4f, 16f), Colour = Color4.Cyan },
                        },
                    };
                    cluster.Add(timingBarContainer);
                }

                AddInternal(cluster);

                int fs = cfg.FastSlowType;
                int gt = cfg.GhostPosType;
                bool separate = cfg.ScratchFastSlow && fs > 0;
                // IIBMS judge.lua: Type A 同开 FAST/SLOW 与 Ghost 时自动左右错位防重叠
                float fsShift = (fs == 1 && gt == 1) ? (separate ? 45f : 90f) : 0f;
                float ghostShift = (fs == 1 && gt == 1) ? (separate ? 90f : 40f) : 0f;

                if (fs > 0)
                {
                    var keyArc = isDp
                        ? (separate && fs == 1 ? fs_separate_a_dp[sideIndex] : fs_combined_dp[fs - 1, sideIndex])
                        : (cfg.IsSp2P
                            ? (separate && fs == 1 ? fs_separate_a_sp2 : fs_combined_sp2[fs - 1])
                            : (separate && fs == 1 ? fs_separate_a_sp : fs_combined_sp[fs - 1]));

                    float fx = mapX(keyArc.X + (fs == 1 ? fsShift : 0f));
                    float fy = fs == 1 ? (actualTop + (keyArc.Y - 515f)) : (60f + keyArc.Y - pd);

                    fsKeySprite = new Sprite
                    {
                        Position = new Vector2(fx, fy),
                        Size = new Vector2(64f, 22f),
                        Colour = loCol,
                        Alpha = 0f,
                    };
                    AddInternal(fsKeySprite);

                    if (separate)
                    {
                        var scArc = isDp
                            ? fs_scratch_dp[fs - 1, sideIndex]
                            : (cfg.IsSp2P ? fs_scratch_sp2[fs - 1] : fs_scratch_sp[fs - 1]);
                        float sx = mapX(scArc.X + (fs == 1 ? fsShift : 0f));
                        float sy = fs == 1 ? (actualTop + (scArc.Y - 515f)) : (60f + scArc.Y - pd);

                        fsScratchSprite = new Sprite
                        {
                            Position = new Vector2(sx, sy),
                            Size = new Vector2(64f, 22f),
                            Colour = loCol,
                            Alpha = 0f,
                        };
                        AddInternal(fsScratchSprite);
                    }
                }

                // DP Type C Ghost 位于屏幕正中同一点 (912, 685)，只由 1P 侧绘制一份避免双份重影
                bool buildGhost = gt > 0 && !(isDp && gt == 3 && sideIndex == 1);
                if (buildGhost)
                {
                    var gArc = isDp
                        ? ghost_dp[gt - 1, sideIndex]
                        : (cfg.IsSp2P ? ghost_sp2[gt - 1] : ghost_sp[gt - 1]);
                    float gx = mapX(gArc.X - (gt == 1 ? ghostShift : 0f)) - 7f;
                    float gy = gt == 1 ? (actualTop + (gArc.Y + 7f - 515f)) : (60f + (gArc.Y + 7f) - pd);

                    ghostContainer = new Container
                    {
                        Position = new Vector2(gx, gy),
                        Size = new Vector2(110f, 20f),
                        Colour = loCol,
                        Alpha = 0f,
                    };
                    ghostSign = new Sprite { Position = new Vector2(0f, 0f), Size = new Vector2(22f, 20f) };
                    ghostContainer.Add(ghostSign);
                    for (int i = 0; i < 4; i++)
                    {
                        ghostDigits[i] = new Sprite { Position = new Vector2(22f + i * 22f, 0f), Size = new Vector2(22f, 20f) };
                        ghostContainer.Add(ghostDigits[i]);
                    }
                    AddInternal(ghostContainer);
                }
            }

            private float mapX(float arcX)
            {
                if (isDp)
                    return arcX;

                // SP 坐标直接按 IIBMS 1920x1200 原生位置对齐；开启居中（非 Wide）时平滑平移轨道侧坐标
                return applySpCenterShift(arcX, 8, cfg);
            }

            public void Clear()
            {
                hasActive = false;
                activeComboDigitCount = 0;
                hasKeyFs = false;
                hasScratchFs = false;
                if (cluster != null) cluster.Alpha = 0f;
                if (fsKeySprite != null) fsKeySprite.Alpha = 0f;
                if (fsScratchSprite != null) fsScratchSprite.Alpha = 0f;
                if (ghostContainer != null) ghostContainer.Alpha = 0f;
            }

            public void UpdatePersistentGhost(int delta)
            {
                if (ghostContainer == null || cfg.GhostPosType < 2)
                    return;

                applyGhostDelta(delta);
                ghostContainer.Alpha = 1f;
            }

            public void ShowResult(HitResult result, int combo, double timeOffsetMs, bool isScratch, int? ghostDelta, double nowMs)
            {
                activeResult = result;
                activeCombo = Math.Clamp(combo, 0, 9999);
                triggerTime = nowMs;
                hasActive = true;

                bool showCombo = activeCombo > 0 && (result == HitResult.Perfect || result == HitResult.Great || result == HitResult.Good || result == HitResult.Ok);
                activeComboDigitCount = showCombo ? extractComboDigits(activeCombo) : 0;
                int digitCount = activeComboDigitCount;

                if (cfg.JudgeComboOnly)
                {
                    wordSprite.Alpha = 0f;
                    float startX = -(digitCount * 55f) * 0.5f + (27.5f - digitCenter);
                    for (int i = 0; i < 4; i++)
                    {
                        comboSprites[i].X = startX + i * 55f;
                        comboSprites[i].Alpha = i < digitCount ? 1f : 0f;
                    }
                }
                else
                {
                    wordSprite.Alpha = 1f;
                    // 对齐 IIBMS judge.lua WORD_DX / DIGIT_OFF，并在有连击数字时按连击宽度一半左移居中（beatoraja shift=true）
                    float wordDx = result switch
                    {
                        HitResult.Perfect or HitResult.Great => -132.5f,
                        HitResult.Good or HitResult.Ok => -109.5f,
                        HitResult.Meh => -80f,
                        _ => -102f,
                    };
                    float digitOff = result == HitResult.Perfect || result == HitResult.Great ? 234f : 188f;
                    float startX = wordDx - (showCombo ? digitCount * 55f * 0.5f : 0f);

                    wordSprite.X = startX;
                    for (int i = 0; i < 4; i++)
                    {
                        comboSprites[i].X = startX + digitOff + i * 55f;
                        comboSprites[i].Alpha = i < digitCount ? 1f : 0f;
                    }
                }

                // FAST / SLOW（含 Scratch 独立通道；空按 Poor 不显示 FAST/SLOW）
                bool showFs = cfg.FastSlowType > 0 && result != HitResult.Perfect && result != HitResult.Miss && result != HitResult.Poor && Math.Abs(timeOffsetMs) > 0.5;
                if (showFs)
                {
                    bool fast = timeOffsetMs < 0;
                    if (isScratch && cfg.ScratchFastSlow && fsScratchSprite != null)
                    {
                        fsScratchSprite.Texture = fast ? fsSFast : fsSSlow;
                        fsScratchSprite.Alpha = fsScratchSprite.Texture != null ? 1f : 0f;
                        scratchFsTime = nowMs;
                        hasScratchFs = true;
                    }
                    else if (fsKeySprite != null)
                    {
                        fsKeySprite.Texture = fast ? fsFast : fsSlow;
                        fsKeySprite.Alpha = fsKeySprite.Texture != null ? 1f : 0f;
                        keyFsTime = nowMs;
                        hasKeyFs = true;
                    }
                }
                else if (fsKeySprite != null && !cfg.ScratchFastSlow)
                {
                    fsKeySprite.Alpha = 0f;
                    hasKeyFs = false;
                }

                if (timingBarContainer != null && timingNeedle != null)
                {
                    if (result != HitResult.Miss && result != HitResult.Poor)
                    {
                        float norm = (float)Math.Clamp(timeOffsetMs / 60.0, -1.0, 1.0);
                        timingNeedle.X = norm * 58f;
                        timingNeedle.Colour = Math.Abs(timeOffsetMs) <= 18.0 ? new Color4(100, 235, 255, 255)
                            : timeOffsetMs < 0 ? new Color4(90, 185, 255, 255) : new Color4(255, 100, 100, 255);
                        timingBarContainer.Alpha = 1f;
                    }
                    else
                    {
                        timingBarContainer.Alpha = 0f;
                    }
                }

                if (ghostContainer != null && ghostDelta.HasValue)
                {
                    applyGhostDelta(ghostDelta.Value);
                    ghostContainer.Alpha = 1f;
                }

                applyFrame(0.0);
            }

            private void applyGhostDelta(int delta)
            {
                if (ghostSign == null)
                    return;

                bool positive = delta >= 0;
                bool useRed = !positive && !cfg.GhostWhiteOnly;
                int absVal = Math.Abs(delta);
                var numTex = useRed ? sabunRed : sabunWhite;

                ghostSign.Texture = positive ? sabunPlusW : (useRed ? sabunMinusR : sabunMinusW);
                int v = absVal;
                for (int i = 3; i >= 0; i--)
                {
                    ghostDigits[i].Texture = numTex[v % 10];
                    ghostDigits[i].Alpha = 1f;
                    v /= 10;
                }
            }

            protected override void Update()
            {
                base.Update();

                double now = Clock.CurrentTime;

                if (hasKeyFs && fsKeySprite != null)
                {
                    double e = now - keyFsTime;
                    if (e < 0 || e >= 500.0)
                    {
                        hasKeyFs = false;
                        fsKeySprite.Alpha = 0f;
                    }
                }

                if (hasScratchFs && fsScratchSprite != null)
                {
                    double e = now - scratchFsTime;
                    if (e < 0 || e >= 500.0)
                    {
                        hasScratchFs = false;
                        fsScratchSprite.Alpha = 0f;
                    }
                }

                if (!hasActive)
                    return;

                double elapsed = now - triggerTime;
                if (elapsed < 0 || elapsed >= 500.0)
                {
                    hasActive = false;
                    cluster.Alpha = 0f;
                    if (ghostContainer != null && cfg.GhostPosType == 1)
                        ghostContainer.Alpha = 0f;
                    return;
                }

                applyFrame(elapsed);
            }

            private void applyFrame(double elapsedMs)
            {
                if (activeResult == HitResult.Perfect)
                {
                    char c = cfg.JudgeFlicker
                        ? pg_seq[(int)(elapsedMs / (1000.0 / 120.0)) % pg_seq.Length]
                        : 'b';
                    wordSprite.Texture = c switch
                    {
                        'w' => pgTexW,
                        'p' => pgTexP,
                        'b' => pgTexB,
                        _ => null,
                    };
                    updateComboTextures(c);
                    cluster.Alpha = 1f;
                }
                else
                {
                    bool visible = !cfg.JudgeFlicker || (((int)(elapsedMs / (500.0 / 12.0))) % 2) == 0;
                    wordSprite.Texture = activeResult switch
                    {
                        HitResult.Great => wordTexGr,
                        HitResult.Good or HitResult.Ok => wordTexGd,
                        HitResult.Meh => wordTexBd,
                        _ => wordTexPr,
                    };
                    updateComboTextures('y');
                    cluster.Alpha = visible ? 1f : 0f;
                }
            }

            private int extractComboDigits(int value)
            {
                int count;
                if (value >= 1000) count = 4;
                else if (value >= 100) count = 3;
                else if (value >= 10) count = 2;
                else count = 1;

                int v = value;
                for (int i = count - 1; i >= 0; i--)
                {
                    comboDigits[i] = v % 10;
                    v /= 10;
                }
                return count;
            }

            private void updateComboTextures(char color)
            {
                if (activeComboDigitCount <= 0)
                    return;

                if (!comboTex.TryGetValue(color, out var arr))
                    return;

                for (int i = 0; i < activeComboDigitCount; i++)
                {
                    int d = comboDigits[i];
                    if (d >= 0 && d <= 9)
                        comboSprites[i].Texture = arr[d];
                }
            }
        }
    }

    private partial class IidxBarLine : CompositeDrawable
    {
        private readonly ISkin skin;

        public IidxBarLine(ISkin skin)
        {
            this.skin = skin;
            RelativeSizeAxes = Axes.X;
            Height = 1.5f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Texture? lineTex = skin.GetTexture("iidx/line");
            InternalChild = lineTex != null
                ? new Sprite { RelativeSizeAxes = Axes.Both, Texture = lineTex, Alpha = 0.65f }
                : new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White, Alpha = 0.35f };
        }
    }
}
