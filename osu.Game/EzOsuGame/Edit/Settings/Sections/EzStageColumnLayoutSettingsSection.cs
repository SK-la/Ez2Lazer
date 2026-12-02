// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Edit.Components;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays.Settings;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Edit.Settings.Sections
{
    public partial class EzStageColumnLayoutSettingsSection : EzSkinEditorSettingsGroup
    {
        private static readonly int[] available_key_modes = { 4, 5, 6, 7, 8, 9, 10, 12, 14, 16, 18 };

        private readonly Bindable<int> selectedColumn = new Bindable<int>(1);
        private readonly Bindable<bool> visible = new Bindable<bool>(true);
        private readonly Bindable<bool> customTouchArea = new Bindable<bool>();
        private readonly Dictionary<string, Bindable<string>> columnValues = new Dictionary<string, Bindable<string>>();
        private readonly Dictionary<string, Bindable<string>> touchValues = new Dictionary<string, Bindable<string>>();

        private Bindable<string> stageName = null!;
        private Bindable<int> configuredKeyMode = null!;
        private Bindable<int?>? suggestedKeyMode;
        private EzStageColumnLayoutEditSession session = null!;
        private SettingsDropdown<int> columnDropdown = null!;
        private FillFlowContainer touchAreaFields = null!;
        private OsuSpriteText statusText = null!;

        private bool applying;
        private int currentKeyMode;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved]
        private EzSkinEditorPreviewState previewState { get; set; } = null!;

        public EzStageColumnLayoutSettingsSection()
            : base(EzEditorStrings.GROUP_STAGE_COLUMN_LAYOUT)
        {
            Spacing = new Vector2(8);
        }

        [BackgroundDependencyLoader]
        private void load(EzStageColumnLayoutEditSession session)
        {
            this.session = session;
            stageName = ezConfig.GetBindable<string>(Ez2Setting.StageName);
            configuredKeyMode = ezConfig.GetBindable<int>(Ez2Setting.ColumnTypeListSelect);
            suggestedKeyMode = previewState.SuggestedKeyMode.GetBoundCopy();

            Children = new[]
            {
                columnDropdown = new SettingsDropdown<int>
                {
                    LabelText = EzEditorStrings.STAGE_COLUMN_NUMBER,
                    Current = selectedColumn,
                    Items = new[] { 1 },
                },
                new SettingsCheckbox
                {
                    LabelText = EzEditorStrings.STAGE_COLUMN_VISIBLE,
                    Current = visible,
                },
                createColumnField("layerOrder", EzEditorStrings.STAGE_COLUMN_LAYER_ORDER, "0"),
                createColumnField("widthRatio", EzEditorStrings.STAGE_COLUMN_WIDTH_RATIO, "1"),
                createColumnField("heightRatio", EzEditorStrings.STAGE_COLUMN_HEIGHT_RATIO, "1"),
                createColumnField("offsetX", EzEditorStrings.STAGE_COLUMN_OFFSET_X, "0"),
                createColumnField("offsetY", EzEditorStrings.STAGE_COLUMN_OFFSET_Y, "0"),
                new SettingsCheckbox
                {
                    LabelText = EzEditorStrings.STAGE_COLUMN_TOUCH_AREA,
                    Current = customTouchArea,
                },
                touchAreaFields = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(8),
                    Children = new[]
                    {
                        createTouchAreaField("x", EzEditorStrings.STAGE_COLUMN_TOUCH_X, "0.5"),
                        createTouchAreaField("y", EzEditorStrings.STAGE_COLUMN_TOUCH_Y, "0.75"),
                        createTouchAreaField("width", EzEditorStrings.STAGE_COLUMN_TOUCH_WIDTH, "0.25"),
                        createTouchAreaField("height", EzEditorStrings.STAGE_COLUMN_TOUCH_HEIGHT, "0.5"),
                    },
                },
                statusText = new OsuSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Font = OsuFont.Default.With(size: 12),
                    Colour = Color4.Gray,
                },
            };

            visible.BindValueChanged(e =>
            {
                if (!applying)
                    session.SetVisible(e.NewValue);
            });

            customTouchArea.BindValueChanged(e =>
            {
                if (applying)
                    return;

                session.SetTouchAreaEnabled(e.NewValue);
                reloadTouchAreaFields();
            });

            selectedColumn.BindValueChanged(_ =>
            {
                if (!applying)
                    reloadSelectedColumn();
            });
            stageName.BindValueChanged(_ => reloadSelectedColumn());
            configuredKeyMode.BindValueChanged(_ => reloadSelectedColumn());
            suggestedKeyMode.BindValueChanged(onSuggestedKeyModeChanged);

            reloadSelectedColumn();
        }

        private Drawable createColumnField(string propertyName, LocalisableString label, string fallback)
        {
            var value = new Bindable<string>(fallback);
            columnValues[propertyName] = value;
            value.ValueChanged += e =>
            {
                if (!applying)
                    session.SetColumnNumber(propertyName, e.NewValue);
            };

            return new SettingsTextBox
            {
                LabelText = label,
                Current = value,
            };
        }

        private Drawable createTouchAreaField(string propertyName, LocalisableString label, string fallback)
        {
            var value = new Bindable<string>(fallback);
            touchValues[propertyName] = value;
            value.ValueChanged += e =>
            {
                if (!applying)
                    session.SetTouchAreaNumber(propertyName, e.NewValue);
            };

            return new SettingsTextBox
            {
                LabelText = label,
                Current = value,
            };
        }

        private void reloadSelectedColumn()
        {
            currentKeyMode = getKeyMode();
            columnDropdown.Items = Enumerable.Range(1, currentKeyMode).ToArray();

            if (selectedColumn.Value < 1 || selectedColumn.Value > currentKeyMode)
            {
                applying = true;
                selectedColumn.Value = 1;
                applying = false;
            }

            session.Select(stageName.Value, currentKeyMode, selectedColumn.Value - 1);

            applying = true;
            visible.Value = session.GetVisible();
            customTouchArea.Value = session.HasTouchArea;

            foreach (var (property, bindable) in columnValues)
            {
                string value = session.GetColumnValue(property, property.EndsWith("Ratio", StringComparison.Ordinal) ? "1" : "0");
                bindable.Value = value;
            }

            foreach (var (property, bindable) in touchValues)
                bindable.Value = session.GetTouchAreaValue(property, getTouchAreaDefault(property));

            if (session.HasTouchArea)
                touchAreaFields.Show();
            else
                touchAreaFields.Hide();

            statusText.Text = session.LoadError == null ? string.Empty : EzEditorStrings.STAGE_COLUMN_LAYOUT_LOAD_FAILED;
            applying = false;
        }

        private void reloadTouchAreaFields()
        {
            applying = true;
            customTouchArea.Value = session.HasTouchArea;

            foreach (var (property, bindable) in touchValues)
                bindable.Value = session.GetTouchAreaValue(property, getTouchAreaDefault(property));

            if (session.HasTouchArea)
                touchAreaFields.Show();
            else
                touchAreaFields.Hide();

            applying = false;
        }

        private string getTouchAreaDefault(string propertyName) => propertyName switch
        {
            "x" => ((selectedColumn.Value - 0.5) / currentKeyMode).ToString("G", System.Globalization.CultureInfo.InvariantCulture),
            "y" => "0.75",
            "width" => (1.0 / currentKeyMode).ToString("G", System.Globalization.CultureInfo.InvariantCulture),
            "height" => "0.5",
            _ => "0",
        };

        private int getKeyMode()
        {
            int suggested = suggestedKeyMode?.Value ?? 0;

            if (available_key_modes.Contains(suggested))
                return suggested;

            int configured = configuredKeyMode.Value;

            return available_key_modes.Contains(configured) ? configured : 4;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                stageName.UnbindAll();
                configuredKeyMode.UnbindAll();
                suggestedKeyMode?.UnbindAll();
            }

            base.Dispose(isDisposing);
        }

        private void onSuggestedKeyModeChanged(ValueChangedEvent<int?> _) => reloadSelectedColumn();
    }
}
