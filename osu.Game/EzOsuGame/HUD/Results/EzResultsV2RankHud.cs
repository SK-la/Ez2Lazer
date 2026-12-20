// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.Leaderboards;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Square results HUD that shows the current <see cref="ScoreRank"/> as a central sun
    /// and the remaining official ranks as planets on distance-ordered orbits.
    /// </summary>
    public partial class EzResultsV2RankHud : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public const float CANVAS_SIZE = 780f;
        public const float SUN_RADIUS = 85f;
        public const float SUN_CLIP_RADIUS = 89f;
        public const double ORBIT_CYCLE_DURATION = 48000;
        public const double ORBIT_REASSIGN_DURATION = 480;

        internal static readonly ScoreRank[] RANK_ORDER =
        {
            ScoreRank.F,
            ScoreRank.D,
            ScoreRank.C,
            ScoreRank.B,
            ScoreRank.A,
            ScoreRank.S,
            ScoreRank.SH,
            ScoreRank.X,
            ScoreRank.XH,
        };

        internal static readonly OrbitSpec[] ORBIT_SPECS =
        {
            new OrbitSpec(124f, 108f, 16f, 208f),
            new OrbitSpec(144f, 122f, -28f, 328f),
            new OrbitSpec(164f, 138f, 34f, 148f),
            new OrbitSpec(186f, 154f, -40f, 28f),
            new OrbitSpec(208f, 172f, 22f, 248f),
            new OrbitSpec(230f, 190f, -18f, 72f),
            new OrbitSpec(252f, 208f, 38f, 176f),
            new OrbitSpec(272f, 226f, -12f, 188f),
        };

        private static readonly Color4 dark_body = Color4Extensions.FromHex("11141B");
        private static readonly Color4 dark_label = Color4Extensions.FromHex("F1F2F5");
        private static readonly Vector2 canvas_centre = new Vector2(CANVAS_SIZE / 2f);
        private static readonly Dictionary<ScoreRank, DriftKey[]> drift_key_cache = createDriftKeyCache();

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public bool CanBeScaled(Axes axes) => axes == Axes.Both;

        [Resolved(CanBeNull = true)]
        private IBindable<IScoreInfo>? score { get; set; }

        private readonly Dictionary<ScoreRank, PlanetBadge> planets = new Dictionary<ScoreRank, PlanetBadge>();
        private readonly Dictionary<ScoreRank, int> planetOrbitIndices = new Dictionary<ScoreRank, int>();

        private OrbitLayer backOrbits = null!;
        private OrbitLayer frontOrbits = null!;
        private SunCore sun = null!;
        private ScoreRank displayedRank = ScoreRank.S;
        private bool layoutReady;

        internal ScoreRank DisplayedRank => displayedRank;

        internal IReadOnlyDictionary<ScoreRank, int> PlanetOrbitIndices => planetOrbitIndices;

        public EzResultsV2RankHud()
        {
            Size = new Vector2(CANVAS_SIZE);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var planetLayer = new Container { RelativeSizeAxes = Axes.Both };

            foreach (var rank in RANK_ORDER)
            {
                var planet = new PlanetBadge(rank);
                planets[rank] = planet;
                planetLayer.Add(planet);
            }

            InternalChild = new DrawSizePreservingFillContainer
            {
                RelativeSizeAxes = Axes.Both,
                TargetDrawSize = new Vector2(CANVAS_SIZE),
                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        backOrbits = new OrbitLayer(front: false),
                        frontOrbits = new OrbitLayer(front: true),
                        planetLayer,
                        sun = new SunCore(),
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (score != null)
                score.BindValueChanged(_ => applyScoreRank(), true);
            else
                applyRank(ScoreRank.S, animated: false);

            layoutReady = true;
        }

        protected override void Update()
        {
            base.Update();

            if (!layoutReady)
                return;

            double cycleTime = Clock.CurrentTime % ORBIT_CYCLE_DURATION;

            foreach (var planet in planets.Values)
            {
                if (planet.Alpha > 0)
                    planet.ApplyDrift(cycleTime);
            }
        }

        private void applyScoreRank()
        {
            applyRank(score?.Value?.Rank ?? ScoreRank.S, animated: layoutReady);
        }

        private void applyRank(ScoreRank rank, bool animated)
        {
            displayedRank = rank;
            sun.SetRank(rank);

            var remaining = RANK_ORDER.Where(r => r != rank)
                                      .OrderBy(r => RankDistance(r, rank))
                                      .ThenBy(RankIndex)
                                      .ToArray();

            planetOrbitIndices.Clear();

            for (int i = 0; i < remaining.Length; i++)
            {
                var planetRank = remaining[i];
                planetOrbitIndices[planetRank] = i;
                planets[planetRank].MoveToOrbit(ORBIT_SPECS[i], animated);
            }

            planets[rank].HidePlanet();
        }

        internal static int RankIndex(ScoreRank rank)
        {
            int index = Array.IndexOf(RANK_ORDER, rank);
            return index < 0 ? 0 : index;
        }

        internal static int RankDistance(ScoreRank rank, ScoreRank current) => Math.Abs(RankIndex(rank) - RankIndex(current));

        internal bool FrontOrbitsClearSun()
        {
            foreach (var path in frontOrbits.Paths)
            {
                foreach (var vertex in path.Vertices)
                {
                    if (Vector2.Distance(path.Position + vertex, canvas_centre) < SUN_CLIP_RADIUS - 0.75f)
                        return false;
                }
            }

            return frontOrbits.Paths.Count > 0;
        }

        internal bool PlanetsClearSun()
        {
            foreach (var planet in planets.Values)
            {
                if (!planet.IsPresent)
                    continue;

                if (Vector2.Distance(planet.Position, canvas_centre) < SUN_CLIP_RADIUS + planet.DrawWidth / 2f - 0.75f)
                    return false;
            }

            return true;
        }

        internal static Color4 RankAccent(ScoreRank rank, bool classicSun)
        {
            if (rank == ScoreRank.F)
                return Color4Extensions.FromHex("D5DCE6");

            return classicSun ? OsuColour.ForRankClassic(rank) : OsuColour.ForRank(rank);
        }

        internal static Vector2 KeepOutsideSun(Vector2 position, float drawableRadius)
        {
            Vector2 delta = position - canvas_centre;
            float minDistance = SUN_CLIP_RADIUS + drawableRadius;
            float length = delta.Length;

            if (length >= minDistance)
                return position;

            if (length < 0.001f)
                return canvas_centre + new Vector2(0, minDistance);

            return canvas_centre + delta * (minDistance / length);
        }

        internal readonly record struct OrbitSpec(float RadiusX, float RadiusY, float RotationDegrees, float RestAngleDegrees);

        private partial class OrbitLayer : CompositeDrawable
        {
            private readonly bool front;
            private readonly List<SmoothPath> paths = new List<SmoothPath>();

            public IReadOnlyList<SmoothPath> Paths => paths;

            public OrbitLayer(bool front)
            {
                this.front = front;
                RelativeSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                foreach (var spec in ORBIT_SPECS)
                {
                    if (!front)
                    {
                        foreach (var segment in sampleOrbitSegments(spec, frontHalf: false, clipSun: false))
                        {
                            addPath(segment, Color4Extensions.FromHex("6288A8").Opacity(0.18f), 1.6f);
                            addPath(segment, Color4Extensions.FromHex("9CBAD4").Opacity(0.42f), 0.45f);
                        }
                    }
                    else
                    {
                        foreach (var segment in sampleOrbitSegments(spec, frontHalf: true, clipSun: true))
                            addPath(segment, Color4Extensions.FromHex("DDF3FF").Opacity(0.55f), 0.48f);
                    }
                }
            }

            private void addPath(Vector2[] vertices, Color4 colour, float radius)
            {
                if (vertices.Length < 2)
                    return;

                var path = new SmoothPath
                {
                    PathRadius = radius,
                    Colour = colour,
                    Vertices = vertices,
                };

                paths.Add(path);
                AddInternal(path);
            }

            private static List<Vector2[]> sampleOrbitSegments(OrbitSpec spec, bool frontHalf, bool clipSun)
            {
                var segments = new List<Vector2[]>();
                var current = new List<Vector2>();
                const int samples = 180;

                for (int i = 0; i <= samples; i++)
                {
                    var point = pointOnOrbit(spec, i / (float)samples * MathF.PI * 2f);
                    bool inHalf = frontHalf ? point.Y >= canvas_centre.Y - 0.01f : point.Y <= canvas_centre.Y + 0.01f;
                    bool visible = inHalf && (!clipSun || Vector2.Distance(point, canvas_centre) >= SUN_CLIP_RADIUS);

                    if (visible)
                    {
                        current.Add(point);
                    }
                    else if (current.Count > 0)
                    {
                        if (current.Count >= 2)
                            segments.Add(current.ToArray());

                        current.Clear();
                    }
                }

                if (current.Count >= 2)
                    segments.Add(current.ToArray());

                return segments;
            }
        }

        private static Vector2 pointOnOrbit(OrbitSpec spec, float theta)
        {
            float rotation = MathHelper.DegreesToRadians(spec.RotationDegrees);
            float cos = MathF.Cos(rotation);
            float sin = MathF.Sin(rotation);
            float x = spec.RadiusX * MathF.Cos(theta);
            float y = spec.RadiusY * MathF.Sin(theta);

            return canvas_centre + new Vector2(x * cos - y * sin, x * sin + y * cos);
        }

        private static Vector2 restPosition(OrbitSpec spec)
            => pointOnOrbit(spec, MathHelper.DegreesToRadians(spec.RestAngleDegrees));

        private partial class SunCore : CompositeDrawable
        {
            private CircularContainer body = null!;
            private CircularContainer glow = null!;
            private OsuSpriteText letter = null!;

            public SunCore()
            {
                Size = new Vector2(SUN_RADIUS * 2f);
                Anchor = Anchor.TopLeft;
                Origin = Anchor.Centre;
                Position = canvas_centre;

                letter = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(size: 106, weight: FontWeight.Bold),
                    Shadow = false,
                    Colour = dark_label,
                };
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                InternalChildren = new Drawable[]
                {
                    glow = new CircularContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            AlwaysPresent = true,
                        },
                    },
                    body = new CircularContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        BorderThickness = 2.2f,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = dark_body,
                        },
                    },
                    letter,
                };
            }

            public void SetRank(ScoreRank rank)
            {
                var rankColour = RankAccent(rank, classicSun: true);

                body.BorderColour = rankColour;
                glow.EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Glow,
                    Colour = rankColour.Opacity(0.42f),
                    Radius = 36,
                };

                letter.Text = DrawableRank.GetRankLetter(rank);
                letter.Colour = sunLetterColour(rank);
            }

            private static ColourInfo sunLetterColour(ScoreRank rank)
            {
                switch (rank)
                {
                    case ScoreRank.S:
                    case ScoreRank.X:
                    case ScoreRank.SH:
                    case ScoreRank.XH:
                        return DrawableRank.GetRankLetterColour(rank);

                    default:
                        return dark_label;
                }
            }
        }

        private partial class PlanetBadge : CompositeDrawable
        {
            public readonly ScoreRank Rank;

            private Vector2 restPosition;
            private Vector2 restMoveFrom;
            private Vector2 driftOffset;
            private double restMoveStart = double.NegativeInfinity;

            public PlanetBadge(ScoreRank rank)
            {
                Rank = rank;
                Size = new Vector2(badgeSize(rank));
                Origin = Anchor.Centre;
                Anchor = Anchor.TopLeft;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                var rankColour = RankAccent(Rank, classicSun: false);

                InternalChildren = new Drawable[]
                {
                    new CircularContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        EdgeEffect = new EdgeEffectParameters
                        {
                            Type = EdgeEffectType.Glow,
                            Colour = rankColour.Opacity(0.38f),
                            Radius = 10,
                        },
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            AlwaysPresent = true,
                        },
                    },
                    new CircularContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        BorderThickness = 1.35f,
                        BorderColour = rankColour,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = dark_body,
                        },
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = DrawableRank.GetRankLetter(Rank),
                        Font = OsuFont.GetFont(size: badgeFontSize(Rank), weight: FontWeight.Bold),
                        Colour = dark_label,
                        Shadow = false,
                    },
                };
            }

            public void MoveToOrbit(OrbitSpec spec, bool animated)
            {
                var nextRest = EzResultsV2RankHud.restPosition(spec);
                Show();
                ClearTransforms();

                if (animated)
                {
                    restMoveFrom = currentRest();
                    restPosition = nextRest;
                    restMoveStart = Clock.CurrentTime;
                }
                else
                {
                    restPosition = nextRest;
                    restMoveStart = double.NegativeInfinity;
                    Position = KeepOutsideSun(restPosition + driftOffset, DrawWidth / 2f);
                }
            }

            public void HidePlanet()
            {
                restMoveStart = double.NegativeInfinity;
                ClearTransforms();
                Hide();
            }

            public void ApplyDrift(double cycleTime)
            {
                driftOffset = sampleDrift(Rank, cycleTime);
                Position = KeepOutsideSun(currentRest() + driftOffset, DrawWidth / 2f);
            }

            private Vector2 currentRest()
            {
                if (double.IsNegativeInfinity(restMoveStart))
                    return restPosition;

                double progress = (Clock.CurrentTime - restMoveStart) / ORBIT_REASSIGN_DURATION;

                if (progress >= 1)
                {
                    restMoveStart = double.NegativeInfinity;
                    return restPosition;
                }

                float eased = (float)Interpolation.ApplyEasing(Easing.OutQuint, Math.Clamp(progress, 0, 1));
                return Vector2.Lerp(restMoveFrom, restPosition, eased);
            }

            private static float badgeSize(ScoreRank rank) => rank switch
            {
                ScoreRank.F => 20f,
                ScoreRank.D => 22f,
                ScoreRank.C => 24f,
                ScoreRank.B => 26f,
                ScoreRank.A => 30f,
                ScoreRank.XH => 31f,
                ScoreRank.SH => 32f,
                ScoreRank.X => 33f,
                _ => 28f,
            };

            private static float badgeFontSize(ScoreRank rank) => rank switch
            {
                ScoreRank.XH => 9.61f,
                ScoreRank.X => 10.23f,
                ScoreRank.B => 10.4f,
                ScoreRank.A => 12f,
                ScoreRank.SH => 12.8f,
                _ => 10f,
            };
        }

        private static Vector2 sampleDrift(ScoreRank rank, double cycleTime)
        {
            var keys = drift_key_cache[rank];
            double progress = cycleTime / ORBIT_CYCLE_DURATION;

            for (int i = 0; i < keys.Length - 1; i++)
            {
                if (progress > keys[i + 1].Time && i < keys.Length - 2)
                    continue;

                double span = keys[i + 1].Time - keys[i].Time;
                double local = span <= 0 ? 1 : Math.Clamp((progress - keys[i].Time) / span, 0, 1);
                float eased = (float)Interpolation.ApplyEasing(Easing.InOutSine, local);
                return Vector2.Lerp(keys[i].Offset, keys[i + 1].Offset, eased);
            }

            return keys[^1].Offset;
        }

        private static Dictionary<ScoreRank, DriftKey[]> createDriftKeyCache()
        {
            var cache = new Dictionary<ScoreRank, DriftKey[]>();

            foreach (var rank in RANK_ORDER)
                cache[rank] = driftKeys(rank);

            return cache;
        }

        private static DriftKey[] driftKeys(ScoreRank rank) => rank switch
        {
            ScoreRank.C => repeatingKeys(0.0625, new Vector2(-17.366f, -6.033f), new Vector2(17.034f, 5.011f)),
            ScoreRank.F => repeatingKeys(0.04167, new Vector2(-4.729f, 29.469f), new Vector2(7.517f, -28.897f)),
            ScoreRank.D => repeatingKeys(0.03125, new Vector2(16.267f, 22.585f), new Vector2(-14.124f, -22.474f)),
            ScoreRank.B => repeatingKeys(0.04167, new Vector2(19.029f, -2.482f), new Vector2(-17.564f, 1.776f)),
            ScoreRank.A => repeatingKeys(0.03125, new Vector2(-6.163f, 1.982f), new Vector2(5.564f, -1.024f)),
            ScoreRank.SH => repeatingKeys(0.0625, new Vector2(8.752f, -13.702f), new Vector2(-10.023f, 13.076f)),
            ScoreRank.X => repeatingKeys(0.04167, new Vector2(7.191f, 7.57f), new Vector2(-6.608f, -8.473f)),
            ScoreRank.XH => repeatingKeys(0.03125, new Vector2(12.426f, 12.925f), new Vector2(-11.259f, -12.478f)),
            _ => repeatingKeys(0.0625, Vector2.Zero, Vector2.Zero),
        };

        private static DriftKey[] repeatingKeys(double step, Vector2 firstExtreme, Vector2 secondExtreme)
        {
            var keys = new List<DriftKey> { new DriftKey(0, Vector2.Zero) };
            int index = 0;
            double time = 0;

            while (time < 1 - 0.000001)
            {
                index++;
                time = Math.Min(1, index * step);
                Vector2 offset = index % 4 == 1 ? firstExtreme : index % 4 == 3 ? secondExtreme : Vector2.Zero;
                keys.Add(new DriftKey(time, offset));
            }

            keys[^1] = new DriftKey(1, Vector2.Zero);
            return keys.ToArray();
        }

        private readonly record struct DriftKey(double Time, Vector2 Offset);
    }
}
