using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewEnergistics.Core.Storage;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Mods;

namespace StardewEnergistics.UI;

/// <summary>
/// Settings for a Chest Link, opened with the Network Wrench: the mode (Storage, Pull or Push), an item list
/// (click inventory items to add; Push sets how many of each to keep in the chest), and taking the Link off.
/// Controller: every button and backpack slot is on the snap path; A presses, X (right-click) steps amounts by 10.
/// </summary>
internal sealed class ChestLinkMenu : IClickableMenu
{
    private const int RowHeight = 56;

    private readonly ITranslationHelper i18n;
    private readonly Func<string, Texture2D> sprite;
    private readonly ModDataDictionary target;
    private readonly Action<ModDataDictionary, ChestLinkSettings> onSave;
    private readonly Action<ModDataDictionary> onRemove;
    private readonly InventoryMenu inventory;

    private ChestMode mode;
    private readonly List<ChestFilterRule> filter;

    private readonly List<(ClickableComponent Button, Action<bool> Click, string? Label, int Icon)> buttons = new();
    private Item? hoverItem;
    private bool removed;

    public ChestLinkMenu(ITranslationHelper i18n, Func<string, Texture2D> sprite, ModDataDictionary target, ChestLinkSettings settings,
        Action<ModDataDictionary, ChestLinkSettings> onSave, Action<ModDataDictionary> onRemove)
        : base(0, 0, 0, 0, showUpperRightCloseButton: true)
    {
        this.i18n = i18n;
        this.sprite = sprite;
        this.target = target;
        this.onSave = onSave;
        this.onRemove = onRemove;
        mode = settings.Mode;
        filter = settings.Filter.ToList();

        width = 12 * 64 + borderWidth * 2;
        height = 176 + ChestLinkSettings.MaxFilter * RowHeight + 3 * 64 + borderWidth * 2;
        var pos = Utility.getTopLeftPositionForCenteringOnScreen(width, height);
        xPositionOnScreen = (int)pos.X;
        yPositionOnScreen = (int)pos.Y;
        initializeUpperRightCloseButton();

        inventory = new InventoryMenu(xPositionOnScreen + borderWidth, yPositionOnScreen + height - borderWidth - 3 * 64, playerInventory: true);
        Layout();
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    /// <summary>The settings as shown now.</summary>
    public ChestLinkSettings Current => new(mode, filter.ToList());

    private int Left => xPositionOnScreen + borderWidth;

    private int Top => yPositionOnScreen + borderWidth;

    private int ListTop => Top + 168;

    private void Add(Rectangle r, Action<bool> click, string? label = null, int icon = -1, string? name = null) =>
        buttons.Add((new ClickableComponent(r, name ?? label ?? icon.ToString())
        {
            myID = 7100 + buttons.Count,
            leftNeighborID = ClickableComponent.SNAP_AUTOMATIC,
            rightNeighborID = ClickableComponent.SNAP_AUTOMATIC,
            upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
            downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        }, click, label, icon));

    /// <summary>Rebuilds buttons after any change.</summary>
    private void Layout()
    {
        buttons.Clear();
        int right = Left + 12 * 64;
        Add(new Rectangle(Left, Top + 64, 300, 52), _ => NextMode(), "mode", name: "mode");
        Add(new Rectangle(right - 104, Top + 8, 52, 52), _ => Remove(), icon: 3, name: "remove");

        for (int i = 0; i < filter.Count; i++)
        {
            int index = i;
            int rowY = ListTop + i * RowHeight;
            if (mode == ChestMode.Push)
            {
                Add(new Rectangle(right - 360, rowY, 56, 44), big => Amount(index, big ? -10 : -1), "-", name: $"less{i}");
                Add(new Rectangle(right - 160, rowY, 56, 44), big => Amount(index, big ? 10 : 1), "+", name: $"more{i}");
            }
            Add(new Rectangle(right - 80, rowY + 4, 36, 36), _ => { filter.RemoveAt(index); Game1.playSound("trashcan"); Layout(); }, icon: 3, name: $"drop{i}");
        }

        allClickableComponents = buttons.Select(b => b.Button).ToList();
        allClickableComponents.AddRange(inventory.inventory);
        if (upperRightCloseButton != null)
            allClickableComponents.Add(upperRightCloseButton);
    }

    public override void snapToDefaultClickableComponent()
    {
        currentlySnappedComponent = buttons.FirstOrDefault().Button ?? inventory.inventory.FirstOrDefault();
        snapCursorToCurrentSnappedComponent();
    }

    private void NextMode()
    {
        mode = ChestLinkSettings.Next(mode);
        Game1.playSound("drumkit6");
        Layout();
    }

    private void Amount(int index, int delta)
    {
        var rule = filter[index];
        filter[index] = rule with { Amount = Math.Clamp(rule.Amount + delta, 0, ChestLinkSettings.MaxAmount) };
        Game1.playSound("smallSelect");
    }

    /// <summary>Adds an item to the list (no duplicates, at most <see cref="ChestLinkSettings.MaxFilter"/>). False if it wasn't added.</summary>
    public bool AddItem(Item item)
    {
        if (filter.Count >= ChestLinkSettings.MaxFilter || filter.Any(f => f.QualifiedId == item.QualifiedItemId))
            return false;
        filter.Add(new ChestFilterRule(item.QualifiedItemId, Math.Max(1, item.maximumStackSize())));
        Game1.playSound("coin");
        Layout();
        return true;
    }

    private void Remove()
    {
        removed = true;
        onRemove(target);
        exitThisMenu();
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true) => Click(x, y, big: false);

    public override void receiveRightClick(int x, int y, bool playSound = true) => Click(x, y, big: true);

    private void Click(int x, int y, bool big)
    {
        if (upperRightCloseButton != null && upperRightCloseButton.containsPoint(x, y))
        {
            exitThisMenu();
            return;
        }

        foreach (var (button, click, _, _) in buttons.ToList())
        {
            if (button.containsPoint(x, y))
            {
                click(big || Game1.oldKBState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.LeftShift));
                return;
            }
        }

        if (inventory.getItemAt(x, y) is { } item)
            AddItem(item);
    }

