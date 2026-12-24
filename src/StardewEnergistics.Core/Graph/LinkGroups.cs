namespace StardewEnergistics.Core.Graph;

/// <summary>A network as the farm-wide linker sees it.</summary>
/// <param name="Id">The network's ID (unique across locations, since block IDs include the location).</param>
/// <param name="HasCore">True if the network has exactly one Computer Core.</param>
/// <param name="IsHome">True for the host's farmhouse network: it leads its group when present.</param>
/// <param name="IsOwnerHome">True for a farmhand's cabin network: it leads a group without the farmhouse.</param>
/// <param name="Virtual">A linker-only node (one owner's lane on an outdoor cable): never listed as a member.</param>
public sealed record LinkNode(string Id, bool HasCore, bool IsHome = false, bool IsOwnerHome = false, bool Virtual = false);

/// <summary>Networks joined through Network Ports. <see cref="Primary"/> is null if no member has a Core.</summary>
public sealed record LinkGroup(IReadOnlyList<string> Members, string? Primary)
{
    public bool Working => Primary != null;
}

/// <summary>
/// Joins per-location networks into farm-wide groups. A Port links the building network it sits beside
/// (inside) with the outdoor network its wire is on; every network sharing an outdoor network ends up in
/// one group. A group works if any member has a Core: storage is shared across the whole group,
/// while power stays per building (a member with its own Core runs on its own power;
/// a member without a Core, like outdoor wire, uses the group's primary network's power).
/// </summary>
public sealed class LinkGroups
{
    private readonly Dictionary<string, LinkGroup> byMember = new();

    public LinkGroups(IEnumerable<LinkNode> nodes, IEnumerable<(string A, string B)> links)
    {
        var all = nodes.GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First());
        var parent = all.Keys.ToDictionary(k => k, k => k);

        string Find(string x)
        {
            while (parent[x] != x)
                x = parent[x] = parent[parent[x]];
            return x;
        }

        foreach (var (a, b) in links)
        {
            if (!parent.ContainsKey(a) || !parent.ContainsKey(b))
                continue;
            string ra = Find(a), rb = Find(b);
            if (ra != rb)
                parent[ra] = rb;
        }

        foreach (var set in all.Keys.GroupBy(Find))
        {
            var members = set.Where(s => !all[s].Virtual).OrderBy(s => s, StringComparer.Ordinal).ToList();
            string? primary = members.Select(m => all[m])
                .Where(n => n.HasCore)
                .OrderByDescending(n => n.IsHome)
                .ThenByDescending(n => n.IsOwnerHome)
                .ThenBy(n => n.Id, StringComparer.Ordinal)
                .Select(n => n.Id)
                .FirstOrDefault();
            var group = new LinkGroup(members, primary);
            foreach (var m in members)
                byMember[m] = group;
        }
    }

    public IEnumerable<LinkGroup> All => byMember.Values.Distinct().Where(g => g.Members.Count > 0);

    /// <summary>The group a network is in (a group of one if it has no links), or null if unknown.</summary>
    public LinkGroup? GroupOf(string networkId) => byMember.TryGetValue(networkId, out var g) ? g : null;

    /// <summary>The network whose power a member uses: itself if it has a Core, else the group's primary.</summary>
    public string? PowerSourceOf(string networkId, bool hasCore) => hasCore ? networkId : GroupOf(networkId)?.Primary;
}

/// <summary>A Network Port: joins a building's network to the outdoor network (cable) it sits on.</summary>
/// <param name="Conduit">The outdoor network the Port is on.</param>
/// <param name="Building">The building network the Port leads into.</param>
/// <param name="Owner">The building's owner.</param>
/// <param name="Shares">False when the owner set the Port private.</param>
public sealed record PortLink(string Conduit, string Building, long Owner, bool Shares = true);

/// <summary>
/// Builds the farm-wide groups with players' ownership (docs/multiplayer-plan.md §4): each player's Ports on one
/// outdoor cable join that player's buildings; different players' buildings on the same cable join only when each
/// player's Ports there all share (one private Port keeps all of that player's buildings on the cable to themselves).
/// The outdoor cable itself (and anything placed on it) goes with the sharing players, or with
/// <paramref name="preferredOwner"/> (the host) when nobody shares, else the lowest owner ID.
/// </summary>
public static class FarmLinks
{
    public static LinkGroups Build(IEnumerable<LinkNode> nodes, IEnumerable<PortLink> ports, IEnumerable<(string A, string B)> otherLinks, long? preferredOwner = null)
    {
        var list = nodes.ToList();
        var links = otherLinks.ToList();
        foreach (var onCable in ports.GroupBy(p => p.Conduit))
        {
            var owners = onCable.GroupBy(p => p.Owner).OrderBy(g => g.Key).ToList();
            bool anyJoined = false;
            foreach (var mine in owners)
            {
                string lane = LaneId(onCable.Key, mine.Key);
                list.Add(new LinkNode(lane, false, Virtual: true));
                foreach (var p in mine)
                    links.Add((p.Building, lane));
                if (owners.Count == 1 || mine.All(p => p.Shares))
                {
                    links.Add((lane, onCable.Key));
                    anyJoined = true;
                }
            }
            if (!anyJoined)
            {
                long keeper = owners.Any(o => o.Key == preferredOwner) ? preferredOwner!.Value : owners[0].Key;
                links.Add((LaneId(onCable.Key, keeper), onCable.Key));
            }
        }
        return new LinkGroups(list, links);
    }

    /// <summary>The virtual node for one owner's Ports on one outdoor cable.</summary>
    public static string LaneId(string conduit, long owner) => $"{conduit}#lane{owner}";
}

/// <summary>
/// Network Ports indoors join a house and its cellar (the cellar has no outside wall for a Port): every network in the
/// cellar with a Port on it joins every network in the house above with a Port on it. A cellar network without a Core
/// then runs on the house's power, like outdoor wire.
/// </summary>
public static class CellarLinks
{
    public static IEnumerable<(string A, string B)> Edges(IEnumerable<string> housePortNetworks, IEnumerable<string> cellarPortNetworks)
    {
        var house = housePortNetworks.Distinct().ToList();
        foreach (string cellar in cellarPortNetworks.Distinct())
            foreach (string h in house)
                yield return (h, cellar);
    }
}
