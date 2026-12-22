// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Statistics
{
    /// <summary>
    /// 基类分数图表，用于分析和可视化得分数据。
    /// </summary>
    public abstract partial class EzScoreGraphBase : CompositeDrawable
    {
        protected readonly ScoreInfo Score;
        protected readonly IBeatmap Beatmap;

        protected HitWindows HitWindows { get; set; }

        protected static double HP;
        protected static double OD;

        protected float LeftMarginConst { get; set; } = 165;
        protected float RightMarginConst { get; set; } = 10;

        /// <summary>
        /// Whether the left-side statistics text is created. v1 Space Graph keeps this enabled.
        /// </summary>
        public bool ShowText { get; set; } = true;

        /// <summary>
        /// Whether the health curve is drawn. v1 Space Graph keeps this enabled.
        /// </summary>
        public bool ShowHealthGraph { get; set; } = true;

        /// <summary>
        /// Whether judgement-window labels are drawn beside the offset graph. v1 Space Graph keeps this enabled.
        /// </summary>
        public bool ShowBoundaryLabels { get; set; } = true;

        /// <summary>
        /// When true, derived graphs may draw stored score HitEvents before a live replay session is ready.
        /// </summary>
        public bool AllowStoredHitEventsFallback { get; set; }

        /// <summary>
        /// When true, the graph draws <see cref="Score"/> hit events and does not start an independent replay session.
        /// </summary>
        public bool UseProvidedHitEventsOnly { get; set; }

        /// <summary>
        /// Offset already applied to the provided hit events. Coarse drag preview is relative to this value.
        /// </summary>
        public double SnapshotOffset { get; set; }

        internal IReadOnlyList<HitEvent> DisplayedEventsForTesting => GetDisplayHitEvents();

        /// <summary>
        /// Drops the v1 right-side inset so a results HUD host can align this plot with other graphs.
        /// </summary>
        public void UseHudPlotMargins()
        {
            RightMarginConst = 0;
        }

        internal RectangleF PlotScreenRect
            => boundaryContainer?.ScreenSpaceDrawQuad.AABBFloat ?? default;

        private const float compact_left_margin = 8;
        private const float boundary_label_margin = 40;
        private const int time_bins = 50;

        private float graphLeftMargin => ShowText
            ? LeftMarginConst
            : ShowBoundaryLabels
                ? boundary_label_margin
                : compact_left_margin;

        private double binSize;
        private double maxTime;
        private double minTime;
        private double timeRange;

        // 用于绘制主图表的容器（位于左侧统计宽度 LeftMarginConst 的右侧）。
        private Container graphContainer = null!;

        // 边界线和标签的专用容器（整个生命周期保持不变，offset 拖动时不受影响）。
        private Container boundaryContainer = null!;

        // 左侧预留用于判定区间标签的容器。派生类可在 X = LeftMarginConst - labelAreaWidth 处创建并赋值给它以预留标签区域。
        protected Container? LeftLabelContainer;

        // offset ≠ 0 时显示提醒文本（CreateTextUI 中创建一次，UpdateDisplay 仅更新值/可见性）
        protected readonly OsuSpriteText OffsetOverlayText = new OsuSpriteText();

        [Resolved]
        protected OsuColour Colours { get; private set; } = null!;

        [Resolved]
        protected IEzReplaySession ReplaySession { get; private set; } = null!;

        // Graph-UX: 双轨刷新状态管理
        /// <summary>
        /// 当前 ReplaySession 运行结果的 Score（包含临时 ManiaOffsetPlus），用于在图表中显示已提交的 Now 统计。
        /// </summary>
        protected Score? ReplaySessionScore;

        /// <summary>
        /// V1 列专用的 Session 结果：同一份 replay，判定档位由 <see cref="CreateV1RunRequest"/> 钉死。
        /// </summary>
        /// <remarks>
        /// 只能取 Session 输出，不能由 <c>ScoreInfo.HitEvents</c> 反推——auto miss 的 stored offset 不是按键时刻，
        /// 长条档位需要头尾两时刻，持有期连击增量也不在 events 里。
        /// </remarks>
        protected Score? V1SessionScore;

        /// <summary>
        /// 当前图表展示使用的 offset（仅用于 UI 展示，未提交到 Session）。
        /// displayOffset 由 RefreshDisplayOnly 管理（拖动时），RefreshFromService 成功后重置为 0。
        /// </summary>
        protected double DisplayOffset;

        /// <summary>上次 Session 完成时的 offset（来自 <see cref="ReplayRunResult.ResolvedEnvironment"/>）。</summary>
        protected double LastApplyOffset;

        // Debounce 控制 — offset 拖动时仅展示，落定后触发 Session
        private CancellationTokenSource? debounceCancellation;
        private const int debounce_ms = 300; // offset 落定延迟

        protected double V1Accuracy { get; set; }
        protected long V1Score { get; set; }
        protected Dictionary<HitResult, int> V1Counts { get; set; } = new Dictionary<HitResult, int>();

        protected double NowAccuracy { get; set; }
        protected long NowScore { get; set; }
        protected Dictionary<HitResult, int> NowCounts { get; set; } = new Dictionary<HitResult, int>();

        protected IReadOnlyList<HitEvent> HitEvents => GetDisplayHitEvents();
        protected IReadOnlyList<HitEvent> OriginalHitEvents { get; }

        /// <summary>
        /// 继承类应 HitWindows.IsHitResultAllowed 等方式过滤出有效的 HitEvent。
        /// </summary>
        /// <returns>应当返回与当前规则集HitWindows匹配的 HitEvent</returns>
        protected virtual IReadOnlyList<HitEvent> FilterHitEvents()
        {
            return OriginalHitEvents.Where(e => e.Result.IsBasic()).ToList();
        }

        /// <summary>
        /// 当前图表展示使用的事件集合（通常随当前设置变化）。
        /// </summary>
        protected virtual IReadOnlyList<HitEvent> GetDisplayHitEvents() => FilterHitEvents();

        /// <summary>
        /// V1(Classic) 重算使用的事件集合。默认与展示集合一致，派生类可覆写为固定路线。
        /// </summary>
        protected virtual IReadOnlyList<HitEvent> GetV1HitEvents() => GetDisplayHitEvents();

        /// <summary>
        /// Now(Now) 重算使用的事件集合。默认与展示集合一致。
        /// </summary>
        protected virtual IReadOnlyList<HitEvent> GetNowHitEvents() => GetDisplayHitEvents();

        /// <summary>
        /// 获取用于展示的 HitEvents（应用 displayOffset）
        /// </summary>
        protected IReadOnlyList<HitEvent> GetDisplayEventsWithOffset()
        {
            var baseEvents = ReplaySessionScore?.ScoreInfo.HitEvents ?? OriginalHitEvents;

#pragma warning disable IDE0046 // displayOffset == 0 的简化写法
            if (DisplayOffset == 0)
                return baseEvents;
#pragma warning restore IDE0046

            return baseEvents.Select(e => new HitEvent(
                e.TimeOffset + DisplayOffset,
                e.GameplayRate,
                e.Result,
                e.HitObject,
                e.LastHitObject,
                e.Position
            )).ToList();
        }

        protected EzScoreGraphBase(ScoreInfo score, IBeatmap beatmap, HitWindows hitWindows)
        {
            Score = score;
            HitWindows = hitWindows;
            OriginalHitEvents = score.HitEvents.ToList();
            Beatmap = beatmap;

            HP = beatmap.Difficulty.DrainRate;
            OD = beatmap.Difficulty.OverallDifficulty;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var displayEvents = GetDisplayHitEvents();

            if (displayEvents.Count == 0)
                return;

            binSize = Math.Ceiling(displayEvents.Max(e => e.HitObject.StartTime) / time_bins);
            binSize = Math.Max(1, binSize);

            maxTime = displayEvents.Count > 0 ? displayEvents.Max(e => e.HitObject.StartTime) : 1;
            minTime = displayEvents.Count > 0 ? displayEvents.Min(e => e.HitObject.StartTime) : 0;
            timeRange = maxTime - minTime;

            Scheduler.AddOnce(UpdateDisplay);
        }

        /// <summary>
        /// 计算 V1（Classic）准确率。子类应覆盖 CalculateV1ScoresManually 而不是此方法。
        /// 将结果设置到 V1Accuracy、V1Score 和 V1Counts 属性，而不是通过返回值提供。
        /// </summary>
        protected virtual void CalculateV1Accuracy()
        {
            var v1Sp = Score.Ruleset.CreateInstance().CreateScoreProcessor();

            // 必须在 ApplyBeatmap() 前设置 Legacy 标记与 Mods：
            // ManiaScoreProcessor 在 ApplyBeatmap() 内缓存 judgeMode 与 stable 分值倍率，
            // 顺序反了会把当前 JudgeMode 当成 V1 路线，且 mod 倍率不会生效。
            v1Sp.IsLegacyScore = true;
            v1Sp.Mods.Value = Score.Mods;
            v1Sp.ApplyBeatmap(Beatmap);

            var v1Counts = new Dictionary<HitResult, int>();

            foreach (var hitEvent in GetV1HitEvents())
            {
                var recalculated = RecalculateV1Result(hitEvent);

                // None 表示该事件在 V1 路线里不构成判定（例如 stable 的长条头）。
                if (recalculated == HitResult.None)
                    continue;

                v1Counts[recalculated] = v1Counts.GetValueOrDefault(recalculated, 0) + 1;
                v1Sp.ApplyResult(new JudgementResult(hitEvent.HitObject, hitEvent.HitObject.CreateJudgement())
                {
                    Type = recalculated,
                    TimeOffset = hitEvent.TimeOffset
                });
            }

            double accuracy = v1Sp.AccuracyClassic.Value;
            long totalScore = v1Sp.TotalScoreWithoutMods.Value;

            // Logger.Log($"[V1 ScoreProcessor] {accuracy * 100:F2}%, Score: {totalScore / 10000}w", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);

            V1Accuracy = accuracy;
            V1Score = totalScore;
            V1Counts = v1Counts;
        }

        /// <summary>
        /// 为给定的 <see cref="HitEvent"/> 重新计算 V1 风格的 HitResult。
        /// 子类可以覆写以提供规则集特定的 V1 判定逻辑（例如 Mania 的 CustomHitWindowsHelper）。
        /// </summary>
        /// <param name="hitEvent">要重新计算的命中事件。</param>
        /// <returns>用于 V1 准确率的重新计算后的 <see cref="HitResult"/>。</returns>
        protected virtual HitResult RecalculateV1Result(HitEvent hitEvent)
        {
            return HitWindows.ResultFor(hitEvent.TimeOffset);
        }

        protected virtual HitResult RecalculateNowResult(HitEvent hitEvent)
        {
            return HitWindows.ResultFor(hitEvent.TimeOffset);
        }

        protected virtual double UpdateBoundary(HitResult result, double? time = null)
        {
            return HitWindows.WindowFor(result);
        }

        /// <summary>
        /// 图表展示阶段用于着色和血量推演的判定结果。
        /// 默认使用当前 Now 重算结果，保证图形与当前设置一致。
        /// </summary>
        protected virtual HitResult GetDisplayResult(HitEvent hitEvent) => RecalculateNowResult(hitEvent);

        /// <summary>
        /// 从当前 displayOffset 重新计算 Now 统计（用于 offset 拖动时的实时预览）。
        /// 子类可覆盖以提供规则集特定的统计逻辑。
        /// </summary>
        protected virtual void RecalculateNowFromDisplayEvents()
        {
            // 默认实现：子类（Mania）会 override
        }

        /// <summary>
        /// 图表血量起始值。默认按游戏内从满血开始。
        /// </summary>
        protected virtual double GetInitialHealth() => 1.0;

        /// <summary>
        /// 血量推演使用的事件集合。默认与散点展示集合一致；
        /// 派生类可补回不参与散点（例如 Poor）但会改变血量的事件。
        /// </summary>
        protected virtual IReadOnlyList<HitEvent> GetHealthHitEvents() => GetDisplayHitEvents();

        /// <summary>
        /// 逐事件推演血量，返回与 <paramref name="sortedEvents"/> 下标一一对应的血量值（0..1）。
        /// </summary>
        /// <remarks>
        /// 默认按 <see cref="GetDisplayHealthIncrease"/> 逐条累加；派生类可覆写以直接复用规则集的真实血量处理器。
        /// </remarks>
        protected virtual IReadOnlyList<float> ComputeHealthSeries(IReadOnlyList<HitEvent> sortedEvents)
        {
            var healthValues = new float[sortedEvents.Count];
            double currentHealth = GetInitialHealth();

            for (int i = 0; i < sortedEvents.Count; i++)
            {
                var hitEvent = sortedEvents[i];
                double increase = GetDisplayHealthIncrease(hitEvent, GetDisplayResult(hitEvent), currentHealth);
                currentHealth = Math.Clamp(currentHealth + increase, 0, 1);
                healthValues[i] = (float)currentHealth;
            }

            return healthValues;
        }

        /// <summary>
        /// 图表血量推演使用的单次血量变化。
        /// 默认使用 Judgement 的血量变化逻辑，规则集可覆写以对齐自定义血量模式。
        /// </summary>
        protected virtual double GetDisplayHealthIncrease(HitEvent hitEvent, HitResult displayResult, double currentHealth)
        {
            var judgement = hitEvent.HitObject.CreateJudgement();
            var judgementResult = new JudgementResult(hitEvent.HitObject, judgement) { Type = displayResult };
            return judgement.HealthIncreaseFor(judgementResult);
        }

        /// <summary>
        /// 计算 Now 准确率。子类可覆写以定制计算逻辑。
        /// 将结果设置到 NowAccuracy、NowScore 和 NowCounts 属性，而不是通过返回值提供。
        /// </summary>
        protected virtual void CalculateNowAccuracy()
        {
            var v2ScoreProcessor = Score.Ruleset.CreateInstance().CreateScoreProcessor();
            v2ScoreProcessor.ApplyBeatmap(Beatmap);
            v2ScoreProcessor.Mods.Value = Score.Mods;

            var v2Counts = new Dictionary<HitResult, int>();

            foreach (var hitEvent in GetNowHitEvents())
            {
                var recalculated = RecalculateNowResult(hitEvent);
                v2Counts[recalculated] = v2Counts.GetValueOrDefault(recalculated, 0) + 1;
                v2ScoreProcessor.ApplyResult(new JudgementResult(hitEvent.HitObject, hitEvent.HitObject.CreateJudgement())
                {
                    Type = recalculated,
                    TimeOffset = hitEvent.TimeOffset
                });
            }

            double accuracy = v2ScoreProcessor.Accuracy.Value;
            long totalScore = v2ScoreProcessor.TotalScore.Value;

            // Logger.Log($"[Now ScoreProcessor] {accuracy * 100:F2}%, Score: {totalScore / 10000}w", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);

            NowAccuracy = accuracy;
            NowScore = totalScore;
            NowCounts = v2Counts;
        }

        protected virtual void UpdateDisplay()
        {
            if (!IsAlive || IsDisposed)
                return;

            if (DrawWidth <= 0 || DrawHeight <= 0)
            {
                Scheduler.AddOnce(UpdateDisplay);
                return;
            }

            ClearInternal();
            LeftLabelContainer = null;
            textInitialized = false; // 全量刷新后标记文本未初始化，下次 UpdateText 会重建 UI

            CalculateV1Accuracy();
            CalculateNowAccuracy();
            updateTimeExtentsFromDisplayEvents();

            if (ShowText)
                UpdateText();

            // 创建边界线专用容器（仅含边界线和标签），在整个生命周期内保持不变
            boundaryContainer = new Container
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(graphLeftMargin, 0),
                Size = new Vector2(DrawWidth - graphLeftMargin - RightMarginConst, DrawHeight),
                RelativeSizeAxes = Axes.None,
                AutoSizeAxes = Axes.None,
                Masking = false
            };
            AddInternal(boundaryContainer);

            // 背景中心线（表示 0 ms）
            float centerY = projectOffsetToY(0, minTime);
            boundaryContainer.Add(new Box
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.CentreLeft,
                RelativeSizeAxes = Axes.X,
                Height = 1,
                Width = 1,
                Alpha = 0.1f,
                Colour = Color4.Gray,
                Y = centerY
            });

            foreach (HitResult result in Enum.GetValues(typeof(HitResult)).Cast<HitResult>()
                                             .Where(r => r <= HitResult.Perfect && r >= HitResult.Meh && HitWindows.IsHitResultAllowed(r)))
            {
                drawBoundaryLine(result, isNegative: false);
                drawBoundaryLine(result, isNegative: true);
            }

            // 创建散点/血量专用容器（每次 offset 拖动时重建内容）
            graphContainer = new Container
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Position = new Vector2(graphLeftMargin, 0),
                Size = new Vector2(DrawWidth - graphLeftMargin - RightMarginConst, DrawHeight),
                RelativeSizeAxes = Axes.None,
                AutoSizeAxes = Axes.None,
                Masking = false
            };
            AddInternal(graphContainer);

            var sortedHitEvents = GetDisplayHitEvents().OrderBy(e => e.HitObject.StartTime).ToList();

            drawHealthLine();
            drawPointsGraph(sortedHitEvents, applyOffset: false);
        }

        private void drawPointsGraph(List<HitEvent> sortedHitEvents, bool applyOffset)
        {
            var pointList = new List<(Vector2 pos, Color4 colour)>();

            float availableWidth = DrawWidth - graphLeftMargin - RightMarginConst;

            foreach (var e in sortedHitEvents)
            {
                double time = e.HitObject.StartTime;
                float xPosition = timeRange > 0 ? (float)((time - minTime) / timeRange) : 0;

                // 与 drawHealthLine(applyOffset: true) 一致：创建临时事件以传递调整后的 TimeOffset
                HitEvent displayEvent = applyOffset
                    ? new HitEvent(
                        e.TimeOffset + DisplayOffset,
                        e.GameplayRate,
                        e.Result,
                        e.HitObject,
                        e.LastHitObject,
                        e.Position)
                    : e;
                var displayResult = GetDisplayResult(displayEvent);

                float x = xPosition * availableWidth;
                float y = projectOffsetToY(
                    applyOffset ? e.TimeOffset + DisplayOffset : e.TimeOffset,
                    time);

                pointList.Add((new Vector2(x, y), Colours.ForHitResult(displayResult)));
            }

            if (pointList.Count > 0)
            {
                var scorePoints = new GirdPoints
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                };

                scorePoints.SetPoints(pointList);
                graphContainer.Add(scorePoints);
            }
        }

        private bool textInitialized;

        /// <summary>
        /// 标记文本统计 UI 需在下次 <see cref="UpdateText"/> 时重建（例如 JudgeMode 切换导致判定行集合变化）。
        /// </summary>
        protected void InvalidateTextUi() => textInitialized = false;

        /// <summary>
        /// 更新文本显示。首次调用或 <see cref="UpdateDisplay"/> 全量刷新后调用 <see cref="CreateTextUI"/> 重建 UI，
        /// 后续调用（如 offset 拖动时）仅调用 <see cref="UpdateTextValues"/> 更新数值。
        /// </summary>
        protected void UpdateText()
        {
            if (!textInitialized)
            {
                CreateTextUI();
                textInitialized = true;
            }
            else
            {
                UpdateTextValues();
            }
        }

        /// <summary>
        /// 创建文本统计 UI 结构。由 <see cref="UpdateText"/> 在首次或全量刷新后调用。
        /// 子类应在此方法中创建控件并缓存引用，供 <see cref="UpdateTextValues"/> 后续只更新数值。
        /// </summary>
        protected virtual void CreateTextUI()
        {
        }

        /// <summary>
        /// 更新文本统计数值。由 <see cref="UpdateText"/> 在非首次（如 offset 拖动）时调用。
        /// 子类应在此方法中仅更新已缓存 <see cref="SimpleStatisticItem{TValue}"/>，不重建 UI。
        /// </summary>
        protected virtual void UpdateTextValues()
        {
        }

        /// <summary>
        /// 请求图表重新计算并重绘。可安全从其他线程调用（会安排到更新线程）。
        /// </summary>
        protected void Refresh()
        {
            Scheduler.AddOnce(UpdateDisplay);
        }

        // ==================== Graph-UX: 双轨刷新机制 ====================

        /// <summary>Graph Session 请求；ForStored 默认零 offset，ForLive Session 在 EzReplaySession 内传 ignoreOffset。</summary>
        protected virtual ReplayRunRequest CreateReplayRunRequest(Score score)
            => new ReplayRunRequest(score, Beatmap, ReplayRunPurpose.ForLive);

        /// <summary>
        /// V1 列专用的 Session 请求（判定档位钉死）。返回 null 表示该规则集没有 V1 投影。
        /// </summary>
        protected virtual ReplayRunRequest? CreateV1RunRequest(Score score) => null;

        /// <summary>
        /// 轻量重绘：拖动时仅更新 scatter/health，Now 数字等 debounce Session。
        /// </summary>
        protected void RefreshDisplayOnly(double fakeOffset)
        {
            DisplayOffset = fakeOffset;

            if (ReplaySessionScore == null)
                RecalculateNowFromDisplayEvents();

            if (ShowText)
                UpdateText();

            redrawScatterAndHealthWithOffset(fakeOffset);
        }

        /// <summary>
        /// 真实重算：调用 Session，更新 committed Now
        /// Graph-UX: offset 落定后触发，使用 ForLive 目的
        /// </summary>
        protected async Task RefreshFromService()
        {
            if (UseProvidedHitEventsOnly)
                return;

            var inputScore = ResolveInputScore();

            if (inputScore == null)
                return;

            try
            {
                var result = await ReplaySession.RunRequestAsync(
                    CreateReplayRunRequest(inputScore.DeepClone())
                ).ConfigureAwait(false);

                if (!result.IsValidReplay)
                    return;

                ReplaySessionScore = result.Score;
                LastApplyOffset = result.ResolvedEnvironment?.OffsetPlusMania ?? 0;
                DisplayOffset = 0;

                V1SessionScore = await runV1SessionAsync(inputScore).ConfigureAwait(false);

                Schedule(Refresh);
            }
            catch (OperationCanceledException)
            {
                // 取消的请求忽略
            }
            catch
            {
                ReplaySessionScore = null;
                V1SessionScore = null;
                LastApplyOffset = 0;
                Schedule(Refresh);
            }
        }

        /// <summary>
        /// 跑 V1 列专用的 Session。请求键与 Now 相同的场合（成绩本身就是该档位）会直接命中缓存，不产生额外计算。
        /// </summary>
        private async Task<Score?> runV1SessionAsync(Score inputScore)
        {
            if (CreateV1RunRequest(inputScore.DeepClone()) is not { } request)
                return null;

            var result = await ReplaySession.RunRequestAsync(request).ConfigureAwait(false);
            return result.IsValidReplay ? result.Score : null;
        }

        /// <summary>
        /// 解析输入 Score（用于 Session 运行）
        /// 子类应重写以提供规则集特定的 Score 获取逻辑
        /// </summary>
        protected virtual Score? ResolveInputScore() => null;

        /// <summary>
        /// Offset 变化处理：debounce 逻辑
        /// Graph-UX: 拖动时立即 display-only，停止后 debounce (300ms) 触发 service
        /// </summary>
        /// <param name="newOffset">新的 offset 值</param>
        protected void OnOffsetChanged(double newOffset)
        {
            if (UseProvidedHitEventsOnly)
            {
                LastApplyOffset = SnapshotOffset;
                RefreshDisplayOnly(newOffset);
                return;
            }

            debounceCancellation?.Cancel();
            debounceCancellation = new CancellationTokenSource();

            var token = debounceCancellation.Token;

            RefreshDisplayOnly(newOffset);

#pragma warning disable CS4014
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(debounce_ms, token).ConfigureAwait(false);

                    if (!token.IsCancellationRequested)
                        await RefreshFromService().ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }, token);
