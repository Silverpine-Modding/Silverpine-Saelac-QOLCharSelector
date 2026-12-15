#nullable enable

using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SilverpineMods.QOLCharSelector;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency(ModdingToolsGuid, ModdingToolsVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid =
        "renegadex.silverpine.qolcharselector";
    public const string PluginName = "QOLCharSelector";
    public const string PluginVersion = "1.0.3";
    public const string ModdingToolsGuid =
        "Saelac.Silverpine.ModdingTools";
    public const string ModdingToolsVersion = "1.9.3";

    internal static ManualLogSource Log { get; private set; } = null!;

    private void Awake()
    {
        Log = Logger;
        Harmony.CreateAndPatchAll(typeof(Plugin).Assembly, PluginGuid);
        Log.LogInfo(
            $"{PluginName} {PluginVersion} installed its process-lifetime "
            + "main-menu hook.");
    }

    private void OnDestroy()
    {
        // Silverpine destroys this bootstrap host before gameplay. Following
        // ModdingTools' lifecycle contract, the static Harmony hook remains
        // installed until the process exits.
        Logger.LogInfo(
            "Plugin host destroyed during Silverpine bootstrap; the "
            + "character-list hook remains installed for the process "
            + "lifetime.");
    }
}

[HarmonyPatch(typeof(MainMenuUI), "Awake")]
internal static class MainMenuCharacterListPatch
{
    private static void Postfix(MainMenuUI __instance,
        Button ___createCustomButton, TMP_InputField ___nameInputField)
    {
        try
        {
            SwitchSelectionUI selector = __instance.characterSelectionUI;
            if (!selector.TryGetComponent(out CharacterSelectionListController controller))
                controller = selector.gameObject.AddComponent<CharacterSelectionListController>();

            controller.Initialize(__instance, ___createCustomButton, ___nameInputField);
        }
        catch (Exception exception)
        {
            Plugin.Log.LogError(
                "Could not attach the start-screen character list:\n" + exception);
        }
    }
}

internal sealed partial class CharacterSelectionListController : MonoBehaviour
{
    private const float RosterCheckInterval = 0.25f;

    private readonly struct Entry
    {
        internal readonly CharacterField Field;
        internal readonly GameObject Target;
        internal readonly string RawName;
        internal readonly string Name;
        internal readonly bool Custom;

        internal Entry(CharacterField field)
        {
            Field = field;
            Target = field.gameObject;
            RawName = field.defaultCharacterName;
            Name = string.IsNullOrWhiteSpace(RawName)
                ? Target.name.Replace("Field", "")
                : RawName.Trim();
            Custom = field.customCharacter;
        }
    }

    private readonly List<Entry> roster = new();
    private readonly List<int> matches = new();
    private readonly Dictionary<string, Sprite?> builtInSprites =
        new(StringComparer.Ordinal);

    private SwitchSelectionUI selector = null!;
    private CanvasGroup creationGroup = null!;
    private CanvasGroup menuGroup = null!;
    private Button buttonTemplate = null!;
    private TMP_InputField nameInput = null!;
    private GameObject? knownSelection;
    private bool rosterDirty = true;
    private bool showing;
    private float nextRosterCheck;
    private string filter = "";

    internal void Initialize(MainMenuUI menu, Button template, TMP_InputField input)
    {
        selector = menu.characterSelectionUI;
        creationGroup = selector.transform.parent.GetComponent<CanvasGroup>();
        menuGroup = menu.GetComponent<CanvasGroup>();
        buttonTemplate = template;
        nameInput = input;
        RebuildRows();
    }

    // The controller lives on the native selector. Load/Unload can replace a
    // child at the same index and reset the native selection multiple times.
    // Coalesce the notifications until all of those operations have finished.
    private void OnTransformChildrenChanged() => RebuildRows();

    // QuitToMainMenu also clears builtInSprites and calls this method when
    // restoring the menu, while character creation is still hidden.
    private void RebuildRows() => rosterDirty = true;

    private static bool Visible(CanvasGroup group) =>
        group != null && group.alpha > 0f && group.blocksRaycasts && group.interactable;

    private bool CanShow()
    {
        if (!Visible(creationGroup) || !Visible(menuGroup))
            return false;

        var editor = CustomPlayerCharacterDefinitionEditorUI.Instance;
        return editor == null || !editor.gameObject.activeInHierarchy;
    }

    private void LateUpdate()
    {
        if (selector == null || !CanShow())
        {
            HidePanel();
            return;
        }

        try
        {
            bool firstOpen = panel == null;
            if (firstOpen)
                CreatePanel();
            if (!showing)
            {
                showing = true;
                layoutDirty = true;
                panel!.gameObject.SetActive(true);
                rosterDirty = true;
            }

            if (layoutDirty)
            {
                FitPanel();
                if (!rosterDirty)
                {
                    ResizeContent(resetScroll: false);
                    BindVisibleRows(force: true);
                }
            }

            GameObject selected = selector.GetSelected();
            bool selectionChanged = !ReferenceEquals(knownSelection, selected);
            knownSelection = selected;

            bool checkEdits = Time.unscaledTime >= nextRosterCheck;
            if (rosterDirty || (checkEdits && HasNameChanges()))
            {
                RefreshRoster();
                // A save resets the native selector to zero. Preserve the user's
                // place in the filtered list instead of jumping to the top.
                ApplySearchFilter(resetScroll: false, revealSelection: firstOpen);
                nextRosterCheck = Time.unscaledTime + RosterCheckInterval;
                return;
            }
            if (selectionChanged)
            {
                RevealSelection();
                BindVisibleRows(force: false);
                RefreshHighlights();
            }

            if (checkEdits)
            {
                nextRosterCheck = Time.unscaledTime + RosterCheckInterval;
                RefreshIcons();
            }
        }
        catch (Exception exception)
        {
            // Never leave a half-built overlay intercepting menu input or
            // retry a failed template operation every frame.
            enabled = false;
            if (panel != null)
                panel.gameObject.SetActive(false);
            Plugin.Log.LogError("Disabled the character list for this menu:\n" + exception);
        }
    }

