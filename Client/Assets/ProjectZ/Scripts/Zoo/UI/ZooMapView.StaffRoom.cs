using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform teamShade, teamPanel;
        Text teamOnDuty, teamGold, teamEffects, teamManage, teamFurnitureAction, teamPreview, teamSlots;
        readonly RawImage[] roomLayers = new RawImage[4];
        readonly ZooPlate[] furnitureRows = new ZooPlate[4];
        readonly Text[] furnitureState = new Text[4];
        StaffFurniture selectedFurniture;
        bool previewFurniture = true;

        string FurnitureTitle(StaffFurniture item) => item switch
        {
            StaffFurniture.Bed => Word("휴식 침대 2개", "Twin beds"),
            StaffFurniture.Desk => Word("3인 업무석", "Three desks"),
            StaffFurniture.Sofa => Word("공용 라운지", "Lounge"),
            _ => Word("실내 정원", "Indoor garden")
        };

        string FurnitureBonus(StaffFurniture item)
        {
            int rest = ZooState.RestBonus(item), care = ZooState.CareBonus(item);
            return rest > 0 ? Word($"휴식 시간 {rest}분 단축", $"Rest time −{rest} min") :
                Word($"돌봄 간격 {care}분 단축", $"Care interval −{care} min");
        }

        void LayoutTeam()
        {
            if (!teamPanel) return;
            var area = safe.rect;
            var size = teamPanel.sizeDelta;
            teamPanel.localScale = Vector3.one * Mathf.Clamp(
                Mathf.Min((area.width - 34) / size.x, (area.height - 38) / size.y), .25f, 1.12f);
        }

        void CreateTeam()
        {
            teamShade = At(safe, "Staff overview", Mid, 0, 0, 0, 0);
            teamShade.anchorMin = BL;
            teamShade.anchorMax = TR;
            teamShade.offsetMin = teamShade.offsetMax = Vector2.zero;
            teamShade.gameObject.AddComponent<Image>().color = new Color32(8,35,33,176);
            Action(teamShade, CloseJournal);
            teamPanel = Panel(teamShade, "Staff", Mid, 0, 0, 1250, 712, Cream, 36);
            teamPanel.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            Glyph(teamPanel, ZooIcon.Keeper, -570, 307, 46, Forest);
            Copy(teamPanel, Word("직원","Staff"), -495, 306, 80, 51, 34, Ink);
            teamOnDuty = Copy(teamPanel, "", -216, 305, 450, 42, 23, Forest);
            var walletBar = Panel(teamPanel, "Balance", Mid, 409, 305, 225, 55, Forest, 26, true);
            Glyph(walletBar, ZooIcon.Coin, -79, 1, 36, Color.white);
            teamGold = Copy(walletBar, "", 21, 1, 158, 46, 24, Cream, TextAnchor.MiddleCenter);
            var close = Panel(teamPanel, "Close staff", Mid, 566, 306, 54, 54, Mist, 27);
            Glyph(close, ZooIcon.Cross, 0, 0, 27, Forest);
            Action(close, CloseJournal);

            // Local Office_2 models are baked into matching isometric layers.
            // Cropped transparent furniture shares the 1408 x 928 room coordinates.
            var room = Panel(teamPanel, "Staff room", Mid, -215, 8, 762, 500,
                new Color32(223,241,220,255), 28, true);
            var scene = At(room, "Room interior", Mid, 0, 0, 1408, 928);
            scene.localScale = Vector3.one * .53f;
            var floor = scene.gameObject.AddComponent<RawImage>();
            floor.texture = Resources.Load<Texture2D>("StaffRoom/Room");
            floor.raycastTarget = false;
            var tag = Panel(room, "Preview label", Mid, -282, 205, 168, 49, Forest, 24, true);
            teamPreview = Copy(tag, "", 0, 1, 151, 40, 18, Cream, TextAnchor.MiddleCenter);
            Copy(teamPanel, Word("꾸미기", "Furnishings"), 316, 232, 220, 48, 28, Ink);
            teamSlots = Copy(teamPanel, "", 504, 231, 163, 42, 19, Forest, TextAnchor.MiddleRight);
            void Slot(StaffFurniture item, int x, int y, int w, int h)
            {
                int i = (int)item;
                var texture = Resources.Load<Texture2D>("StaffRoom/" + item);
                var layer = At(scene, item.ToString(), Mid, x, y, w, h).gameObject.AddComponent<RawImage>();
                layer.texture = texture;
                layer.raycastTarget = false;
                roomLayers[i] = layer;

                var row = Panel(teamPanel, "Furnish " + item, Mid, 395, 150 - 102 * i, 400, 91, Pale, 23);
                furnitureRows[i] = row.GetComponent<ZooPlate>();
                float scale = Mathf.Min(76f / w, 68f / h);
                var icon = At(row, "Preview", Mid, -150, 1, w * scale, h * scale).gameObject.AddComponent<RawImage>();
                icon.texture = texture;
                icon.raycastTarget = false;
                Copy(row, FurnitureTitle(item), -17, 16, 178, 33, 22, Ink);
                Copy(row, FurnitureBonus(item), -8, -15, 196, 30, 18, Forest, TextAnchor.MiddleLeft, false);
                furnitureState[i] = Copy(row, "", 134, 0, 97, 52, 19, Forest, TextAnchor.MiddleCenter);
                Action(row, () => { selectedFurniture = item; previewFurniture = true; RefreshTeam(); });
            }
            Slot(StaffFurniture.Bed, -184, 140, 416, 304);
            Slot(StaffFurniture.Desk, 374, -28, 516, 320);
            Slot(StaffFurniture.Sofa, -400, -50, 344, 324);
            Slot(StaffFurniture.Plants, 242, -224, 388, 352);
            teamManage = ButtonAt(teamPanel, "Manage keepers", Word("사육사 관리", "Keepers"), ZooIcon.Keeper,
                -458, -292, 276, 72, Forest, Color.white, () => Visit(Page.Staff), 23);
            teamEffects = Copy(teamPanel, "", -76, -292, 401, 72, 21, Forest);
            teamFurnitureAction = ButtonAt(teamPanel, "Furnish", "", ZooIcon.Coin,
                395, -292, 400, 72, Emerald, Color.white, ToggleFurniture, 23);
            LayoutTeam();
        }

        void RefreshTeam()
        {
            if (page != Page.Team)
            {
                if (teamShade && teamShade.gameObject.activeSelf) teamShade.gameObject.SetActive(false);
                return;
            }
            if (!teamShade) CreateTeam();
            teamShade.gameObject.SetActive(true);
            var data = herd.Data;
            int working = 0, resting = 0, placed = 0;
            long now = herd.Store.Now;
            foreach (var keeper in data.keepers)
                if (keeper.OnDuty(now, data.RestSeconds)) working++; else resting++;
            teamOnDuty.text = Word($"근무 중 {working}명    ·    휴식 중 {resting}명",
                $"{working} on duty    ·    {resting} resting");
            teamGold.text = $"{data.Gold:N0} G";
            for (int i = 0; i < roomLayers.Length; i++)
            {
                var item = (StaffFurniture)i;
                bool on = data.Furnished(item), selected = selectedFurniture == item;
                if (on) placed++;
                roomLayers[i].gameObject.SetActive(on || selected && previewFurniture);
                roomLayers[i].color = on ? Color.white : new Color(1,1,1,.62f);
                furnitureRows[i].color = selected ? new Color32(255,224,149,255) : on ? Mist : Pale;
                furnitureState[i].text = on ? Word("배치 중", "Placed") :
                    data.OwnsFurniture(item) ? Word("보관 중", "Stored") : $"{ZooState.FurnitureCost(item)} G";
                furnitureState[i].color = on ? Emerald : Forest;
            }
            teamSlots.text = Word($"배치  {placed} / 4", $"{placed} / 4 placed");
            long hours = data.RestSeconds / 3600, minutes = data.RestSeconds % 3600 / 60;
            teamEffects.text = (minutes == 0 ? Word($"휴식 시간  {hours}시간", $"Rest time  {hours} h") :
                Word($"휴식 시간  {hours}시간 {minutes}분", $"Rest time  {hours} h {minutes} min")) +
                "\n" + (data.CareMinutesSaved == 0 ? Word("기본 돌봄 간격", "Standard care interval") :
                    Word($"돌봄 간격  {data.CareMinutesSaved}분 단축", $"Care interval −{data.CareMinutesSaved} min"));
            bool active = data.Furnished(selectedFurniture), owned = data.OwnsFurniture(selectedFurniture);
            teamPreview.text = active ? Word("배치 완료","Placed") : previewFurniture ? Word("미리보기","Preview") : Word("보관 완료", "Stored");
            int price = ZooState.FurnitureCost(selectedFurniture);
            bool enough = owned || data.Gold >= price;
            string action = active ? Word("보관하기", "Put away") : owned ? Word("다시 배치", "Place") :
                enough ? Word($"{price} G로 구매 후 배치",$"Buy and place for {price} G") :
                Word($"{price-data.Gold:N0} G 부족",$"Need {price-data.Gold:N0} G");
            Change(teamFurnitureAction, action, active ? ZooIcon.Storage : owned ? ZooIcon.Check : ZooIcon.Coin,
                !enough ? Mist : active ? Honey : Emerald, enough && !active ? Color.white : Ink, enough);
        }

        void ToggleFurniture()
        {
            if (page != Page.Team) return;
            bool active = herd.Data.Furnished(selectedFurniture);
            if (!herd.Store.SetFurniture(selectedFurniture, !active))
            {
                teamPreview.text = Word("저장 실패", "Save failed");
                return;
            }
            previewFurniture = false;
            RefreshTeam();
        }
    }
}
