namespace JellyBusters
{
    /// <summary>
    /// Tuning numbers taken from the original game's data (PixelFightConfiguration.asset, prefab scenarios, animation clips).
    /// Keep every gameplay/feel constant that has an original value here, so it is not scattered and guessed.
    /// </summary>
    public static class GameConfig
    {
        // PixelFightConfiguration
        public const float BeltLoopSeconds = 5.1f;          // _treadmillLoopDuration
        public const float BeltFastLoopSeconds = 2f;        // _treadmillFastAnimationLoopDuration
        public const int BeltTrays = 5;                     // _treadmillTrayCountBase
        public const int HolderCapacity = 5;
        public const int QueueColumnsBase = 3;
        public const float BulletTravelTime = 0.5f;         // _bulletTravelTime (upper bound)
        public const float BulletSpeed = 18f;               // PixelFightBulletsView _bulletFlySpeed; matches the real game (~1.8 u in 0.09 s)
        public const float EntryGap = 1.25f;                // world units between jellies that enter the belt back to back (measured on the real belt)

        // JellyBusters_Voxel_Prefab
        public const float CellDestroyDuration = 0.25f;     // _destroyAnimationDuration

        // Sound volumes used by the original's scenarios
        public const float VolShoot = 0.15f, VolVoice = 0.3f, VolVoiceSpecial = 0.09f, VolWiggle = 0.1f, VolIceHidden = 0.12f,
                           VolClaw = 0.4f, VolBooster = 0.15f, VolFireball = 0.075f;
        public const float MusicVolume = 0.25f;
    }
}
