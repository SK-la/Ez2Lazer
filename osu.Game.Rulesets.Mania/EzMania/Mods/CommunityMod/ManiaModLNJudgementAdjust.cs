// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using JetBrains.Annotations;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Judgements;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Mania.EzMania.Mods.CommunityMod
{
    public partial class ManiaModLNJudgementAdjust : Mod, IApplicableToDifficulty, IApplicableAfterBeatmapConversion, IApplicableToDrawableRuleset<ManiaHitObject>
    {
        public override string Name => "LN Judgement Adjust";

        public override string Acronym => "LA";

        public override LocalisableString Description => LNJudgementAdjustStrings.LN_JUDGEMENT_ADJUST_DESCRIPTION;

        public override IconUsage? Icon => FontAwesome.Solid.BalanceScale;

        public override bool Ranked => false;
        public override bool ValidForMultiplayer => true;
        public override bool ValidForFreestyleAsRequiredMod => false;

        public override ModType Type => ModType.CommunityMod;

        public HitWindows HitWindows { get; set; } = new ManiaHitWindows();

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                if (BodyJudgementSwitch.Value)
                    yield return (LNJudgementAdjustStrings.BODY_JUDGEMENT_SWITCH_LABEL, "On");

                if (TailJudgementSwitch.Value)
                    yield return (LNJudgementAdjustStrings.TAIL_JUDGEMENT_SWITCH_LABEL, "On");
            }
        }

        [SettingSource(typeof(LNJudgementAdjustStrings), nameof(LNJudgementAdjustStrings.BODY_JUDGEMENT_SWITCH_LABEL), nameof(LNJudgementAdjustStrings.BODY_JUDGEMENT_SWITCH_DESCRIPTION))]
        public BindableBool BodyJudgementSwitch { get; } = new BindableBool();

        [SettingSource(typeof(LNJudgementAdjustStrings), nameof(LNJudgementAdjustStrings.TAIL_JUDGEMENT_SWITCH_LABEL), nameof(LNJudgementAdjustStrings.TAIL_JUDGEMENT_SWITCH_DESCRIPTION))]
        public BindableBool TailJudgementSwitch { get; } = new BindableBool();

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            var maniaBeatmap = (ManiaBeatmap)beatmap;
            var hitObjects = maniaBeatmap.HitObjects.Select(obj =>
            {
                //if (obj is Note note)
                //    return new NoLNNote(note);

                if (obj is HoldNote hold) return new LNHoldNote(hold);

                return obj;
            }).ToList();

            maniaBeatmap.HitObjects = hitObjects;
        }

        public void ApplyToDrawableRuleset(DrawableRuleset<ManiaHitObject> drawableRuleset)
        {
            var maniaRuleset = (DrawableManiaRuleset)drawableRuleset;

            foreach (var stage in maniaRuleset.Playfield.Stages)
            {
                foreach (var column in stage.Columns)
                {
                    column.RegisterPool<NoLNNote, DrawableNote>(10, 50);
                    column.RegisterPool<NoLNHeadNote, DrawableHoldNoteHead>(10, 50);

                    if (!TailJudgementSwitch.Value && !BodyJudgementSwitch.Value)
                    {
                        column.RegisterPool<NoLNBodyNote, NoLNDrawableHoldNoteBody>(10, 50);
                        column.RegisterPool<NoLNTailNote, NoLNDrawableHoldNoteTail>(10, 50);
                    }

                    if (BodyJudgementSwitch.Value && !TailJudgementSwitch.Value)
                    {
                        column.RegisterPool<AllLNBodyNote, AllLNDrawableHoldNoteBody>(10, 50);
                        column.RegisterPool<NoLNTailNote, NoLNDrawableHoldNoteTail>(10, 50);
                    }

                    if (BodyJudgementSwitch.Value && TailJudgementSwitch.Value)
                    {
                        column.RegisterPool<AllLNBodyNote, AllLNDrawableHoldNoteBody>(10, 50);
                        column.RegisterPool<TailNote, DrawableHoldNoteTail>(10, 50);
                    }

                    if (!BodyJudgementSwitch.Value && TailJudgementSwitch.Value)
                    {
                        column.RegisterPool<HoldNoteBody, DrawableHoldNoteBody>(10, 50);
                        column.RegisterPool<TailNote, DrawableHoldNoteTail>(10, 50);
                        // Vanilla LN
                    }
                }
            }
        }

        public void ApplyToDifficulty(BeatmapDifficulty difficulty)
        {
            HitWindows = new ManiaHitWindows();
            HitWindows.SetDifficulty(difficulty.OverallDifficulty);

            NoLNDrawableHoldNoteTail.HitWindows = HitWindows;
            LNHoldNote.BodyJudgementSwitch = BodyJudgementSwitch.Value;
            LNHoldNote.TailJudgementSwitch = TailJudgementSwitch.Value;
        }

        [UsedImplicitly]
        private class NoLNNote : Note
        {
            public NoLNNote(Note note)
            {
                StartTime = note.StartTime;
                Column = note.Column;
                Samples = note.Samples;
            }

            protected override void CreateNestedHitObjects(CancellationToken cancellationToken)
            {
            }
        }

        [UsedImplicitly]
        private class NoLNHeadNote : HeadNote
        {
        }

        private class NoLNBodyNote : HoldNoteBody
        {
            public override Judgement CreateJudgement()
            {
                return new NoLNBodyJudgement();
            }

            protected override HitWindows CreateHitWindows()
            {
                return HitWindows.Empty;
            }
        }

        private class AllLNBodyNote : HoldNoteBody
        {
            public override Judgement CreateJudgement()
            {
                return new AllLNBodyJudgement();
            }

            protected override HitWindows CreateHitWindows()
            {
                return HitWindows.Empty;
            }
        }

        private class NoLNTailNote : TailNote
        {
            public override Judgement CreateJudgement()
            {
                return new NoLNTailJudgement();
            }

            protected override HitWindows CreateHitWindows()
            {
                return new ManiaHitWindows();
            }
        }

        private class LNHoldNote : HoldNote
        {
            public static bool BodyJudgementSwitch;

            public static bool TailJudgementSwitch;

            public LNHoldNote(HoldNote hold)
            {
                StartTime = hold.StartTime;
                Duration = hold.Duration;
                Column = hold.Column;
                NodeSamples = hold.NodeSamples;
            }

            static LNHoldNote()
            {
                TailJudgementSwitch = false;
            }

            protected override void CreateNestedHitObjects(CancellationToken cancellationToken)
            {
                AddNested(Head = new HeadNote
                {
                    StartTime = StartTime,
                    Column = Column,
                    Samples = GetNodeSamples(0)
                });

                if (!BodyJudgementSwitch && !TailJudgementSwitch)
                {
                    AddNested(Body = new NoLNBodyNote
                    {
                        StartTime = StartTime,
                        Column = Column
                    });

                    AddNested(Tail = new NoLNTailNote
                    {
                        StartTime = EndTime,
                        Column = Column,
                        Samples = GetNodeSamples(NodeSamples?.Count - 1 ?? 1)
                    });
                }
                else if (BodyJudgementSwitch && !TailJudgementSwitch)
                {
                    AddNested(Body = new AllLNBodyNote
                    {
                        StartTime = StartTime,
                        Column = Column
                    });

                    AddNested(Tail = new NoLNTailNote
                    {
                        StartTime = EndTime,
                        Column = Column,
                        Samples = GetNodeSamples(NodeSamples?.Count - 1 ?? 1)
                    });
                }
                else if (!BodyJudgementSwitch && TailJudgementSwitch)
                {
                    AddNested(Body = new HoldNoteBody
                    {
                        StartTime = StartTime,
                        Column = Column
                    });

                    AddNested(Tail = new TailNote
                    {
                        StartTime = EndTime,
                        Column = Column,
                        Samples = GetNodeSamples(NodeSamples?.Count - 1 ?? 1)
                    });
                }
                else
                {
                    AddNested(Body = new AllLNBodyNote
                    {
                        StartTime = StartTime,
                        Column = Column
                    });

                    AddNested(Tail = new TailNote
                    {
                        StartTime = EndTime,
                        Column = Column,
                        Samples = GetNodeSamples(NodeSamples?.Count - 1 ?? 1)
                    });
                }
            }
        }

        private class NoLNBodyJudgement : ManiaJudgement
        {
            public override HitResult MaxResult => HitResult.IgnoreHit;

            public override HitResult MinResult => HitResult.IgnoreMiss;
        }

        private class AllLNBodyJudgement : ManiaJudgement
        {
            public override HitResult MaxResult => HitResult.Perfect;

            public override HitResult MinResult => HitResult.Miss;
        }

        private class NoLNTailJudgement : ManiaJudgement
        {
            public override HitResult MaxResult => HitResult.IgnoreHit;

            public override HitResult MinResult => HitResult.ComboBreak;
        }

        public partial class NoLNDrawableHoldNoteBody : DrawableHoldNoteBody
        {
            public new bool HasHoldBreak => false;

            internal override void TriggerResult(bool hit)
            {
                if (AllJudged) return;

                ApplyMaxResult();
            }

            // 无 LN 模式下 Body 不参与判定，不再补发断连。
            internal override void EzDispatchExtraResult(HitResult result)
            {
            }
        }

        public partial class AllLNDrawableHoldNoteBody : DrawableHoldNoteBody
        {
            public override bool DisplayResult => true;

            internal override void TriggerResult(bool hit)
            {
                if (AllJudged) return;

                if (ParentHitObject is not DrawableHoldNote holdNote)
                    return;

                if (hit)
                    ApplyResult(holdNote.Head.Result.Type);
                else
                    ApplyResult(HitResult.Miss);
            }

            // 全 LN 模式下 Body 已按头档位/断连落一次判定，不再补发断连。
            internal override void EzDispatchExtraResult(HitResult result)
            {
            }
        }

        public partial class NoLNDrawableHoldNoteTail : DrawableHoldNoteTail
        {
            public static HitWindows HitWindows = new ManiaHitWindows();

            public override bool DisplayResult => false;

            protected override void CheckForResult(bool userTriggered, double timeOffset)
            {
                if (!HoldNote.Head.IsHit) return;

                if (timeOffset > 0 && HoldNote.Head.IsHit)
                {
                    ApplyMaxResult();
                    return;
                }
                else if (timeOffset > 0)
                {
                    ApplyMinResult();
                    return;
                }

                if (HoldNote.IsHolding.Value) return;

                if (HoldNote.Head.IsHit && Math.Abs(timeOffset) < Math.Abs(HitWindows.WindowFor(HitResult.Meh) * TailNote.RELEASE_WINDOW_LENIENCE))
                {
                    ApplyMaxResult();
                }
                else
                {
                    ApplyMinResult();
                }
            }
        }
    }

    public static class LNJudgementAdjustStrings
    {
        public static readonly LocalisableString LN_JUDGEMENT_ADJUST_DESCRIPTION = new EzLocalizationManager.EzLocalisableString("调整LN的判定", "Adjust the judgement of LN.");
        public static readonly LocalisableString BODY_JUDGEMENT_SWITCH_LABEL = new EzLocalizationManager.EzLocalisableString("主体判定开关", "Body Judgement Switch");
        public static readonly LocalisableString BODY_JUDGEMENT_SWITCH_DESCRIPTION = new EzLocalizationManager.EzLocalisableString("开启/关闭主体判定", "Turn on/off body judgement.");
        public static readonly LocalisableString TAIL_JUDGEMENT_SWITCH_LABEL = new EzLocalizationManager.EzLocalisableString("尾部判定开关", "Tail Judgement Switch");
        public static readonly LocalisableString TAIL_JUDGEMENT_SWITCH_DESCRIPTION = new EzLocalizationManager.EzLocalisableString("开启/关闭尾部判定", "Turn on/off tail judgement.");
    }
}
