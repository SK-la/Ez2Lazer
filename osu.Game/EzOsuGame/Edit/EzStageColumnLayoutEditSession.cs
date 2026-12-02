// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using osu.Framework.Platform;

namespace osu.Game.EzOsuGame.Edit
{
    /// <summary>
    /// Holds editable Stage layout drafts and writes user overrides under EzResources.
    /// </summary>
    internal sealed class EzStageColumnLayoutEditSession
    {
        private static readonly JsonSerializerOptions json_options = new JsonSerializerOptions { WriteIndented = true };

        private readonly EzResourceStore resources;
        private readonly Storage resourceStorage;
        private readonly Dictionary<string, StageDocument> documents = new Dictionary<string, StageDocument>(StringComparer.OrdinalIgnoreCase);

        private StageDocument? current;
        private int keyMode;
        private int columnIndex;

        public event Action? Changed;

        public bool IsDirty => documents.Values.Any(document => document.IsDirty);

        public string? LoadError => current?.LoadError;

        public EzStageColumnLayoutEditSession(EzResourceStore resources, Storage storage)
        {
            this.resources = resources;
            resourceStorage = storage.GetStorageForDirectory(EzModifyPath.RESOURCES_PATH);
        }

        public void Select(string? stageName, int selectedKeyMode, int selectedColumnIndex)
        {
            if (!isSafeStageName(stageName) || selectedKeyMode <= 0 || selectedColumnIndex < 0)
            {
                current = null;
                keyMode = 0;
                columnIndex = -1;
                Changed?.Invoke();
                return;
            }

            if (!documents.TryGetValue(stageName!, out StageDocument? document) || document.LoadError != null)
            {
                document = loadDocument(stageName!);
                documents[stageName!] = document;
            }

            current = document;
            keyMode = selectedKeyMode;
            columnIndex = selectedColumnIndex;
            Changed?.Invoke();
        }

        public bool GetVisible()
        {
            JsonNode? visible = getColumn(create: false)?["visible"];

            return visible is JsonValue value && value.TryGetValue(out bool enabled) ? enabled : true;
        }

        public string GetColumnValue(string propertyName, string fallback)
        {
            JsonNode? value = getColumn(create: false)?[propertyName];
            return value == null ? fallback : value.ToJsonString();
        }

        public void SetVisible(bool visible)
        {
            JsonObject? column = getColumn(create: true);

            if (column == null)
                return;

            column["visible"] = visible;
            Changed?.Invoke();
        }

        public void SetColumnNumber(string propertyName, string value)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                return;

            if (propertyName == "layerOrder")
            {
                if (number < int.MinValue || number > int.MaxValue || number != Math.Truncate(number))
                    return;
            }
            else if (propertyName is not ("widthRatio" or "heightRatio" or "offsetX" or "offsetY"))
                return;

            JsonObject? column = getColumn(create: true);

            if (column == null)
                return;

            column[propertyName] = propertyName == "layerOrder" ? JsonValue.Create((int)number) : JsonValue.Create(number);
            Changed?.Invoke();
        }

        public bool HasTouchArea => getColumn(create: false)?["touchArea"] is JsonObject;

        public string GetTouchAreaValue(string propertyName, string fallback)
        {
            JsonNode? value = (getColumn(create: false)?["touchArea"] as JsonObject)?[propertyName];
            return value == null ? fallback : value.ToJsonString();
        }

        public void SetTouchAreaEnabled(bool enabled)
        {
            JsonObject? column = getColumn(create: true);

            if (column == null)
                return;

            if (!enabled)
                column.Remove("touchArea");
            else if (column["touchArea"] is not JsonObject)
            {
                column["touchArea"] = new JsonObject
                {
                    ["x"] = (columnIndex + 0.5) / keyMode,
                    ["y"] = 0.75,
                    ["width"] = 1.0 / keyMode,
                    ["height"] = 0.5,
                };
            }

            Changed?.Invoke();
        }

        public void SetTouchAreaNumber(string propertyName, string value)
        {
            if (propertyName is not ("x" or "y" or "width" or "height")
                || !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                || !double.IsFinite(number))
                return;

            JsonObject? touchArea = getColumn(create: true)?["touchArea"] as JsonObject;

            if (touchArea == null)
                return;

            touchArea[propertyName] = number;
            Changed?.Invoke();
        }

        public bool Save()
        {
            StageDocument[] dirtyDocuments = documents.Values.Where(document => document.IsDirty).ToArray();

            if (dirtyDocuments.Length == 0)
                return false;

            foreach (StageDocument document in dirtyDocuments)
            {
                string path = FormattableString.Invariant($"Stage/{document.StageName}/Stage/layout.json");
                string serialized = document.Document.ToJsonString(json_options);

                using (Stream stream = resourceStorage.CreateFileSafely(path))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(serialized);

                document.SavedDocument = document.Document.ToJsonString();
            }

            Changed?.Invoke();
            return true;
        }

        public void Discard()
        {
            foreach (StageDocument document in documents.Values.Where(document => document.IsDirty))
                document.Document = (JsonObject)JsonNode.Parse(document.SavedDocument)!;

            Changed?.Invoke();
        }

        private JsonObject? getColumn(bool create)
        {
            if (current == null || current.LoadError != null)
                return null;

            if (current.Document["columns"] is not JsonObject columns)
            {
                if (!create)
                    return null;

                columns = new JsonObject();
                current.Document["columns"] = columns;
            }

            string key = keyMode.ToString(CultureInfo.InvariantCulture);

            if (columns[key] is not JsonArray keyColumns)
            {
                if (!create)
                    return null;

                keyColumns = new JsonArray();
                columns[key] = keyColumns;
            }

            if (!create && keyColumns.Count <= columnIndex)
                return null;

            while (keyColumns.Count <= columnIndex)
                keyColumns.Add((JsonNode?)null);

            if (keyColumns[columnIndex] is JsonObject column)
                return column;

            if (!create)
                return null;

            column = new JsonObject();
            keyColumns[columnIndex] = column;
            return column;
        }

        private StageDocument loadDocument(string stageName)
        {
            try
            {
                using Stream? stream = resources.GetEzResourceStream(FormattableString.Invariant($"Stage/{stageName}/Stage/layout.json"));

                if (stream == null)
                    return new StageDocument(stageName, new JsonObject(), "No Stage layout JSON was found.");

                JsonNode? node = JsonNode.Parse(stream);

                if (node is not JsonObject document || document["meter"] == null)
                    return new StageDocument(stageName, new JsonObject(), "Stage layout JSON is not supported.");

                return new StageDocument(stageName, document);
            }
            catch (Exception e) when (e is JsonException or IOException)
            {
                return new StageDocument(stageName, new JsonObject(), e.Message);
            }
        }

        private static bool isSafeStageName(string? stageName)
            => !string.IsNullOrWhiteSpace(stageName)
               && stageName != "."
               && stageName != ".."
               && !stageName.Contains('/')
               && !stageName.Contains('\\');

        private sealed class StageDocument
        {
            public readonly string StageName;
            public JsonObject Document { get; set; }
            public readonly string? LoadError;

            public string SavedDocument { get; set; }

            public bool IsDirty => LoadError == null && !string.Equals(SavedDocument, Document.ToJsonString(), StringComparison.Ordinal);

            public StageDocument(string stageName, JsonObject document, string? loadError = null)
            {
                StageName = stageName;
                Document = document;
                LoadError = loadError;
                SavedDocument = document.ToJsonString();
            }
        }
    }
}
