using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform fieldGuide, guideSheet, speciesDetail;
        bool ClosedForAnimals => herd.Data.parkOpened && !herd.Data.animals.Exists(a => a.Exhibited);
        bool GuidebookOpen => fieldGuide && fieldGuide.gameObject.activeSelf;

        // Display order is independent from encounter IDs and the texture atlas.
        // The two tutorial species lead the guide; every other entry keeps its atlas order.
        int[] SpeciesOrder() => HuntingSpeciesTable.Load().Profiles.Values.Select(p => ZooSpecies.CollectionId(p.SpeciesId))
            .Distinct().OrderBy(id => herd.Catalog.Key(id) switch
            {
                "Rabbit" => -2, "Zebra" => -1, var key => ZooPortraits.Number(key)
            }).ToArray();

        // Null corresponds to the whole collection. Numbering never changes when filtering.
        sealed class GuideCard
        {
            public int id;
            public RectTransform box;
            public Text owned;
        }
        GuideCard[] guideCards;
        readonly Text[] gradeTabs = new Text[ZooFieldGuide.GradeCount + 1];
        ScrollRect guideScroll;
        ZooFieldGuide guideRecords;
        ZooRarity? guideGrade;
        Text guideCount, emptyGuide;
        string Unidentified => Word("[미확인]", "[Unknown]");

        void OpenRecords()
        {
            if (GuidebookOpen || Shopping || editing || parkGuide || FirstReturnOpen || OperationsOpen ||
                GuidingCare || GuidingOpening || herd.Data.FirstHunt) return;
            HideParkMenu();
            tracking = false;
            var ids = SpeciesOrder();
            guideRecords = new ZooFieldGuide(herd.Data);
            fieldGuide = Panel(canvas.transform, "Animal guide", Mid, 0, 0, 0, 0, new Color32(15,56,49,255), 0, true);
            fieldGuide.anchorMin = BL;
            fieldGuide.anchorMax = TR;
            fieldGuide.GetComponent<ZooPlate>().raycastTarget = true;
            var safeSheet = At(fieldGuide, "Guide safe area", Mid, 0, 0, 0, 0);
            var sheet = guideSheet = At(safeSheet, "Species catalogue", Mid, 0, 0, 1320, 692);
            FitGuidebook();
            Glyph(sheet, ZooIcon.Paw, -614, 296, 52, Honey);
            Copy(sheet, Word("동물 도감","Animal guide"), -404,298,335,58,36,Cream);
            guideCount = Copy(sheet, "", 265,296,400,48,23,Cream,TextAnchor.MiddleRight);
            ButtonAt(sheet,"Close guide",Word("닫기","Close"),ZooIcon.Cross,557,298,158,59,Cream,Forest,CloseGuidebook,22);
            for (int i = 0; i < gradeTabs.Length; ++i)
            {
                ZooRarity? grade = i == 0 ? null : (ZooRarity)i;
                var tab = Panel(sheet, "Grade filter " + i, Mid, (i-2.5f)*214, 222, 199, 52, Forest, 20);
                Action(tab, () => FilterGuide(grade));
                if (grade.HasValue)
                    Panel(tab, "Grade", Mid, -76, 0, 17, 17, ZooGrades.ColorFor(grade.Value), 9, true);
                string label = grade.HasValue ? Grade(grade.Value) : Word("전체", "All");
                gradeTabs[i] = Copy(tab, $"{label}   {guideRecords.SpeciesCount(grade)}", i == 0 ? 0 : 11, 1,
                    151, 39, 21, Cream, TextAnchor.MiddleCenter);
            }

            var area = At(sheet, "Species", Mid, 0, -57, 1294, 478);
            area.gameObject.AddComponent<RectMask2D>();
            area.gameObject.AddComponent<Image>().color = Color.clear;
            var top = new Vector2(.5f, 1);
            var content = At(area, "Species rows", top, 0, 0, 1280, 0);
            content.pivot = top;
            guideScroll = area.gameObject.AddComponent<ScrollRect>();
            guideScroll.horizontal = false;
            guideScroll.viewport = area;
            guideScroll.content = content;
            guideScroll.scrollSensitivity = 84;
            guideScroll.decelerationRate = .09f;
            guideScroll.elasticity = .09f;
            emptyGuide = Copy(area, "", 0,0,720,94,25,Mint,TextAnchor.MiddleCenter);
            guideCards = new GuideCard[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                int number = i+1, id = ids[i];
                var key = herd.Catalog.Key(id);
                bool found = guideRecords.Record(id).Collected > 0;
                var card = Panel(content,"Species "+number,top,0,0,199,222,
                    found ? Cream : new Color32(53,94,82,255),24,true);
                var row = guideCards[i] = new GuideCard { id = id, box = card };
                card.GetComponent<ZooPlate>().raycastTarget = true;
                Action(card, () => InspectSpecies(id, number));
                Copy(card,$"#{number:D2}",-46,86,76,31,18,found ? Forest : Mint);
                if (found) row.owned = Copy(card, "", 42,86,92,31,18,Forest,TextAnchor.MiddleRight);
                else Glyph(card,ZooIcon.Lock,69,86,23,Mint);
                Panel(card,"Medallion",Mid,0,16,112,112,found ? Mist : new Color32(99,136,121,255),56,true);
                var pic = Picture(card,0,16,109);
                ZooPortraits.Set(pic,key,rabbitPicture);
                if (!found) pic.color = Color.black;
                Copy(card,found ? SpeciesName(key) : Unidentified,0,-60,182,37,22,
                    found ? Ink : Cream,TextAnchor.MiddleCenter);
                if (!found) continue;
                for (int g = 1; g <= ZooFieldGuide.GradeCount; ++g)
                {
                    var grade = (ZooRarity)g;
                    var color = guideRecords.Record(id, grade).Collected > 0
                        ? ZooGrades.ColorFor(grade) : (Color)new Color32(218,224,202,255);
                    Panel(card,"Collected " + grade,Mid,(g-3)*22,-90,14,14,color,7,true);
                }
            }
            Copy(sheet,Word("동물을 눌러 등급별 수집 기록을 확인하세요","Select an animal to view its collection by grade"),
                0,-323,1055,36,18,Mint,TextAnchor.MiddleCenter,false);
            FilterGuide(null);
        }

        void FilterGuide(ZooRarity? grade)
        {
            guideGrade = grade;
            int selected = (int)grade.GetValueOrDefault();
            for (int i = 0; i < gradeTabs.Length; ++i)
            {
                var label = gradeTabs[i];
                label.color = i == selected ? Ink : Cream;
                label.transform.parent.GetComponent<ZooPlate>().color = i == selected ? Cream : Forest;
            }
            int found = guideRecords.SpeciesCount(grade);
            string filter = grade.HasValue ? Grade(grade.Value) : Word("전체","All");
            guideCount.text = Word($"{filter}   발견  {found} / {guideCards.Length}종",
                $"{filter}   Found  {found} / {guideCards.Length}");
            int count = 0;
            foreach (var row in guideCards)
            {
                var info = guideRecords.Record(row.id, grade);
                bool visible = !grade.HasValue || info.Collected > 0;
                row.box.gameObject.SetActive(visible);
                if (!visible) continue;
                row.box.anchoredPosition = new Vector2((count%6-2.5f)*214, -117-(count/6)*238);
                if (row.owned) row.owned.text = Word($"보유 {info.Owned}", $"Owned {info.Owned}");
                ++count;
            }
            emptyGuide.gameObject.SetActive(count == 0);
            if (count == 0) emptyGuide.text = Word($"아직 {filter} 등급의 동물을 수집하지 못했어요.",
                $"No {filter} animals collected yet.");
            guideScroll.StopMovement();
            guideScroll.content.sizeDelta = new Vector2(1280, Mathf.Max(478, (count+5)/6*238));
            guideScroll.content.anchoredPosition = Vector2.zero;
        }

        void InspectSpecies(int id, int number)
        {
            CloseSpeciesDetail();
            string key = herd.Catalog.Key(id);
            bool found = guideRecords.Record(id).Collected > 0;
            var modal = speciesDetail = Panel(guideSheet,"Species detail shade",Mid,0,0,4096,2304,new Color(0,.06f,.05f,.7f),0,true);
            modal.GetComponent<ZooPlate>().raycastTarget = true;
            Action(modal,CloseSpeciesDetail);
            var box = Panel(modal, "Species detail", Mid, 0, 0, found ? 916 : 528, 512, Cream, 32);
            Action(box,()=>{});
            float left = found ? -314 : 0;
            Copy(box, $"#{number:D2}   " + (found ? SpeciesName(key) : Unidentified), left, 198, 268, 54, 30, Ink, TextAnchor.MiddleCenter);
            ButtonAt(box, "Close details", "", ZooIcon.Cross, found ? 404 : 212, 202, 54, 54, Mist, Forest, CloseSpeciesDetail, 18);
            Panel(box, "Animal", Mid, left, 27, 218, 218, Mist,109,true);
            var portrait = Picture(box, left, 27, 211);
            ZooPortraits.Set(portrait, key, rabbitPicture);
            if (!found)
            {
                portrait.color = Color.black;
                Copy(box, Word("이 동물을 처음 얻으면\n이름과 수집 기록이 공개됩니다.",
                    "Collect this animal to reveal\nits name and collection record."),
                    0, -161, 436, 93, 23, Forest, TextAnchor.MiddleCenter);
                return;
            }
            string biome = ZooSpecies.EnvironmentFor(key) switch
            {
                ProjectZ.MapAuthoring.HabitatEnvironment.Forest => Word("숲","Forest"),
                ProjectZ.MapAuthoring.HabitatEnvironment.Waterside => Word("수변","Waterside"),
                _ => Word("초원","Grassland")
            };
            Copy(box,Word(biome+" 사육장",biome+" habitat"),left,-115,246,39,22,Forest,TextAnchor.MiddleCenter);
            Copy(box,Word("등급별 수집 기록","Collection by grade"),64,201,410,45,25,Forest);
            var labels = ko ? new[] { "등급","수집","보유","포획","분양","탈출" } :
                new[] { "Grade","Total","Owned","Caught","Adopted","Escaped" };
            float Column(int index) => index == 0 ? -205 : 82*index-158;
            var columns = At(box, "Collection statistics", Mid, 128, 147, 592, 37);
            for (int i = 0; i < labels.Length; ++i)
                Copy(columns,labels[i],Column(i),0,i == 0 ? 150 : 80,35,18,Faded,TextAnchor.MiddleCenter);

            var note = Copy(box, "", 128,-191,590,72,19,Forest,TextAnchor.MiddleCenter);
            ZooAnimal resident = null;
            var viewAnimal = ButtonAt(box, "View resident", "", ZooIcon.Paw,left,-193,235,59,Emerald,Color.white,() =>
            {
                if (resident == null || !herd.Data.animals.Contains(resident)) return;
                CloseGuidebook();
                SelectAnimal(resident);
            },21);
            var rows = new ZooPlate[ZooFieldGuide.GradeCount + 1];
            for (int g = 0; g < rows.Length; ++g)
            {
                ZooRarity? grade = g == 0 ? null : (ZooRarity)g;
                var info = guideRecords.Record(id, grade);
                var row = Panel(box, "History " + g, Mid, 128, 104 - 43*g, 592, 40, Pale, 13, true);
                rows[g] = row.GetComponent<ZooPlate>();
                rows[g].raycastTarget = info.Collected > 0;
                if (info.Collected > 0) Action(row, () => SelectHistory(grade));
                if (grade.HasValue) Panel(row, "Grade", Mid, -273, 0, 15, 15, ZooGrades.ColorFor(grade.Value), 8, true);
                var totals = new[]{info.Collected, info.Owned, info.Caught, info.Adopted, info.Escaped};
                var color = info.Collected > 0 ? Ink : Faded;
                Copy(row, grade.HasValue ? Grade(grade.Value) : Word("전체", "All"),
                    Column(0), 0,118,32,19,color,TextAnchor.MiddleCenter);
                for (int i = 0; i < totals.Length; ++i)
                    Copy(row, info.Collected == 0 ? "–" : $"{totals[i]:N0}", Column(i+1),0,80,35,19,color,TextAnchor.MiddleCenter);
            }
            SelectHistory(guideGrade);

            void SelectHistory(ZooRarity? grade)
            {
                int selected = (int)grade.GetValueOrDefault();
                for (int i = 0; i < rows.Length; ++i) rows[i].color = i == selected ? Honey : Pale;
                var info = guideRecords.Record(id, grade);
                resident = info.Resident;
                string label = grade.HasValue ? Grade(grade.Value) : Word("전체", "All");
                string date = info.FirstCatch?.ToLocalTime().ToString("yyyy.MM.dd") ?? "—";
                note.text = Word($"{label}    첫 포획  {date}\n보유 {info.Owned}마리    암컷 {info.Female}    수컷 {info.Owned-info.Female}",
                    $"{label}    First catch  {date}\nOwned {info.Owned}    Female {info.Female}    Male {info.Owned-info.Female}");
                Change(viewAnimal, resident != null ? Word("동물 수첩","View animal") : Word("보유 동물 없음","None owned"),
                    ZooIcon.Paw, resident != null ? Emerald : Mist, resident != null ? Color.white : Faded, resident != null);
            }
        }

        void FitGuidebook()
        {
            guideSheet.parent.GetComponent<RectTransform>().anchorMin = safe.anchorMin;
            guideSheet.parent.GetComponent<RectTransform>().anchorMax = safe.anchorMax;
            guideSheet.localScale = Vector3.one*Mathf.Min(safe.rect.width/1320f,safe.rect.height/692f);
        }
        void CloseSpeciesDetail()
        {
            if (speciesDetail) { speciesDetail.gameObject.SetActive(false); Destroy(speciesDetail.gameObject); }
            speciesDetail=null;
        }
        void CloseGuidebook()
        {
            if (fieldGuide) { fieldGuide.gameObject.SetActive(false); Destroy(fieldGuide.gameObject); }
            fieldGuide=guideSheet=speciesDetail=null;
            guideCards = null;
            guideRecords = null;
            guideScroll = null;
            guideCount = emptyGuide = null;
            Array.Clear(gradeTabs, 0, gradeTabs.Length);
            tracking=false;
        }
        void TickGuidebook()
        {
            FitGuidebook();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame != true) return;
            if (speciesDetail) CloseSpeciesDetail(); else CloseGuidebook();
        }
    }
}