    public override void performHoverAction(int x, int y)
    {
        base.performHoverAction(x, y);
        hoverItem = inventory.hover(x, y, null);
    }

    protected override void cleanupBeforeExit()
    {
        if (!removed)
            onSave(target, Current);
        base.cleanupBeforeExit();
    }

    private string ModeName => i18n.Get(mode switch
    {
        ChestMode.Pull => "chestLink.mode.pull",
        ChestMode.Push => "chestLink.mode.push",
        _ => "chestLink.mode.storage",
    });

    private string Hint => i18n.Get(mode switch
    {
        ChestMode.Pull => filter.Count == 0 ? "chestLink.hint.pullAll" : "chestLink.hint.pull",
        ChestMode.Push => filter.Count == 0 ? "chestLink.hint.pushNone" : "chestLink.hint.push",
        _ => filter.Count == 0 ? "chestLink.hint.storageAll" : "chestLink.hint.storage",
    });

    public override void draw(SpriteBatch b)
    {
        if (!Game1.options.showClearBackgrounds)
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);

        Utility.drawTextWithShadow(b, i18n.Get("chestLink.title"), Game1.dialogueFont, new Vector2(Left, Top), Game1.textColor);
        bool idle = mode == ChestMode.Push && filter.Count == 0;
        string hint = Game1.parseText(Hint, Game1.smallFont, 12 * 64 - 320);
        b.DrawString(Game1.smallFont, hint, new Vector2(Left + 316, Top + 64), idle ? Color.DarkRed : Game1.textColor);
        b.DrawString(Game1.smallFont, i18n.Get("chestLink.add"), new Vector2(Left, ListTop - 40), Game1.textColor);

        for (int i = 0; i < filter.Count; i++)
        {
            int rowY = ListTop + i * RowHeight;
            var item = ItemRegistry.Create(filter[i].QualifiedId, 1, allowNull: true);
            item?.drawInMenu(b, new Vector2(Left, rowY - 6), 0.8f, 1f, 0.9f, StackDrawType.Hide);
            b.DrawString(Game1.smallFont, item?.DisplayName ?? filter[i].QualifiedId, new Vector2(Left + 64, rowY + 10), Game1.textColor);
            if (mode == ChestMode.Push)
                b.DrawString(Game1.smallFont, i18n.Get("chestLink.keep", new { n = filter[i].Amount }), new Vector2(Left + 12 * 64 - 296, rowY + 10), Game1.textColor);
        }

        foreach (var (button, _, label, icon) in buttons)
        {
            var r = button.bounds;
            if (icon >= 0)
            {
                b.Draw(sprite("settings-icons.png"), new Vector2(r.X, r.Y), new Rectangle(icon * 9, 0, 9, 9), Color.White, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.9f);
                continue;
            }
            drawTextureBox(b, r.X, r.Y, r.Width, r.Height, Color.White);
            string text = label == "mode" ? i18n.Get("chestLink.mode", new { mode = ModeName }) : label ?? "";
            var size = Game1.smallFont.MeasureString(text);
            float scale = Math.Min(1f, (r.Width - 12) / Math.Max(1f, size.X));
            b.DrawString(Game1.smallFont, text, new Vector2(r.Center.X - size.X * scale / 2, r.Center.Y - size.Y * scale / 2), Game1.textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
        }

        inventory.draw(b);
        base.draw(b);
        if (hoverItem != null)
            drawToolTip(b, hoverItem.getDescription(), hoverItem.DisplayName, hoverItem);
        drawMouse(b);
    }
}
