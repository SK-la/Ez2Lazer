// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Select;

namespace osu.Game.EzOsuGame.Pets
{
    public partial class EzDesktopPetLayer
    {
        /// <summary>
        /// Solo song select implements <see cref="ISongSelect"/>. Custom song select screens (ruleset-dedicated or
        /// scripted) are plain <c>OsuScreen</c>s that declare themselves through the generic
        /// <see cref="IEzCustomSongSelectHudScreen"/>, so both count as the song select scene for the pet.
        /// </summary>
        private static bool isSongSelectScreen(IScreen? screen) => screen is ISongSelect || IEzCustomSongSelectHudScreen.From(screen) != null;

        private void onScreenChanged(IScreen lastScreen, IScreen newScreen) => applyCurrentScreen(newScreen);

        private void applyCurrentScreen(IScreen? screen)
        {
            bool wasGameplay = inGameplay;
            bool wasResults = currentScene == PetScene.Results;

            inGameplay = screen is Player;

            if (screen is MainMenu)
                currentScene = PetScene.Menu;
            else if (isSongSelectScreen(screen))
                currentScene = PetScene.SongSelect;
            else if (screen is Player)
                currentScene = PetScene.Gameplay;
            else if (screen is ResultsScreen)
                currentScene = PetScene.Results;
            else
                currentScene = PetScene.Other;

            if (wasGameplay && !inGameplay)
            {
                eventHidden = false;
                stateMachine.HandleGameplayLeave();
            }

            if (screen is Player player)
            {
                bindPlayer(player);

                if (!wasGameplay)
                    stateMachine.HandleGameplayEnter();
            }
            else
                unbindPlayer();

            if (screen is ResultsScreen results)
            {
                if (!wasResults)
                {
                    eventHidden = false;
                    string? rankName = results.Score?.Rank.ToString();
                    stateMachine.HandleResultsRank(rankName);
                }
            }

            if (isSongSelectScreen(screen))
                tryHandleStarRating();

            updateVisibility();
        }

        private void onBeatmapChanged()
        {
            if (isSongSelectScreen(game?.ScreenStack.CurrentScreen))
                tryHandleStarRating();

            updateMouthSyncGate();
        }

        private void updateMouthSyncGate()
        {
            if (cubismSession == null)
                return;

            var triggers = currentPack?.Definition.Live2D?.MetadataTriggers;
            var metadata = beatmap.Value?.Metadata;

            bool gate = EzPetMetadataTriggerMatcher.PassesGate(
                triggers,
                EzPetMetadataTriggerMatcher.ACTION_LIP_SYNC,
                metadata);

            cubismSession.SetMouthSyncGate(gate);
        }

        private void tryHandleStarRating()
        {
            // AFK carousel / auto beatmap changes must not flip star clips.
            if (idleTracker != null && idleTracker.IsIdle.Value)
                return;

            var info = beatmap.Value?.BeatmapInfo;
            if (info == null)
                return;

            double stars = info.StarRating;

            if (info.ID == lastStarBeatmapId && stars.Equals(lastStarRating))
                return;

            lastStarBeatmapId = info.ID;
            lastStarRating = stars;
            stateMachine.HandleStarRating(stars);
        }

        private void bindPlayer(Player player)
        {
            if (boundPlayer == player && boundScoreProcessor != null)
                return;

            unbindPlayer();
            boundPlayer = player;
            stateMachine.ResetPlaySession();
            firedFail = false;
            firedClear = false;

            if (player.IsLoaded)
                attachScoreProcessor(player);
            else
                player.OnLoadComplete += onPlayerLoadComplete;
        }

        private void onPlayerLoadComplete(Drawable loaded)
        {
            if (boundPlayer == loaded)
                attachScoreProcessor(boundPlayer);
        }

        private void attachScoreProcessor(Player player)
        {
            if (player != boundPlayer || player.GameplayState == null)
                return;

            boundScoreProcessor = player.GameplayState.ScoreProcessor;
            boundScoreProcessor.Combo.ValueChanged += onComboChanged;
            boundScoreProcessor.NewJudgement += onNewJudgement;
        }

        private void unbindPlayer()
        {
            if (boundPlayer != null)
                boundPlayer.OnLoadComplete -= onPlayerLoadComplete;

            if (boundScoreProcessor != null)
            {
                boundScoreProcessor.Combo.ValueChanged -= onComboChanged;
                boundScoreProcessor.NewJudgement -= onNewJudgement;
            }

            boundPlayer = null;
            boundScoreProcessor = null;
        }

        private void onComboChanged(ValueChangedEvent<int> e)
        {
            if (e.NewValue > 0)
                stateMachine.HandleCombo(e.NewValue);
        }

        private void onNewJudgement(JudgementResult result)
        {
            if (result.Type.BreaksCombo())
                stateMachine.HandleMiss();
            else
                stateMachine.NotifyNonMissJudgement();
        }
    }
}
