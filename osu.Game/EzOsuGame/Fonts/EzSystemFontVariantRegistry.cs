// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Text;
using osu.Game.Graphics;

namespace osu.Game.EzOsuGame.Fonts
{
    public static class EzSystemFontVariantRegistry
    {
        private static readonly FontWeight[] standard_weights =
        {
            FontWeight.Light,
            FontWeight.Regular,
            FontWeight.Medium,
            FontWeight.SemiBold,
            FontWeight.Bold,
            FontWeight.Black,
        };

        private static readonly Dictionary<string, EzSystemFontFaceStore> face_stores = new Dictionary<string, EzSystemFontFaceStore>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> registered_aliases = new HashSet<string>(StringComparer.Ordinal);

        internal static void PrepareForNewGameInstance()
        {
            registered_aliases.Clear();
            face_stores.Clear();
        }

        public static string GetLookupId(string rootLookupId, FontWeight weight, bool italic)
            => $"{rootLookupId}-{weight}{(italic ? "Italic" : string.Empty)}";

        /// <summary>
        /// Registers every weight/italic alias for a single font file at <paramref name="path"/>.
        /// Used for bundled resources (after materialize) and for settings when the family resolves to one VF or one file.
        /// </summary>
        public static void RegisterFromPath(OsuGameBase game, string path, int faceIndex, string rootLookupId)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            string? familyName = OutlineFont.TryGetFamilyName(path, faceIndex);
            string family = string.IsNullOrWhiteSpace(familyName) ? Path.GetFileNameWithoutExtension(path) : familyName;
            var entry = new EzSystemFontEntry(family, family, path, faceIndex);
            var info = EzSystemFontFaceInfoReader.Read(path, faceIndex);
            var regularFace = new EzSystemFontStyleFace(entry, info);

            registerFromRegularFace(game, regularFace, rootLookupId);
        }

        public static void Register(OsuGameBase game, string? family, string rootLookupId)
        {
            var selected = EzSystemFontCatalog.TryResolveFamily(family);

            if (selected == null)
                return;

            var faces = EzSystemFontCatalog.GetStyleFaces(family);
            EzSystemFontStyleFace? regular = EzSystemFontCatalog.FindStyleFace(family, 400, italic: false);
            EzSystemFontStyleFace regularFace = regular ?? faces.FirstOrDefault(face => face.Entry.Path == selected.Value.Path && face.Entry.FaceIndex == selected.Value.FaceIndex);

            if (string.IsNullOrEmpty(regularFace.Entry.Path))
                regularFace = new EzSystemFontStyleFace(selected.Value, EzSystemFontFaceInfoReader.Read(selected.Value.Path, selected.Value.FaceIndex));

            int distinctPaths = faces.Select(face => face.Entry.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();

            if (regularFace.Info.IsVariable || distinctPaths <= 1)
            {
                RegisterFromPath(game, regularFace.Entry.Path, regularFace.Entry.FaceIndex, rootLookupId);
                return;
            }

            foreach (FontWeight weight in standard_weights)
            {
                registerCatalogVariant(game, family!, rootLookupId, regularFace, weight, italic: false);
                registerCatalogVariant(game, family!, rootLookupId, regularFace, weight, italic: true);
            }
        }

        private static void registerFromRegularFace(OsuGameBase game, EzSystemFontStyleFace regularFace, string rootLookupId)
        {
            foreach (FontWeight weight in standard_weights)
            {
                registerFace(game, regularFace, GetLookupId(rootLookupId, weight, italic: false), (int)weight, italic: false);
                registerFace(game, regularFace, GetLookupId(rootLookupId, weight, italic: true), (int)weight, italic: regularFace.Info.SupportsItalic);
            }
        }

        private static void registerCatalogVariant(OsuGameBase game, string family, string rootLookupId, EzSystemFontStyleFace regularFace, FontWeight weight, bool italic)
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

            FontVariation? variation = face.Info.IsVariable ? face.Info.CreateVariation(weight, italic) : null;
            getFaceStore(game, face.Entry.Path, face.Entry.FaceIndex).AddInstance(variation, lookupId);
        }

        private static EzSystemFontFaceStore getFaceStore(OsuGameBase game, string path, int faceIndex)
        {
            string key = $"{path}\0{faceIndex}";

            if (face_stores.TryGetValue(key, out var store))
                return store;

            store = new EzSystemFontFaceStore(game.FontRenderer, path, faceIndex);
            game.Fonts.AddStore(store);
            face_stores.Add(key, store);
            return store;
        }
    }

    internal sealed class EzSystemFontFaceStore : FontStore
    {
        private readonly OutlineFont font;

        public EzSystemFontFaceStore(IRenderer renderer, string path, int faceIndex)
            : base(renderer, null, 100, TextureFilteringMode.Linear)
        {
            font = new OutlineFont(
                new ResourceStore<byte[]>(new FileResourceStore(path)),
                Path.GetFileNameWithoutExtension(path),
                faceIndex)
            {
                Resolution = 100
            };
        }

        public void AddInstance(FontVariation? variation, string name)
        {
            addInstance(variation, name);
        }

        public Task AddInstanceAsync(FontVariation? variation, string name)
            => addInstance(variation, name).LoadFontAsync();

        private OutlineGlyphStore addInstance(FontVariation? variation, string name)
        {
            var glyphStore = new OutlineGlyphStore(font, variation, name);
            AddTextureSource(glyphStore);
            return glyphStore;
        }

        protected override void Dispose(bool disposing)
        {
            try
            {
                base.Dispose(disposing);
            }
            finally
            {
                if (disposing)
                    font.Dispose();
            }
        }
    }
}
