// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.IO.Stores;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    public static class EzSystemFontVariantRegistry
    {
        private static readonly Dictionary<string, OutlineFontStore> variable_font_stores = new Dictionary<string, OutlineFontStore>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> registered_aliases = new HashSet<string>(StringComparer.Ordinal);

        public static string GetLookupId(string rootLookupId, FontWeight weight, bool italic)
        {
            if (weight == FontWeight.Regular && !italic)
                return rootLookupId;

            return $"{rootLookupId}-{weight}{(italic ? "Italic" : string.Empty)}";
        }

        public static EzSystemFontStyleSupport Register(OsuGameBase game, string? family, string rootLookupId)
        {
            var selected = EzSystemFontCatalog.TryResolveFamily(family);

            if (selected == null)
                return default;

            var faces = EzSystemFontCatalog.GetStyleFaces(family);
            EzSystemFontStyleFace? regular = EzSystemFontCatalog.FindStyleFace(family, 400, italic: false);
            EzSystemFontStyleFace regularFace = regular ?? faces.FirstOrDefault(face => face.Entry.Path == selected.Value.Path && face.Entry.FaceIndex == selected.Value.FaceIndex);

            if (regularFace.Entry.Path == null)
                regularFace = new EzSystemFontStyleFace(selected.Value, EzSystemFontFaceInfoReader.Read(selected.Value.Path, selected.Value.FaceIndex));

            registerFace(game, regularFace, rootLookupId, 400, italic: false);

            foreach (var weight in new[] { FontWeight.Light, FontWeight.Regular, FontWeight.Medium, FontWeight.SemiBold, FontWeight.Bold, FontWeight.Black })
            {
                registerVariant(game, family!, rootLookupId, regularFace, weight, italic: false);
                registerVariant(game, family!, rootLookupId, regularFace, weight, italic: true);
            }

            return EzSystemFontCatalog.GetStyleSupport(family);
        }

        private static void registerVariant(OsuGameBase game, string family, string rootLookupId, EzSystemFontStyleFace regularFace, FontWeight weight, bool italic)
        {
            EzSystemFontStyleFace face = EzSystemFontCatalog.FindStyleFace(family, (int)weight, italic)
                                         ?? EzSystemFontCatalog.FindStyleFace(family, (int)weight, italic: false)
                                         ?? regularFace;

            string lookupId = GetLookupId(rootLookupId, weight, italic);
            registerFace(game, face, lookupId, (int)weight, italic && face.Info.SupportsItalic);
        }

        private static void registerFace(OsuGameBase game, EzSystemFontStyleFace face, string lookupId, double weight, bool italic)
        {
            string aliasKey = $"{face.Entry.Path}\0{face.Entry.FaceIndex}\0{lookupId}";

            if (!registered_aliases.Add(aliasKey))
                return;

            if (face.Info.IsVariable)
            {
                var store = getVariableStore(game, face.Entry.Path);
                store.AddInstance(face.Info.CreateVariation(weight, italic), lookupId);
            }
            else
                game.AddOutlineFontFromFile(face.Entry.Path, lookupId, face.Entry.FaceIndex);
        }

        private static OutlineFontStore getVariableStore(OsuGameBase game, string path)
        {
            if (variable_font_stores.TryGetValue(path, out var store))
                return store;

            store = game.AddVariableFont(new ResourceStore<byte[]>(new FileResourceStore(path)), Path.GetFileNameWithoutExtension(path));
            variable_font_stores.Add(path, store);
            return store;
        }
    }
}
