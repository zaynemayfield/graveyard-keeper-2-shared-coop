using System.Collections;
using System.Linq;

public sealed partial class GameplayProbe
{
    private static string ContributionStats(string[] args)
    {
        var type = T("GK2Coop.CoopContributionStats");
        var all = (IEnumerable)type.GetMethod("CurrentRows", Flags).Invoke(null, null);
        var stat = type.GetNestedType("Stat", Flags);
        string[] labels = System.Enum.GetNames(stat);
        string range = args.Length > 1 && args[1] == "all" ? "Lifetime" : "Session";
        return string.Join("\n", all.Cast<object>().Select(row =>
        {
            string name = (string)type.GetMethod("Name", Flags).Invoke(null, new[] { row });
            var counts = G(row, range);
            var values = (int[])G(counts, "Values");
            var fish = (IDictionary)G(counts, "Fish");
            return "CONTRIBUTION " + name + " | " + string.Join(" ", values.Select((value, i) => labels[i] + "=" + value)) +
                   " | " + string.Join(" ", fish.Keys.Cast<string>().OrderBy(id => id).Select(id => id + "=" + fish[id]));
        }));
    }
}
