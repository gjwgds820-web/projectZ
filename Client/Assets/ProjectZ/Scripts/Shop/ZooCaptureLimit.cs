namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        public const int BaseCaptureLimit = 2;
        public const int MaxCaptureLimit = 5;
        public int CaptureLimit => hunting.CaptureLimit;
        public int CaptureUpgradeLevel => CaptureLimit < MaxCaptureLimit ? CaptureLimit : 0;
        public int CaptureUpgradePrice => CaptureLimit switch { 2 => 30, 3 => 60, 4 => 100, _ => 0 };
        public bool CaptureUpgradeUnlocked => CaptureUpgradeLevel > 0 && Management(settledAt).Level >= CaptureUpgradeLevel;
    }

    public sealed partial class ZooStore
    {
        public bool UpgradeCaptureLimit()
        {
            if (!Data.CaptureUpgradeUnlocked || Data.CaptureUpgradePrice <= 0) return false;
            var bag = Data.hunting;
            return Trade(-Data.CaptureUpgradePrice, () => bag.captureUpgrades++, () => bag.captureUpgrades--);
        }
    }
}
