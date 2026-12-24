using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text districtButton, districtOverview;
        RectTransform districtPanel;
        readonly Text[] districtCounts = new Text[6];
        readonly int[] districtTotals = new int[6];
        int districtVersion = -1;

        string CurrentDistricts(ZooPen pen)
        {
            if (pen == null || pen.District == ZooDistrict.None) return "";
            string summary = "";
            void Add(ZooDistrict kind, string label)
            {
                if ((pen.District & kind) != 0) summary += "  ·  " + label;
            }
            Add(ZooDistrict.Loop,Word("추가 관람","Lookout"));
            Add(ZooDistrict.Plaza,Word("광장","Plaza"));
            Add(ZooDistrict.Pond,Word("수련","Lilies"));
            Add(ZooDistrict.Garden,Word("정원","Garden"));
            Add(ZooDistrict.Access,Word("양방향","Two-way"));
            return summary;
        }

        void CreateDistrictGuide()
        {
            districtButton = Label(Word("배치 효과", "Layout"),184,56,Ink,Mint,ToggleDistrictGuide);
            Anchor(districtButton,TL,new Vector2(119,-47));
            Show(districtButton,false);
        }

        void ToggleDistrictGuide()
        {
            if (districtPanel && districtPanel.gameObject.activeSelf)
            {
                districtPanel.gameObject.SetActive(false);
                return;
            }
            if (!districtPanel)
            {
                districtPanel = Panel(safe,"Layout benefits",TL,0,0,396,423,Cream,24);
                districtPanel.pivot = TL;
                districtPanel.anchoredPosition = new Vector2(26,-86);
                districtOverview = Copy(districtPanel,"",0,183,354,34,22,Forest);
                Row(0, Word("추가 관람 지점","Extra lookout"),
                    Word("맞은편을 포함한 세 방향에 길 4칸 이상","4 path tiles on 3 sides, including opposite sides"));
                Row(1, Word("광장   첫 관람 선호도 +25%","Plaza   First stop weight +25%"),
                    Word("세 갈래 이상 교차로 두 칸 안에 사육장 3곳","3 habitats within 2 tiles of a 3-way junction"));
                Row(2, Word("매장과 쉼터   이용률 +10%p","Paired services   Chance +10%p"),
                    Word("유료 매장 바로 옆 길에 그늘 쉼터 배치","Place a rest stop on the next tile to a shop"));
                Row(3, Word("수련 개화   사진 확률 +15%p","Water lilies   Photo chance +15%p"),
                    Word("수변 사육장 두 칸 안에 수련 연못 배치","Lily pond within 2 tiles of a waterside habitat"));
                Row(4, Word("테마 정원   첫 관람 선호도 +20%","Garden   First stop weight +20%"),
                    Word("같은 조경 3개 연결 후 두 칸 안에 사육장 배치","Chain 3 matching plants within 2 tiles of a habitat"));
                Row(5, Word("양방향 관람   혼잡 완화","Two-way viewing   Split crowds"),
                    Word("사육장 양쪽에 길을 놓아 한산한 쪽부터 관람","Paths on opposite sides, start on the quieter side"));
            }
            districtPanel.localScale = Vector3.one * Mathf.Clamp((safe.rect.height - 238)/423f,.68f,1f);
            districtPanel.SetAsLastSibling();
            districtPanel.gameObject.SetActive(true);
            UpdateDistrictGuide(true);

            void Row(int id, string name, string description)
            {
                var row = Panel(districtPanel,"Benefit",Mid,0,134-id*61,372,55,Mist,14,true);
                Copy(row,name,-31,11,273,24,18,Forest);
                Copy(row,description,0,-12,336,21,15,Faded,TextAnchor.MiddleLeft,false);
                districtCounts[id] = Copy(row,"",142,11,54,24,17,Emerald,TextAnchor.MiddleRight);
            }
        }

        void UpdateDistrictGuide(bool force = false)
        {
            bool show = editing && savingEnabled && !GuidedInstall && !(selected?.IsDecoration == true && selected.Installed);
            Show(districtButton,show);
            if (!show && districtPanel) districtPanel.gameObject.SetActive(false);
            if (!show || !force && districtVersion == placement.DistrictVersion) return;
            districtVersion = placement.DistrictVersion;
            System.Array.Clear(districtTotals,0,districtTotals.Length);
            foreach (var pen in placement.OpenPens)
            {
                var flags = pen.District;
                if ((flags & ZooDistrict.Loop) != 0) districtTotals[0]++;
                if ((flags & ZooDistrict.Plaza) != 0) districtTotals[1]++;
                if ((flags & ZooDistrict.Pond) != 0) districtTotals[3]++;
                if ((flags & ZooDistrict.Garden) != 0) districtTotals[4]++;
                if ((flags & ZooDistrict.Access) != 0) districtTotals[5]++;
            }
            foreach (var k in Visits.kiosks)
                if (ZooPlacement.PairedService(Visits.kiosks,k.cell,k.kind)) districtTotals[2]++;

            int active = 0;
            for (int i = 0; i < districtTotals.Length; ++i)
            {
                int count = districtTotals[i];
                if (count > 0) active++;
                if (!districtPanel) continue;
                var label = districtCounts[i];
                label.text = count > 0 ? Word($"{count}곳",$"×{count}") : "—";
                label.transform.parent.GetComponent<ZooPlate>().color = count > 0
                    ? new Color32(211,241,213,255) : Mist;
            }
            districtButton.text = Word($"배치 효과   {active}/6",$"Layout   {active}/6");
            if (districtOverview)
                districtOverview.text = Word("적용 중인 배치 효과","Current layout benefits");
        }
    }
}
