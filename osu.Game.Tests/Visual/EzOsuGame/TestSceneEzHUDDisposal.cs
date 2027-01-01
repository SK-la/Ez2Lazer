// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Scoring;

namespace osu.Game.Tests.Visual.EzOsuGame
{
    public partial class TestSceneEzHUDDisposal : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Test]
        public void TestLoadedResultsComponentUnsubscribesOnDispose()
        {
            var component = new TrackingResultsComponent();
            int before = 0;

            AddStep("load component", () => Child = component);
            AddUntilStep("component loaded", () => component.IsLoaded);
            AddStep("trigger score while loaded", () =>
            {
                before = component.Updates;
                score.Value = new ScoreInfo();
            });
            AddAssert("score change received", () => component.Updates == before + 1);
            AddStep("dispose component and trigger score", () =>
            {
                Clear();
                component.Dispose();
                before = component.Updates;
                score.Value = new ScoreInfo();
            });
            AddAssert("score change no longer received", () => component.Updates == before);
        }

        [Test]
        public void TestLoadedCameraUnsubscribesOnDispose()
        {
            var camera = new TrackingCamera();

            AddStep("load camera", () => Child = camera);
            AddUntilStep("camera loaded", () => camera.IsLoaded);
            AddStep("trigger camera setting while loaded", () =>
            {
                camera.Masked = true;
                cameraBinding(camera).TriggerChange();
            });
            AddAssert("camera setting change received", () => !camera.Masked);
            AddStep("dispose camera and trigger setting", () =>
            {
                Clear();
                camera.Dispose();
                camera.Masked = true;
                cameraBinding(camera).TriggerChange();
            });
            AddAssert("camera setting change no longer received", () => camera.Masked);
        }

        [Test]
        public void TestLoadedCameraSelectorUnsubscribesOnDispose()
        {
            var camera = new EzHUDCamera();
            var selector = new EzHUDCamera.CameraDeviceSelectorControl
            {
                SettingSourceObject = camera,
                Current = camera.DeviceId,
            };

            int before = 0;

            AddStep("load selector", () => Child = selector);
            AddUntilStep("selector loaded", () => selector.IsLoaded);
            AddStep("trigger camera setting while loaded", () =>
            {
                before = refreshGeneration(selector);
                cameraBinding(selector).TriggerChange();
            });
            AddAssert("camera setting change received", () => refreshGeneration(selector) == before + 1);
            AddStep("dispose selector and trigger setting", () =>
            {
                Clear();
                selector.Dispose();
                before = refreshGeneration(selector);
                cameraBinding(selector).TriggerChange();
            });
            AddAssert("camera setting change no longer received", () => refreshGeneration(selector) == before);
            AddStep("dispose camera source", camera.Dispose);
        }

        private static int refreshGeneration(EzHUDCamera.CameraDeviceSelectorControl selector)
            => (int)typeof(EzHUDCamera.CameraDeviceSelectorControl).GetField("refreshGeneration", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(selector)!;

        private static Bindable<bool> cameraBinding(Drawable component)
            => (Bindable<bool>)(component is EzHUDCamera ? typeof(EzHUDCamera) : component.GetType()).GetField("cameraEnabled", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(component)!;

        private partial class TrackingCamera : EzHUDCamera
        {
            public bool Masked
            {
                get => Masking;
                set => Masking = value;
            }
        }

        private partial class TrackingResultsComponent : EzResultsAnalysisComponent
        {
            public int Updates { get; private set; }

            protected override bool CanLoadFromScore(ScoreInfo scoreInfo) => true;

            protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation) => Updates++;

            protected override void ShowDataUnavailable() => Updates++;
        }
    }
}