    private bool HasNameChanges()
    {
        // Fields can be edited in place without a hierarchy notification.
        // Read cached components, with no transform walk or sprite loads.
        foreach (Entry entry in roster)
        {
            CharacterField field = entry.Field;
            if (field == null || field.defaultCharacterName != entry.RawName
                || field.customCharacter != entry.Custom
                || (string.IsNullOrWhiteSpace(entry.RawName)
                    && entry.Target.name.Replace("Field", "") != entry.Name))
                return true;
        }
        return false;
    }

    private void RefreshRoster()
    {
        rosterDirty = false;
        roster.Clear();
        Transform root = selector.transform;
        int count = root.childCount;
        for (int i = 0; i < count; i++)
        {
            if (root.GetChild(i).TryGetComponent(out CharacterField field))
                roster.Add(new Entry(field));
        }
    }

    private void OnSearchChanged(string value)
    {
        string next = (value ?? "").Trim();
        if (string.Equals(filter, next, StringComparison.OrdinalIgnoreCase))
            return;

        filter = next;
        if (showing && !rosterDirty)
            ApplySearchFilter(resetScroll: true, revealSelection: false);
    }

    private void ApplySearchFilter(bool resetScroll, bool revealSelection)
    {
        matches.Clear();
        for (int i = 0; i < roster.Count; i++)
        {
            if (filter.Length == 0 ||
                roster[i].Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                matches.Add(i);
        }

        title.text = filter.Length == 0
            ? $"Characters ({roster.Count})"
            : $"Characters ({matches.Count}/{roster.Count})";
        ResizeContent(resetScroll);
        if (revealSelection)
            RevealSelection();
        BindVisibleRows(force: true);
    }

    private Sprite? ResolveSmallSprite(Entry entry)
    {
        string name = entry.RawName;
        if (entry.Custom)
        {
            if (!string.IsNullOrEmpty(name) &&
                CustomContentDefinition_PlayerCharacter.loaded.TryGetValue(name, out var definition)
                && definition?.assets != null)
            {
                var assets = definition.assets;
                if (assets.smallSprite != null)
                    return assets.smallSprite;
                if (assets.downSprite != null)
                    return assets.downSprite;
            }
        }
        else if (!string.IsNullOrWhiteSpace(name))
        {
            // Only load built-in sprites as they come into view. A destroyed
            // Unity sprite compares equal to null but remains a managed object.
            if (!builtInSprites.TryGetValue(name, out Sprite? sprite)
                || (!ReferenceEquals(sprite, null) && sprite == null))
            {
                sprite = Resources.Load<Sprite>(
                    "Sprites/Player/sprite_player_" + entry.Name.ToLowerInvariant() + "_small");
                builtInSprites[name] = sprite;
            }
            if (sprite != null)
                return sprite;
        }

        Transform portrait = entry.Target.transform.Find("CharacterSprite");
        if (portrait != null && portrait.TryGetComponent(out Image image) && image.sprite != null)
            return image.sprite;
        return null;
    }

    private void SelectCharacter(CharacterRow row)
    {
        CharacterField? character = row.Character;
        if (!showing || !CanShow() || selector == null || character == null
            || !row.Button.isActiveAndEnabled || character.transform.parent != selector.transform
            || character.gameObject == selector.GetSelected())
            return;

        // Reordering between pointer-down and LateUpdate must never redirect
        // a click. Re-selecting also resets the player's typed name in vanilla.
        selector.SetIndex(character.transform.GetSiblingIndex());
    }

    private void HidePanel()
    {
        if (!showing)
            return;
        showing = false;
        if (panel != null)
            panel.gameObject.SetActive(false);

        // The menu can survive an entire play session. Release references to
        // old definitions and artwork while keeping the bounded UI pool.
        foreach (CharacterRow row in rows)
            row.Unbind();
        roster.Clear();
        matches.Clear();
        builtInSprites.Clear();
        knownSelection = null;
    }

    private void OnDisable() => HidePanel();

    private void OnDestroy()
    {
        // The panel is a sibling of the native selector, not one of the
        // children SwitchSelectionUI iterates over.
        if (searchInput != null)
            searchInput.onValueChanged.RemoveListener(OnSearchChanged);
        if (scrollRect != null)
            scrollRect.onValueChanged.RemoveListener(OnScroll);
        if (panel != null)
            Destroy(panel.gameObject);
    }
}
