using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Definition = CustomContentDefinition_PlayerCharacter;

[BepInPlugin("local.qolcharselector.checks", "Isolated character list checks", "1.0.0")]
[BepInDependency("renegadex.silverpine.qolcharselector", "1.0.3")]
public sealed class RuntimeChecks : BaseUnityPlugin
{
    private static string report;

    private void Awake()
    {
        string root = Paths.GameRootPath;
        string marker = Path.Combine(root, "quit-to-menu-test.instance");
        if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != "Isolated QOLCharSelector regression checks"
            || Path.GetFullPath(Application.persistentDataPath) != Path.Combine(root, "TestData"))
            throw new InvalidOperationException("This test requires an isolated game copy.");

        report = Path.Combine(root, "runtime-report.txt");
        File.WriteAllText(report, "Isolated menu checks\n");
        Application.runInBackground = true;
        var harmony = new Harmony("local.qolcharselector.checks");
        harmony.Patch(AccessTools.Method(typeof(InferenceServerSetupHandler), "SetUp"),
            prefix: new HarmonyMethod(typeof(RuntimeChecks), nameof(SkipInference)));
        harmony.Patch(AccessTools.Method(typeof(MainMenuUI), "LoadCustomContentDefinitions"),
            postfix: new HarmonyMethod(typeof(RuntimeChecks), nameof(Run)));
    }

    private static bool SkipInference() => false;
    private static T Field<T>(object obj, string name) =>
        (T)AccessTools.Field(obj.GetType(), name).GetValue(obj);

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        File.AppendAllText(report, "PASS " + message + "\n");
    }

    private static async Task Frames(int count = 3)
    {
        while (count-- > 0)
            await Task.Yield();
    }

    private static async void Run(MainMenuUI __instance, Task __result)
    {
        try
        {
            await __result;
            var timer = Stopwatch.StartNew();
            while (Field<List<string>>(__instance, "customContentErrors") != null)
            {
                if (timer.Elapsed.TotalSeconds > 30)
                    throw new TimeoutException("Menu did not finish loading definitions.");
                await Task.Yield();
            }
            await Frames();
            await Exercise(__instance);
            File.AppendAllText(report, "ALL CHECKS PASSED\n");
            Application.Quit(0);
        }
        catch (Exception ex)
        {
            File.AppendAllText(report, "FAILED " + ex + "\n");
            Application.Quit(2);
        }
    }

    private static async Task Exercise(MainMenuUI menu)
    {
        var selector = menu.characterSelectionUI;
        Transform root = selector.transform;
        Transform parent = root.parent;
        const string panelName = "Character Selection List";
        var sample = Definition.loaded.Values.First();
        int initial = root.childCount;
        Check(parent.Find(panelName) == null, "Startup does not construct hidden controls.");
        Definition Load(string name)
        {
            var definition = new Definition
            {
                characterFieldGameObject = root.GetChild(0).gameObject,
                characterSelectionUI = selector, customContentName = name,
                assets = sample.assets, allowedSexes = sample.allowedSexes
            };
            definition.Load();
            return definition;
        }

        for (int i = 0; i < 100; i++)
        {
            Load($"Trial {i:D3}");
            if (i % 25 == 0)
                await Frames(1);
        }
        Check(parent.Find(panelName) == null, "100 hidden additions created no list or buttons.");
        selector.SetIndex(root.childCount - 1);
        Field<Button>(menu, "newGameButton").onClick.Invoke();
        await Frames(6);
        var panel = (RectTransform)parent.Find(panelName);
        Check(panel != null && panel.gameObject.activeInHierarchy, "New Game opens the list.");
        var controller = selector.GetComponents<MonoBehaviour>().Single(b => b.GetType().Name == "CharacterSelectionListController");
        var scroll = panel.GetComponentInChildren<ScrollRect>();
        var input = panel.GetComponentInChildren<TMP_InputField>();
        var title = panel.Find("Character List Title").GetComponent<TextMeshProUGUI>();
        var playerName = Field<TMP_InputField>(menu, "nameInputField");
        var content = scroll.content;
        var ids = content.GetComponentsInChildren<Button>(true).Select(b => b.GetInstanceID()).ToArray();
        Button[] Active() => content.GetComponentsInChildren<Button>();
        string Name(Button b) => b.GetComponentInChildren<TextMeshProUGUI>().text;
        Image Icon(Button b) => b.transform.Find("Character Sprite").GetComponent<Image>();
        bool Highlight(Button b) => b.transform.Find("Selected").GetComponent<Image>().color.a > 0;
        Button Named(string name) => Active().Single(b => Name(b) == name);
        Check(Highlight(Named("Trial 099")) && Active().All(b => Name(b).Length != 0),
            "Opening on the last character reveals it without any blank buttons.");
        selector.SetIndex(0);
        await Frames();
        Check(ids.Length <= Mathf.CeilToInt(scroll.viewport.rect.height / 67f) + 1
            && title.text == $"Characters ({initial + 100})",
            $"{initial + 100} characters use just {ids.Length} row buttons.");
        var corners = new Vector3[4];
        panel.GetWorldCorners(corners);
        var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
        var canvasRect = (RectTransform)canvas.transform;
        var left = canvasRect.InverseTransformPoint(corners[0]).x;
        File.AppendAllText(report, $"Canvas {canvasRect.rect}, panel left {left}, viewport {scroll.viewport.rect}\n");
        Check(left >= canvasRect.rect.xMin && parent.InverseTransformPoint(corners[2]).x <= ((RectTransform)parent).rect.xMin,
            "The panel fits inside the canvas and stays left of character creation.");
        Check(input != playerName && input.textComponent.font == playerName.textComponent.font
            && !input.richText, "Search uses the name field style and plain text.");
        input.ActivateInputField();
        await Frames();
        Check(input.isFocused && input.textViewport.Find("Caret") != null && input.placeholder.enabled,
            "The search caret and placeholder work on the first opening.");
        input.DeactivateInputField();
        string first = root.GetChild(0).GetComponent<CharacterField>().defaultCharacterName;
        var firstIcon = Icon(Named(first)).sprite;
        Check(Highlight(Named(first)) && firstIcon != null, "Initial native character has a sprite and highlight.");
        var probe = (Func<bool>)AccessTools.Method(controller.GetType(), "HasNameChanges")
            .CreateDelegate(typeof(Func<bool>), controller);
        var icons = (Action)AccessTools.Method(controller.GetType(), "RefreshIcons")
            .CreateDelegate(typeof(Action), controller);
        var tick = (Action)AccessTools.Method(controller.GetType(), "LateUpdate")
            .CreateDelegate(typeof(Action), controller);
        void IdlePass()
        {
            tick();
            if (probe())
                throw new Exception("Idle roster is unexpectedly dirty.");
            icons();
        }
        for (int i = 0; i < 10; i++)
            IdlePass();
        var timer = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            IdlePass();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        timer.Stop();
        File.AppendAllText(report, $"1,000 idle controller, roster and icon checks used {bytes} managed bytes in {timer.Elapsed.TotalMilliseconds:F2} ms.\n");
        Check(bytes == 0, "Warmed-up idle checks allocate no managed memory.");
        Definition.loaded.Add(first, sample);
        await Task.Delay(320);
        await Frames();
        Check(Icon(Named(first)).sprite == firstIcon, "A custom definition cannot replace a native namesake's icon.");
        Definition.loaded.Remove(first);
        playerName.text = "Testname";
        Named(first).onClick.Invoke();
        Check(playerName.text == "Testname", "Clicking the current row preserves a typed player name.");

        input.text = "  tRIaL 09 ";
        await Frames();
        Check(title.text == $"Characters (10/{initial + 100})" && Active().All(b => Name(b).StartsWith("Trial 09")),
            "Trimmed case-insensitive search keeps only matching rows.");
        scroll.verticalNormalizedPosition = 0;
        await Frames();
        var last = Named("Trial 099");
        Check(Icon(last).sprite == sample.assets.smallSprite, "Last custom row is reachable and displays the small sprite.");
        last.onClick.Invoke();
        await Frames();
        Check(selector.GetSelected().transform == root.GetChild(root.childCount - 1) && Highlight(last),
            "A scrolled, filtered click selects the correct native character.");
        input.text = "Nothing matches this";
        await Frames();
        Check(Active().Length == 0 && content.anchoredPosition.y == 0, "An empty search result has no stale rows or scroll.");
        input.text = "";
        await Frames();
        Field<Button>(selector, "leftButton").onClick.Invoke();
        await Frames();
        Check(Highlight(Named("Trial 098")) && content.anchoredPosition.y > 0, "Native arrows reveal and highlight a distant row.");
        float position = content.anchoredPosition.y;
        var stale = Named("Trial 098");
        var press = new PointerEventData(EventSystem.current) { pointerPress = stale.gameObject, eligibleForClick = true };
        ExecuteEvents.Execute(stale.gameObject, press, ExecuteEvents.pointerDownHandler);
        Definition.loaded["Trial 098"].Unload();
        stale.onClick.Invoke();
        Check(selector.GetSelected().transform == root.GetChild(0), "A click on a removed field cannot select its replacement.");
        var edited = Load("Edited");
        await Frames();
        Check(!press.eligibleForClick && content.anchoredPosition.y == position && Named("Edited") != null,
            "Same-count replacement cancels an outstanding press and preserves scroll.");
        input.text = "edited";
        await Frames();
        var oldField = root.GetChild(root.childCount - 1);
        edited.Unload();
        edited = Load("Edited");
        await Frames();
        Named("Edited").onClick.Invoke();
        Check(oldField == null && selector.GetSelected().transform == root.GetChild(root.childCount - 1)
            && input.text == "edited", "Same-name replacement retains search and binds the new field.");

        var current = selector.GetSelected().GetComponent<CharacterField>();
        current.defaultCharacterName = "Renamed";
        await Task.Delay(380);
        await Frames();
        Check(Active().Length == 0, "A silent in-place rename removes a filtered result.");
        current.defaultCharacterName = "Edited";
        edited.assets = new CharacterAssetPack { downSprite = sample.assets.leftSprite };
        await Task.Delay(380);
        await Frames();
        Check(Icon(Named("Edited")).sprite == sample.assets.leftSprite, "Missing small art falls back to the live directional sprite.");
        edited.assets.smallSprite = sample.assets.upSprite;
        await Task.Delay(380);
        await Frames();
        Check(Icon(Named("Edited")).sprite == sample.assets.upSprite, "In-place art changes update the visible row.");
        Sprite temporary = UnityEngine.Object.Instantiate(sample.assets.smallSprite);
        edited.assets.smallSprite = temporary;
        await Task.Delay(350);
        await Frames();
        Check(Icon(Named("Edited")).sprite == temporary, "A replacement sprite binds without rebuilding the list.");
        UnityEngine.Object.Destroy(temporary);
        await Task.Delay(350);
        await Frames();
        Check(Icon(Named("Edited")).sprite == sample.assets.leftSprite, "Destroyed sprites revert to the alternate artwork.");

        var editor = CustomPlayerCharacterDefinitionEditorUI.Instance;
        editor.Open();
        await Frames();
        Check(!panel.gameObject.activeSelf, "Opening the native editor deactivates the whole list.");
        edited.Unload();
        Load("Edited Again");
        AccessTools.Method(editor.GetType(), "Close").Invoke(editor, null);
        await Frames();
        Check(panel.gameObject.activeSelf && input.text == "edited" && Named("Edited Again") != null,
            "Closing the editor refreshes edited names and preserves the filter.");

        Field<Button>(menu, "backButton").onClick.Invoke();
        await Frames();
        Check(!panel.gameObject.activeSelf, "Back hides the panel.");
        Field<System.Collections.IDictionary>(controller, "builtInSprites").Clear();
        AccessTools.Method(controller.GetType(), "RebuildRows").Invoke(controller, null);
        Field<Button>(menu, "newGameButton").onClick.Invoke();
        await Frames();
        input.text = "";
        await Frames();
        Check(Icon(Named(first)).sprite != null && ids.SequenceEqual(content.GetComponentsInChildren<Button>(true)
            .Select(b => b.GetInstanceID())), "Return to menu restores icons and reuses all original buttons.");
        for (int i = 0; i <= 20; i++)
        {
            scroll.verticalNormalizedPosition = 1f - i / 20f;
            await Frames(2);
            int firstVisible = Mathf.Max(0, Mathf.FloorToInt((content.anchoredPosition.y - 4) / 67f));
            int end = Mathf.Min(root.childCount, Mathf.CeilToInt((content.anchoredPosition.y + scroll.viewport.rect.height - 4) / 67f));
            for (int index = firstVisible; index < end; index++)
                Named(root.GetChild(index).GetComponent<CharacterField>().defaultCharacterName);
            foreach (var button in Active())
            {
                int index = Mathf.RoundToInt((-((RectTransform)button.transform).anchoredPosition.y - 4f) / 67f);
                if (Name(button) != root.GetChild(index).GetComponent<CharacterField>().defaultCharacterName)
                    throw new Exception("Row content does not match native slot " + index);
            }
        }
        Check(Active().Length > 0 && content.childCount == ids.Length, "Scrolling end to end reuses the pool and keeps names in native order.");
        var target = root.GetChild(root.childCount - 1);
        var moved = Named(target.GetComponent<CharacterField>().defaultCharacterName);
        target.SetSiblingIndex(1);
        moved.onClick.Invoke();
        Check(selector.GetSelected().transform == target, "A reordered row uses its live sibling index before the next refresh.");
        await Frames();
        scroll.verticalNormalizedPosition = 1;
        await Frames();
        Check(Highlight(Named("Edited Again")), "Reordering refreshes the row order and highlight.");
        target.SetAsLastSibling();
        await Frames();
        scroll.verticalNormalizedPosition = 0;
        await Frames();
        foreach (var entry in Definition.loaded.Values.Where(d => d != sample).ToArray())
            entry.Unload();
        await Frames();
        Check(title.text == $"Characters ({initial})" && Active().All(b => !Name(b).StartsWith("Trial"))
            && content.anchoredPosition.y <= Mathf.Max(0, content.rect.height - scroll.viewport.rect.height) + 0.1f,
            "Bulk removal clamps scrolling and clears stale rows.");
        UnityEngine.Object.Destroy(controller);
        await Frames();
        Check(parent.Find(panelName) == null, "Destroying the controller cleans up its sibling panel.");
    }
}
