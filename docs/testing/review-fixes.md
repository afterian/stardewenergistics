# Final review fixes: in-game checks

Fixes from the final code review (after M6). None of these has been tried in the game yet. Use any test save with a powered network.

| # | Do this | Expect |
| --- | --- | --- |
| 1 | Machine Link on a Crystalarium with a gem in it; let it finish | The copy goes to storage and the Crystalarium starts the same gem again, without taking a new one |
| 2 | Power Feed on a Solar Panel; wait for two batteries | Both batteries reach the Power Rack (the panel keeps working after the first) |
| 3 | Machine Link on a Processor Press, inputs: Copper Bar; Refined Quartz in storage | The Press loads from storage and makes Copper Processors |
| 4 | Fill storage, then let a linked Keg finish | The wine stays in the Keg (nothing lost); it's collected once there's room |
| 5 | Put items on a Copper Disk, then just hover the Iron Disk recipe in the crafting menu, then close it | The Copper Disk still has all its items |
| 6 | Craft the Iron Disk from that Copper Disk | The Iron Disk has the same items |
| 7 | Pick up a Storage Rack with disks in it, and an empty one | They don't stack; placing the first back still shows its disks |
| 8 | Online co-op: the farmhand adds a Chest Link | The host's Terminal shows that chest's items straight away |
| 9 | T6 gates on: 100 Golden Walnuts found, Ginger Island visited, a Prismatic Shard in the inventory, T5 built | Maru's T6 letter arrives the next morning (it never could before) |
| 10 | Let a network's power fall to 3 days | HUD warning plus a letter from Maru |
| 11 | Outdoor wire with Network Ports and Machine Links: check the farmhouse Core's daily use | It includes the outdoor blocks (1 per Port, 0.3 per Link) |
| 12 | Generic Mod Config Menu: turn on "Terminals reach all buildings early" | A farmhouse Terminal shows a shed's storage without any Network Port |

## Decisions applied (2026-11-28)

| # | Do this | Expect |
| --- | --- | --- |
| 13 | Load a save whose config.json has `"CoalPower": 1` | It becomes 20 (and `"ConfigVersion": 3`); one Coal adds 20 fuel |
| 14 | Right-click the farm's Shipping Bin holding a Shipping Link | "Link attached to the Shipping Bin…"; the Link is used up |
| 15 | Run wire from an outdoor Computer Core (with power) to a tile right beside the bin; wrench the bin, add an item with Keep 2; put 10 in storage; sleep | 8 shipped overnight; the shipping summary shows them |
| 16 | Wrench the bin, press Remove | The Shipping Link drops back |
| 17 | Autocraft 2 Iron Bars' worth of something (e.g. a Sprinkler) with exactly the ore/bars it needs in storage | Right after Start, those ingredients are gone from the Terminal (set aside); the job still finishes and the item lands in storage |
| 18 | Start a job, then cancel it at once | The set-aside ingredients come back to storage |
| 19 | A Machine Link feeds Kegs from the same storage while a job runs | The job isn't starved: its items are set aside |
| 20 | Two Computer Cores touching one network | Right-click a Core: "two Cores" problem; nothing runs until one is moved |

## Controller targeting (Steam Deck playtest, 2026-11-28)

Bug: on a controller, a Battery Pack wouldn't go into a Power Rack and Coal wouldn't go into the Coal Generator. The mod only looked at the tile under the cursor or straight in front of the player. The game also lets controllers reach the 8 tiles around the player, and players often press X (use) instead of A.

| # | Do this (controller) | Expect |
| --- | --- | --- |
| 1 | Stand next to a Power Rack (also diagonally, or not facing it), hold a Battery Pack, press A | Battery goes in, "1/4 Battery Packs" |
| 2 | Same, press X | Same |
| 3 | Hold Coal next to the Coal Generator, press A or X | Fuel loaded message |
| 4 | Hold a Battery Pack next to a vanilla chest (no rack nearby), press A | Normal game behaviour |
| 5 | With the mouse, click a rack 1 tile away | Works as before; clicking empty ground does nothing special |

## Block reach matches vanilla machines (Steam Deck playtest, 2026-11-30)

Bug: some blocks answered from further away than the machines beside them. With a controller the mod looked at all 8 tiles around the player for any of our blocks, even with an empty hand or an item the block doesn't take, and a top half counted on every tile, so a block two tiles below the player could answer. Now a block answers from the tile under the cursor (when in reach), the tile in front, or its top half when the block itself is next to the player. The controller still reaches round the player, but only while holding something that goes into a block there (disk into a Storage Rack, Battery Pack into a Power Rack, Coal or Hardwood into a Coal Generator, a Link onto a fitting chest or machine).

| # | Do this (controller) | Expect |
| --- | --- | --- |
| 1 | Empty hand, stand diagonally next to a Computer Core or Terminal, facing away, press A | Nothing, like a vanilla Keg there |
| 2 | Stand two tiles above a Storage Rack, facing down at its top, press A with a disk | Nothing; step down one tile and it goes in |
| 3 | Hold a Battery Pack diagonally next to a Storage Rack (no Power Rack near), press A | Normal game behaviour, the rack ignores it |
| 4 | Hold a Battery Pack diagonally next to a Power Rack, press A or X | Battery goes in (as before) |
| 5 | Mouse: click the top half of a rack right next to you | Works as before |

