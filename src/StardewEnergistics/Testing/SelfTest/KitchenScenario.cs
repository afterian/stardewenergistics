using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Multiplayer;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Menus;

namespace StardewEnergistics.Testing.SelfTest;

/// <summary>
/// The kitchen cooks from network storage: the game's cooking page, opened in a building with a powered network,
/// sees that network's cooking ingredients, spends them, and puts the rest back on close. Then the online farmhand's
/// kitchen checkout, host side (cooking ingredients only, all back on close).
/// </summary>
internal static class KitchenScenario
{
    private const string Egg = "(O)176", Wood = "(O)388", FriedEgg = "(O)194", Recipe = "Fried Egg";

    public static IEnumerable<object?> Run(SelfTestContext c)
    {
        c.Step("no network here yet: the kitchen has nothing to add");
        c.Check("an empty building has no kitchen network", c.S.Kitchen.NetworkFor(c.Loc) == null);

        c.BuildBasicNetwork();
        c.InsertDisk(c.T(1, 0), c.NewDisk(Ids.IronDisk));
        var storage = c.StorageAt(c.T(3, 0));
        c.Require("network storage found", storage != null);
        storage!.Put(ItemRegistry.Create(Egg, 3));
        storage.Put(ItemRegistry.Create(Wood, 20));
        c.Require("the building's network is found for the kitchen", c.S.Kitchen.NetworkFor(c.Loc) != null);

        bool knew = c.Player.cookingRecipes.ContainsKey(Recipe);
        if (!knew)
            c.Player.cookingRecipes.Add(Recipe, 0);
        try
        {
            c.Step("open the stove's cooking page: the network's Eggs join the fridge");
            c.CheckEqual("no Eggs carried: every Egg must come from the network", 0, c.Carried(Egg));
            c.CloseMenu();
            int w = 800 + IClickableMenu.borderWidth * 2, h = 600 + IClickableMenu.borderWidth * 2;
            var pos = Utility.getTopLeftPositionForCenteringOnScreen(w, h);
            var page = new CraftingPage((int)pos.X, (int)pos.Y, w, h, true, true, new List<IInventory>());
            c.Require("it is a cooking page", c.S.Kitchen.IsCookingPage(page));
            Game1.activeClickableMenu = page;
            yield return Wait.Until(() => c.S.Kitchen.IsAttached(page), "network storage joins the cooking page", 120);

            var contents = HarmonyLib.AccessTools.Method(typeof(CraftingPage), "getContainerContents").Invoke(page, null) as IList<Item> ?? new List<Item>();
            c.CheckEqual("the cooking page sees 3 Eggs", 3, contents.Where(i => i?.QualifiedItemId == Egg).Sum(i => i.Stack));
            c.CheckEqual("Wood isn't a cooking ingredient: it stays in storage", 20L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Wood));
            var recipe = new CraftingRecipe(Recipe, true);
            c.Check("Fried Egg can be cooked from the network", recipe.doesFarmerHaveIngredientsInInventory(contents));

            ClickableTextureComponent? button = null;
            for (int p = 0; p < page.pagesOfCraftingRecipes.Count && button == null; p++)
                foreach (var (component, r) in page.pagesOfCraftingRecipes[p])
                    if (r.name == Recipe)
                    {
                        page.currentCraftingPage = p;
                        button = component;
                        break;
                    }
            c.Require("Fried Egg is shown on the cooking page", button != null);

            c.Step("cook a Fried Egg");
            int carriedBefore = c.Carried(FriedEgg);
            c.KeepHandFree(() =>
            {
                page.receiveLeftClick(button!.bounds.Center.X, button.bounds.Center.Y);
                var held = page.heldItem;
                page.heldItem = null;
                if (held != null)
                    c.Player.addItemToInventoryBool(held);
            });
            c.CheckEqual("a Fried Egg was cooked", carriedBefore + 1, c.Carried(FriedEgg));

            c.Step("close the page: the Eggs left go back to storage");
            c.CloseMenu();
            yield return Wait.Until(() => !c.S.Kitchen.IsAttached(page), "the cooking page lets go of storage", 120);
            c.CheckEqual("2 Eggs back in storage", 2L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Egg));
            c.CheckEqual("no Eggs carried", 0, c.Carried(Egg));

            // The bug fixed in 0.7.6 for Machine Links: a used-up stack leaves the inventory with its Stack unchanged,
            // so putting items back by their old Stack duplicates them. Using the whole last stack must leave none.
            c.Step("open again and cook with the last 2 Eggs: none may come back");
            var again = new CraftingPage((int)pos.X, (int)pos.Y, w, h, true, true, new List<IInventory>());
            Game1.activeClickableMenu = again;
            yield return Wait.Until(() => c.S.Kitchen.IsAttached(again), "network storage joins the cooking page again", 120);
            var button2 = again.pagesOfCraftingRecipes.SelectMany(d => d).FirstOrDefault(kv => kv.Value.name == Recipe).Key;
            c.Require("Fried Egg is shown again", button2 != null);
            again.currentCraftingPage = Enumerable.Range(0, again.pagesOfCraftingRecipes.Count).First(i => again.pagesOfCraftingRecipes[i].ContainsKey(button2!));
            for (int i = 0; i < 2; i++)
                c.KeepHandFree(() =>
                {
                    again.receiveLeftClick(button2!.bounds.Center.X, button2.bounds.Center.Y);
                    var held = again.heldItem;
                    again.heldItem = null;
                    if (held != null)
                        c.Player.addItemToInventoryBool(held);
                });
            c.CheckEqual("3 Fried Eggs cooked in all", carriedBefore + 3, c.Carried(FriedEgg));
            c.CloseMenu();
            yield return Wait.Until(() => !c.S.Kitchen.IsAttached(again), "the cooking page lets go of storage again", 120);
            c.CheckEqual("no Eggs back in storage (nothing duplicated)", 0L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Egg));
            c.CheckEqual("still no Eggs carried", 0, c.Carried(Egg));
            c.StorageAt(c.T(3, 0))!.Put(ItemRegistry.Create(Egg, 2));

            c.Step("an online farmhand cooking in their cabin: the host's kitchen checkout");
            var home = c.S.Kitchen.NetworkFor(c.Loc)!.Value;
            var inv = c.S.CraftNet.FillCheckout(c.StorageAt(c.T(3, 0))!, c.Player, CraftNet.OriginOf(home.Loc, home.Net), cooking: true);
            c.CheckEqual("the checkout has the Eggs", 2, inv.CountId(Egg));
            c.CheckEqual("but no Wood", 0, inv.CountId(Wood));
            var left = c.S.CraftNet.EmptyCheckoutInto(c.StorageAt(c.T(3, 0))!, c.Player.UniqueMultiplayerID);
            c.CheckEqual("everything fit back", 0, left.Count);
            c.CheckEqual("the Eggs are back in storage", 2L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Egg));
        }
        finally
        {
            c.S.Kitchen.Finish();
            if (!knew)
                c.Player.cookingRecipes.Remove(Recipe);
        }
    }
}
