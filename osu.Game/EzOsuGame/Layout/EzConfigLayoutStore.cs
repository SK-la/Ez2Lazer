// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.IO.Serialization;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Rulesets;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Layout
{
    /// <summary>
    /// Theme JSON under <c>layout</c> / <c>layout-*</c>. <see cref="UseSet"/> rebinds this directory.
    /// </summary>
    public sealed class EzConfigLayoutStore
    {
        private static readonly JsonSerializerSettings json_settings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            Converters = new List<JsonConverter> { new Vector2Converter() },
        };

        private const int playfield_save_debounce_ms = 200;

        private readonly Storage gameStorage;
        private readonly Lock playfieldSaveLock = new Lock();
        private readonly Dictionary<string, SkinLayoutInfo> pendingLayouts = new Dictionary<string, SkinLayoutInfo>();
        private readonly Dictionary<string, EzResultsPageType> pendingResultsPageTypes = new Dictionary<string, EzResultsPageType>();
        private readonly Dictionary<string, EzResultsPageDirection> pendingResultsPageDirections = new Dictionary<string, EzResultsPageDirection>();
        private Storage storage = null!;
        private int lastPlayfieldSave;
        private bool suppressPlayfieldSave;

        public string LayoutSetName { get; private set; }

        public bool IsClientRoot { get; }

        public ManiaPlayfieldLayoutConfig PlayfieldLayout { get; }

        public event Action? SetChanged;

        public EzConfigLayoutStore(Storage gameStorage)
            : this(gameStorage, clientRoot: false)
        {
        }

        /// <summary>
        /// JSON under <see cref="EzModifyPath.CONFIG_ROOT_PATH"/>. <see cref="UseSet"/> is a no-op.
        /// </summary>
        public static EzConfigLayoutStore CreateClientRoot(Storage gameStorage) =>
            new EzConfigLayoutStore(gameStorage, clientRoot: true);

        private EzConfigLayoutStore(Storage gameStorage, bool clientRoot)
        {
            this.gameStorage = gameStorage;
            IsClientRoot = clientRoot;
            PlayfieldLayout = new ManiaPlayfieldLayoutConfig();

            if (clientRoot)
            {
                LayoutSetName = string.Empty;
                storage = gameStorage.GetStorageForDirectory(EzModifyPath.CONFIG_ROOT_PATH);
                return;
            }

            LayoutSetName = EzModifyPath.LAYOUT_SET_DEFAULT;
            bind(LayoutSetName);
            reloadPlayfield();
            PlayfieldLayout.StageX.BindValueChanged(_ => queuePlayfieldSave());
            PlayfieldLayout.StageY.BindValueChanged(_ => queuePlayfieldSave());
        }

        /// <summary>
        /// Points this store at <c>EzResources/Config/{layoutSetName}</c> and reloads subscribers.
        /// </summary>
        public void UseSet(string layoutSetName)
        {
            if (IsClientRoot)
                return;

            if (LayoutSetName == layoutSetName)
                return;

            LayoutSetName = layoutSetName;
            DiscardPending();
            bind(layoutSetName);
            reloadPlayfield();
            SetChanged?.Invoke();
        }

        public SkinLayoutInfo Load(string layoutFile)
            => load(layoutFile, null);

        private SkinLayoutInfo load(string layoutFile, EzResultsPageType? resultsPageType)
        {
            EzResultsPageType? selectedPageType = layoutFile == EzLayoutFiles.RESULTS ? resultsPageType ?? GetResultsPageType() : null;

            if (pendingLayouts.TryGetValue(layoutFile, out var pending)
                && (layoutFile != EzLayoutFiles.RESULTS
                    || pendingResultsPageTypes.TryGetValue(layoutFile, out var pendingPageType) && pendingPageType == selectedPageType))
                return cloneLayout(pending);

            string? json = readText(layoutFile);

            if (string.IsNullOrEmpty(json))
                return new SkinLayoutInfo();

            json = EzLegacySkinFolders.StripUtf8Bom(json);

            try
            {
                if (layoutFile == EzLayoutFiles.RESULTS)
                {
                    var document = readResultsDocument();
                    EzResultsPageType pageType = selectedPageType ?? EzResultsPageType.EzV1;
                    var layout = document.GetLayout(pageType) ?? new SkinLayoutInfo();
                    layout.RemoveNullEntries();
                    return layout;
                }

                return SkinLayoutInfo.Deserialize(json, json_settings);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load Ez layout {layoutFile}");
                return new SkinLayoutInfo();
            }
        }

        /// <summary>
        /// Keeps the live container in the session cache. Does not write JSON until <see cref="FlushPending"/>.
        /// Unloaded containers are ignored so a reload cannot replace the session cache with an empty layout.
        /// </summary>
        public void Capture(EzLayoutContainer container)
        {
            if (!container.ComponentsLoaded)
                return;

            Capture(container.LayoutFile, container.Ruleset, ((ISerialisableDrawableContainer)container).CreateSerialisedInfo().ToArray(), container.ResultsPageType, container.ResultsPageDirection);
        }

        public void Capture(string layoutFile,
                            RulesetInfo? ruleset,
                            SerialisedDrawableInfo[] components,
                            EzResultsPageType? resultsPageType = null,
                            EzResultsPageDirection? resultsPageDirection = null)
        {
            EzResultsPageType? capturedPageType = layoutFile == EzLayoutFiles.RESULTS ? resultsPageType ?? GetResultsPageType() : null;
            EzResultsPageDirection? capturedPageDirection = layoutFile == EzLayoutFiles.RESULTS ? resultsPageDirection ?? GetResultsPageDirection() : null;
            var layout = load(layoutFile, capturedPageType);
            layout.Update(ruleset, components);
            pendingLayouts[layoutFile] = layout;

            if (capturedPageType is EzResultsPageType pageType)
                pendingResultsPageTypes[layoutFile] = pageType;

            if (capturedPageDirection is EzResultsPageDirection pageDirection)
                pendingResultsPageDirections[layoutFile] = pageDirection;
        }

        public EzResultsPageType GetResultsPageType() =>
            pendingResultsPageTypes.TryGetValue(EzLayoutFiles.RESULTS, out var pending)
                ? pending
                : getResultsPageType(readResultsDocument());

        public EzResultsPageDirection GetResultsPageDirection() =>
            pendingResultsPageDirections.TryGetValue(EzLayoutFiles.RESULTS, out var pending)
                ? pending
                : getResultsPageDirection(readResultsDocument());

        /// <summary>
        /// Whether any captured layout serialises differently from the on-disk JSON.
        /// </summary>
        public bool HasUnflushedChanges()
        {
            foreach ((string file, SkinLayoutInfo layout) in pendingLayouts)
            {
                string json = serializeLayout(file, layout, pendingResultsPageTypes.GetValueOrDefault(file), pendingResultsPageDirections.GetValueOrDefault(file));

                if (readText(file) != json)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Writes captured layouts that differ from disk. Returns whether any file changed.
        /// </summary>
        public bool FlushPending(string? layoutFile = null)
        {
            bool written = false;
            string[] files = layoutFile == null
                ? pendingLayouts.Keys.ToArray()
                : pendingLayouts.ContainsKey(layoutFile)
                    ? new[] { layoutFile }
                    : Array.Empty<string>();

            foreach (string file in files)
            {
                if (!pendingLayouts.TryGetValue(file, out var layout))
                    continue;

                string json = serializeLayout(file, layout, pendingResultsPageTypes.GetValueOrDefault(file), pendingResultsPageDirections.GetValueOrDefault(file));

                if (readText(file) != json)
                {
                    writeText(file, json);
                    written = true;
                }

                pendingLayouts.Remove(file);
                pendingResultsPageTypes.Remove(file);
                pendingResultsPageDirections.Remove(file);
            }

            return written;
        }

        public void DiscardPending(string? layoutFile = null)
        {
            if (layoutFile == null)
            {
                pendingLayouts.Clear();
                pendingResultsPageTypes.Clear();
                pendingResultsPageDirections.Clear();
            }
            else
            {
                pendingLayouts.Remove(layoutFile);
                pendingResultsPageTypes.Remove(layoutFile);
                pendingResultsPageDirections.Remove(layoutFile);
            }
        }

        public void Save(string layoutFile, SkinLayoutInfo layout, EzResultsPageType? resultsPageType = null, EzResultsPageDirection? resultsPageDirection = null)
        {
            EzResultsPageType? savedPageType = layoutFile == EzLayoutFiles.RESULTS ? resultsPageType ?? GetResultsPageType() : null;
            EzResultsPageDirection? savedPageDirection = layoutFile == EzLayoutFiles.RESULTS ? resultsPageDirection ?? GetResultsPageDirection() : null;
            pendingLayouts.Remove(layoutFile);
            pendingResultsPageTypes.Remove(layoutFile);
            pendingResultsPageDirections.Remove(layoutFile);
            writeText(layoutFile, serializeLayout(layoutFile, layout, savedPageType, savedPageDirection));
        }

        public void Reset(string layoutFile)
        {
            pendingLayouts.Remove(layoutFile);
            pendingResultsPageTypes.Remove(layoutFile);
            pendingResultsPageDirections.Remove(layoutFile);

            if (storage.Exists(layoutFile))
                storage.Delete(layoutFile);
        }

        public ManiaPlayfieldLayout LoadManiaPlayfieldLayout()
        {
            string? json = readText(ManiaPlayfieldLayout.FILENAME);

            if (string.IsNullOrEmpty(json))
                return new ManiaPlayfieldLayout();

            try
            {
                return ManiaPlayfieldLayout.Parse(json);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load Ez mania playfield layout {ManiaPlayfieldLayout.FILENAME}");
                return new ManiaPlayfieldLayout();
            }
        }

        public void SaveManiaPlayfieldLayout(ManiaPlayfieldLayout layout) =>
            writeText(ManiaPlayfieldLayout.FILENAME, layout.Serialize());

        private void reloadPlayfield()
        {
            suppressPlayfieldSave = true;

            try
            {
                PlayfieldLayout.ApplySaved(LoadManiaPlayfieldLayout());
            }
            finally
            {
                suppressPlayfieldSave = false;
            }
        }

        private void queuePlayfieldSave()
        {
            if (suppressPlayfieldSave)
                return;

            int current = Interlocked.Increment(ref lastPlayfieldSave);

            Task.Delay(playfield_save_debounce_ms).ContinueWith(_ =>
            {
                if (current != lastPlayfieldSave)
                    return;

                lock (playfieldSaveLock)
                {
                    var layout = LoadManiaPlayfieldLayout();
                    layout.Stage.X = PlayfieldLayout.StageXFraction;
                    layout.Stage.Y = PlayfieldLayout.StageYFraction;
                    SaveManiaPlayfieldLayout(layout);
                }
            });
        }

        public void Reset(string layoutFile, RulesetInfo? ruleset)
        {
            var layout = Load(layoutFile);
            layout.Reset(ruleset);

            if (layoutFile == EzLayoutFiles.RESULTS && layout.DrawableInfo.Count == 0)
                resetResultsLayout();
            else if (layout.DrawableInfo.Count == 0)
                Reset(layoutFile);
            else
                Save(layoutFile, layout);
        }

        public Container CreateComponentsContainer(string layoutFile, RulesetInfo? ruleset)
        {
            bool isResults = layoutFile == EzLayoutFiles.RESULTS;
            EzResultsPageType pageType = isResults ? GetResultsPageType() : EzResultsPageType.EzV1;
            EzResultsPageDirection pageDirection = isResults ? GetResultsPageDirection() : EzResultsPageDirection.Vertical;
            bool isEzV2 = isResults && pageType == EzResultsPageType.EzV2;

            if (isEzV2 && !hasResultsLayout(EzResultsPageType.EzV2))
                return configureResultsContainer(EzResultsV2LayoutDefaults.CreateComponentsContainer(), pageDirection);

            var layout = Load(layoutFile);

            if (!layout.TryGetDrawableInfo(ruleset, out var drawableInfos) || drawableInfos.Length == 0)
            {
                if (isEzV2)
                    return createResultsContainer(pageDirection);

                return new Container
                {
                    RelativeSizeAxes = Axes.Both,
                };
            }

            if (isEzV2)
                return createResultsContainer(pageDirection, drawableInfos.Select(i => i.CreateInstance()));

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                ChildrenEnumerable = drawableInfos.Select(i => i.CreateInstance())
            };
        }

        private void bind(string layoutSetName) =>
            storage = gameStorage.GetStorageForDirectory(EzModifyPath.LayoutSetPath(layoutSetName));

        private static SkinLayoutInfo cloneLayout(SkinLayoutInfo layout)
        {
            string json = JsonConvert.SerializeObject(layout, json_settings);
            return SkinLayoutInfo.Deserialize(json, json_settings);
        }

        private static Container configureResultsContainer(Container container, EzResultsPageDirection pageDirection)
        {
            container.AutoSizeAxes = Axes.None;
            container.RelativeSizeAxes = pageDirection == EzResultsPageDirection.Horizontal ? Axes.Y : Axes.X;
            container.AutoSizeAxes = pageDirection == EzResultsPageDirection.Horizontal ? Axes.X : Axes.Y;
            return container;
        }

        private static Container createResultsContainer(EzResultsPageDirection pageDirection, IEnumerable<Drawable>? children = null) =>
            configureResultsContainer(new Container
            {
                ChildrenEnumerable = children ?? Enumerable.Empty<Drawable>(),
            }, pageDirection);

        private void resetResultsLayout()
        {
            EzResultsPageType pageType = GetResultsPageType();
            EzResultsPageDirection pageDirection = GetResultsPageDirection();
            DiscardPending(EzLayoutFiles.RESULTS);

            var document = readResultsDocument();
            document.PageType = EzResultsLayoutDocument.GetPageTypeName(pageType);
            document.PageDirection = pageDirection == EzResultsPageDirection.Horizontal ? "Horizontal" : "Vertical";
            document.Layouts ??= new Dictionary<string, SkinLayoutInfo>();
            document.Layouts.Remove(EzResultsLayoutDocument.GetPageTypeName(pageType));
            writeText(EzLayoutFiles.RESULTS, JsonConvert.SerializeObject(document, json_settings));
        }

        private string serializeLayout(string layoutFile, SkinLayoutInfo layout, EzResultsPageType? resultsPageType = null, EzResultsPageDirection? resultsPageDirection = null)
        {
            object serialisedLayout = layout;

            if (layoutFile == EzLayoutFiles.RESULTS)
            {
                var document = readResultsDocument();
                EzResultsPageType pageType = resultsPageType ?? GetResultsPageType();
                EzResultsPageDirection pageDirection = resultsPageDirection ?? GetResultsPageDirection();
                document.PageType = EzResultsLayoutDocument.GetPageTypeName(pageType);
                document.PageDirection = pageDirection == EzResultsPageDirection.Horizontal ? "Horizontal" : "Vertical";
                document.SetLayout(pageType, layout);
                serialisedLayout = document;
            }

            return JsonConvert.SerializeObject(serialisedLayout, json_settings);
        }

        private bool hasResultsLayout(EzResultsPageType pageType)
        {
            if (pendingResultsPageTypes.TryGetValue(EzLayoutFiles.RESULTS, out var pendingPageType) && pendingPageType == pageType && pendingLayouts.ContainsKey(EzLayoutFiles.RESULTS))
                return true;

            return readResultsDocument().Layouts?.ContainsKey(EzResultsLayoutDocument.GetPageTypeName(pageType)) == true;
        }

        private EzResultsLayoutDocument readResultsDocument()
        {
            string? json = readText(EzLayoutFiles.RESULTS);

            if (string.IsNullOrEmpty(json))
                return new EzResultsLayoutDocument();

            json = EzLegacySkinFolders.StripUtf8Bom(json);

            try
            {
                var root = JObject.Parse(json);

                if (root.Property(nameof(EzResultsLayoutDocument.PageType)) == null)
                {
                    return new EzResultsLayoutDocument
                    {
                        PageType = "EzV1",
                        Layouts = new Dictionary<string, SkinLayoutInfo>
                        {
                            [EzResultsLayoutDocument.GetPageTypeName(EzResultsPageType.EzV1)] = SkinLayoutInfo.Deserialize(json, json_settings),
                        },
                    };
                }

                var document = JsonConvert.DeserializeObject<EzResultsLayoutDocument>(json, json_settings) ?? new EzResultsLayoutDocument();
                document.Layouts ??= new Dictionary<string, SkinLayoutInfo>();

                if (document.LegacyLayout != null)
                {
                    EzResultsPageType legacyPageType = EzResultsLayoutDocument.TryParsePageType(document.PageType, out var parsedPageType)
                        ? parsedPageType
                        : EzResultsPageType.EzV1;

                    if (!document.Layouts.ContainsKey(EzResultsLayoutDocument.GetPageTypeName(legacyPageType)))
                        document.SetLayout(legacyPageType, document.LegacyLayout);

                    document.LegacyLayout = null;
                }

                return document;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to load results layout document {EzLayoutFiles.RESULTS}");
                return new EzResultsLayoutDocument { PageType = "EzV1" };
            }
        }

        private static EzResultsPageType getResultsPageType(EzResultsLayoutDocument document)
        {
            if (EzResultsLayoutDocument.TryParsePageType(document.PageType, out var pageType))
                return pageType;

            Logger.Log($"Unsupported results page type in {EzLayoutFiles.RESULTS}");
            return EzResultsPageType.EzV1;
        }

        private static EzResultsPageDirection getResultsPageDirection(EzResultsLayoutDocument document)
        {
            if (EzResultsLayoutDocument.TryParsePageDirection(document.PageDirection, out var pageDirection))
                return pageDirection;

            Logger.Log($"Unsupported results page direction in {EzLayoutFiles.RESULTS}");
            return EzResultsPageDirection.Vertical;
        }

        private string? readText(string filename)
        {
            if (!storage.Exists(filename))
                return null;

            try
            {
                using (var stream = storage.GetStream(filename))
                {
                    if (stream == null)
                        return null;

                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                        return reader.ReadToEnd();
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to read Ez layout {filename}");
                return null;
            }
        }

        private void writeText(string filename, string contents)
        {
            if (readText(filename) == contents)
                return;

            using (var stream = storage.CreateFileSafely(filename))
            using (var writer = new StreamWriter(stream, EzLegacySkinFolders.UTF8_NO_BOM))
                writer.Write(contents);
        }
    }
}
