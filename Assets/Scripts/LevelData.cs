using System.Collections.Generic;

namespace JellyBusters
{
    /// <summary>One shooter in the queue. group >= 0 links it to other jellies that always move together.</summary>
    public class JellySpec
    {
        public int color;
        public int ammo;
        public int group = -1;
        public bool hidden;

        public JellySpec Clone()
        {
            return new JellySpec { color = color, ammo = ammo, group = group, hidden = hidden };
        }
    }

    public class LevelData
    {
        public int id;
        public int w, h;
        /// <summary>Palette index per cell, -1 = empty. Index = y * w + x, y = 0 is the bottom row.</summary>
        public int[] cells;
        public List<JellySpec>[] columns;
        public int holderSlots = 5;
        public string title;
    }
}
