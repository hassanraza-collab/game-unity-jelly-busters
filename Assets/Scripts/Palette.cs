using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// The 28 picture colours of the original game (PixelFightGroupsColorConfiguration.asset, ReferenceColor values).
    /// Index order = original id order. Jelly sprites Jelly_&lt;index&gt;.png are baked from these colours.
    /// </summary>
    public static class Palette
    {
        public static readonly string[] Names =
        {
            "01_red",
            "02_red",
            "03_orange",
            "04_yellow",
            "06_yellow",
            "07_pink",
            "08_pink",
            "10_purple",
            "11_purple",
            "12_purple",
            "13_purple",
            "14_blue",
            "15_blue",
            "16_blue",
            "18_cyan",
            "19_cyan",
            "20_green",
            "21_green",
            "22_green",
            "23_creme",
            "24_brown",
            "25_brown",
            "26_grey",
            "27_grey",
            "28_white",
            "30_skin",
            "31_black",
            "32_green"
        };

        public static readonly Color[] Colors =
        {
            new Color(0.9647f, 0.0000f, 0.0000f),
            new Color(0.5882f, 0.0510f, 0.0627f),
            new Color(0.9882f, 0.6196f, 0.1137f),
            new Color(0.9608f, 0.8510f, 0.1059f),
            new Color(0.9843f, 0.9686f, 0.6588f),
            new Color(0.8118f, 0.3765f, 0.5059f),
            new Color(0.9176f, 0.1137f, 0.4863f),
            new Color(0.9176f, 0.3961f, 0.8510f),
            new Color(0.9765f, 0.6902f, 0.9451f),
            new Color(0.3294f, 0.1294f, 0.7529f),
            new Color(0.7686f, 0.1294f, 0.9686f),
            new Color(0.6196f, 0.7569f, 0.9804f),
            new Color(0.0000f, 0.3333f, 0.8824f),
            new Color(0.0000f, 0.6353f, 0.8745f),
            new Color(0.0471f, 0.5922f, 0.5961f),
            new Color(0.1176f, 0.8706f, 0.8980f),
            new Color(0.0000f, 0.5961f, 0.0275f),
            new Color(0.0627f, 0.7647f, 0.4157f),
            new Color(0.2275f, 0.9608f, 0.2235f),
            new Color(0.9647f, 0.7490f, 0.5294f),
            new Color(0.4275f, 0.2667f, 0.2902f),
            new Color(0.5608f, 0.2667f, 0.1922f),
            new Color(0.3843f, 0.3882f, 0.5020f),
            new Color(0.6510f, 0.7529f, 0.8471f),
            new Color(0.9500f, 0.9500f, 0.9500f),
            new Color(0.9569f, 0.5961f, 0.5882f),
            new Color(0.0800f, 0.0800f, 0.0800f),
            new Color(0.0588f, 0.3647f, 0.1098f)
        };

        public static int Count { get { return Colors.Length; } }

        public static int IndexOf(string id)
        {
            for (int i = 0; i < Names.Length; i++) if (Names[i] == id) return i;
            return 0;
        }

        public static int White { get { return IndexOf("28_white"); } }
    }
}