## Playtest fixes (2026-11-28)

1. Put a Copper Disk with items on it into a Storage Rack, then break the rack with an axe or pickaxe. The disk pops out. Put it into a rack again: the Terminal shows the same items.
2. Break a Power Rack holding batteries and a Coal Generator with fuel: Battery Packs and Coal pop out.
3. Open the Terminal and click a stack in your backpack. It leaves your backpack and shows in storage (no duplicate). Right-click stores one.
4. Click an item when the network has no disks: the message says there are no disks, and the item stays in your backpack.
5. Store a plain Pickaxe in the Terminal: it goes on a disk. Take it out: it's the same pickaxe level. An enchanted tool says to use a Chest Link.
6. Take a whole stack out: the disk meter's kinds and items go down.
7. Test menu (L3+R3 or F7) > Recover lost disks: a disk lost before this fix comes back in your backpack with its items. Running it again finds 0.
8. Open the Terminal, then Craft, then close it with X, Escape or B: you are back on the Terminal storage screen, and unused ingredients are back in storage. Do the same with Autocraft.
9. Hold a Chest Link or Machine Link over a chest or machine: no red/green placement square shows, and using it attaches the Link. Hold Copper Wire: only the mod outline (green/red) shows.
10. Hold Copper Wire and move the cursor (mouse, trackpad or stick) over an empty floor tile, flooring, tilled soil, under a chest or machine, and beside objects: the outline is green, and pressing lays wire exactly on the outlined tile. Over water, walls, trees and buildings it is red, and pressing shows why.
11. New farm (or a save where Maru hasn't written yet): talk to Maru once. The next morning her Processor Press letter is in the mailbox, and the journal's first Maru goal is ticked. Her farm computer letter now also waits for 2 hearts.

## Furnaces and the Shipping Bin (Steam Deck playtest, 2026-12-06, 0.7.2)

1. As a farmhand, with your network in your house (cabin): use a Shipping Link on the farm's big Shipping Bin outside. The message says no wire is needed.
2. Hold the Network Wrench and use it on the bin: the Shipping Link settings open. Add an item (say Parsnip) and a keep-back amount, then Save.
3. Sleep. Next morning: the items above the keep-back amount were shipped from your house's storage (the Terminal shows fewer), and you were paid for them.
4. A Furnace with a Machine Link that had stopped being fed and looked stuck: within 20 game minutes its bar goes to storage and it starts smelting again, without breaking it. The SMAPI log says "put right a stuck Furnace" if it was in a stuck state.
5. Start an autocraft job that smelts bars, then cancel it while the Furnaces are working: when they finish, their Machine Link collects the bars and feeds them again.

## Stuck machines and autocraft with machines (0.7.4, 2026-12-10)

1. As a farmhand, with Kegs and Furnaces on Machine Links: leave the building, come back, and collect a few by hand while the Links are running. Any Keg that stops wobbling, or Furnace lit with no flames, starts again within about 20 game minutes without breaking it. The SMAPI log says "put right a stuck ...".
2. Link a Processor Press. Open the Terminal, then Autocraft, and pick something that needs Copper Processors (say Network Wrench) with Copper Bars and Quartz in storage but no processors: the plan presses them first. Start it: the press fills, and its processors go into the wrenches.
3. Link a Keg with Wheat in storage and autocraft Beer: the Keg brews it and the Beer goes to storage. Pick the Keg up and the Autocraft screen no longer offers Beer.

## Machines duplicating inputs (0.7.6, 2026-12-24)

1. Put exactly 5 Copper Ore and 5 Coal in storage with a Furnace on a Machine Link set to Copper Ore: it smelts one bar, the ore goes to 0 and the Furnace then stays empty.
2. Put one fruit in storage with a linked Keg or Preserves Jar set to it: you get one Wine or Jelly, and the fruit doesn't come back.

## Cellar Port (0.7.7, 2026-12-24)

1. In the farmhouse, put a Network Port on the wire of your house network. Go down to the cellar, lay some wire, put a Network Port on it and a Terminal (or a Chest Link or Machine Link) on the same wire. No Core needed in the cellar.
2. Click the cellar's Port: it says it joined the farmhouse. The cellar's Terminal shows your house storage, and machines linked in the cellar are fed from it.
3. Pick up the house's Port: clicking the cellar's Port now says to put one in the house, and the cellar's Terminal has no power.
4. As a farmhand with an upgraded cabin: the same works between your cabin and its cellar.

## Cellar Machine Links (0.7.11, 2026-12-26)

1. With the cellar joined to the house (one Port on each floor's wire), put a Machine Link on a Cask in the cellar and set it to Wine. Store some fruit Wine (say Blackberry Wine) in the house: within 10 game minutes the Cask takes one and starts aging it.
2. Let the house Core run out of power (or take its batteries out) and click the cellar's Port: it says it joined the farmhouse, then that there's no power.
