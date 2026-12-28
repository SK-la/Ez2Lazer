// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.Video;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Gameplay consumer for decoded BGA, mine and invisible-note data.
    /// Behaviour follows lr2oraja-endlessdream: BGAProcessor for base/layer/poor images,
    /// JudgeManager for mines (damage while the lane key is held when the mine passes, no score)
    /// and hidden notes (not judged, not drawn unless hidden notes are shown).
    /// </summary>
    internal partial class BmsGameplayExtensionOverlay : CompositeDrawable, IKeyBindingHandler<ManiaAction>, IKeyBindingHandler<BMSAction>
    {
        private static readonly string[] video_extensions = { ".mp4", ".wmv", ".m4v", ".webm", ".mpg", ".mpeg", ".m1v", ".m2v", ".avi" };
        private static readonly string[] image_extensions = { ".bmp", ".png", ".jpg", ".jpeg", ".gif", ".tga" };

        private readonly IBeatmap playableBeatmap;
        private readonly List<BmsBgaEvent> bgaEvents;
        private readonly List<BmsMineNote> mines;
        private readonly List<BmsHiddenNote> hiddenNotes;

        private readonly HashSet<int> pressedColumns = new HashSet<int>();
        private readonly bool[] mineConsumed;
        private readonly Dictionary<string, Texture?> textures = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);

        private Container bgaContainer = null!;
        private Sprite baseSprite = null!;
        private Sprite layerSprite = null!;
        private Sprite poorSprite = null!;
        private Container videoContainer = null!;
        private Container layerVideoContainer = null!;
        private Container poorVideoContainer = null!;

        private LargeTextureStore? textureStore;
        private BMSWorkingBeatmap? sourceBeatmap;
        private BmsKeysoundManager? keysounds;
        private Playfield? subscribedPlayfield;

        private double poorStart = double.NaN;
        private List<BmsBgaEvent> poorSequence = new List<BmsBgaEvent>();

        [Resolved(CanBeNull = true)]
        private HealthProcessor? healthProcessor { get; set; }

        [Resolved(CanBeNull = true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(CanBeNull = true)]
        private IBindable<WorkingBeatmap>? workingBeatmap { get; set; }

        [Resolved]
        private IRenderer renderer { get; set; } = null!;

        public BmsGameplayExtensionOverlay(IBeatmap playableBeatmap)
        {
            this.playableBeatmap = playableBeatmap;
            RelativeSizeAxes = Axes.Both;

            switch (playableBeatmap)
            {
                case BmsManiaBeatmap mania:
                    bgaEvents = mania.BgaEvents;
                    mines = mania.MineNotes;
                    hiddenNotes = mania.HiddenNotes;
                    break;

                case BmsNativeBeatmap native:
                    bgaEvents = native.BgaEvents;
                    mines = native.MineNotes;
                    hiddenNotes = native.HiddenNotes;
                    break;

                case BMSBeatmap bms:
                    bgaEvents = bms.BgaEvents;
                    mines = bms.MineNotes;
                    hiddenNotes = bms.HiddenNotes;
                    break;

                default:
                    bgaEvents = new List<BmsBgaEvent>();
                    mines = new List<BmsMineNote>();
                    hiddenNotes = new List<BmsHiddenNote>();
                    break;
            }

            mineConsumed = new bool[mines.Count];
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            switch (workingBeatmap?.Value)
            {
                case ManiaConvertedWorkingBeatmap converted:
                    sourceBeatmap = converted.SourceBeatmap;
                    keysounds = converted.KeysoundManager;
                    break;

                case BMSWorkingBeatmap bms:
                    sourceBeatmap = bms;
                    keysounds = bms.KeysoundManager;
                    break;
            }

            if (sourceBeatmap != null && Directory.Exists(sourceBeatmap.FolderPath))
            {
                var storage = new NativeStorage(sourceBeatmap.FolderPath);
                textureStore = new LargeTextureStore(renderer, new TextureLoaderStore(new StorageBackedResourceStore(storage)));
            }

            InternalChildren = new Drawable[]
            {
                bgaContainer = new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    RelativeSizeAxes = Axes.Both,
                    Width = 0.32f,
                    Padding = new MarginPadding(12),
                    Children = new Drawable[]
                    {
                        videoContainer = new Container { RelativeSizeAxes = Axes.Both },
                        baseSprite = new Sprite { RelativeSizeAxes = Axes.Both, FillMode = FillMode.Fit, Anchor = Anchor.Centre, Origin = Anchor.Centre },
                        layerVideoContainer = new Container { RelativeSizeAxes = Axes.Both },
                        layerSprite = new Sprite { RelativeSizeAxes = Axes.Both, FillMode = FillMode.Fit, Anchor = Anchor.Centre, Origin = Anchor.Centre },
                        poorVideoContainer = new Container { RelativeSizeAxes = Axes.Both, Alpha = 0 },
                        poorSprite = new Sprite { RelativeSizeAxes = Axes.Both, FillMode = FillMode.Fit, Anchor = Anchor.Centre, Origin = Anchor.Centre, Alpha = 0 },
                    },
                },
            };

            poorSequence = bgaEvents.Where(e => e.Layer == BmsBgaLayer.Poor).OrderBy(e => e.Time).ToList();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            subscribedPlayfield = this.FindClosestParent<DrawableRuleset>()?.Playfield;
            if (subscribedPlayfield != null)
                subscribedPlayfield.NewResult += onNewResult;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (subscribedPlayfield != null)
            {
                subscribedPlayfield.NewResult -= onNewResult;
                subscribedPlayfield = null;
            }

            textureStore?.Dispose();
            textureStore = null;

            base.Dispose(isDisposing);
        }

        private void onNewResult(DrawableHitObject drawable, JudgementResult result)
        {
            if (!result.HasResult || scoreProcessor == null)
                return;

            // lr2oraja BMSPlayer.update sets the poor layer time when the combo is 0 after a judgement.
            if (scoreProcessor.Combo.Value == 0 && poorSequence.Count > 0)
                poorStart = Time.Current;
        }

        protected override void Update()
        {
            base.Update();
            updateBga(Time.Current);
            updateMines(Time.Current);
        }

        private void updateBga(double time)
        {
            if (bgaEvents.Count == 0)
                return;

            bool poorActive = !double.IsNaN(poorStart) && time >= poorStart && time < poorStart + 500;

            if (poorActive)
            {
                List<BmsBgaEvent> sequence = poorSequenceAt(time);
                if (sequence.Count == 0)
                    sequence = poorSequence;

                int index = (int)((sequence.Count - 1) * (time - poorStart) / 500.0);
                index = Math.Clamp(index, 0, sequence.Count - 1);
                show(poorSprite, sequence[index].Filename, poorVideoContainer, poorStart);
                baseSprite.Alpha = 0;
                layerSprite.Alpha = 0;
                videoContainer.Alpha = 0;
                layerVideoContainer.Alpha = 0;
                poorVideoContainer.Alpha = 1;
                poorSprite.Alpha = poorSprite.Texture == null ? 0 : 1;
                syncVideo(poorVideoContainer, time - poorStart);
                return;
            }

            poorSprite.Alpha = 0;
            poorVideoContainer.Alpha = 0;
            videoContainer.Alpha = 1;
            layerVideoContainer.Alpha = 1;

            BmsBgaEvent? baseEvent = lastEvent(BmsBgaLayer.Base, time);
            BmsBgaEvent? layerEvent = lastEvent(BmsBgaLayer.Layer, time);

            show(baseSprite, clearIfUndefined(baseEvent), videoContainer, baseEvent?.Time ?? time);
            show(layerSprite, clearIfUndefined(layerEvent), layerVideoContainer, layerEvent?.Time ?? time);
            baseSprite.Alpha = baseSprite.Texture == null && videoContainer.Count == 0 ? 0 : 1;
            layerSprite.Alpha = layerSprite.Texture == null && layerVideoContainer.Count == 0 ? 0 : 1;
            syncVideo(videoContainer, time - (baseEvent?.Time ?? time));
            syncVideo(layerVideoContainer, time - (layerEvent?.Time ?? time));
        }

        private static string? clearIfUndefined(BmsBgaEvent? evt)
        {
            // Undefined BMP ids, including the usual 00, clear the layer (lr2oraja stores them as -2).
            return evt?.Filename;
        }

        /// <summary>
        /// Channel 06 defines a poor sequence at a measure start. A later measure replaces the sequence.
        /// Frames of one sequence lie within 500 ms of that measure start.
        /// </summary>
        private List<BmsBgaEvent> poorSequenceAt(double time)
        {
            var groups = new List<List<BmsBgaEvent>>();

            foreach (BmsBgaEvent evt in poorSequence)
            {
                if (groups.Count == 0 || evt.Time - groups[^1][0].Time >= 500)
                    groups.Add(new List<BmsBgaEvent>());

                groups[^1].Add(evt);
            }

            List<BmsBgaEvent>? chosen = null;

            foreach (List<BmsBgaEvent> group in groups)
            {
                if (group[0].Time <= time)
                    chosen = group;
            }

            return chosen ?? new List<BmsBgaEvent>();
        }

        private BmsBgaEvent? lastEvent(BmsBgaLayer layer, double time)
        {
            BmsBgaEvent? last = null;

            foreach (BmsBgaEvent evt in bgaEvents)
            {
                if (evt.Layer != layer || evt.Time > time)
                    continue;

                if (last == null || evt.Time >= last.Time)
                    last = evt;
            }

            return last;
        }

        private void show(Sprite sprite, string? filename, Container videos, double startTime)
        {
            if (string.IsNullOrEmpty(filename))
            {
                sprite.Texture = null;
                videos.Clear();
                videos.Name = string.Empty;
                return;
            }

            if (isVideo(filename))
            {
                sprite.Texture = null;
                showVideo(videos, filename, startTime);
                return;
            }

            videos.Clear();
            videos.Name = string.Empty;
            sprite.Texture = loadTexture(filename);
        }

        private void showVideo(Container videos, string filename, double startTime)
        {
            // A failed load leaves the container empty but keeps the filename, so matching the name alone
            // avoids reopening and decoding a missing or undecodable video on every frame.
            // Clearing the layer or showing an image resets the name, so the video is loaded again afterwards.
            if (videos.Name == filename)
                return;

            videos.Clear();
            videos.Name = filename;

            Video? video = loadVideo(filename);

            if (video != null)
            {
                video.RelativeSizeAxes = Axes.Both;
                video.Loop = false;
                videos.Add(video);
            }
        }

        private static void syncVideo(Container videos, double position)
        {
            if (videos.Count == 0 || position < 0)
                return;

            if (videos[0] is Video video)
                video.PlaybackPosition = position;
        }

        private Texture? loadTexture(string filename)
        {
            if (textures.TryGetValue(filename, out Texture? cached))
                return cached;

            Texture? texture = null;

            try
            {
                if (sourceBeatmap?.ResourceProvider != null)
                {
                    using Stream? stream = sourceBeatmap.ResourceProvider.OpenStream(filename);
                    if (stream != null)
                        texture = Texture.FromStream(renderer, stream);
                }
                else if (textureStore != null)
                {
                    texture = textureStore.Get(filename);

                    if (texture == null)
                    {
                        string stem = Path.ChangeExtension(filename, null);

                        foreach (string ext in image_extensions)
                        {
                            texture = textureStore.Get(stem + ext);

                            if (texture != null)
                                break;
                        }
                    }
                }
            }
            catch
            {
                texture = null;
            }

            textures[filename] = texture;
            return texture;
        }

        private Video? loadVideo(string filename)
        {
            try
            {
                Stream? stream = openFile(filename);
                if (stream != null)
                    return new BmsDrawableVideo(stream);
            }
            catch
            {
            }

            return null;
        }

        private Stream? openFile(string filename)
        {
            if (sourceBeatmap?.ResourceProvider != null)
                return sourceBeatmap.ResourceProvider.OpenStream(filename);

            if (sourceBeatmap == null)
                return null;

            string path = Path.Combine(sourceBeatmap.FolderPath, filename.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path))
                return File.OpenRead(path);

            string stem = Path.Combine(sourceBeatmap.FolderPath, Path.ChangeExtension(filename, null));

            foreach (string ext in video_extensions.Concat(image_extensions))
            {
                if (File.Exists(stem + ext))
                    return File.OpenRead(stem + ext);
            }

            return null;
        }

        private static bool isVideo(string filename)
            => video_extensions.Contains(Path.GetExtension(filename).ToLowerInvariant());

        private void updateMines(double time)
        {
            for (int i = 0; i < mines.Count; i++)
            {
                if (mineConsumed[i] || mines[i].Time > time)
                    continue;

                mineConsumed[i] = true;

                if (!pressedColumns.Contains(mines[i].Column))
                    continue;

                applyMineDamage(mines[i].Damage);

                string? mineKeysound = mines[i].Filename;
                if (!string.IsNullOrEmpty(mineKeysound))
                    keysounds?.TriggerKeysound(mineKeysound);
            }
        }

        private void applyMineDamage(double damage)
        {
            if (healthProcessor == null || damage <= 0)
                return;

            // lr2oraja subtracts the mine value from the 0-100 gauge.
            double next = healthProcessor.Health.Value - damage / 100.0;
            var bmsHealth = healthProcessor as BMSNoFailHealthProcessor;

            if (bmsHealth != null && !bmsHealth.IsSurvivalGauge)
                next = Math.Max(BmsGaugeRules.MINIMUM_HEALTH, next);

            healthProcessor.Health.Value = Math.Max(0, next);

            if (bmsHealth is { IsSurvivalGauge: true } && healthProcessor.Health.Value < BmsGaugeRules.DEATH_THRESHOLD)
            {
                healthProcessor.Health.Value = 0;
                healthProcessor.TriggerFailure();
            }
        }

        public bool OnPressed(KeyBindingPressEvent<ManiaAction> e)
        {
            int column = e.Action - ManiaAction.Key1;
            if (column >= 0)
                pressedColumns.Add(column);
            playHiddenKeysound(column);
            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<ManiaAction> e)
        {
            int column = e.Action - ManiaAction.Key1;
            pressedColumns.Remove(column);
        }

        public bool OnPressed(KeyBindingPressEvent<BMSAction> e)
        {
            int column = columnFor(e.Action);
            pressedColumns.Add(column);
            playHiddenKeysound(column);
            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<BMSAction> e)
        {
            pressedColumns.Remove(columnFor(e.Action));
        }

        private static int columnFor(BMSAction action)
            => action switch
            {
                BMSAction.Scratch1 => 14,
                BMSAction.Scratch2 => 15,
                _ => (int)action,
            };

        private void playHiddenKeysound(int column)
        {
            if (keysounds == null || hiddenNotes.Count == 0)
                return;

            double now = Time.Current;
            BmsHiddenNote? latestHidden = null;
            double latestHiddenTime = double.NegativeInfinity;

            foreach (BmsHiddenNote hidden in hiddenNotes)
            {
                if (hidden.Column != column || hidden.Time > now)
                    continue;

                if (hidden.Time >= latestHiddenTime)
                {
                    latestHidden = hidden;
                    latestHiddenTime = hidden.Time;
                }
            }

            if (latestHidden?.Filename == null)
                return;

            double latestNoteTime = double.NegativeInfinity;

            foreach (var hit in playableBeatmap.HitObjects)
            {
                if (hit.GetEndTime() > now && hit.StartTime > now)
                    continue;

                if (hit is Objects.BmsManiaNote maniaNote && maniaNote.Column != column)
                    continue;
                if (hit is Objects.BmsManiaHoldNote maniaHold && maniaHold.Column != column)
                    continue;
                if (hit is Objects.BMSHitObject bmsHit && bmsHit.Column != column)
                    continue;

                double t = Math.Min(hit.GetEndTime(), now);
                if (hit.StartTime <= now && hit.StartTime >= latestNoteTime)
                    latestNoteTime = hit.StartTime;
                else if (t <= now && t >= latestNoteTime)
                    latestNoteTime = t;
            }

            // Empty presses play the latest earlier note on the lane, including an invisible note.
            if (latestHiddenTime >= latestNoteTime)
                keysounds.TriggerKeysound(latestHidden.Filename);
        }

        private partial class BmsDrawableVideo : Video
        {
            public BmsDrawableVideo(Stream stream)
                : base(stream, false)
            {
            }
        }
    }
}