#pragma warning restore CS4014
        }

        /// <summary>
        /// 轻量重绘 scatter + health line（带 offset）
        /// Graph-UX: 使用 <see cref="GetDisplayHitEvents"/>（已按 JudgeMode 过滤，含 fake offset）
        /// 重建 scatter 和血量，不清空边界线，拖动时性能友好。
        /// 注意：事件 TimeOffset 已经由 <see cref="FilterHitEvents"/> 链路的
        /// applyFakeOffsetToEvents 叠加了 displayOffset，因此 drawPointsGraph 无需再 applyOffset。
        /// </summary>
        private void redrawScatterAndHealthWithOffset(double offset)
        {
            if (graphContainer == null)
                return;

            // 移除旧的 scatter 和血量 path（保留边界线）
            var toRemove = graphContainer.Children
                                         .Where(c => c is GirdPoints || c is Path)
                                         .ToList();

            foreach (var child in toRemove)
                graphContainer.Remove(child, true);

            // 使用 GetDisplayHitEvents（已按 JudgeMode 过滤，已含 displayOffset）
            var displayEvents = GetDisplayHitEvents().OrderBy(e => e.HitObject.StartTime).ToList();
            drawPointsGraph(displayEvents, applyOffset: false);

            drawHealthLine();
        }

        private void drawHealthLine()
        {
            if (!ShowHealthGraph)
                return;

            var healthEvents = GetHealthHitEvents().OrderBy(e => e.HitObject.StartTime).ToList();

            if (healthEvents.Count < 2)
                return;

            var healthValues = ComputeHealthSeries(healthEvents);

            List<Vector2> healthPoints = new List<Vector2>(healthEvents.Count);

            float availableWidth = DrawWidth - graphLeftMargin - RightMarginConst;

            for (int i = 0; i < healthEvents.Count; i++)
            {
                double time = healthEvents[i].HitObject.StartTime;
                float xPosition = timeRange > 0 ? (float)((time - minTime) / timeRange) : 0;
                float x = xPosition * availableWidth;
                float y = (float)((1 - healthValues[i]) * DrawHeight);

                healthPoints.Add(new Vector2(x, y));
            }

            graphContainer.Add(new HealthLine
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                PathRadius = 1,
                Colour = Color4.Red,
                Alpha = 0.3f,
                Vertices = healthPoints.ToArray()
            });
        }

        private void drawBoundaryLine(HitResult result, bool isNegative)
        {
            float availableWidth = DrawWidth - graphLeftMargin - RightMarginConst;
            int sampleCount = Math.Max(2, Math.Min(240, (int)Math.Ceiling(availableWidth / 8f)));
            double sign = isNegative ? -1 : 1;
            var vertices = new List<Vector2>(sampleCount);

            for (int i = 0; i < sampleCount; i++)
            {
                double ratio = i / (double)(sampleCount - 1);
                double time = minTime + timeRange * ratio;
                double boundary = UpdateBoundary(result, time);
                float x = (float)(ratio * availableWidth);
                float y = projectOffsetToY(sign * boundary, time);
                vertices.Add(new Vector2(x, y));
            }

            boundaryContainer.Add(new Path
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                PathRadius = 1,
                Colour = Colours.ForHitResult(result),
                Alpha = 0.1f,
                Vertices = vertices.ToArray()
            });

            if (!ShowBoundaryLabels)
                return;

            // 在左侧标签区域绘制判定标签（优先使用 LeftLabelContainer）
            double firstBoundary = UpdateBoundary(result, minTime) * sign;
            var label = new OsuSpriteText
            {
                Text = $"{firstBoundary:+0.##;-0.##}",
                Font = OsuFont.GetFont(size: 12),
                Colour = Color4.White,
                Y = projectOffsetToY(firstBoundary, minTime),
            };

            if (LeftLabelContainer != null)
            {
                // 在预留标签区域右侧对齐，并使文字垂直中心与线中心对齐
                label.Anchor = Anchor.TopRight;
                label.Origin = Anchor.CentreRight;
                label.X = -4;
                LeftLabelContainer.Add(label);
            }
            else
            {
                // 没有预留标签区域则回退：贴在绘图区左侧，文字右对齐以免画出宿主
                label.Anchor = Anchor.TopLeft;
                label.Origin = Anchor.CentreRight;
                label.X = graphLeftMargin - 4;
                AddInternal(label);
            }
        }

        internal partial class HealthLine : Path
        {
        }

        private float projectOffsetToY(double offset, double? time)
        {
            double miss = Math.Max(1, UpdateBoundary(HitResult.Miss, time));
            // 使用 tanh 渐进映射替代线性+硬截断：
            //   offset=0        → y = 0.5*H(中心)
            //   offset=±miss    → y ≈ 0.88*H 或 0.12*H
            //   offset=±2*miss  → y ≈ 0.98*H 或 0.02*H
            //   offset→±∞       → y → H 或 0(渐进，不硬截断)
            // 这样超过 miss 窗口的事件仍可区分纵坐标，而不会全部归一化到边缘。
            float y = (float)((Math.Tanh(offset / miss) + 1) * 0.5 * DrawHeight);
            return Math.Clamp(y, 0, DrawHeight);
        }

        private void updateTimeExtentsFromDisplayEvents()
        {
            var displayEvents = GetDisplayHitEvents();
            var eventsForExtent = displayEvents.Count > 0 ? displayEvents : OriginalHitEvents;

            if (eventsForExtent.Count == 0)
                return;

            binSize = Math.Ceiling(eventsForExtent.Max(e => e.HitObject.StartTime) / time_bins);
            binSize = Math.Max(1, binSize);

            maxTime = eventsForExtent.Max(e => e.HitObject.StartTime);
            minTime = eventsForExtent.Min(e => e.HitObject.StartTime);
            timeRange = maxTime - minTime;
        }
    }
}
