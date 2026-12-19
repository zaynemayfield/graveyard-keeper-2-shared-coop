using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Netcode;

public sealed partial class GameplayProbe
{
    private static bool holdOperatorTestSave, operatorSaveHookInstalled;
    private static string holdQuestStep;
    private static bool questStepHookInstalled;
    private static bool AllowOperatorTestSave() => !holdOperatorTestSave;
    private static bool AllowQuestStep(string __0) => __0 != holdQuestStep;

    private static string ServerOperator(string[] args)
    {
        var operators = T("GK2Coop.CoopServerOperators");
        var optionType = T("GK2Coop.CoopWorldSettings").GetNestedType("Option", BindingFlags.NonPublic);
        var net = NetworkManager.Singleton;
        switch (args[1])
        {
            case "state":
                return "OP available=" + operators.GetProperty("Available", Flags).GetValue(null) +
                    " operator=" + operators.GetProperty("IsOperator", Flags).GetValue(null);
            case "draft-length":
                return "OP draft-length=" + Convert.ToString(G(T("GK2Coop.CoopPauseEntry"), "pairingDraft")).Length;
            case "permissions":
                return "OP permissions=" + Convert.ToInt32(G(operators, "Access"));
            case "item-feedback":
                return "OP feedback=" + G(operators, "ItemGrantFeedback");
            case "inventory-item-slots":
                var items = MainGame.PlayerData.inventory.Data.Inventory.Where(item => item.id == args[2]).ToArray();
                return $"OP count={items.Sum(item => item.Count)} slots={items.Length} unique={items.Select(item => item.UniqueId).Distinct().Count()}";
            case "rusty-equipment":
            {
                var player = MainGame.PlayerData;
                var bag = player.inventory;
                var belt = player.toolBeltInventory;
                if (args[2] == "fixture")
                {
                    var definition = GameBalance.Me.GetData<ItemDef>(args[3]);
                    foreach (var inventory in new[] { bag, belt })
                        foreach (var gear in inventory.Data.Inventory.Where(item => item.Definition?.type == definition.type).ToArray())
                            inventory.RemoveItemFromInventoryByUID(gear);
                    if (!bag.AddItemToInventory(new Item(definition.id))) throw new InvalidOperationException("Test backpack is full.");
                    if (args.Length > 4)
                    {
                        var replacement = new Item(args[4]);
                        if (args.Length > 5 && args[5] == "belt") player.EquipItem(replacement);
                        else if (!bag.AddItemToInventory(replacement)) throw new InvalidOperationException("Test backpack is full.");
                    }
                    return "RUSTY fixture ready";
                }
                var item = bag.Data.Inventory.First(gear => gear.id == args[3]);
                var holder = new UnityEngine.GameObject("Rusty Equipment Test", typeof(UnityEngine.RectTransform));
                holder.SetActive(false);
                var window = LazyBearTechnology.LazyUI.GetWindow<UIContextMenuWindow>();
                try
                {
                    var cell = holder.AddComponent<UIItemCell>();
                    typeof(UIItemCell).GetField("displayingItem", Flags).SetValue(cell, item);
                    new PlayerInventoryUIItemOpHandler(player).OnPlayerInvItemPressed2(cell);
                    var options = ((UIContextMenuWindowData)G(window, "data")).Options;
                    var destroy = options.Single(entry => entry.name == LazyBearTechnology.LLBase.L("ui_destroy"));
                    if (destroy.enabled && args[2] == "destroy")
                    {
                        if (args.Length > 4) bag.Data.RemoveItemFromInventoryById(args[4], 1);
                        destroy.callback();
                    }
                    return $"RUSTY enabled={destroy.enabled} remaining={bag.Data.GetTotalCountInInventory(item.id)} protectedDefinition={item.Definition.CanNotBeDestroyed}";
                }
                finally
                {
                    if (window.IsShown) window.Close();
                    UnityEngine.Object.Destroy(holder);
                }
            }
            case "header-close":
            {
                var closeButton = (UnityEngine.UI.Button)(args[2] switch
                {
                    "main" => G(G(G(T("GK2Coop.CoopMenu"), "gameUi"), "Panel"), "close"),
                    "status" => G(T("GK2Coop.CoopProgressWindow"), "close"),
                    _ => G(G(T("GK2Coop.CoopPauseEntry"), "panel"), "close")
                });
                if (closeButton == null || !closeButton.gameObject.activeInHierarchy || !closeButton.IsInteractable()) return "OP header close unavailable";
                UnityEngine.Canvas.ForceUpdateCanvases();
                var rect = (UnityEngine.RectTransform)closeButton.transform;
                var canvas = closeButton.GetComponentInParent<UnityEngine.Canvas>().rootCanvas;
                var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                {
                    position = UnityEngine.RectTransformUtility.WorldToScreenPoint(
                        canvas.renderMode == UnityEngine.RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                        rect.TransformPoint(rect.rect.center))
                };
                var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                UnityEngine.EventSystems.EventSystem.current.RaycastAll(pointer, hits);
                bool hit = hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(rect);
                if (hit && args.Length > 3 && args[3] == "click")
                    T("GK2Coop.GameUi").GetMethod("ClickForTest", Flags).Invoke(null, new object[] { closeButton });
                return "OP header close clickable=" + hit;
            }
            case "story-feedback":
                return "OP feedback=" + G(operators, "StoryFeedback");
            case "f4":
                return "OP story hotkey=" + T("GK2Coop.CoopPauseEntry").GetMethod("ToggleStoryRecovery", Flags).Invoke(null, null);
            case "marker-feedback":
                return "OP feedback=" + G(operators, "MarkerFeedback");
            case "harvest-check":
                var harvestSession = T("GK2Coop.CoopSession");
                ulong acting = ((ulong[])G(harvestSession, "PlayingIds")).Single(id =>
                    (string)harvestSession.GetMethod("NameFor", Flags).Invoke(null, new object[] { id }) == args[3]);
                var target = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                if (target == null) return "HARVEST host target missing";
                var actor = (PlayerData)T("GK2Coop.CoopDropSync").GetMethod("ResolvePlayerDataFor", Flags).Invoke(null, new object[] { acting });
                var worker = (PlayerController)T("GK2Coop.CoopToolSync").GetMethod("ResolveController", Flags).Invoke(null, new object[] { actor });
                string scene = (string)T("GK2Coop.CoopSceneSync").GetMethod("SceneOf", Flags).Invoke(null, new object[] { acting });
                return $"HARVEST guestScene={scene} workScene={target.WorldId} pos={actor?.position.Value} range={(actor == null ? -1f : UnityEngine.Vector3.Distance(actor.position.Value, target.Position)):F2} interactable={target.IsInteractable} hp={target.HpComponent.Hp}/{target.HpComponent.MaxHpValue} tool={worker?.GetToolForWorkOnCraft(target, null)?.id} mastery={worker?.GetMasteryLevelForTalentBranch(target.Definition.talent)}/{target.Definition.MasteryLock}";
            case "marker-rules":
                var built = (IDictionary)T("GK2Coop.CoopStoryMarkers").GetMethod("BuildRules", Flags).Invoke(null, null);
                return string.Join("\n", built.Keys.Cast<object>()
                    .Select(key => (Key: key, Rule: built[key], Finishes: (System.Collections.Generic.IEnumerable<string>)G(built[key], "RetirementQuests")))
                    .Where(entry => entry.Finishes.Any())
                    .Select(entry => "RULE " + entry.Key + " finishes=" + string.Join(",", entry.Finishes) +
                        " quests=" + string.Join(",", (System.Collections.Generic.IEnumerable<string>)G(entry.Rule, "Quests"))));
            case "marker-fixture":
            case "marker-state":
                var wgo = MainGame.WorldData.GetWgoDataByCustomTag(args[2]) ?? MainGame.WorldData.GetWgoDataList(args[2]).Single();
                if (args[1] == "marker-fixture")
                {
                    // Reproduce a cue left ahead of the native events on this isolated copy.
                    wgo.Events.Insert(0, new InteractionEvent(args[3], isFake: true));
                    Call(wgo, "NotifyInteractionEventChanged");
                    if (args.Length > 4)
                    {
                        var journal = MainGame.Instance.GameSave.questSystemData.questCollection.questsCache;
                        foreach (string questId in args[4].Split(','))
                            journal[questId].status = (QuestStatus)Enum.Parse(typeof(QuestStatus), args[5]);
                    }
                }
                var hint = wgo.PeekFirstAddedEvent();
                var hud = NetworkManager.Singleton?.IsHost == true ? null : LazyBearTechnology.LazyUI.Get<HUD>();
                return "MARKER eligible=" + typeof(HUD).GetMethod("HasWorkInteractionEvent", Flags).Invoke(null, new[] { wgo }) +
                    " event=" + hint?.str + " tracked=" + (((IDictionary)G(hud, "trackedWorkEventTargets"))?.Contains(wgo.UniqueId) == true);
            case "story-landing":
                var share = T("GK2Coop.CoopSceneShare");
                object landing = G(share, "lastCompletedLanding");
                return "OP landing=" + G(share, "CanRegroupParty") + " scene=" + G(landing, "Scene") + " at=" + G(landing, "Position");
            case "story-regroup-pending":
                return "OP regroup pending=" + (G(T("GK2Coop.CoopPartyTools"), "pendingRegroup") != null);
            case "story-viewing":
                var sceneShare = T("GK2Coop.CoopSceneShare");
                return "OP viewing=" + (Equals(G(sceneShare, "StoryOwnsScreen"), true) ||
                    Equals(G(sceneShare, "ReplayTransitionPending"), true));
            case "story-action":
                return "OP sent=" + operators.GetMethod(args[2], Flags).Invoke(null, null);
            case "story-leader-without-permission":
                var leaderAction = operators.GetNestedType("Action", BindingFlags.NonPublic);
                return "OP sent=" + operators.GetMethod("Send", Flags).Invoke(null, new[] {
                    Enum.Parse(leaderAction, "AssignStoryLeader"), G(operators, "clientKey"), 0, 0, ulong.Parse(args[2]), "" });
            case "recover-quest":
                return "OP sent=" + operators.GetMethod("RecoverQuest", Flags).Invoke(null, new object[] {
                    args[2], QuestStatus.InProgress });
            case "story-without-permission":
                // Exercise the server's real permission check via an authenticated request.
                var storyAction = operators.GetNestedType("Action", BindingFlags.NonPublic);
                return "OP sent=" + operators.GetMethod("Send", Flags).Invoke(null, new[] {
                    Enum.Parse(storyAction, args[2]), G(operators, "clientKey"),
                    args.Length > 3 ? (int)QuestStatus.InProgress : 0, 0, 0ul, args.Length > 3 ? args[3] : "" });
            case "record-missed-objective":
                if (net?.IsHost != true) throw new InvalidOperationException("Use the private server for this fixture.");
                var check = MainGame.Instance.GameSave.questSystemData.questCollection.questsCache[args[2]].Definition.finishCheck;
                if (!questStepHookInstalled)
                {
                    PatchTestPrefix(typeof(QuestSystemData).GetMethod("CompleteQuest", Flags), nameof(AllowQuestStep));
                    questStepHookInstalled = true;
                }
                holdQuestStep = args[2];
                try { GlobalEventsSystem.FireTrigger(check.triggerType, check.triggerId); }
                finally { holdQuestStep = null; }
                return "OP observed missed objective " + args[2];
            case "item-field":
                var itemPanel = G(T("GK2Coop.CoopPauseEntry"), "panel");
                var itemField = List(itemPanel, "items").Cast<object>().Single(field => G(field, "Input") != null);
                Call(G(itemField, "Input"), "SetTextWithoutNotify", args[2]);
                itemField.GetType().GetField("Typed", Flags).SetValue(itemField, args[2]);
                return "OP item field filled";
            case "keep-resolution":
                // The game otherwise alternates between its saved desktop size and the probe's
                // small quiet-mode window during the screenshots and button presses.
                var probe = UnityEngine.Object.FindFirstObjectByType<GameplayProbe>();
                probe.quiet = false;
                return "OP using game resolution";
            case "click":
                var activePanel = G(T("GK2Coop.CoopPauseEntry"), "panel");
                var button = Call(activePanel, "FindButton", args[2]);
                if (button == null) return "OP no button " + args[2];
                Call(G(button, "onClick"), "Invoke");
                return "OP chose " + args[2];
            case "pair":
            case "paste-pair":
                string folder = Environment.GetEnvironmentVariable("GK2COOP_TEST_SAVE_FOLDER");
                if (string.IsNullOrEmpty(folder)) throw new InvalidOperationException("A private save folder is required.");
                string pairing = Path.Combine(folder, "pairing-test.txt");
                string code = File.ReadAllText(pairing).Trim();
                File.Delete(pairing);
                if (args[1] == "paste-pair")
                {
                    // Use the same text handoff as the controller keyboard. The disposable
                    // background game cannot take physical keyboard focus.
                    var field = PairingField();
                    field.GetType().GetField("Typed", Flags).SetValue(field, code);
                    return "OP pairing field filled";
                }
                return "OP sent=" + operators.GetMethod("Pair", Flags).Invoke(null, new object[] { code });
            case "save":
                return "OP sent=" + operators.GetMethod("Save", Flags).Invoke(null, null);
            case "stop":
                return "OP sent=" + operators.GetMethod("Stop", Flags).Invoke(null, null);
            case "hold-save":
                if (net?.IsHost != true) throw new InvalidOperationException("Use the private server for this fixture.");
                if (!operatorSaveHookInstalled)
                {
                    PatchTestPrefix(T("GK2Coop.CoopDedicatedHost").GetMethod("TrySave", Flags), nameof(AllowOperatorTestSave));
                    operatorSaveHookInstalled = true;
                }
                holdOperatorTestSave = bool.Parse(args[2]);
                return "OP hold-save=" + holdOperatorTestSave;
            case "option":
                return "OP sent=" + operators.GetMethod("SetOption", Flags).Invoke(null, new[] {
                    Enum.Parse(optionType, args[2]), (object)int.Parse(args[3]) });
            case "stack":
                return "OP sent=" + operators.GetMethod("SetStack", Flags).Invoke(null, new object[] {args[2], int.Parse(args[3])});
            case "force-option":
                // Exercise the server check independently of the client's disabled settings.
                var actionType = operators.GetNestedType("Action", BindingFlags.NonPublic);
                object key = operators.GetField("clientKey", Flags).GetValue(null) ?? new byte[32];
                return "OP sent=" + operators.GetMethod("Send", Flags).Invoke(null, new[] {
                    Enum.Parse(actionType, "Setting"), key, (object)Convert.ToInt32(Enum.Parse(optionType, args[2])),
                    int.Parse(args[3]), 0ul, "" });
            case "kick":
                var session = T("GK2Coop.CoopSession");
                var playing = (ulong[])session.GetProperty("PlayingIds", Flags).GetValue(null);
                ulong guest = playing.Single(id => id != net.LocalClientId &&
                    (string)session.GetMethod("NameFor", Flags).Invoke(null, new object[] { id }) == args[2]);
                return "OP sent=" + operators.GetMethod("Kick", Flags).Invoke(null, new object[] { guest });
            case "give-items":
            case "give-without-permission":
                var roster = T("GK2Coop.CoopSession");
                ulong recipient = args[2] == "@self" ? net.LocalClientId :
                    ((ulong[])roster.GetProperty("PlayingIds", Flags).GetValue(null)).Single(
                        id => (string)roster.GetMethod("NameFor", Flags).Invoke(null, new object[] { id }) == args[2]);
                int quantity = int.Parse(args[4]);
                if (args[1] == "give-items")
                    return "OP sent=" + operators.GetMethod("GiveItems", Flags).Invoke(null, new object[] { recipient, args[3], quantity });
                var action = operators.GetNestedType("Action", BindingFlags.NonPublic);
                byte[] operatorKey = (byte[])G(operators, "clientKey");
                return "OP sent=" + operators.GetMethod("Send", Flags).Invoke(null, new object[] {
                    Enum.Parse(action, "GiveItems"), operatorKey, 0, quantity, recipient, args[3] });
            case "menu":
                var menu = T("GK2Coop.CoopPauseEntry");
                var page = menu.GetNestedType("Page", BindingFlags.NonPublic);
                menu.GetField("open", Flags).SetValue(null, true);
                menu.GetMethod("OpenPage", Flags).Invoke(null, new[] { Enum.Parse(page, args[2]) });
                return "OP menu opened";
            default: throw new InvalidOperationException("Unknown operator test action");
        }
    }

    private static object PairingField() =>
        List(G(T("GK2Coop.CoopPauseEntry"), "panel"), "items").Cast<object>()
            .Single(item => Convert.ToString(G(G(item, "Input"), "contentType")) == "Password");
}
