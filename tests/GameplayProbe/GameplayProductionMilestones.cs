using System;
using System.Linq;

public sealed partial class GameplayProbe
{
    private static string ProductionMilestones(string[] args)
    {
        var type = T("GK2Coop.CoopProductionMilestones");
        var track = type.GetNestedType("Track", Flags);
        if (args[1] == "state")
        {
            var counts = Enum.GetValues(track).Cast<object>().Where(value => value.ToString() != "Count")
                .Select(value => value + "=" + type.GetMethod("Count", Flags).Invoke(null, new[] { value }) +
                    ":" + type.GetMethod("Rate", Flags).Invoke(null, new[] { value }));
            return $"PRODUCTION installed={G(type, "installed")} " + string.Join(" ", counts);
        }
        if (args[1] == "seed")
        {
            if (!Unity.Netcode.NetworkManager.Singleton.IsHost) return "PRODUCTION seed refused";
            var value = Enum.Parse(track, args[2]);
            string key = (string)type.GetMethod("Key", Flags).Invoke(null, new[] { value });
            MainGame.Instance.GameSave.playerData.SetResWithoutSystemsCheck(key, int.Parse(args[3]));
            type.GetField("dirty", Flags).SetValue(null, true);
            return "PRODUCTION seeded " + args[2];
        }
        var station = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
        var craft = station.CraftComponent;
        var job = craft.CurrentCraftElement;
        if (job == null) return "PRODUCTION no job";
        switch (args[1])
        {
            case "manual":
            {
                int total = args.Length > 4 ? int.Parse(args[4]) : 100;
                typeof(CraftElementBase).GetField("totalProgressTicks", Flags).SetValue(job, total);
                int before = job.ProgressTicks;
                for (int i = 0; i < int.Parse(args[3]); i++) craft.UpdateManual(1);
                return $"PRODUCTION work={job.ProgressTicks - before} zombie={station.Worker is ZombieWgoData}";
            }
            case "timed":
            {
                int total = args.Length > 3 ? int.Parse(args[3]) : 100;
                typeof(CraftElementBase).GetField("totalProgressTicks", Flags).SetValue(job, total);
                typeof(CraftComponent).GetField("autoCraftTickDuration", Flags).SetValue(craft, 1f);
                typeof(CraftComponent).GetField("currentAutoCraftTickTime", Flags).SetValue(craft, 0f);
                int before = job.ProgressTicks;
                craft.Update(4f);
                return $"PRODUCTION timed={job.ProgressTicks - before} auto={craft.IsAutoCraftable}";
            }
            default: throw new ArgumentException("Unknown production probe.");
        }
    }
}
