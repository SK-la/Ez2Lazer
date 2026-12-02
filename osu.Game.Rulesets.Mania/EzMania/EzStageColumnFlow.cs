// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.UI;
using osuTK;

namespace osu.Game.Rulesets.Mania.EzMania
{
    internal sealed partial class EzStageColumnFlow : ColumnFlow<Column>
    {
        private readonly int keyMode;
        private readonly EzStageColumnLayout?[] columnLayouts;

        [Resolved]
        private EzLocalTextureFactory factory { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezSkinConfig { get; set; } = null!;

        private Bindable<string>? stageName;
        private Vector2 lastAvailableSize = new Vector2(float.NaN, float.NaN);

        public EzStageColumnFlow(StageDefinition stageDefinition)
            : base(stageDefinition)
        {
            keyMode = stageDefinition.Columns;
            columnLayouts = new EzStageColumnLayout?[Content.Length];
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            stageName = ezSkinConfig.GetBindable<string>(Ez2Setting.StageName);
            stageName.ValueChanged += onStageNameChanged;
            updateColumnLayouts();
        }

        protected override void Update()
        {
            base.Update();

            Vector2 availableSize = getAvailableSize();

            if (availableSize == lastAvailableSize)
                return;

            lastAvailableSize = availableSize;
            applyColumnLayout(availableSize);
        }

        private void onStageNameChanged(ValueChangedEvent<string> _)
            => updateColumnLayouts();

        private void updateColumnLayouts()
        {
            bool customGeometry = false;

            for (int i = 0; i < columnLayouts.Length; i++)
            {
                columnLayouts[i] = factory.GetStageColumnLayout(keyMode, i);

                EzStageColumnLayout? layout = columnLayouts[i];

                if (layout != null
                    && (!layout.GetWidthRatio().Equals(1)
                        || !layout.GetHeightRatio().Equals(1)
                        || !layout.OffsetX.Equals(0)
                        || !layout.OffsetY.Equals(0)))
                    customGeometry = true;
            }

            Masking = !customGeometry;
            lastAvailableSize = getAvailableSize();
            applyColumnLayout(lastAvailableSize);
        }

        private void applyColumnLayout(Vector2 availableSize)
        {
            for (int i = 0; i < Content.Length; i++)
            {
                Column column = Content[i];
                EzStageColumnLayout? layout = columnLayouts[i];

                column.Width = layout?.GetWidthRatio() ?? 1;
                column.Height = layout?.GetHeightRatio() ?? 1;

                Vector2 offset = layout?.GetOffset(availableSize) ?? Vector2.Zero;

                if (column.Position != offset)
                    column.Position = offset;

                Container<Column>? columnContainer = column.FindClosestParent<Container<Column>>();

                if (columnContainer != null)
                    columnContainer.Depth = -(float)(layout?.GetLayerOrder(i) ?? i);
            }
        }

        private Vector2 getAvailableSize() => this.FindClosestParent<Stage>()?.Parent?.DrawSize ?? DrawSize;

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && stageName != null)
                stageName.ValueChanged -= onStageNameChanged;

            base.Dispose(isDisposing);
        }
    }
}
