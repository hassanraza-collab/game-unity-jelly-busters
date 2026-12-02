using UnityEngine;

namespace JellyBusters
{
    public static class Palette
    {
        public static readonly string[] Names =
        {
            "red", "orange", "yellow", "green", "cyan", "blue", "navy",
            "purple", "pink", "white", "black", "brown", "beige", "grey"
        };

        public static readonly Color[] Colors =
        {
            new Color(0.93f, 0.15f, 0.17f), new Color(0.99f, 0.62f, 0.11f), new Color(0.97f, 0.85f, 0.12f),
            new Color(0.22f, 0.78f, 0.24f), new Color(0.10f, 0.80f, 0.86f), new Color(0.15f, 0.36f, 0.92f),
            new Color(0.10f, 0.13f, 0.45f), new Color(0.55f, 0.22f, 0.85f), new Color(0.96f, 0.52f, 0.76f),
            new Color(0.96f, 0.96f, 0.96f), new Color(0.10f, 0.10f, 0.12f), new Color(0.52f, 0.31f, 0.16f),
            new Color(0.96f, 0.80f, 0.60f), new Color(0.56f, 0.60f, 0.65f)
        };

        public static int Count { get { return Colors.Length; } }
    }
}
