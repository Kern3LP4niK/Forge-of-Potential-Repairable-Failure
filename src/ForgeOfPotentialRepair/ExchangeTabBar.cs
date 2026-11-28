using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ForgeOfPotentialRepair
{
    // The game still owns the selected Craft/Upgrade state and recipe list. These buttons expose
    // the two exchange categories using the art and footprint of the native tabs.
    internal sealed class ExchangeTabBar
    {
        private readonly Button nativeCraft;
        private readonly Button nativeUpgrade;
        private readonly RectTransform parent;
        private readonly RectTransform bar;
        private readonly Button upgrade;
        private readonly Button promote;
        private readonly Button convert;
        private readonly CanvasGroup craftVisibility;
        private readonly CanvasGroup upgradeVisibility;
        private readonly Vector3[] corners = new Vector3[4];

        internal ExchangeTabBar(Button craft, Button refine, RectTransform parent, Action<bool?> select)
        {
            nativeCraft = craft;
            nativeUpgrade = refine;
            this.parent = parent;

            var root = new GameObject("Forge Exchange Tabs", typeof(RectTransform), typeof(LayoutElement));
            root.SetActive(false);
            bar = (RectTransform)root.transform;
            bar.SetParent(parent, false);
            root.GetComponent<LayoutElement>().ignoreLayout = true;
            upgrade = CreateButton(refine, "Forge Upgrade Tab", () => select(null));
            promote = CreateButton(craft, "Forge Promote Tab", () => select(true));
            convert = CreateButton(craft, "Forge Convert Tab", () => select(false));

            craftVisibility = craft.gameObject.AddComponent<CanvasGroup>();
            upgradeVisibility = refine.gameObject.AddComponent<CanvasGroup>();
        }

        private Button CreateButton(Button source, string objectName, Action click)
        {
            var button = UnityEngine.Object.Instantiate(source, bar, false);
            button.gameObject.name = objectName;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => click());
            return button;
        }

        internal bool Matches(Button craft, Button refine) => nativeCraft == craft && nativeUpgrade == refine && bar;

        internal void Show(bool showPromotion, bool showConversion, bool? selected)
        {
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            IncludeRect((RectTransform)nativeCraft.transform, ref min, ref max);
            IncludeRect((RectTransform)nativeUpgrade.transform, ref min, ref max);
            bar.anchorMin = Vector2.zero;
            bar.anchorMax = Vector2.zero;
            bar.pivot = Vector2.zero;
            bar.anchoredPosition = min - parent.rect.min;
            bar.sizeDelta = max - min;

            int count = 1 + (showPromotion ? 1 : 0) + (showConversion ? 1 : 0);
            var originalLabel = nativeUpgrade.GetComponentInChildren<TMP_Text>(true);
            Place(upgrade, originalLabel ? originalLabel.text : "Upgrade", 0, count, selected == null);
            if (showPromotion) Place(promote, "Promote", 1, count, selected == true);
            if (showConversion) Place(convert, "Convert", showPromotion ? 2 : 1, count, selected == false);
            promote.gameObject.SetActive(showPromotion);
            convert.gameObject.SetActive(showConversion);
            SetNativeVisibility(craftVisibility, false);
            SetNativeVisibility(upgradeVisibility, false);
            bar.gameObject.SetActive(true);
        }

        private void IncludeRect(RectTransform button, ref Vector2 min, ref Vector2 max)
        {
            button.GetWorldCorners(corners);
            foreach (Vector3 corner in corners)
            {
                Vector2 point = parent.InverseTransformPoint(corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
        }

        private static void Place(Button button, string label, int index, int count, bool selected)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2((float)index / count, 0f);
            rect.anchorMax = new Vector2((float)(index + 1) / count, 1f);
            rect.offsetMin = new Vector2(2f, 0f);
            rect.offsetMax = new Vector2(-2f, 0f);
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text) text.text = label;
            button.interactable = !selected;
        }

        internal void Hide()
        {
            if (bar) bar.gameObject.SetActive(false);
            SetNativeVisibility(craftVisibility, true);
            SetNativeVisibility(upgradeVisibility, true);
        }

        private static void SetNativeVisibility(CanvasGroup group, bool visible)
        {
            if (!group) return;
            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = visible;
            group.interactable = visible;
        }

        internal void Destroy()
        {
            Hide();
            if (bar) UnityEngine.Object.Destroy(bar.gameObject);
            if (craftVisibility) UnityEngine.Object.Destroy(craftVisibility);
            if (upgradeVisibility) UnityEngine.Object.Destroy(upgradeVisibility);
        }
    }
}
