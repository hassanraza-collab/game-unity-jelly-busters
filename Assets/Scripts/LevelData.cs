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
        /// <summary>> 0 means this queue slot is an ice block that melts after this many jellies leave the queue.</summary>
        public int ice;
        /// <summary>With ice > 0: the block is a crate instead (original BlockerType.Crate). It breaks after "ice" jellies of
        /// crateColor (any colour when -1) are cleared, then frees the jelly inside (color / ammo / group).</summary>
        public bool crate;
        public int crateColor = -1;
        /// <summary>> 0 means this queue slot is a cone that locks the column until that many picture cells have been destroyed.</summary>
        public int cone;
        /// <summary>>= 0: this queue slot is the lawnmower of hedge (wall) index "mower". It can't be tapped; at the head of its
        /// column it drives off and trims its hedge away (original RemovableWallKey).</summary>
        public int mower = -1;
        /// <summary>Position in the generated solution sequence (used by the solver as a tie-break).</summary>
        public int order = 1000000;

        public JellySpec Clone()
        {
            return new JellySpec { color = color, ammo = ammo, group = group, hidden = hidden, ice = ice, crate = crate, crateColor = crateColor, cone = cone, mower = mower, order = order };
        }
    }

    /// <summary>A brick wall overlay on the picture: rectangle (x, y = bottom-left cell) with hit points.</summary>
    public class WallSpec
    {
        public int x, y, w, h, hp;
        /// <summary>A hedge (original RemovableWall): stops shots like a wall but never counts down; its lawnmower removes it.</summary>
        public bool hedge;
    }

    /// <summary>A pencil (original Gate blocker): a straight line of len cells from the base (x, y) towards (dx, dy), with a
    /// colour. "Hit the Pencil with a matching color to shorten it!": each matching hit takes the tip cell off; other colours
    /// are stopped by it. The cells under it open up as it shortens.</summary>
    public class PencilSpec
    {
        public int x, y, dx, dy, len, color;
        /// <summary>Colour hydrant (original ColorChanging): seg[i] is the colour of hose cell i from the hydrant; the cell at the
        /// tip sets the colour that winds it up ("Hit it with a matching Jelly to wind up the hose and clear the path!").</summary>
        public int[] seg;
        public bool hydrant;
    }

    /// <summary>A cube block (original MergedPixel): a w x h group of same-coloured cubes drawn as one big cube. "More hits
    /// needed to bust it!": every matching hit on any of its cells costs 1 of its w * h hits; at 0 all its cubes go at once.</summary>
    public class BlockSpec
    {
        public int x, y, w, h;
    }

    public class LevelData
    {
        public List<BlockSpec> blocks = new List<BlockSpec>();
        public List<WallSpec> walls = new List<WallSpec>();
        public List<PencilSpec> pencils = new List<PencilSpec>();
        /// <summary>Mystery cubes (original HiddenPixel): cell indexes whose colour is hidden until revealed.</summary>
        public List<int> mystery = new List<int>();
        public int id;
        public int w, h;
        /// <summary>Palette index per cell, -1 = empty. Index = y * w + x, y = 0 is the bottom row.</summary>
        public int[] cells;
        public List<JellySpec>[] columns;
        public int holderSlots = 5;
        public string title;
    }
}
