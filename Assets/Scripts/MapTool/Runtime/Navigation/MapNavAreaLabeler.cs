using System.Collections.Generic;

namespace PWTA.MapTool
{
    /// <summary>
    /// Connected areas of a view: which open cells can reach each other (moving actors ignored). A view takes its labels
    /// from the bake when they match its profile and the objects are as baked, else from a flood fill.
    /// </summary>
    internal sealed class MapNavAreaLabeler
    {
        private readonly MapNavTerrain terrain;
        private int[] floodStack;

        public MapNavAreaLabeler(MapNavTerrain terrain) => this.terrain = terrain;

        /// <summary>
        /// Gives <paramref name="view"/> its areas when it has none: the entry of <paramref name="baked"/> for its profile when
        /// <paramref name="objectsAsBaked"/>, else a flood fill.
        /// </summary>
        public void Ensure(MapNavView view, IReadOnlyList<MapNavAreaBake> baked, bool objectsAsBaked)
        {
            if (view.areas != null)
                return;
            int cells = terrain.CellCount;
            MapNavAreaBake match = null;
            if (baked != null && objectsAsBaked)
            {
                int hash = view.profile.SettingsHash();
                foreach (var entry in baked)
                    if (entry != null && entry.profileHash == hash && entry.labels != null && entry.labels.Length == cells)
                    {
                        match = entry;
                        break;
                    }
            }
            int count;
            int[] labels;
            if (match != null)
            {
                count = match.count;
                labels = new int[cells];
                for (int i = 0; i < cells; i++)
                    labels[i] = match.labels[i];
            }
            else
                Label(view, out labels, out count);
            var sizes = new int[count + 1];
            foreach (int label in labels)
                sizes[label]++;
            sizes[0] = 0;
            view.areas = labels;
            view.areaSizes = sizes;
            view.areasBaked = match != null;
        }

        /// <summary>The view's labels packed for the asset, or null when there are too many areas to pack.</summary>
        public MapNavAreaBake Bake(MapNavView view)
        {
            Label(view, out int[] labels, out int count);
            if (count >= ushort.MaxValue)
                return null;
            var packed = new ushort[labels.Length];
            for (int i = 0; i < labels.Length; i++)
                packed[i] = (ushort)labels[i];
            return new MapNavAreaBake { profileHash = view.profile.SettingsHash(), count = count, labels = packed };
        }

        /// <summary>
        /// Flood fill of the cells open for the view's profile, moving actors ignored, over straight steps allowed by step
        /// height and slope. Straight steps are enough: a diagonal step needs both routes around its corner open.
        /// </summary>
        private void Label(MapNavView view, out int[] labels, out int count)
        {
            int width = terrain.Width, depth = terrain.Depth;
            int cells = terrain.CellCount;
            labels = new int[cells];
            count = 0;
            if (floodStack == null || floodStack.Length < cells)
                floodStack = new int[cells];
            byte[] reasons = view.reasons;
            var profile = view.profile;
            const int ignore = (int)NavigationBlock.Actor;
            for (int seed = 0; seed < cells; seed++)
            {
                if (labels[seed] != 0 || (reasons[seed] & ~ignore) != 0)
                    continue;
                int label = ++count;
                int top = 0;
                labels[seed] = label;
                floodStack[top++] = seed;
                while (top > 0)
                {
                    int cell = floodStack[--top];
                    int x = cell % width, z = cell / width;
                    if (x + 1 < width && labels[cell + 1] == 0 && terrain.ConnectsEast(cell, profile, reasons, ignore))
                    { labels[cell + 1] = label; floodStack[top++] = cell + 1; }
                    if (x > 0 && labels[cell - 1] == 0 && terrain.ConnectsWest(cell, profile, reasons, ignore))
                    { labels[cell - 1] = label; floodStack[top++] = cell - 1; }
                    if (z + 1 < depth && labels[cell + width] == 0 && terrain.ConnectsNorth(cell, profile, reasons, ignore))
                    { labels[cell + width] = label; floodStack[top++] = cell + width; }
                    if (z > 0 && labels[cell - width] == 0 && terrain.ConnectsSouth(cell, profile, reasons, ignore))
                    { labels[cell - width] = label; floodStack[top++] = cell - width; }
                }
            }
        }
    }
}
