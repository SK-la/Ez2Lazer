// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Imaging;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using SkinEditorComponent = osu.Game.Overlays.SkinEditor.SkinEditor;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Square results HUD that shows the current score rank as a central sun
    /// and the remaining grades as planets on distance-ordered 2.5D orbits.
    /// </summary>
    public partial class EzResultsRankHud : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public const float CANVAS_SIZE = 780f;
        public const float SUN_RADIUS = 85f;
        public const float SUN_CLIP_RADIUS = 89f;
        public const int ORBIT_TEXTURE_SIZE = 1560;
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

        [Resolved(CanBeNull = true)]
        private EzResultsEnvironmentAnalysis? environmentAnalysis { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsV2PreviewState? previewState { get; set; }

        [Resolved(CanBeNull = true)]
        private SkinEditorComponent? skinEditor { get; set; }

        private EzResultsDisplayScoreBinder? displayScoreBinder;
        private Container planetLayer = null!;
        private readonly Dictionary<ScoreRank, PlanetBadge> planets = [];
        private readonly Dictionary<ScoreRank, int> planetOrbitIndices = [];
        private readonly PlanetBadge[] planetList = new PlanetBadge[ALL_PLANET_RANKS.Length];
        private readonly Dictionary<string, PlanetBadge> customPlanets = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> customPlanetOrbitIndices = new(StringComparer.OrdinalIgnoreCase);

        private OrbitLayer backOrbits = null!;
        private OrbitLayer frontOrbits = null!;
        private SunCore sun = null!;
        private ScoreRank displayedRank = ScoreRank.S;
        private string? displayedGradeKey;
        private int customOrbitTarget;
        private bool usingCustomScheme;
        private bool displayedSilver;
        private bool layoutReady;

        [Resolved(CanBeNull = true)]
        private EzResourceStore? ezResourceStore { get; set; }

        internal ScoreRank DisplayedRank => displayedRank;

        internal bool DisplayedSilver => displayedSilver;

        internal IReadOnlyDictionary<ScoreRank, int> PlanetOrbitIndices => planetOrbitIndices;

        internal IReadOnlyDictionary<string, int> CustomPlanetOrbitIndices => customPlanetOrbitIndices;

        internal Color4 SunLetterColour => sun.LetterColour;

        internal Color4 SunBodyColour => sun.BodyColour;

        internal bool UsesAntialiasedOrbitTextures => backOrbits.HasTexture && frontOrbits.HasTexture;

        public EzResultsRankHud()
        {
            Size = new Vector2(CANVAS_SIZE);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            planetLayer = new Container { RelativeSizeAxes = Axes.Both };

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

            displayScoreBinder = new EzResultsDisplayScoreBinder(environmentAnalysis, previewState, () => Schedule(applyScore));

            if (score != null)
                score.BindValueChanged(_ => applyScore(), true);
            else
                applyRank(ScoreRank.S, silver: false, animated: false);

            layoutReady = true;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
                displayScoreBinder?.Dispose();

            base.Dispose(isDisposing);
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

            foreach (PlanetBadge planet in customPlanets.Values)
            {
                if (planet.Alpha > 0)
                    planet.ApplyOrbitMotion(cycleTime);
            }
        }

        private void applyScore()
        {
            var stored = score?.Value;
            var current = stored == null
                ? null
                : EzResultsDisplayScore.Resolve(stored, environmentAnalysis, previewState, skinEditor);

            int judgeMode = current == null ? (int)EzEnumJudgeMode.Lazer : ScoreRankSchemeResolver.GetJudgeMode(current);

            if (current != null && ScoreRankSchemeResolver.TryResolve(current, out ScoreRankScheme scheme))
            {
                applyCustomRank(current, scheme, judgeMode, animated: layoutReady);
                return;
            }

            applyRank(current?.Rank ?? ScoreRank.S, UsesSilverRanks(current), animated: layoutReady);
        }

        private void applyRank(ScoreRank rank, bool silver, bool animated)
        {
            usingCustomScheme = false;
            customOrbitTarget = 0;
            displayedGradeKey = null;
            displayedSilver = silver;
            displayedRank = NormaliseRank(rank, silver);
            string currentRankPath = ScoreRankSchemeResolver.DefaultResourceDirectory(displayedRank.ToString());
            sun.SetRank(displayedRank, prepareRankDrawable(ezResourceStore?.GetRankAnimation(currentRankPath, looping: true)));

            foreach (PlanetBadge customPlanet in customPlanets.Values)
                customPlanet.HidePlanet();

            customPlanetOrbitIndices.Clear();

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
                    string planetRankPath = ScoreRankSchemeResolver.DefaultResourceDirectory(planetRank.ToString());
                    planets[planetRank].SetRankTexture(ezResourceStore?.GetRankLastFrame(planetRankPath));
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

        private void applyCustomRank(IScoreInfo scoreInfo, ScoreRankScheme scheme, int judgeMode, bool animated)
        {
            usingCustomScheme = true;
            displayedSilver = false;
            int currentIndex = scheme.IndexForAccuracy(scoreInfo.Accuracy);
            ScoreRankGrade currentGrade = scheme.Grades[currentIndex];
            displayedGradeKey = currentGrade.Key;
            displayedRank = rankForGradeIndex(currentIndex);

            Drawable? currentArt = ezResourceStore?.GetRankAnimation(ScoreRankSchemeResolver.ResourceDirectory(judgeMode, currentGrade.Key), looping: true);
            sun.SetCustomRank(currentGrade.Key, prepareRankDrawable(currentArt), RankAccent(displayedRank, classicSun: true));

            foreach (PlanetBadge planet in planetList)
                planet.HidePlanet();

            customPlanetOrbitIndices.Clear();

            var orderedGradeIndices = new List<int>(Math.Min(ORBIT_SPECS.Length, scheme.Grades.Count - 1));

            for (int distance = 1; distance < scheme.Grades.Count && orderedGradeIndices.Count < ORBIT_SPECS.Length; distance++)
            {
                int higherGradeIndex = currentIndex - distance;

                if (higherGradeIndex >= 0 && orderedGradeIndices.Count < ORBIT_SPECS.Length)
                    orderedGradeIndices.Add(higherGradeIndex);

                int lowerGradeIndex = currentIndex + distance;

                if (lowerGradeIndex < scheme.Grades.Count && orderedGradeIndices.Count < ORBIT_SPECS.Length)
                    orderedGradeIndices.Add(lowerGradeIndex);
            }

            customOrbitTarget = orderedGradeIndices.Count;

            for (int orbit = 0; orbit < customOrbitTarget; orbit++)
            {
                ScoreRankGrade grade = scheme.Grades[orderedGradeIndices[orbit]];
                string path = ScoreRankSchemeResolver.ResourceDirectory(judgeMode, grade.Key);

                if (!customPlanets.TryGetValue(grade.Key, out PlanetBadge? planet))
                {
                    planet = new PlanetBadge(grade.Key, RankAccent(rankForGradeIndex(orderedGradeIndices[orbit]), classicSun: false), ezResourceStore?.GetRankLastFrame(path));
                    customPlanets.Add(grade.Key, planet);
                    planetLayer.Add(planet);
                }
                else
                    planet.SetCustomVisual(grade.Key, RankAccent(rankForGradeIndex(orderedGradeIndices[orbit]), classicSun: false), ezResourceStore?.GetRankLastFrame(path));

                customPlanetOrbitIndices[grade.Key] = orbit;
                planet.MoveToOrbit(orbit, animated);
            }

            foreach ((string key, PlanetBadge planet) in customPlanets)
            {
                if (!customPlanetOrbitIndices.ContainsKey(key))
                    planet.HidePlanet();
            }

            planetOrbitIndices.Clear();
        }

        private static Drawable? prepareRankDrawable(Drawable? drawable)
        {
            if (drawable == null)
                return null;

            drawable.Anchor = Anchor.Centre;
            drawable.Origin = Anchor.Centre;
            drawable.RelativeSizeAxes = Axes.Both;
            drawable.Size = Vector2.One;

            if (drawable is CustomisableSizeCompositeDrawable customisable)
                customisable.FillMode = FillMode.Fit;

            return drawable;
        }

        private static ScoreRank rankForGradeIndex(int index) => index switch
        {
            0 => ScoreRank.X,
            1 => ScoreRank.S,
            2 => ScoreRank.A,
            3 => ScoreRank.B,
            4 => ScoreRank.C,
            5 => ScoreRank.D,
            _ => ScoreRank.F,
        };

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
            const int samples = 180;

            for (int orbit = 0; orbit < ORBIT_SPECS.Length; orbit++)
            {
                var spec = ORBIT_SPECS[orbit];

                for (int i = 0; i <= samples; i++)
                {
                    var point = PointOnOrbit(spec, i / (float)samples * MathF.PI * 2f);

                    if (point.Y < canvas_centre.Y)
                        continue;

                    if (Vector2.Distance(point, canvas_centre) < SUN_CLIP_RADIUS - 0.75f)
                        return false;
                }
            }

            return frontOrbits.HasTexture;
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

            foreach (PlanetBadge planet in customPlanets.Values)
            {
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

            foreach (PlanetBadge planet in customPlanets.Values)
            {
                if (!planet.IsPresent)
                    continue;

                if (EllipseResidual(planet.CurrentOrbit, planet.Position) > epsilon)
                    return false;
            }

            return usingCustomScheme
                ? customPlanetOrbitIndices.Count == customOrbitTarget
                : planetOrbitIndices.Count == Math.Min(ORBIT_SPECS.Length, ActiveRanks(displayedSilver).Length - 1);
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

        internal static float OrbitSignedDistance(OrbitSpec spec, Vector2 point)
        {
            float rotation = MathHelper.DegreesToRadians(spec.RotationDegrees);
            return orbitSignedDistance(spec, MathF.Cos(rotation), MathF.Sin(rotation), point);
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

        private static float orbitSignedDistance(OrbitSpec spec, float cos, float sin, Vector2 point)
        {
            float dx = point.X - canvas_centre.X;
            float dy = point.Y - canvas_centre.Y;
            float localX = dx * cos + dy * sin;
            float localY = -dx * sin + dy * cos;
            float radiusX = spec.RadiusX;
            float radiusY = spec.RadiusY;
            float nx = localX / radiusX;
            float ny = localY / radiusY;
            float k1 = MathF.Sqrt(nx * nx + ny * ny);
            float gx = localX / (radiusX * radiusX);
            float gy = localY / (radiusY * radiusY);
            float k2 = MathF.Sqrt(gx * gx + gy * gy);

            if (k2 < 1e-6f)
                return -MathF.Min(radiusX, radiusY);

            return k1 * (k1 - 1f) / k2;
        }

        private readonly record struct OrbitMath(float Cos, float Sin, float RestTheta);

        private partial class OrbitLayer : CompositeDrawable
        {
            private readonly bool front;
            private Texture? texture;

            public bool HasTexture => texture != null;

            public OrbitLayer(bool front)
            {
                this.front = front;
                RelativeSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load(IRenderer renderer)
            {
                texture = createOrbitTexture(renderer, front);
                InternalChild = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = texture,
                };
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (isDisposing)
                    texture?.Dispose();
            }

            private static Texture createOrbitTexture(IRenderer renderer, bool front)
            {
                const float texture_scale = ORBIT_TEXTURE_SIZE / CANVAS_SIZE;
                const float pixel_size = 1f / texture_scale;
                const float aa = pixel_size * 0.85f;

                var image = new RgbaImage(ORBIT_TEXTURE_SIZE, ORBIT_TEXTURE_SIZE);
                var pixels = image.PixelSpan;

                for (int i = 0; i < ORBIT_SPECS.Length; i++)
                {
                    var spec = ORBIT_SPECS[i];
                    float rotation = MathHelper.DegreesToRadians(spec.RotationDegrees);
                    float cos = MathF.Cos(rotation);
                    float sin = MathF.Sin(rotation);
                    float extentX = MathF.Sqrt(square(spec.RadiusX * cos) + square(spec.RadiusY * sin));
                    float extentY = MathF.Sqrt(square(spec.RadiusX * sin) + square(spec.RadiusY * cos));
                    float pad = (front ? 0.48f : 1.6f) + 2f;

                    int minX = Math.Clamp((int)MathF.Floor((canvas_centre.X - extentX - pad) * texture_scale), 0, ORBIT_TEXTURE_SIZE - 1);
                    int maxX = Math.Clamp((int)MathF.Ceiling((canvas_centre.X + extentX + pad) * texture_scale), 0, ORBIT_TEXTURE_SIZE - 1);
                    int minY = Math.Clamp((int)MathF.Floor((canvas_centre.Y - extentY - pad) * texture_scale), 0, ORBIT_TEXTURE_SIZE - 1);
                    int maxY = Math.Clamp((int)MathF.Ceiling((canvas_centre.Y + extentY + pad) * texture_scale), 0, ORBIT_TEXTURE_SIZE - 1);

                    if (front)
                        minY = Math.Max(minY, (int)MathF.Floor((canvas_centre.Y - pad) * texture_scale));
                    else
                        maxY = Math.Min(maxY, (int)MathF.Ceiling((canvas_centre.Y + pad) * texture_scale));

                    for (int y = minY; y <= maxY; y++)
                    {
                        float canvasY = (y + 0.5f) / texture_scale;
                        float halfMask = front
                            ? smoothstep(canvas_centre.Y - aa, canvas_centre.Y + aa, canvasY)
                            : 1f - smoothstep(canvas_centre.Y - aa, canvas_centre.Y + aa, canvasY);

                        if (halfMask <= 0)
                            continue;

                        for (int x = minX; x <= maxX; x++)
                        {
                            float canvasX = (x + 0.5f) / texture_scale;
                            var point = new Vector2(canvasX, canvasY);
                            float sunMask = 1f;

                            if (front)
                            {
                                float sunDistance = Vector2.Distance(point, canvas_centre);
                                sunMask = smoothstep(SUN_CLIP_RADIUS - aa, SUN_CLIP_RADIUS + aa, sunDistance);

                                if (sunMask <= 0)
                                    continue;
                            }

                            float signedDistance = orbitSignedDistance(spec, cos, sin, point);
                            int index = y * ORBIT_TEXTURE_SIZE + x;

                            if (front)
                            {
                                blendStroke(ref pixels[index], signedDistance, 0.48f, Color4Extensions.FromHex("DDF3FF"), 0.55f, halfMask * sunMask, aa);
                            }
                            else
                            {
                                blendStroke(ref pixels[index], signedDistance, 1.6f, Color4Extensions.FromHex("6288A8"), 0.18f, halfMask, aa);
                                blendStroke(ref pixels[index], signedDistance, 0.45f, Color4Extensions.FromHex("9CBAD4"), 0.42f, halfMask, aa);
                            }
                        }
                    }
                }

                var created = renderer.CreateTexture(ORBIT_TEXTURE_SIZE, ORBIT_TEXTURE_SIZE, false, TextureFilteringMode.Linear);
                created.SetData(new TextureUpload(image));
                return created;
            }

            private static void blendStroke(ref Rgba32 pixel, float signedDistance, float halfWidth, Color4 colour, float opacity, float mask, float aa)
            {
                float coverage = 1f - smoothstep(-aa, aa, MathF.Abs(signedDistance) - halfWidth);
                float alpha = coverage * opacity * mask;

                if (alpha <= 0)
                    return;

                float sourceAlpha = alpha;
                float destAlpha = pixel.A / 255f;
                float outAlpha = sourceAlpha + destAlpha * (1f - sourceAlpha);

                if (outAlpha <= 0)
                    return;

                float sourceR = colour.R;
                float sourceG = colour.G;
                float sourceB = colour.B;
                float destR = pixel.R / 255f;
                float destG = pixel.G / 255f;
                float destB = pixel.B / 255f;

                pixel.R = toByte((sourceR * sourceAlpha + destR * destAlpha * (1f - sourceAlpha)) / outAlpha);
                pixel.G = toByte((sourceG * sourceAlpha + destG * destAlpha * (1f - sourceAlpha)) / outAlpha);
                pixel.B = toByte((sourceB * sourceAlpha + destB * destAlpha * (1f - sourceAlpha)) / outAlpha);
                pixel.A = toByte(outAlpha);
            }

            private static float smoothstep(float edge0, float edge1, float value)
            {
                float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
                return t * t * (3f - 2f * t);
            }

            private static float square(float value) => value * value;

            private static byte toByte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
        }

        private partial class SunCore : CompositeDrawable
        {
            private CircularContainer body = null!;
            private CircularContainer glow = null!;
            private OsuSpriteText letter = null!;
            private Container rankArt = null!;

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
                    rankArt = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.74f),
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    },
                    letter,
                };

                BodyColour = dark_body;
            }

            public void SetRank(ScoreRank rank, Drawable? art = null)
            {
                var rankColour = RankAccent(rank, classicSun: true);
                rankArt.Clear();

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
                letter.Font = OsuFont.GetFont(size: 106, weight: FontWeight.Bold);

                if (art != null)
                    rankArt.Child = art;

                letter.Alpha = art == null ? 1 : 0;
            }

            public void SetCustomRank(string key, Drawable? art, Color4 rankColour)
            {
                body.BorderColour = rankColour;
                glow.EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Glow,
                    Colour = rankColour.Opacity(0.42f),
                    Radius = 36,
                };

                LetterColour = rankColour;
                rankArt.Clear();

                if (art != null)
                    rankArt.Child = art;
                letter.Text = key;
                letter.Colour = LetterColour;
                letter.Font = OsuFont.GetFont(size: Math.Max(36, 112f / key.Length), weight: FontWeight.Bold);
                letter.Alpha = art == null ? 1 : 0;
            }
        }

        private partial class PlanetBadge : CompositeDrawable
        {
            public readonly ScoreRank Rank;
            public readonly string GradeKey;

            private readonly bool isCustom;
            private Color4 customColour;
            private Texture? customTexture;
            private Texture? rankTexture;
            private CircularContainer glowCircle = null!;
            private CircularContainer borderCircle = null!;
            private Sprite gradeIcon = null!;
            private OsuSpriteText gradeLetter = null!;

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
                GradeKey = rank.ToString();
                Size = new Vector2(badgeSize(rank));
                Origin = Anchor.Centre;
                Anchor = Anchor.TopLeft;
            }

            public PlanetBadge(string gradeKey, Color4 colour, Texture? texture)
            {
                Rank = ScoreRank.F;
                GradeKey = gradeKey;
                isCustom = true;
                customColour = colour;
                customTexture = texture;
                Size = new Vector2(30f);
                Origin = Anchor.Centre;
                Anchor = Anchor.TopLeft;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                var rankColour = isCustom ? customColour : RankAccent(Rank, classicSun: false);
                LetterColour = isCustom ? rankColour : RankLetterColour(Rank);

                InternalChildren = new Drawable[]
                {
                    glowCircle = new CircularContainer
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
                    borderCircle = new CircularContainer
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
                    gradeIcon = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Size = new Vector2(0.68f),
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        FillMode = FillMode.Fit,
                        Texture = isCustom ? customTexture : rankTexture,
                        Alpha = (isCustom ? customTexture : rankTexture) == null ? 0 : 1,
                    },
                    gradeLetter = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = isCustom ? GradeKey : DrawableRank.GetRankLetter(Rank),
                        Font = OsuFont.GetFont(size: isCustom ? Math.Max(8, 30f / GradeKey.Length) : badgeFontSize(Rank), weight: FontWeight.Bold),
                        Colour = LetterColour,
                        Shadow = false,
                        Alpha = (isCustom ? customTexture : rankTexture) == null ? 1 : 0,
                    },
                };
            }

            public void SetCustomVisual(string gradeKey, Color4 colour, Texture? texture)
            {
                if (!isCustom)
                    return;

                customColour = colour;
                customTexture = texture;

                if (!IsLoaded)
                    return;

                LetterColour = colour;
                borderCircle.BorderColour = colour;
                glowCircle.EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Glow,
                    Colour = colour.Opacity(0.38f),
                    Radius = 10,
                };

                gradeIcon.Texture = texture;
                gradeIcon.Alpha = texture == null ? 0 : 1;
                gradeLetter.Text = gradeKey;
                gradeLetter.Font = OsuFont.GetFont(size: Math.Max(8, 30f / gradeKey.Length), weight: FontWeight.Bold);
                gradeLetter.Colour = colour;
                gradeLetter.Alpha = texture == null ? 1 : 0;
            }

            public void SetRankTexture(Texture? texture)
            {
                if (isCustom)
                    return;

                rankTexture = texture;

                if (!IsLoaded)
                    return;

                gradeIcon.Texture = texture;
                gradeIcon.Alpha = texture == null ? 0 : 1;
                gradeLetter.Alpha = texture == null ? 1 : 0;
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
