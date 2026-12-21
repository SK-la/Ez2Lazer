// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;

namespace osu.Game.Overlays.SkinEditor
{
    /// <summary>
    /// A skin-editor target whose layout is split across two or more pages.
    /// </summary>
    public interface ISkinEditorPaginatedTarget
    {
        /// <summary>
        /// Number of pages currently available for editing.
        /// </summary>
        int SkinEditorPageCount { get; }

        /// <summary>
        /// Zero-based index of the page currently shown.
        /// </summary>
        IBindable<int> SkinEditorCurrentPage { get; }

        /// <summary>
        /// Shows <paramref name="page"/> so its components can be edited.
        /// </summary>
        void GoToSkinEditorPage(int page);
    }
}
