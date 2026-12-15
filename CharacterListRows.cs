#nullable enable

using System.Collections.Generic;
using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SilverpineMods.QOLCharSelector;

internal sealed partial class CharacterSelectionListController
{
    private sealed class CharacterRow
    {
        internal int Index = -1;
        internal CharacterField? Character;
        internal Button Button = null!;
        internal RectTransform Rect = null!;
        internal RowPress Press = null!;
        internal Image Icon = null!;
        internal Image SelectionBar = null!;
        internal TextMeshProUGUI Label = null!;
        internal Color NormalTextColor;

        internal void Unbind()
        {
            if (Index == -1 && (Button == null || !Button.gameObject.activeSelf))
                return;

            Index = -1;
            Character = null;
            if (Button == null)
                return;
            Press.Cancel();
            Icon.sprite = null;
            Button.gameObject.SetActive(false);
        }

        internal void Highlight(bool selected)
        {
            SelectionBar.color = selected ? SelectedColor : UnselectedBarColor;
            Label.color = selected ? SelectedColor : NormalTextColor;
        }
    }

    private readonly List<CharacterRow> rows = new();
    private int firstVisible = -1;

    private void ResizeContent(bool resetScroll)
    {
        float height = matches.Count == 0 ? 0f :
            2 * Padding + matches.Count * Stride - RowSpacing;
        content.sizeDelta = new Vector2(0f, height);
        SetOffset(resetScroll ? 0f : content.anchoredPosition.y);

        // One extra slot covers a partially visible row at each end. Grow
        // only as far as the viewport requires, regardless of roster size.
        int capacity = Mathf.CeilToInt(viewport.rect.height / Stride) + 1;
        while (rows.Count < capacity && rows.Count < matches.Count)
            rows.Add(CreateRow());
    }

    private void SetOffset(float offset)
    {
        scrollRect.StopMovement();
        float maximum = Mathf.Max(0f, content.rect.height - viewport.rect.height);
        content.anchoredPosition = new Vector2(0f, Mathf.Clamp(offset, 0f, maximum));
    }

    private void RevealSelection()
    {
        if (knownSelection == null)
            return;

        int sibling = knownSelection.transform.GetSiblingIndex();
        // The usual unfiltered list maps directly to native sibling indices.
        int index = sibling;
        if (sibling >= matches.Count || roster[matches[sibling]].Target != knownSelection)
        {
            index = 0;
            while (index < matches.Count && roster[matches[index]].Target != knownSelection)
                index++;
        }
        if (index >= matches.Count)
            return;

        float top = Padding + index * Stride;
        float bottom = top + RowHeight;
        float offset = content.anchoredPosition.y;
        float height = viewport.rect.height;
        SetOffset(Mathf.Clamp(offset, bottom - height, top));
    }

    private void OnScroll(Vector2 _)
    {
        if (showing && !rosterDirty)
            BindVisibleRows(force: false);
    }

    private void BindVisibleRows(bool force)
    {
        int first = Mathf.Max(0, Mathf.FloorToInt((content.anchoredPosition.y - Padding) / Stride));
        if (!force && first == firstVisible)
            return;
        firstVisible = first;

        // Assign result i to slot i % pool size. Scrolling by one row only
        // changes the slot leaving the viewport, even halfway through a drag.
        for (int slot = 0; slot < rows.Count; slot++)
        {
            CharacterRow row = rows[slot];
            int index = first - first % rows.Count + slot;
            if (index < first)
                index += rows.Count;
            if (index >= matches.Count)
            {
                row.Unbind();
                continue;
            }
            if (!force && index == row.Index)
                continue;

            Entry entry = roster[matches[index]];
            if (entry.Field == null)
            {
                row.Unbind();
                RebuildRows();
                continue;
            }

            if (row.Character != entry.Field || row.Index != index)
                row.Press.Cancel();
            row.Character = entry.Field;
            row.Index = index;
            row.Rect.anchoredPosition = new Vector2(0f, -Padding - index * Stride);
            row.Label.text = entry.Name;
            UpdateIcon(row, entry);
            row.Highlight(entry.Target == knownSelection);
            row.Button.gameObject.SetActive(true);
        }
    }

    private void RefreshHighlights()
    {
        foreach (CharacterRow row in rows)
        {
            if (row.Character != null)
                row.Highlight(row.Character.gameObject == knownSelection);
        }
    }

    private void RefreshIcons()
    {
        // In-place art changes have no game event. Only visible entries need
        // checking, since every newly visible entry resolves its own icon.
        foreach (CharacterRow row in rows)
        {
            if (row.Character != null)
                UpdateIcon(row, roster[matches[row.Index]]);
        }
    }

    private void UpdateIcon(CharacterRow row, Entry entry)
    {
        Sprite? icon = ResolveSmallSprite(entry);
        if (!ReferenceEquals(row.Icon.sprite, icon))
            row.Icon.sprite = icon;
        bool visible = icon != null;
        if (row.Icon.enabled != visible)
            row.Icon.enabled = visible;
    }

    private CharacterRow CreateRow()
    {
        var row = new CharacterRow();
        Button button = ModUi.CloneButton(
            buttonTemplate, content, "", () => SelectCharacter(row), RowHeight);
        button.name = "Character List Row";
        row.Button = button;
        row.Press = button.gameObject.AddComponent<RowPress>();
        // ModUi replaces the event after the native sound component's Awake.
        if (button.TryGetComponent(out ButtonSoundPlayer sound))
            sound.Subscribe();

        RectTransform rect = row.Rect = (RectTransform)button.transform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(-2 * Padding, RowHeight);
        row.SelectionBar = AddRowImage(rect, "Selected", 7f, 4f);
        row.Icon = AddRowImage(rect, "Character Sprite", 20f, 46f);
        row.Icon.preserveAspect = true;

        TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        row.Label = label;
        row.NormalTextColor = label.color;
        label.richText = false;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.enableAutoSizing = true;
        label.fontSizeMin = 15f;
        label.fontSizeMax = 25f;
        label.raycastTarget = false;
        RectTransform text = label.rectTransform;
        text.anchorMin = Vector2.zero;
        text.anchorMax = Vector2.one;
        text.offsetMin = new Vector2(75f, 6f);
        text.offsetMax = new Vector2(-9f, -6f);
        return row;
    }

    private static Image AddRowImage(RectTransform parent, string name, float left, float width)
    {
        GameObject obj = new(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)obj.transform;
        rect.SetParent(parent, worldPositionStays: false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = new Vector2(left, 0f);
        rect.sizeDelta = new Vector2(width, 46f);
        Image image = obj.GetComponent<Image>();
        image.raycastTarget = false;
        return image;
    }
}

// Unity delivers a click to the button that received pointer-down. A filtered
// or scrolled list can reuse that same GameObject before pointer-up.
internal sealed class RowPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private PointerEventData? press;

    public void OnPointerDown(PointerEventData data) => press = data;
    public void OnPointerUp(PointerEventData data) => press = null;

    internal void Cancel()
    {
        if (press != null && press.pointerPress == gameObject)
            press.eligibleForClick = false;
        press = null;
    }
}
