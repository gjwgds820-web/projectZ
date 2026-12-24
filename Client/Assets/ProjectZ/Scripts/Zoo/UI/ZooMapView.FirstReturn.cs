using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform firstReturnShade, firstReturnSheet;
        CanvasGroup firstReturnHud;
        bool resumeNavigation;
        bool FirstReturnOpen => firstReturnShade;

        // Resume from the committed choice, names, placement and departure. Replaying a
        // screen must never re-grant the naming bonus or pay for an adoption twice.
        void ResumeFirstReturn(bool justReturned)
        {
            if (Pending == 0) { GuideFirstCare(); return; }
            var data = herd.Data;
            if (!string.IsNullOrEmpty(data.firstPairHuntId))
            {
                var pair = data.animals.Where(a => a.huntId == data.firstPairHuntId).ToArray();
                if (pair.Length == 2)
                {
                    if (string.IsNullOrEmpty(data.firstCareId)) { ChooseCompanion(pair); return; }
                    var chosen = pair.First(a => a.id == data.firstCareId);
                    var partner = pair.First(a => a != chosen);
                    if (!chosen.namedByPlayer) NameCompanion(chosen, true);
                    else if (!partner.namedByPlayer) NameCompanion(partner, false);
                    else if (chosen.pending) PlaceCompanion(chosen);
                    else AdoptCompanion(partner);
                    return;
                }
            }
            // The old tutorial promised a spot for each arrival. Keep that promise
            // for in-progress saves, and keep the single starter rabbit path.
            NextArrival();
            ExplainAnimalPlacement(justReturned);
        }

        RectTransform FirstReturnPanel(string key, string titleText, string description, ZooIcon icon)
        {
            ZooSpotlight.Clear(canvas.transform);
            if (!FirstReturnOpen)
            {
                resumeNavigation = navigation.enabled;
                navigation.enabled = false;
                tracking = grabbedPlacement = draggingPlacement = false;
                firstReturnHud = safe.gameObject.AddComponent<CanvasGroup>();
                firstReturnHud.interactable = false;
                firstReturnShade = At(canvas.transform, "First return", BL, 0, 0, 0, 0);
                firstReturnShade.anchorMax = TR;
                firstReturnShade.gameObject.AddComponent<Image>().color = new Color(.02f,.11f,.09f,.62f);
            }
            if (firstReturnSheet)
            {
                firstReturnSheet.gameObject.SetActive(false);
                Destroy(firstReturnSheet.gameObject);
            }
            var sheet = firstReturnSheet = Panel(firstReturnShade, key, Mid, 0, 0, 636, 446, Cream, 34);
            var badge = Panel(sheet, "Emblem", Mid, -253, 163, 62, 62, Honey, 31, true);
            Glyph(badge, icon, 0, 0, 37, Forest);
            Copy(sheet, titleText, 36, 163, 480, 52, 32, Ink);
            var message = Copy(sheet, description, 0, 92, 570, 66, 22, Ink, TextAnchor.MiddleCenter, false);
            message.supportRichText = true;
            FitFirstReturn();
            return sheet;
        }

        void FitFirstReturn()
        {
            float scale = Mathf.Clamp01(Mathf.Min((safe.rect.width - 36) / firstReturnSheet.sizeDelta.x,
                (safe.rect.height - 36) / firstReturnSheet.sizeDelta.y));
            firstReturnSheet.localScale = Vector3.one * scale;
            var center = Vector2.Scale((safe.anchorMin + safe.anchorMax) * .5f - Mid, firstReturnShade.rect.size);
            if (TouchScreenKeyboard.visible)
                center.y += Mathf.Max(0, (safe.rect.height - firstReturnSheet.sizeDelta.y * scale) * .5f - 12);
            firstReturnSheet.anchoredPosition = center;
        }

        void CloseFirstReturn()
        {
            ZooSpotlight.Clear(canvas.transform);
            firstReturnShade.gameObject.SetActive(false);
            Destroy(firstReturnShade.gameObject);
            firstReturnShade = firstReturnSheet = null;
            firstReturnHud.interactable = true;
            Destroy(firstReturnHud);
            navigation.enabled = resumeNavigation;
        }

        void ArrivalPortrait(RectTransform root, ZooAnimal animal, float x, float y, float size)
        {
            var disk = Panel(root, "Portrait", Mid, x, y, size, size, new Color32(255, 235, 191, 255), size / 2, true);
            DrawPortrait(Picture(disk, 0, 0, size * .9f), animal);
        }

        void ChooseCompanion(ZooAnimal[] pair)
        {
            var sheet = FirstReturnPanel("First hunt complete", Word("첫 사냥 완료", "First hunt complete"),
                Word("<b><color=#087558>사육장에 배치할 동물</color></b>을 먼저 골라 주세요.\n다른 한 마리는 이름을 지어 준 뒤 분양할 거예요.",
                    "Choose the animal to <b><color=#087558>keep in your zoo</color></b>.\nYou'll name both and find the other one a new home."), ZooIcon.Paw);
            var choices = At(sheet, "First arrivals", Mid, 0, -46, 570, 190);
            // Leave the space below the choices for the animated hand.
            var status = Copy(sheet, "", 0, -175, 560, 34, 19, Danger, TextAnchor.MiddleCenter);
            for (int i = 0; i < pair.Length; ++i)
            {
                var animal = pair[i];
                var tile = Panel(choices, "Animal " + (i + 1), Mid, i == 0 ? -147 : 147, 0, 274, 190, Mist, 24);
                var number = Panel(tile, "Order", Mid, -103, 63, 38, 38, Forest, 19, true);
                Copy(number, (i + 1).ToString(), 0, 0, 30, 32, 20, Cream, TextAnchor.MiddleCenter);
                ArrivalPortrait(tile, animal, 0, 29, 104);
                var label = Copy(tile, NameOf(animal), 0, -45, 215, 36, 24, Ink, TextAnchor.MiddleCenter);
                ZooPortraits.ShowSex(label, animal.Female);
                Copy(tile, Grade(animal.rarity) + "  ·  #" + animal.id.Substring(0, 6).ToUpperInvariant(),
                    0, -74, 218, 25, 16, Faded, TextAnchor.MiddleCenter);
                Action(tile, () =>
                {
                    if (firstReturnSheet != sheet) return;
                    if (!herd.Store.ChooseFirstAnimal(animal))
                    {
                        ZooSpotlight.Clear(canvas.transform);
                        status.text = SaveError;
                        return;
                    }
                    ResumeFirstReturn(false);
                });
            }
            ZooSpotlight.Focus(canvas.transform, choices, false);
        }

        void NameCompanion(ZooAnimal animal, bool keeping)
        {
            var sheet = FirstReturnPanel("First name", Word("이름 짓기", "A new name") + (keeping ? "   1 / 2" : "   2 / 2"),
                keeping ? Word("함께 지낼 동물에게 <b><color=#087558>이름</color></b>을 지어 주세요.",
                    "Name the animal staying with you.")
                : Word("이번에는 <b><color=#087558>분양할 동물</color></b>에게 이름을 지어 주세요.",
                    "Now name the animal going to a new home."), ZooIcon.Tag);
            ArrivalPortrait(sheet, animal, -202, -12, 126);
            var label = Copy(sheet, SpeciesName(animal.prefabKey) + "  ·  #" + animal.id.Substring(0, 6).ToUpperInvariant(),
                76, 26, 368, 31, 20, Forest);
            ZooPortraits.ShowSex(label, animal.Female);
            var field = Panel(sheet, "Nickname", Mid, 76, -26, 372, 61, Mist, 17);
            Glyph(field, ZooIcon.Edit, -151, 0, 28, Forest);
            var value = Copy(field, "", 16, 0, 282, 50, 24, Ink, TextAnchor.MiddleCenter);
            value.supportRichText = value.resizeTextForBestFit = false;
            var input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = field.GetComponent<Image>();
            input.textComponent = value;
            input.characterLimit = ZooAnimal.NicknameLength;
            input.text = keeping ? Word("보리", "Sunny") : Word("두리", "Clover");
            var hint = Copy(sheet, "", 0, -96, 560, 36, 19, Forest, TextAnchor.MiddleCenter);
            var done = ButtonAt(sheet, "Done", Word("완료", "Done"), ZooIcon.Check, 0, -158, 342, 68,
                Emerald, Color.white, () =>
                {
                    if (firstReturnSheet != sheet || ZooAnimal.CleanNickname(input.text) == null) return;
                    if (!herd.Store.NameFirstArrival(animal, input.text)) { hint.color = Danger; hint.text = SaveError; return; }
                    ResumeFirstReturn(false);
                }, 25);
            void Validate(string text)
            {
                bool valid = ZooAnimal.CleanNickname(text) != null;
                hint.color = valid ? Forest : Danger;
                hint.text = valid ? Word($"첫 이름 무료   ·   친밀도 +{animal.NamingBonus}   ·   최대 {ZooAnimal.NicknameLength}자",
                    $"First name free   ·   Bond +{animal.NamingBonus}   ·   Up to {ZooAnimal.NicknameLength} characters")
                    : Word("글자나 숫자가 들어간 이름을 입력해 주세요", "Use a name with letters or numbers.");
                Style(done, valid ? Emerald : Mist, valid ? Color.white : Faded, valid);
                if (valid) ZooSpotlight.Focus(canvas.transform, (RectTransform)done.transform.parent, false);
                else ZooSpotlight.Clear(canvas.transform);
            }
            input.onValueChanged.AddListener(Validate);
            Validate(input.text);
        }

        void ShowCompanion(RectTransform sheet, ZooAnimal animal, string caption)
        {
            var row = Panel(sheet, "Companion", Mid, 0, -11, 548, 125, Mist, 23, true);
            ArrivalPortrait(row, animal, -200, 0, 108);
            var name = Copy(row, NameOf(animal), 52, 20, 349, 43, 26, Ink);
            ZooPortraits.ShowSex(name, animal.Female);
            Copy(row, SpeciesName(animal.prefabKey) + "   ·   " + caption, 52, -24, 349, 35, 19, Forest);
        }

        void PlaceCompanion(ZooAnimal animal)
        {
            var sheet = FirstReturnPanel("First placement", Word("첫 동물 배치", "Your first resident"),
                Word("이제 <b><color=#087558>초원 사육장</color></b>으로 데려갈 차례예요.\n배치하기를 눌러 동물이 지낼 자리를 정해 보세요.",
                    "Let's move your animal into the <b>grassland habitat</b>.\nTap Place to choose a spot."), ZooIcon.Leaf);
            ShowCompanion(sheet, animal, Word("초원 사육장", "Grassland habitat"));
            var place = ButtonAt(sheet, "Place", Word("배치하기", "Place"), ZooIcon.Move, 0, -150, 342, 68, Emerald, Color.white, () =>
            {
                if (firstReturnSheet != sheet) return;
                CloseFirstReturn();
                SetCurrent(animal);
                StartPlacement();
                ExplainAnimalPlacement(false);
            }, 25);
            ZooSpotlight.Focus(canvas.transform, (RectTransform)place.transform.parent, false);
        }

        void AdoptCompanion(ZooAnimal animal)
        {
            var quote = herd.Store.Offer(animal);
            var sheet = FirstReturnPanel("First adoption", Word("새 가족 찾기", "A new home"),
                Word("남은 한 마리는 다른 동물원에 <b><color=#087558>분양</color></b>할 수 있어요.\n이번에는 분양해서 골드를 받아 보세요.",
                    "Another zoo can offer your second animal a home.\nComplete the adoption to receive gold."), ZooIcon.Home);
            ShowCompanion(sheet, animal, Word($"분양가 {quote.Rule.Gold:N0} G", $"Adoption {quote.Rule.Gold:N0} G"));
            var hint = Copy(sheet, Word("분양한 동물은 다시 데려올 수 없어요.", "This adoption cannot be undone."),
                0, -99, 563, 34, 18, Danger, TextAnchor.MiddleCenter);
            var adopt = ButtonAt(sheet, "Adopt", Word($"분양하기   +{quote.Rule.Gold:N0} G", $"Adopt out   +{quote.Rule.Gold:N0} G"),
                ZooIcon.Coin, 0, -161, 350, 66, Honey, Ink, () =>
                {
                    if (firstReturnSheet != sheet || !animal.pending || animal.id == herd.Data.firstCareId) return;
                    // The tutorial explicitly confirms the retained animal, the departing animal and the price.
                    if (herd.Store.Adopt(quote, true) != ZooAdoptionResult.Completed) { hint.text = SaveError; return; }
                    CloseFirstReturn();
                    GuideFirstCare();
                }, 24);
            ZooSpotlight.Focus(canvas.transform, (RectTransform)adopt.transform.parent, false);
        }
    }
}
