using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // Reuse the same ownership and environment filter in the shop and the park.
        ZooAnimal[] Compatible(ZooPen pen, bool newPlot = false)
        {
            long now = herd.Store.Now;
            var environment = pen.Region.environment;
            string occupant = newPlot ? null : herd.SpeciesKey(pen);
            return herd.Data.animals.Where(a => a.allowed.Contains(environment) &&
                (occupant == null || a.prefabKey == occupant)).ToArray();
        }

        sealed partial class Storefront
        {
            RectTransform plotList;
            Text plotTitle, deduction;
            ScrollRect matches;
            long debit;
            RectTransform plotGuide;

            static bool StarterPlot(Product item) => item?.Environment == HabitatEnvironment.Grassland;
            bool ExplainingPlot => plotGuide && plotGuide.gameObject.activeSelf;

            void IntroduceHabitats()
            {
                if (!park.herd.Data.NeedsFirstPurchase)
                {
                    // A paid receipt can outlive the shop scene. Reopen the
                    // placement action directly and never charge for it twice.
                    Detail(Catalogue.First(StarterPlot));
                    return;
                }
                plotGuide = ZooGuide.Show(canvas.transform,park.font,T("사육장 고르기","Choosing a habitat"),
                    T("사육장은 초원, 숲, 수변 세 종류예요.\n동물이 사는 환경에 맞춰 골라 주세요.\n먼저 초원 사육장을 눌러 볼까요?",
                        "Choose grassland, forest or waterside\nto match each animal’s natural home.\nTap the grassland habitat to begin."),
                    T("다음","Next"), () => plotGuide = null);
            }

            void ExplainGrassland(Product item)
            {
                if (!firstOrder || !park.herd.Data.NeedsFirstPurchase) return;
                int capacity = park.Plot(item).Region.capacity;
                plotGuide = ZooGuide.Show(canvas.transform,park.font,T("초원 사육장","Grassland habitat"),
                    T($"토끼나 얼룩말을 키울 수 있는 곳이에요.\n한 사육장엔 같은 종끼리 최대 {capacity}마리까지 살아요.\n{item.Price}골드로 첫 사육장을 사 볼까요?",
                        $"Rabbits and zebras live on grassland.\nKeep up to {capacity} animals of one species here.\nBuy your first habitat for {item.Price} G."),
                    T("확인","OK"), () => plotGuide = null);
            }

            internal static void PlotArt(RawImage image, Product item, float size)
            {
                int index = item.Environment == HabitatEnvironment.Grassland ? 0 :
                    item.Environment == HabitatEnvironment.Forest ? 1 : 2;
                image.texture = Resources.Load<Texture2D>("ZooShop/Habitats");
                image.uvRect = new Rect(index / 3f, 0, 1f/3, 1);
                image.rectTransform.sizeDelta = Vector2.one * size;
            }

            internal void RefreshPlotList()
            {
                if (!returning && selected?.Land == true && dialog.gameObject.activeSelf) PlotDetail(selected);
            }

            void PlotDetail(Product item)
            {
                var pen = park.Plot(item);
                if (firstOrder)
                {
                    model.rectTransform.anchoredPosition = new Vector2(0,89);
                    PlotArt(model,item,216);
                    info.text = T($"초원 동물 한 종류   ·   최대 {pen.Region.capacity}마리",
                        $"One grassland species   ·   Up to {pen.Region.capacity} animals");
                    effect.text = T("배치하면 정문까지 길이 자동으로 이어져요","A path to the entrance is included.");
                    return;
                }
                model.rectTransform.anchoredPosition = new Vector2(-118,88);
                PlotArt(model,item,207);
                if (!plotList)
                {
                    plotList = Panel(popup,"Compatible animals",Mid,105,89,228,194,Milk,20,true);
                    plotTitle = park.Copy(plotList,"",0,71,206,34,18,Forest,TextAnchor.MiddleCenter);
                    var area = At(plotList,"List",Mid,0,-20,216,136);
                    area.gameObject.AddComponent<Image>().color = Color.clear;
                    area.gameObject.AddComponent<RectMask2D>();
                    matches = area.gameObject.AddComponent<ScrollRect>();
                    matches.viewport = area;
                    matches.horizontal = false;
                    matches.movementType = ScrollRect.MovementType.Clamped;
                    var top = new Vector2(.5f,1);
                    matches.content = At(area,"Rows",top,0,0,212,136);
                    matches.content.pivot = top;
                }
                plotList.gameObject.SetActive(true);
                foreach (Transform t in matches.content)
                {
                    t.gameObject.SetActive(false);
                    Object.Destroy(t.gameObject);
                }
                var owned = park.Compatible(pen, true);
                var groups = owned.GroupBy(a => a.prefabKey).ToArray();
                plotTitle.text = T($"보유 동물  ·  {owned.Length}마리",$"Your animals  ·  {owned.Length}");
                int height = Mathf.Max(136, groups.Length * 45);
                matches.content.sizeDelta = new Vector2(212,height);
                matches.content.anchoredPosition = Vector2.zero;
                if (groups.Length == 0)
                    park.Copy(matches.content,T("배치 가능한 동물이\n없어요","No matching animals"),0,4,193,70,18,Faded,TextAnchor.MiddleCenter);
                for(int i=0;i<groups.Length;i++)
                {
                    var a = groups[i].First();
                    float y = height*.5f - 23 - i*45;
                    var avatar = park.Picture(matches.content,-78,y,41);
                    park.DrawPortrait(avatar,a);
                    park.Copy(matches.content,park.SpeciesName(a.prefabKey),-3,y,105,38,18,Ink);
                    park.Copy(matches.content,"×"+groups[i].Count(),75,y,49,37,17,Forest,TextAnchor.MiddleRight);
                }
                info.text = T($"정원 {pen.Region.capacity}마리   ·   한 사육장에 한 종류",
                    $"Capacity {pen.Region.capacity}   ·   One species per habitat");
                int max = ZooStore.LandLimit(item.Environment.Value);
                effect.text = T($"지도 확장으로 최대 {max}개까지 구매할 수 있어요",$"Expand the park to unlock up to {max} habitats");
            }

            // Payment is already committed. Interpolate only the displayed balance.
            void AnimatePurchase()
            {
                if (debit <= 0) return;
                float t = Mathf.Clamp01((Time.unscaledTime - lastPurchase) / .82f);
                float amount = Mathf.Pow(1 - Mathf.Clamp01(t * 1.45f),3);
                money.text = $"{balance + (long)System.Math.Round(debit * (double)amount):N0} G";
                money.color = Color.Lerp(Honey,Milk,t);
                money.rectTransform.localScale = Vector3.one * (1 + .12f * Mathf.Sin(Mathf.PI*t));
                if (!deduction)
                    deduction = park.Copy(cost.transform.parent,"",0,0,133,40,23,Danger);
                cost.gameObject.SetActive(t >= 1);
                deduction.gameObject.SetActive(dialog.gameObject.activeSelf && t < 1);
                deduction.text = $"-{debit:N0} G";
                deduction.rectTransform.anchoredPosition = new Vector2(-105,-5 + 12*t);
                deduction.color = Color.Lerp(Danger, Color.clear, Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,1,t)));
                if(t >= 1) debit = 0;
            }
        }
    }
}
