using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfHost.Modules;

// 着せかえ画面の一覧を「このMODで追加された○○」と、いつもの「○○」の2つに分ける。
// 並べる場所を変えるだけで、選ぶ・決める動きには触らない。帽子以外を足した時も、Build と Tick を呼べば同じ形になる。
internal static class CosmeticSections
{
    private const float HeaderHeight = 0.5f;

    private static readonly List<TMPro.TextMeshPro> headers = new();
    private static bool failed;

    internal static void Build(InventoryTab tab, string kind, Func<ColorChip, bool> added)
    {
        foreach (var old in headers) if (old != null) Object.Destroy(old.gameObject);
        headers.Clear();
        if (failed || tab == null || tab.ColorChips == null || tab.scroller == null || tab.scroller.Inner == null || tab.NumPerRow < 2) return;
        try
        {
            var chips = tab.ColorChips.ToArray().Where(c => c != null).ToArray();
            var ours = chips.Where(added).ToArray();
            if (ours.Length == 0) return;
            string name = Translator.GetString(kind);
            float top = tab.YStart;
            top = Section(tab, string.Format(Translator.GetString("CosmeticAdded"), name), ours, top);
            top = Section(tab, name, chips.Where(c => !added(c)).ToArray(), top);
            // 増えた高さの分だけ、下まで動かせるようにする
            float before = tab.YStart - Rows(chips.Length, tab.NumPerRow) * tab.YOffset;
            tab.scroller.SetYBoundsMax(tab.scroller.ContentYBounds.max + Mathf.Max(0f, before - top));
            Tick(tab);
        }
        catch (Exception e) { failed = true; Logger.Exception(e, "CosmeticSections"); } // 着せかえ画面は止めない
    }

    private static int Rows(int count, int perRow) => (count + perRow - 1) / perRow;

    private static float Section(InventoryTab tab, string title, ColorChip[] chips, float top)
    {
        var header = Header(tab, title);
        if (header != null) header.transform.localPosition = new Vector3((tab.XRange.min + tab.XRange.max) / 2f, top + tab.YOffset / 2f - HeaderHeight / 2f, -1f);
        top -= HeaderHeight;
        for (int i = 0; i < chips.Length; i++)
        {
            float x = tab.XRange.Lerp(i % tab.NumPerRow / (tab.NumPerRow - 1f));
            chips[i].transform.localPosition = new Vector3(x, top - i / tab.NumPerRow * tab.YOffset, chips[i].transform.localPosition.z);
        }
        return top - Rows(chips.Length, tab.NumPerRow) * tab.YOffset;
    }

    private static TMPro.TextMeshPro Header(InventoryTab tab, string title)
    {
        var menu = PlayerCustomizationMenu.Instance;
        if (menu == null || menu.itemName == null) return null;
        var text = Object.Instantiate(menu.itemName, tab.scroller.Inner);
        var translator = text.GetComponent<TextTranslatorTMP>();
        if (translator != null) Object.Destroy(translator);
        text.name = "TOH-Shell Section";
        text.gameObject.layer = tab.scroller.Inner.gameObject.layer;
        text.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        text.rectTransform.sizeDelta = new Vector2(tab.XRange.max - tab.XRange.min + tab.YOffset, HeaderHeight);
        text.transform.localScale = Vector3.one;
        text.alignment = TMPro.TextAlignmentOptions.Left;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.fontSize = 2.2f;
        text.color = Color.white;
        text.text = title;
        text.gameObject.SetActive(true);
        headers.Add(text);
        return text;
    }

    // 文字は一覧の枠では切り取られないので、枠の外へ動いた見出しは消す
    internal static void Tick(InventoryTab tab)
    {
        if (failed || headers.Count == 0 || tab.scroller == null || tab.scroller.Hitbox == null) return;
        var area = tab.scroller.Hitbox.bounds;
        foreach (var header in headers)
        {
            if (header == null) continue;
            float y = header.transform.position.y;
            header.enabled = y < area.max.y - 0.1f && y > area.min.y + 0.1f;
        }
    }
}
