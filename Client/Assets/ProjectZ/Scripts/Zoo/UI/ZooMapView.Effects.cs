using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform reaction, meter, fill;
        ZooGlyph reactionIcon;
        ZooResident reactionOwner;
        CanvasGroup reactionFade;
        float reactionStart;
        RectTransform[] glints;

        long walletValue = -1, spend;
        float spendStart;
        Text spentText;

        void RefreshGold(long current)
        {
            if (walletValue == current) return;
            if (!Shopping && walletValue > current)
            {
                spendStart = Time.unscaledTime;
                spend = walletValue - current;
                if (!spentText)
                    spentText = Copy(goldText.transform.parent, "", 20, 1, 116, 38, 21, Honey, TextAnchor.MiddleCenter);
                spentText.text = $"-{spend:N0} G";
                spentText.gameObject.SetActive(true);
            }
            walletValue = current;
            goldText.text = $"{current:N0} G";
            AnimateGold();
        }

        void AnimateGold()
        {
            if (spend <= 0) return;
            float t = Mathf.Clamp01((Time.unscaledTime - spendStart) / .9f);
            goldText.gameObject.SetActive(t >= .48f);
            spentText.gameObject.SetActive(t < .48f);
            spentText.rectTransform.localScale = Vector3.one * (1 + .13f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .48f)));
            float left = Mathf.Pow(Mathf.Clamp01((1 - t) / .52f), 3);
            goldText.color = Color.Lerp(Cream, Honey, left);
            goldText.text = $"{walletValue + (long)System.Math.Round(spend * (double)left):N0} G";
            if (t >= 1) spend = 0;
        }

        void CreateFeedback()
        {
            meter = Panel(card, "Progress", Mid, 94, -3, 115, 11, new Color32(211,227,197,255), 5, true);
            fill = Panel(meter, "Fill", new Vector2(0,.5f), 0, 0, 0, 11, Emerald, 5, true);
            fill.pivot = new Vector2(0,.5f);
            reaction = At(lifeUI, "Reaction", Mid, 0, 0, 0, 0);
            reactionFade = reaction.gameObject.AddComponent<CanvasGroup>();
            reactionFade.blocksRaycasts = false;
            var badge = Panel(reaction, "Bubble", Mid, 0, 0, 62, 62, Cream, 31);
            badge.GetComponent<Image>().raycastTarget = false;
            reactionIcon = Glyph(badge, ZooIcon.Heart, 0, 0, 40, Forest);
            glints = new RectTransform[4];
            for (int i = 0; i < glints.Length; i++)
                glints[i] = Glyph(reaction, ZooIcon.Star, 0, 0, i%2==0 ? 16 : 24, i%2==0 ? Cream : Honey).rectTransform;
            reaction.gameObject.SetActive(false);
            reaction.SetAsFirstSibling();
        }

        void Progress(float ratio, Color color)
        {
            bool visible = ratio >= 0;
            // Animal status includes a timer and fullness. A side-by-side meter
            // leaves too little width for both, particularly in landscape.
            bool stacked = visible && (page == Page.Pen || page == Page.Animal);
            meter.gameObject.SetActive(visible);
            meter.anchoredPosition = stacked ? new Vector2(0, -17) : new Vector2(94, -3);
            meter.sizeDelta = stacked ? new Vector2(312, 8) : new Vector2(115, 11);
            float width = Mathf.Clamp01(ratio) * meter.sizeDelta.x;
            fill.sizeDelta = new Vector2(width == 0 ? 0 : Mathf.Max(width, 6), meter.sizeDelta.y);
            fill.GetComponent<Image>().color = color;
            bool beside = visible && !stacked;
            prompt.rectTransform.anchoredPosition = new Vector2(beside ? -66 : 0, stacked ? 4 : -3);
            prompt.rectTransform.sizeDelta = new Vector2(beside ? 180 : 312, stacked ? 30 : 38);
            hint.rectTransform.anchoredPosition = new Vector2(0, stacked ? -41 : -38);
            hint.rectTransform.sizeDelta = new Vector2(312, stacked ? 36 : 40);
        }

        void Respond(ZooIcon symbol)
        {
            if (herd.Data.AnimalsAsleep) return;
            // The next care step can select a different animal during this animation.
            reactionOwner = resident;
            reactionStart = Time.unscaledTime;
            reactionIcon.icon = symbol;
            reactionIcon.SetVerticesDirty();
            reaction.gameObject.SetActive(true);
            PositionReaction();
        }

        void PositionReaction()
        {
            if (!reaction.gameObject.activeSelf) return;
            float t = (Time.unscaledTime - reactionStart) / 1.75f;
            if (t >= 1 || herd.Data.AnimalsAsleep || !reactionOwner || !reactionOwner.gameObject.activeSelf || page == Page.Home || page == Page.ChoosePen || editing)
            {
                reactionOwner = null;
                reaction.gameObject.SetActive(false);
                return;
            }
            Vector3 p = view.WorldToViewportPoint(reactionOwner.transform.position + Vector3.up * .72f);
            var pin = new Vector2(p.x, p.y);
            var rect = canvas.GetComponent<RectTransform>().rect;
            reaction.anchoredPosition = Vector2.Scale(pin - (safe.anchorMin + safe.anchorMax) * .5f, rect.size) +
                Vector2.up * (48 + 30 * t);
            float pop = Mathf.Clamp01(t * 6);
            reaction.localScale = Vector3.one * (.65f + .35f * pop + .25f * Mathf.Sin(pop * Mathf.PI));
            reactionFade.alpha = Mathf.Clamp01((1 - t) * 4);
            for (int i = 0; i < glints.Length; ++i)
            {
                float angle = .65f + i * Mathf.PI * .5f;
                glints[i].anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (28 + 29 * pop);
                glints[i].localScale = Vector3.one * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 1.4f));
            }
        }
    }
}
