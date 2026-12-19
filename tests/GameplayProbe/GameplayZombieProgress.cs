using System;
using System.Linq;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string ZombieProgress(string[] args)
    {
        if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "SessionSaveFolder"))))
            throw new InvalidOperationException("A private test save is required.");
        var system = MainGame.ZombieSystemData;
        var player = MainGame.PlayerData;
        var op = T("GK2Coop.CoopServerOperators");
        if (args[1] == "fixture")
        {
            if (!NetworkManager.Singleton.IsHost) throw new InvalidOperationException("Only the test host creates fixtures.");
            Vector3 anchor = player.position.Value + Vector3.right;
            string scene = player.currentGameSceneId;
            var body = GameBalance.Me.GetData<BodyDef>("body_zombie_test_5").GenerateItem();
            var skull = GameBalance.Me.itemDefs.First(def => def.redSkulls > 0 && def.itemGroupIds.Contains("bodypart"));
            body.Inventory.Add(new Item(skull.id, 20));
            var worker = system.CreateZombieDrop("zombie", anchor, scene, body, name: "Moss Fixture");
            worker.SetName("Moss Fixture", false);
            system.PutZombieFromStoreToGameScene(worker.UniqueId, scene, anchor);
            var knowledge = MainGame.Instance.GameSave.knowledgeSystem;
            var choice = GameBalance.Me.talentLevelUpDefs.First(def => def.isZombiePerk && !def.availableAtStart &&
                worker.GetTalentBranch(def.talentId) != null && worker.IsParentsUnlockedForTalentLevelUp(def) &&
                def.techRed + def.techGreen + def.techBlue > 0);
            knowledge.hiddenTalentLevelUps.Remove(choice.id);
            knowledge.unknownTalentLevelUps.Remove(choice.id);
            return $"ZOMBIE-FIXTURE id={worker.UniqueId.Id} talent={choice.id} cost={choice.techRed}/{choice.techGreen}/{choice.techBlue}";
        }
        if (args[1] == "field")
        {
            var panel = G(T("GK2Coop.CoopPauseEntry"), "panel");
            var fields = List(panel, "items").Cast<object>().Where(item => G(item, "Input") is Component input && input.gameObject.activeInHierarchy).ToArray();
            for (int index = 0; index < args.Length - 2; index++)
            {
                Call(G(fields[index], "Input"), "SetTextWithoutNotify", args[index + 2]);
                fields[index].GetType().GetField("Typed", Flags).SetValue(fields[index], args[index + 2]);
            }
            return "ZOMBIE fields entered";
        }
        if (args[1] == "feedback") return "ZOMBIE feedback=" + G(op, "ZombieGrantFeedback");
        if (args[1] == "submit")
        {
            var panel = G(T("GK2Coop.CoopPauseEntry"), "panel");
            var item = List(panel, "items").Cast<object>().Single(entry => G(entry, "Shown") as string == "Grant zombie points" && G(entry, "Button") != null);
            var button = (UnityEngine.UI.Button)G(item, "Button");
            if (button.IsInteractable()) button.onClick.Invoke();
            return $"ZOMBIE grant button enabled={button.IsInteractable()} clicked={G(item, "Clicked")}";
        }
        var zombie = system.GetZombie(SGuid.Parse(args[2]));
        if (zombie == null) return "ZOMBIE missing";
        switch (args[1])
        {
            case "grant":
                return "ZOMBIE sent=" + op.GetMethod("GrantZombiePoints", Flags).Invoke(null,
                    new object[] { args[2], int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]) });
            case "grant-request":
                return "ZOMBIE sent=" + op.GetMethod("Send", Flags).Invoke(null, new object[] {
                    Enum.Parse(op.GetNestedType("Action", Flags), "GrantZombiePoints"), G(op, "clientKey"),
                    int.Parse(args[3]), int.Parse(args[4]), ulong.Parse(args[5]), args[2] });
            case "near":
                if (player.currentGameSceneId != zombie.WorldId) return "ZOMBIE different scene";
                MainGame.PlayerController.SetPosition(zombie.Position + Vector3.back);
                return "ZOMBIE near";
            case "open":
                LazyUI.GetWindow<UIZombieWorkerWindow>().Open(new UIZombieWorkerWindowData(zombie));
                return "ZOMBIE window opened";
            case "pickup":
                system.PutZombieFromGameSceneToStoreForPlayer(player, zombie);
                return "ZOMBIE picked up";
            case "place":
                system.PutZombieFromStoreToGameSceneFromPlayer(player, zombie.ZombieItem, player.currentGameSceneId, player.position.Value + Vector3.right);
                return "ZOMBIE placed";
        }
        var talent = GameBalance.Me.GetData<TalentLevelUpDef>(args[3]);
        if (args[1] == "wire")
        {
            var sync = T("GK2Coop.CoopZombieProgress");
            object progress;
            if (NetworkManager.Singleton.IsHost)
            {
                var snapshot = sync.GetMethod("Capture", Flags).Invoke(null, new object[] { zombie });
                var serializer = T("GK2Coop.CoopGameSerializer");
                var packed = serializer.GetMethod("Serialize", Flags).Invoke(null, new[] { snapshot });
                progress = serializer.GetMethod("Deserialize", Flags).Invoke(null, new[] { snapshot.GetType(), packed });
            }
            else progress = ((System.Collections.IDictionary)G(sync, "received"))[zombie.UniqueId];
            if (progress == null) return "ZOMBIE wire snapshot missing";
            return "ZOMBIE wire red=" + G(progress, "Red") + " branches=" + string.Join(";", List(progress, "Talents").Cast<object>()
                .Select(branch => G(branch, "Id") + "=" + G(branch, "Mastery") + "/" + string.Join(",", List(branch, "Unlocked").Cast<object>())));
        }
        if (args[1] == "buy-twice")
        {
            zombie.PurchaseTalentLevelUp(talent);
            zombie.PurchaseTalentLevelUp(talent);
        }
        var window = LazyUI.GetWindow<UIZombieWorkerWindow>();
        string visible = "closed";
        if (window?.IsShown == true && G(window, "data") is UIZombieWorkerWindowData windowData && windowData.ZombieWgoData == zombie)
        {
            visible = string.Join("/", new[] { "redSpheresLabel", "greenSpheresLabel", "blueSpheresLabel" }
                .Select(field => System.Text.RegularExpressions.Regex.Match((string)G(G(window, field), "text"), @"\d+$").Value));
        }
        var branch = zombie.GetTalentBranch(talent.talentId);
        return $"ZOMBIE points={zombie.techRed}/{zombie.techGreen}/{zombie.techBlue} bought={branch.studiedLevelUps.Count(id => id == talent.id)} " +
            $"mastery={branch.curTalentValue} state={zombie.GetLevelUpState(talent)} visible={visible} placed={system.zombieOnSceneWgoIds.Contains(zombie.UniqueId)}";
    }
}
