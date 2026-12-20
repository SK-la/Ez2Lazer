// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Square results HUD that shows the current <see cref="ScoreRank"/> as a central sun
    /// and the remaining official ranks as planets on distance-ordered 2.5D orbits.
    /// </summary>
    public partial class EzResultsRankHud : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public const float CANVAS_SIZE = 780f;
        public const float SUN_RADIUS = 85f;
        public const float SUN_CLIP_RADIUS = 89f;
        public const double ORBIT_CYCLE_DURATION = 48000;
        public const double ORBIT_REASSIGN_DURATION = 480;
        public const int ORBIT_COUNT = 6;

        internal static readonly ScoreRank[] GOLD_RANKS =
        [
            ScoreRank.F,
            ScoreRank.D,
            ScoreRank.C,
            ScoreRank.B,
            ScoreRank.A,
            ScoreRank.S,
            ScoreRank.X,
        ];

        internal static readonly ScoreRank[] SILVER_RANKS =
        [
            ScoreRank.F,
            ScoreRank.D,
            ScoreRank.C,
            ScoreRank.B,
            ScoreRank.A,
            ScoreRank.SH,
            ScoreRank.XH,
        ];

        internal static readonly ScoreRank[] ALL_PLANET_RANKS =
        [
            ScoreRank.F,
            ScoreRank.D,
            ScoreRank.C,
            ScoreRank.B,
            ScoreRank.A,
            ScoreRank.S,
            ScoreRank.SH,
            ScoreRank.X,
            ScoreRank.XH,
        ];

        internal static readonly OrbitSpec[] ORBIT_SPECS =
        [
            new(124f, 108f, 16f, 208f),
            new(148f, 126f, -28f, 328f),
            new(172f, 146f, 34f, 148f),
            new(196f, 166f, -40f, 28f),
            new(220f, 186f, 22f, 248f),
            new(244f, 206f, -18f, 72f),
        ];

        private static readonly Color4 dark_body = Color4Extensions.FromHex("11141B");
        private static readonly Vector2 canvas_centre = new(CANVAS_SIZE / 2f);
        private static readonly OrbitMath[] orbit_math = createOrbitMath();

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public bool CanBeScaled(Axes axes) => axes == Axes.Both;

        [Resolved(CanBeNull = true)]
        private IBindable<IScoreInfo>? score { get; set; }

        private readonly Dictionary<ScoreRank, PlanetBadge> planets = [];
        private readonly Dictionary<ScoreRank, int> planetOrbitIndices = [];
        private readonly PlanetBadge[] planetList = new PlanetBadge[ALL_PLANET_RANKS.Length];

        private OrbitLayer backOrbits = null!;
        private OrbitLayer frontOrbits = null!;
        private SunCore sun = null!;
        private ScoreRank displayedRank = ScoreRank.S;
        private bool displayedSilver;
        private bool layoutReady;

        internal ScoreRank DisplayedRank => displayedRank;

        internal bool DisplayedSilver => displayedSilver;

        internal IReadOnlyDictionary<ScoreRank, int> PlanetOrbitIndices => planetOrbitIndices;

        internal Color4 SunLetterColour => sun.LetterColour;

        internal Color4 SunBodyColour => sun.BodyColour;

        public EzResultsRankHud()
        {
            Size = new Vector2(CANVAS_SIZE);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var planetLayer = new Container { RelativeSizeAxes = Axes.Both };

            for (int i = 0; i < ALL_PLANET_RANKS.Length; i++)
            {
                var planet = new PlanetBadge(ALL_PLANET_RANKS[i]);
                planets[ALL_PLANET_RANKS[i]] = planet;
                planetList[i] = planet;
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
                score.BindValueChanged(_ => applyScore(), true);
            else
                applyRank(ScoreRank.S, silver: false, animated: false);

            layoutReady = true;
        }

        protected override void Update()
        {
            base.Update();

            if (!layoutReady)
                return;

            double cycleTime = Clock.CurrentTime;

            for (int i = 0; i < planetList.Length; i++)
            {
                var planet = planetList[i];

                if (planet.Alpha > 0)
                    planet.ApplyOrbitMotion(cycleTime);
            }
        }

        private void applyScore()
        {
            var current = score?.Value;
            applyRank(current?.Rank ?? ScoreRank.S, UsesSilverRanks(current), animated: layoutReady);
        }

        private void applyRank(ScoreRank rank, bool silver, bool animated)
        {
            displayedSilver = silver;
            displayedRank = NormaliseRank(rank, silver);
            sun.SetRank(displayedRank);

            var active = silver ? SILVER_RANKS : GOLD_RANKS;
            planetOrbitIndices.Clear();

            int orbit = 0;

            for (int distance = 1; distance <= active.Length && orbit < ORBIT_SPECS.Length; distance++)
            {
                for (int i = 0; i < active.Length && orbit < ORBIT_SPECS.Length; i++)
                {
                    var planetRank = active[i];

                    if (planetRank == displayedRank)
                        continue;

                    if (RankDistance(planetRank, displayedRank, silver) != distance)
                        continue;

                    planetOrbitIndices[planetRank] = orbit;
                    planets[planetRank].MoveToOrbit(orbit, animated);
                    orbit++;
                }
            }

            for (int i = 0; i < planetList.Length; i++)
            {
                if (!planetOrbitIndices.ContainsKey(planetList[i].Rank))
                    planetList[i].HidePlanet();
            }
        }

        internal static ScoreRank[] ActiveRanks(bool silver) => silver ? SILVER_RANKS : GOLD_RANKS;

        internal static ScoreRank NormaliseRank(ScoreRank rank, bool silver)
        {
            if (silver)
            {
                if (rank == ScoreRank.S)
                    return ScoreRank.SH;
                if (rank == ScoreRank.X)
                    return ScoreRank.XH;
            }
            else
            {
                if (rank == ScoreRank.SH)
                    return ScoreRank.S;
                if (rank == ScoreRank.XH)
                    return ScoreRank.X;
            }

            return rank;
        }

        internal static int RankIndex(ScoreRank rank, bool silver)
        {
            var ranks = ActiveRanks(silver);
            int index = Array.IndexOf(ranks, NormaliseRank(rank, silver));
            return index < 0 ? 0 : index;
        }

        internal static int RankDistance(ScoreRank rank, ScoreRank current, bool silver)
            => Math.Abs(RankIndex(rank, silver) - RankIndex(current, silver));

        internal static bool UsesSilverRanks(IScoreInfo? score)
        {
            if (score == null)
                return false;

            if (score.Rank is ScoreRank.SH or ScoreRank.XH)
                return true;

            foreach (var configured in score.Mods)
            {
                if (modAdjustsToSilver(configured, score))
                    return true;
            }

            return false;
        }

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
            for (int i = 0; i < planetList.Length; i++)
            {
                var planet = planetList[i];

                if (!planet.IsPresent)
                    continue;

                if (Vector2.Distance(planet.Position, canvas_centre) < SUN_CLIP_RADIUS + planet.DrawWidth / 2f - 0.75f)
                    return false;
            }

            return true;
        }

        internal bool VisiblePlanetsOnOrbits(float epsilon = 0.85f)
        {
            for (int i = 0; i < planetList.Length; i++)
            {
                var planet = planetList[i];

                if (!planet.IsPresent)
                    continue;

                if (EllipseResidual(planet.CurrentOrbit, planet.Position) > epsilon)
                    return false;
            }

            return planetOrbitIndices.Count == ORBIT_COUNT;
        }

        internal Color4 PlanetLetterColour(ScoreRank rank) => planets[rank].LetterColour;

        internal Vector2 PlanetPosition(ScoreRank rank) => planets[rank].Position;

        internal OrbitSpec PlanetOrbit(ScoreRank rank) => planets[rank].CurrentOrbit;

        internal static Color4 RankAccent(ScoreRank rank, bool classicSun)
        {
            if (rank == ScoreRank.F)
                return Color4Extensions.FromHex("D5DCE6");

            return classicSun ? OsuColour.ForRankClassic(rank) : OsuColour.ForRank(rank);
        }

        internal static Color4 RankLetterColour(ScoreRank rank)
        {
            var colour = OsuColour.ForRank(rank);
            return rank == ScoreRank.F ? colour.Lighten(0.72f) : colour;
        }

        internal static Vector2 PointOnOrbit(OrbitSpec spec, float theta)
        {
            float cos = MathF.Cos(MathHelper.DegreesToRadians(spec.RotationDegrees));
            float sin = MathF.Sin(MathHelper.DegreesToRadians(spec.RotationDegrees));
            return pointOnOrbit(spec.RadiusX, spec.RadiusY, cos, sin, theta);
        }

        internal static float EllipseResidual(OrbitSpec spec, Vector2 point)
        {
            float rotation = MathHelper.DegreesToRadians(spec.RotationDegrees);
            float cos = MathF.Cos(rotation);
            float sin = MathF.Sin(rotation);
            float dx = point.X - canvas_centre.X;
            float dy = point.Y - canvas_centre.Y;
            float localX = dx * cos + dy * sin;
            float localY = -dx * sin + dy * cos;
            float nx = spec.RadiusX <= 0 ? 0 : localX / spec.RadiusX;
            float ny = spec.RadiusY <= 0 ? 0 : localY / spec.RadiusY;
            return MathF.Abs(nx * nx + ny * ny - 1f) * MathF.Max(spec.RadiusX, spec.RadiusY);
        }

        internal static OrbitSpec InterpolateOrbit(OrbitSpec from, OrbitSpec to, float amount)
        {
            return new OrbitSpec(
                from.RadiusX + (to.RadiusX - from.RadiusX) * amount,
                from.RadiusY + (to.RadiusY - from.RadiusY) * amount,
                from.RotationDegrees + (to.RotationDegrees - from.RotationDegrees) * amount,
                from.RestAngleDegrees + (to.RestAngleDegrees - from.RestAngleDegrees) * amount);
        }

        internal readonly record struct OrbitSpec(float RadiusX, float RadiusY, float RotationDegrees, float RestAngleDegrees);

        private static bool modAdjustsToSilver(IConfiguredMod configured, IScoreInfo score)
        {
            if (configured is Mod existing)
                return adjustsRankToSilver(existing);

            if (isSilverAcronym(configured.Acronym))
                return true;

            try
            {
                return adjustsRankToSilver(configured.ToMod(score.Ruleset.CreateInstance()));
            }
            catch
            {
                return false;
            }
        }

        private static bool adjustsRankToSilver(Mod mod)
        {
            if (mod is IApplicableToScoreProcessor processor)
            {
                return processor.AdjustRank(ScoreRank.S, 1) == ScoreRank.SH
                       || processor.AdjustRank(ScoreRank.X, 1) == ScoreRank.XH;
            }

            return isSilverAcronym(mod.Acronym);
        }

        private static bool isSilverAcronym(string acronym)
            => acronym is "HD" or "FL" or "FI";

        private static OrbitMath[] createOrbitMath()
        {
            var math = new OrbitMath[ORBIT_SPECS.Length];

            for (int i = 0; i < ORBIT_SPECS.Length; i++)
            {
                var spec = ORBIT_SPECS[i];
                float rotation = MathHelper.DegreesToRadians(spec.RotationDegrees);
                math[i] = new OrbitMath(MathF.Cos(rotation), MathF.Sin(rotation), MathHelper.DegreesToRadians(spec.RestAngleDegrees));
            }

            return math;
        }

        private static Vector2 pointOnOrbit(float radiusX, float radiusY, float cos, float sin, float theta)
        {
            float x = radiusX * MathF.Cos(theta);
            float y = radiusY * MathF.Sin(theta);
            return canvas_centre + new Vector2(x * cos - y * sin, x * sin + y * cos);
        }

        private static Vector2 pointOnOrbit(in OrbitMath math, OrbitSpec spec, float theta)
            => pointOnOrbit(spec.RadiusX, spec.RadiusY, math.Cos, math.Sin, theta);

        private readonly record struct OrbitMath(float Cos, float Sin, float RestTheta);

        private partial class OrbitLayer : CompositeDrawable
        {
            private readonly bool front;
            private readonly List<SmoothPath> paths = [];

            public IReadOnlyList<SmoothPath> Paths => paths;

            public OrbitLayer(bool front)
            {
                this.front = front;
                RelativeSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                for (int i = 0; i < ORBIT_SPECS.Length; i++)
                {
                    var spec = ORBIT_SPECS[i];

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
                    var point = PointOnOrbit(spec, i / (float)samples * MathF.PI * 2f);
                    bool inHalf = frontHalf ? point.Y >= canvas_centre.Y - 0.01f : point.Y <= canvas_centre.Y + 0.01f;
                    bool visible = inHalf && (!clipSun || Vector2.Distance(point, canvas_centre) >= SUN_CLIP_RADIUS);

                    if (visible)
                    {
                        current.Add(point);
                    }
                    else if (current.Count > 0)
                    {
                        if (current.Count >= 2)
                            segments.Add([.. current]);

                        current.Clear();
                    }
                }

                if (current.Count >= 2)
                    segments.Add([.. current]);

                return segments;
            }
        }

        private partial class SunCore : CompositeDrawable
        {
            private CircularContainer body = null!;
            private CircularContainer glow = null!;
            private OsuSpriteText letter = null!;

            public Color4 LetterColour { get; private set; }

            public Color4 BodyColour { get; private set; }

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

                BodyColour = dark_body;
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

                LetterColour = RankLetterColour(rank);
                letter.Text = DrawableRank.GetRankLetter(rank);
                letter.Colour = LetterColour;
            }
        }

        private partial class PlanetBadge : CompositeDrawable
        {
            public readonly ScoreRank Rank;

            private OrbitSpec fromOrbit;
            private OrbitSpec toOrbit;
            private float phase;
            private double reassignStart = double.NegativeInfinity;
            private bool placed;

            public Color4 LetterColour { get; private set; }

            public OrbitSpec CurrentOrbit => currentOrbit();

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
                LetterColour = RankLetterColour(Rank);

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
                        Colour = LetterColour,
                        Shadow = false,
                    },
                };
            }

            public void MoveToOrbit(int orbitIndex, bool animated)
            {
                var nextOrbit = ORBIT_SPECS[orbitIndex];
                bool wasHidden = !placed || Alpha == 0;

                Show();

                if (wasHidden)
                    phase = orbit_math[orbitIndex].RestTheta;

                if (animated && placed && !sameOrbit(toOrbit, nextOrbit))
                {
                    fromOrbit = currentOrbit();
                    toOrbit = nextOrbit;
                    reassignStart = Clock.CurrentTime;
                }
                else if (placed && sameOrbit(toOrbit, nextOrbit))
                {
                    return;
                }
                else
                {
                    fromOrbit = nextOrbit;
                    toOrbit = nextOrbit;
                    reassignStart = double.NegativeInfinity;
                    Position = PointOnOrbit(nextOrbit, currentTheta(Clock.CurrentTime));
                }

                placed = true;
            }

            public void HidePlanet()
            {
                reassignStart = double.NegativeInfinity;
                placed = false;
                Hide();
            }

            public void ApplyOrbitMotion(double time)
            {
                Position = pointOnCurrentOrbit(currentTheta(time));
            }

            private float currentTheta(double time)
                => phase + (float)(time / ORBIT_CYCLE_DURATION * Math.PI * 2);

            private OrbitSpec currentOrbit()
            {
                if (double.IsNegativeInfinity(reassignStart))
                    return toOrbit;

                double progress = (Clock.CurrentTime - reassignStart) / ORBIT_REASSIGN_DURATION;

                if (progress >= 1)
                {
                    reassignStart = double.NegativeInfinity;
                    fromOrbit = toOrbit;
                    return toOrbit;
                }

                float eased = (float)Interpolation.ApplyEasing(Easing.OutQuint, Math.Clamp(progress, 0, 1));
                return InterpolateOrbit(fromOrbit, toOrbit, eased);
            }

            private Vector2 pointOnCurrentOrbit(float theta)
            {
                var spec = currentOrbit();

                if (sameOrbit(spec, toOrbit) && tryAssignedMath(spec, out var math))
                    return pointOnOrbit(math, spec, theta);

                return PointOnOrbit(spec, theta);
            }

            private static bool sameOrbit(OrbitSpec left, OrbitSpec right)
                => left.RadiusX == right.RadiusX
                   && left.RadiusY == right.RadiusY
                   && left.RotationDegrees == right.RotationDegrees;

            private static bool tryAssignedMath(OrbitSpec spec, out OrbitMath math)
            {
                for (int i = 0; i < ORBIT_SPECS.Length; i++)
                {
                    if (ORBIT_SPECS[i].RadiusX == spec.RadiusX
                        && ORBIT_SPECS[i].RadiusY == spec.RadiusY
                        && ORBIT_SPECS[i].RotationDegrees == spec.RotationDegrees)
                    {
                        math = orbit_math[i];
                        return true;
                    }
                }

                math = default;
                return false;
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
    }
}
