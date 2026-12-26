namespace StardewEnergistics.Core.Progression;

/// <summary>
/// Recipes come from reading Maru's letters, and a letter only teaches what it held when it was read. When an update
/// adds or moves a recipe to an earlier letter (the Network Port went from the fifth to the second in 0.7.3), players
/// who had already read that letter would never learn it. This works out what they are owed.
/// </summary>
public static class LetterRecipes
{
    /// <summary>Recipes in letters this player has read that they don't know, in letter order.</summary>
    public static IReadOnlyList<string> Owed(IEnumerable<TierId> lettersRead, Func<TierId, IEnumerable<string>> recipesFor, Func<string, bool> known) =>
        lettersRead.Distinct().OrderBy(t => t).SelectMany(recipesFor).Distinct().Where(r => !known(r)).ToList();
}
