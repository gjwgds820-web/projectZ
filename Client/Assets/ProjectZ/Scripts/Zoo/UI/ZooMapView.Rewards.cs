using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        public static bool TestTopUps
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
                return true;
#else
                return false;
#endif
            }
        }

        public bool TestDiamonds(int amount)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
            if (amount is not (30 or 100 or 300) || Data.NeedsLand || Data.diamonds > long.MaxValue - amount) return false;
            return Trade(0, () => Data.diamonds += amount, () => Data.diamonds -= amount);
#else
            return false;
#endif
        }
    }

    public sealed partial class ZooMapView
    {
        sealed partial class Storefront
        {
            int paidUpgrade;
            static int ArtIndex(Product item) => item.Gems switch { 30 => 0, 100 => 1, 300 => 2, _ => 3 };

            void PaintSpecial(Tile tile)
            {
                var data = park.herd.Data;
                bool gemsOnly = tile.Item.Gems > 0;
                bool full = data.CaptureLimit >= ZooState.MaxCaptureLimit;
                bool ready = gemsOnly ? ZooStore.TestTopUps : data.CaptureUpgradeUnlocked;
                tile.State.text = gemsOnly ? ZooStore.TestTopUps ? T("테스트 충전","Test top-up") : T("준비 중","Coming soon") :
                    full ? T("최대 5마리","Max 5") : ready ? $"{data.CaptureUpgradePrice} G" : T($"Lv.{data.CaptureUpgradeLevel} 해금",$"Zoo Lv.{data.CaptureUpgradeLevel}");
                tile.Symbol.icon = gemsOnly ? ZooIcon.Diamond : full ? ZooIcon.Check : ready ? ZooIcon.Coin : ZooIcon.Lock;
                tile.Symbol.SetVerticesDirty();
                tile.Label.GetComponent<ZooPlate>().color = gemsOnly ? Sea : ready ? Honey : Mist;
            }

            void SpecialDetail(Product item)
            {
                var data = park.herd.Data;
                bool topUp = item.Gems > 0;
                bool final = data.CaptureLimit >= ZooState.MaxCaptureLimit;
                int price = purchased ? paidUpgrade : data.CaptureUpgradePrice;
                bool level = data.CaptureUpgradeUnlocked;
                bool ready = purchased || (topUp ? ZooStore.TestTopUps : level && balance >= price);
                category.text = topUp ? T("유료재화   /   다이아","Premium   /   Diamonds") : T("사냥터   /   확장","Hunting   /   Upgrades");
                warning.color = Faded;
                total.color = Forest;
                if (topUp)
                {
                    info.text = purchased ? T("테스트 충전 완료","Test top-up complete") :
                        ZooStore.TestTopUps ? T("개발용 다이아 충전", "Developer top-up") : T("다이아 상점 준비 중","Diamond shop coming soon");
                    effect.text = ZooStore.TestTopUps ? T("실제 결제 없이 테스트용 다이아를 받아요","Development only. No payment is taken.") :
                        T("아직 구매할 수 없어요","Purchases are currently unavailable.");
                    cost.text = $"+{item.Gems:N0}";
                    total.text = T($"보유 다이아  {data.diamonds:N0}",$"Diamonds   {data.diamonds:N0}");
                    warning.text = ZooStore.TestTopUps ? T("에디터와 개발 빌드 전용","Editor and development builds only") : "";
                }
                else
                {
                    int limit = data.CaptureLimit;
                    info.text = purchased ? T($"포획 한도가 {limit}마리로 늘었어요",$"Capture limit increased to {limit}") :
                        final ? T($"최대 {limit}마리까지 포획할 수 있어요",$"Limit reached   ·   {limit} animals") :
                        T($"한 번의 사냥에  {limit}마리   →   {limit+1}마리",$"Per hunt   {limit}   →   {limit+1} animals");
                    effect.text = T("계속 유지되는 업그레이드   ·   최대 5마리","Permanent upgrade   ·   Up to 5 animals");
                    cost.text = !purchased && final ? T("최대 단계","Max") : $"{price} G";
                    total.text = !purchased && !final && balance >= price ? T($"구매 후  {balance-price:N0} G",$"After purchase  {balance-price:N0} G") :
                        T($"보유 골드  {balance:N0} G",$"Balance  {balance:N0} G");
                    warning.text = purchased ? T("다음 사냥부터 적용돼요","Applies to your next hunt") :
                        final ? T("모든 자리를 열었어요","All slots unlocked") :
                        !level ? T($"동물원 Lv.{data.CaptureUpgradeLevel}에서 해금   ·   현재 Lv.{data.zooLevel}",$"Unlocks at zoo Lv.{data.CaptureUpgradeLevel}   ·   Current Lv.{data.zooLevel}") :
                        !ready ? T($"{price-balance} G 부족해요",$"Need {price-balance} G more") : T("골드로 한 자리를 늘려요","Add one slot with gold");
                }
                Change(secondary,T("닫기","Close"),ZooIcon.Cross,Mist,Forest);
                string label = purchased ? T("확인","OK") : topUp ? ready ? T("테스트 충전","Test top-up") : T("준비 중","Coming soon") :
                    final ? T("최대 단계","Max") : !level ? T($"Lv.{data.CaptureUpgradeLevel} 필요",$"Requires Lv.{data.CaptureUpgradeLevel}") :
                    !ready ? T("골드 부족","Not enough gold") : T("업그레이드","Upgrade");
                Change(confirm,label,purchased ? ZooIcon.Check : !ready ? ZooIcon.Lock : topUp ? ZooIcon.Diamond : ZooIcon.Upgrade,
                    ready ? Emerald : Mist, ready ? Color.white : Faded, ready);
            }

            void BuySpecial()
            {
                if (purchased) { Back(); return; }
                var data = park.herd.Data;
                paidUpgrade = data.CaptureUpgradePrice;
                if (selected.Gems > 0 ? !ZooStore.TestTopUps : !data.CaptureUpgradeUnlocked || data.Gold < paidUpgrade)
                { RefreshDetail(); return; }
                if (selected.Gems > 0 ? park.herd.Store.TestDiamonds(selected.Gems) : park.herd.Store.UpgradeCaptureLimit())
                {
                    Purchased();
                    RefreshBalance();
                    return;
                }
                warning.text = park.SaveError;
                warning.color = Danger;
            }
        }
    }
}
