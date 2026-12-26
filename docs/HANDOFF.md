# Stardew Energistics — Handoff for implementation

Date: 2026-12-26. Status: cellar Machine Links feed flavoured Wine into Casks, Ports say when unpowered (0.7.11); recipes owed from read letters (0.7.10). Earlier: cellar Port (0.7.7), machine input fix (0.7.6); multiplayer MP1–MP6 landed (0.7.0, `docs/multiplayer-plan.md`). Earlier: **M0–M6 merged, all art final, final code review done (`docs/testing/review-fixes.md`); nothing playtested in game yet.** Core library with tests and CI; game side builds on the PC (Stardew 1.6.15, SMAPI 4.5.2, .NET SDK 8.0.428). In-game checks: `docs/testing/m1.md` … `m6.md`. M3 added Machine/Shipping Links, Iron/Gold Disks and the Link settings screen. M4 adds the Crafting Rack, the craft planner (stock first, sub-recipes, Furnace smelting, leftovers reused, cycles cut), jobs saved on the Computer Core, and the Terminal's Autocraft screen (pick, amount, plan, start, jobs with cancel). Known gaps: remote farmhands craft and autocraft through the host (MP3, 2026-11-30); category ingredients ("any egg") aren't planned; Link overlays are drawn on chests and machines (`World/OverlayRenderer.cs`). M5 adds Network Ports (placed outside, right beside a building, on wire; every building whose Port shares an outdoor network joins one group with shared storage; power stays per building and outdoor wire uses the farmhouse's), the Wireless Terminal, the Power Feed (Lightning Rod / Solar Panel batteries go into Power Racks), and the Iridium Disk. Not done yet: Terminal building filter, farmhand messages for combined views. M6 adds the Advanced Crafting Rack (cooking, keep-in-stock rules run overnight, Furnaces in every linked building), Prismatic Disk, Island Uplink (every network with an Uplink joins the others), the T6 letter, Generic Mod Config Menu options, a version-mismatch warning in multiplayer, manifest 0.6.0 (0.6.1 after the final review), and a Nexus page draft (`docs/nexus-page.md`). **Quest guide** (2026-11-28, `docs/testing/guide.md`): the Tinkerer's Journal, mailed by Maru on day one (F8 or use the item): 7 chapters, 40 goals that tick off per player, live recipes and Maru's letter conditions, a thank-you letter with a vanilla gift per chapter. **Test mode** (off by default since 2026-11-28; turn on in the mod settings, `docs/testing/test-mode.md`): click both sticks in (or F7) for a cheat menu with a free catalog, starter kit, materials and unlock all recipes. **Self-test** (`docs/testing/selftest.md`): `se_selftest` in the SMAPI console, or `deploy\selftest.bat` for build, launch, run on the latest save without saving, quit and report; about 26 scenarios through the real game and mod code, including `playthrough` (the whole mod from day one to the journal's last page, checking each tier letter waits for its requirements) and `showcase` (the same, slowly, with screenshots, leaving the game open). Every item, letter and journal goal must have a play test in `PlayTestCoverage` (CI enforces). Block reach (2026-11-30): blocks answer from one tile like vanilla machines; the controller reaches round only with an item the block takes (`docs/testing/review-fixes.md`). Before release: in-game checks M1–M6 on PC and both Decks,  Nexus mod ID for UpdateKeys.

## What this project is

A Stardew Valley SMAPI (C#) mod inspired by Minecraft's Applied Energistics 2. The player builds a computer in each building, lays copper wire to chests and machines, stores everything on tiered disks, configures machines to run from storage, autocrafts, and finally links every building to the farmhouse. Aimed at relaxed players, not network engineers: **no channels, no auto mode, vanilla resources only.**

## Read these, in order

1. `docs/HANDOFF.md` — this file: status, decisions, next steps.
2. `docs/design-plan.md` — the full approved design (mechanics, tiers, 26-item catalog, architecture, roadmap). **Source of truth.**
3. `docs/implementation-plan.md` — code-level plan: solution layout, Core contracts, parallel lanes A–G, spikes, milestone tasks, how code depends on art.
4. `docs/art-asset-list.md` — 36 art files with sizes, frames, descriptions. Art is made in parallel with another tool. Final art so far (Maru purple-and-oak style, `docs/artwork-pipeline.md`): Computer Core, Network Terminal, Copper Wire tiles (normal + Network View) and Heavy Cable tiles; the other 31 still use placeholders. The Terminal shows its "on" frame while its network is powered.
5. Deck setup and the build watcher live in [Stardew Mod Master](https://github.com/afterian/stardewmodmaster); `deploy/README.md` lists what is left here (self-test, two hand-off files).
6. `research/MODDING_AND_ASSET_SPECS.md` — earlier research on sprite sizes and data assets. Note: it suggests a Content Patcher prototype; the approved plan is a single C# SMAPI mod that injects its own content.

Living (online, editable) copies of the plan and art list: https://claude.ai/artifact/XZ6h7hFyLrDj7a15X1MQ1d and https://claude.ai/artifact/48iRmHg7rUvvhcSvZQv4DP. If they differ from the files here, ask the user which wins.

## Key decisions (do not reopen without the user)

- **Name** Stardew Energistics. Credit AE2 as inspiration ("Not affiliated"). No AE2 art, code, item names like "ME Drive", or copied text.
- **Wires without channels.** Copper Wire (small) and Heavy Cable (big, paintable in 20 chest colours). Anything touching wire is connected. Wire is on its own floor layer, can be covered by flooring, and the Network Wrench hides/shows it.
- **Big computer.** Computer Core + racks placed beside it (Storage, Power, Crafting, Advanced Crafting).
- **Each building is a subnetwork** with its own Core. Network Port on the outside wall + Heavy Cable joins a building to the farmhouse. Outdoor wire runs into the farmhouse port (no outdoor Core). Ginger Island via Island Uplink.
- **Terminal = crafting table** using network storage, plus a Storage tab; reaches all linked subnetworks, indoors or out.
- **Vanilla resources only.** New crafted parts: Copper/Gold/Iridium Processors (Processor Press) and wire.
- **Power:** Battery Packs last ~2 weeks for a starter network; Coal Generator as low-tech backup; Power Feed for Lightning Rods/Solar later.
- **No auto mode.** Every Machine Link does nothing until configured (inputs, keep-back, output, schedule; copy/paste settings).
- **No Harvester or Planter.**
- **Gated pace:** components → simple storage + basic crafting → bigger storage + automation → autocrafting → linked buildings → advanced crafting. Maru mails blueprints by hearts.
- **Multiplayer:** host-authoritative; each player's buildings are their own networks, joined by Ports on one outdoor cable unless a Port is private (2026-11-30, `docs/multiplayer-plan.md`). Each player earns their own tiers.
- **Testing:** two Steam Decks auto-updating from a private GitHub release before any Nexus/public release.

## Open items

- [x] **GitHub repo** `afterian/stardewenergistics`; filled into `deploy/README.md` and `manifest.json`.
- [x] **Coal value:** 1 Coal = 20 power (2026-11-30, 4x the earlier 5).
- [x] **Terminal reach before T5:** own building only (2026-11-28); config option for all buildings.
- [x] **Wire connection:** block's own tile or next to it (2026-11-28).
- [ ] Installed versions: PC has Stardew 1.6.15, SMAPI 4.5.2, .NET SDK 8.0.428. Decks still to record.

## Environment

- **Project folder:** the local Stardew Energistics checkout (also the git repo root).
- **User:** has never made a Stardew mod. Wants Claude to write code, test, and deploy. Explain steps simply; give exact clicks/commands.
- **Test devices:** Windows PC (build + local test, split-screen co-op for MP) and two Steam Decks (native Linux SMAPI) for real MP testing.
- **Deploy pipeline (moved 2026-11-28):** Stardew Mod Master (`afterian/stardewmodmaster`) owns the PC build watcher, the Deck installer and launcher, and the pack's mod list; its watcher builds this repo's `main` and publishes it to Mod Master's `test-latest` release. This repo keeps only the self-test scripts and two hand-off files: `deploy/deck/launch.sh` (old Deck launchers update into it and run the Mod Master launcher) and `deploy/pc/build-and-publish.ps1` (turns the old "Stardew Energistics build watcher" task off). Delete both once every Deck has run the Mod Master installer.

## Proposed repo layout (create in M0)

```
StardewEnergistics.sln
src/StardewEnergistics/            SMAPI mod (net6.0, Pathoschild.Stardew.ModBuildConfig, EnableModZip)
  ModEntry.cs, manifest.json, assets/ (placeholder sprites until artwork/exports/ lands)
src/StardewEnergistics.Core/       game-independent logic: wire graph, storage index, power, recipe planner
tests/StardewEnergistics.Tests/    xUnit tests for Core (run without the game)
deploy/                            self-test scripts + hand-offs to Stardew Mod Master
docs/, research/, artwork/         (exist)
```

Use namespaced string IDs, e.g. `StardewEnergistics.ComputerCore`. Keep Core free of Stardew references so tests run in CI or a plain shell.

## Next steps (M0 → M1)

The detailed task breakdown per milestone and lane is in `docs/implementation-plan.md` §7.

1. Confirm the GitHub repo exists and is cloned at the project folder; get `owner/repo`.
2. Walk the user through PC setup: .NET 6 SDK, Visual Studio 2022 Community or Rider, SMAPI, Git, GitHub CLI (`gh auth login`). Record versions in `docs/decisions.md`.
3. Scaffold the solution above; `ModEntry` logs "Stardew Energistics loaded"; add `manifest.json` with `UpdateKeys: []`.
4. Build on the PC; confirm it loads in SMAPI.
5. Set up the PC runner and both Decks (now through Stardew Mod Master); confirm both Decks load the mod. M0 done.
6. Start M1: Processor Press + processors, Copper Wire and Heavy Cable layer with 4-bit auto-tiling, Wrench cover/paint, save/load. Use placeholder art.

## Working agreements

- Follow `docs/design-plan.md`; propose changes to the user rather than silently diverging. Record every confirmed decision in `docs/decisions.md`.
- Each milestone ends with a playable build, a build on the Decks (via Stardew Mod Master), and the milestone's "Done when" check.
- Bugs: ask the user for the SMAPI log link from https://smapi.io/log.
- Don't copy AE2 code or textures (AE2 code LGPL-3.0, API MIT, textures CC BY-NC-SA 3.0); reading it for ideas is fine.


## Playtest fixes (2026-11-28)

The Deck playtest found these, fixed in PRs #19–#32. Manual steps: `docs/testing/review-fixes.md`.
- Wire follows the cursor, goes under machines, and its outline matches where it lands.
- Racks connect through wire.
- The Terminal says why an item didn't fit, no longer duplicates items, and closing Craft returns to it.
- Broken blocks drop what they hold. The test menu can recover lost disks.
- No vanilla placement square on mod items.
- Disks take any item (#32): items with their own state are stored whole in one global inventory per disk. **Not yet self-tested in game:** the `whole-items` scenario has only been compiled (0 errors on Stardew 1.6.15 / SMAPI 4.5.2). Run `deploy\selftest.bat -Only whole-items,terminal,capacity,save` when the PC is free.
- Maru's first letter comes the morning after you talk to her once. Later gates went up: T2 also needs 2 hearts, T3 5, T4 7 (T5 stays 8). **Not yet self-tested in game:** run `deploy\selftest.bat -Only quest,playthrough` when the PC is free.
- Test mode is off by default; old configs on the Decks switch off once (turn it back on in the mod settings). Self-test launches turn it on. **Not yet self-tested in game:** `deploy\selftest.bat -Only config`.
- Faster early game: no iron or Battery Packs before T3, Copper Processors take 2 hours from Copper Bar + Quartz, T2 needs 5 of them (see `docs/decisions.md`). **Not yet self-tested in game:** `deploy\selftest.bat -Only press,quest,playthrough`.

## Link screen shows the last run (0.7.13, 2026-12-26)

The host writes `LinkNote` on each Machine Link every run: "7 of 11 working. Waiting: no Wine in storage / Cask won't take X / No power". The Link screen shows it ("Last run …") to every player, so a farmhand can see why a machine waits; the screen also shrinks its input rows and text to fit the Deck. Scenario `cellar-casks` now has aging Casks in the group and checks the note. All passed on the PC (cellar-casks 58, cellar-port 39, machine-link 22, machine-chain 21). One Link feeds a whole group of touching machines, so with little stock other Casks may fill first.

## Cellar Casks: diagnosis (0.7.12, 2026-12-26)

Playtest (farmhand, cabin cellar, empty Cask, Wine in the Terminal): the Cask still didn't fill on 0.7.11. Not reproduced on the PC: scenario `cellar-casks` uses the game's own Casks in the farmhouse's and both cabins' cellars and passes (55/55, single-player, each house with its own Core). Added: the SMAPI log says why a machine refuses a flavoured item ("won't take", Debug), and an empty Cask left counting down is put right like other stuck machines. Still untested: real multiplayer, a cabin sharing the farmhouse's network, the settings screen's keep-back.

## Cellar Machine Links: Wine in Casks, Port power (0.7.11, 2026-12-26)

Playtest (farmhand): the cellar's Port said it joined, but a Machine Link down there did nothing. Two gaps: a Port only said "joined" even with no power (Links pause; the out-of-power message shows only on the host), and Machine Links never fed whole items (flavoured Wine, Jelly, Juice), so a Cask set to Wine never filled. Now a Port also says when its network has no power (`port.noPower`), and a Link feeds every flavour of a listed item after plain stock (`MachineLinkService.LoadWhole`, `MachineDriver.AcceptsWhole/LoadWhole`, `InputSelector.UsableWhole`, tests in `WholeInputTests`). Scenario `cellar-port` now puts a Machine Link on a cellar Cask. **Not yet self-tested in game:** `deploy\selftest.bat -Only cellar-port,machine-link,machine-chain,playthrough`.

## Recipes from letters already read (0.7.10, 2026-12-26)

Playtest: the Network Port recipe never unlocked though the journal says it came with Maru's second letter. Cause: 0.7.3 moved it from the fifth letter to the second, and a letter only teaches when it is opened, so anyone who had read the second letter earlier never got it. Each morning and on load, every player (host or farmhand) now learns any recipe missing from the letters they have read (`ProgressionService.TeachOwedRecipes`, `Core/Progression/LetterRecipes`, `LetterRecipesTests`). Moving a recipe between tiers needs no other migration. Checked in scenario `quest`. **Not yet self-tested in game:** `deploy\selftest.bat -Only quest,playthrough`.

## Cellar Port (0.7.7, 2026-12-24)

The cellar had no way to join the house (Ports only worked outside beside a building). Now a Network Port on wire in the cellar and one on wire in the house above join the two (`Core/Graph/CellarLinks`, `NetworkManager.HouseOfCellar/CellarOf`, tests in `CellarLinksTests`). The cellar needs no Core; without one it runs on the house's power. Clicking an indoor Port says what it joined or where the other Port goes. Scenario `cellar-port`. Self-tested in game on the PC (2026-12-24); not yet on the Decks or in a farmhand's cabin cellar.

## New recipes in Autocraft at once (0.7.8, 2026-12-24)

The recipe list behind Autocraft (`CraftingService.Book`) only refreshed when the clock changed, so a recipe just learned could be missing for up to 10 game minutes. It now also refreshes when any player's known recipes change. Scenario `autocraft` learns Copper Wire and plans it in the same instant.

## Machines duplicating inputs (0.7.6, 2026-12-24)

Playtest: linked machines kept making output without using anything up. Cause: when a machine used the whole stack it was handed (the last ore, one fruit, and every autocraft machine run, which hands over the exact amount), the game drops the stack from its inventory but leaves its `Stack` number unchanged, and `MachineDriver.Load` put it back in storage by that number. `Load` now offers the input in the same inventory as the extras, as a hopper does, and only returns what is still in it. Scenarios `machine-link` and `autocraft-machines` run storage dry and count. Self-tested in game on the PC (2026-12-24); not yet on the Decks or with an online farmhand.

## Stuck machines, autocraft with machines (0.7.4, 2026-12-10)

Playtest (farmhand): Kegs, Furnaces and other linked machines still froze after leaving and coming back. Cause (game code): a machine only counts down while holding something and refuses automatic loading while counting, so a farmhand's late collect after the host's Link refilled it left it empty and counting forever. Machine Links now reset that state (`MachineDriver.IsStuck/Repair`), put back a lost location or cutscene-hidden flag (`MachineDriver.Reattach`), and warn in the log when a working machine's countdown stops (`MachineLinkService.WatchProgress`). Autocraft now runs steps in any linked machine with simple one-item rules, not just Furnaces: Processor Press (processors), Keg, Cheese Press, Loom, Charcoal Kiln… (`RecipeKind.Machine`, `MachineRecipes`, `RecipeSource.MachineRules`, `CraftingService.BookFor` only plans machines the network has linked; farmhands get the list in the autocraft snapshot). Scenarios `stuck-furnace` (extended), `autocraft-machines`. **Not yet self-tested in game:** `deploy\selftest.bat -Only stuck-furnace,autocraft-machines,autocraft,machine-link,machine-chain,keep-stock,mp-craft,playthrough`.

## Furnaces and the main Shipping Bin (0.7.2, 2026-12-06)

Playtest: linked Furnaces went stale and a Shipping Link on the outdoor bin did nothing (network indoors). Fixes: autocraft claims on Furnaces are dropped when their job no longer exists (`CraftingService.ReleaseStaleClaims`, every 10 minutes and each morning); Machine Links put right machines stuck in states the game never leaves (`MachineDriver.IsStuck/Repair`, after two passes); a Shipping Link on the main Shipping Bin remembers its owner (`LinkOwner`) and, with no wired powered network, ships from the owner's home network, else the farmhouse's (`ShippingLinkService.Sources`). Scenarios `shipping-bin`, `stuck-furnace`; manual checks at the end of `docs/testing/review-fixes.md`. Same day (0.7.3): Shipping Links ship flavoured (whole) items, every flavour of a listed item, keep-back across all (`Core/Machines/ShippingPlanner`, `ShippingPlannerTests`); one Link per main bin, owned and paid to whoever put it on; Network Port moved to T2 with a copper recipe. **Not yet self-tested in game:** `deploy\selftest.bat -Only shipping-bin,stuck-furnace,shipping-link,machine-link,autocraft,quest,playthrough`.

Kitchen (0.7.9, 2026-12-24): the stove's cooking page uses the cooking ingredients in that building's powered network, alongside the fridge (`Crafting/KitchenService.cs`); online farmhands get them through the host's crafting checkout (`CraftNet` `KitchenOpen`). Scenario `kitchen`. **Not yet self-tested in game:** `deploy\selftest.bat -Only kitchen,mp-craft`.

## Chest Link settings (2026-12-04)

The Network Wrench on a linked chest opens its settings (`UI/ChestLinkMenu.cs`): Storage (default; an item list makes it take only those, before disks), Pull (empties the chest into storage every 10 minutes) or Push (keeps listed items stocked at set amounts). Runs in `Storage/ChestLinkService.cs` on the host; logic and save format in Core (`ChestLinkSettings`, `ChestLinkSettingsCodec`, tests in `ChestLinkTests`); scenario `chest-modes`. Remove is now a button on that screen. **Not yet self-tested in game:** `deploy\selftest.bat -Only chest-link,chest-modes,terminal,playthrough`.

## Terminal view (2026-11-30)

The Storage screen has a second button row: Sort, Show (filter by item type) and Group by type, plus a controller-reachable search box (A opens the on-screen keyboard, X clears). Logic in `Core/Storage/TerminalView.cs` (tests in `TerminalViewTests`), scenario `terminal-view`. The menu is 44 px taller (756 px); check it fits on the Deck screen. **Not yet self-tested in game:** `deploy\selftest.bat -Only terminal,terminal-view,playthrough`.

## Multiplayer plan (2026-11-30)

`docs/multiplayer-plan.md` (implemented MP1–MP6, version 0.7.0; in-game checks `docs/testing/mp.md`): separate networks per player (farmhouse, cabins, owned buildings) that join through Ports on the Farm, why a farmhand couldn't craft (mod recipes only come from that player's own Maru letters; online farmhands' Terminals have no Craft/Autocraft), and steps MP1–MP6. Decided: D1 each player earns their own tiers, D2 cable joins players with a private-Port option. **MP1 done** (per-player built tiers, `mp-progression`); **MP2 done** (farmhand disks: bigger-tier upgrade on the host, full-rack marks, disk counts from the host, slow-host warning; `mp-disks`). **MP3 done**: online farmhands craft at a Terminal (the host checks their recipes' ingredients out into a synced global inventory, `Craft_<id>`, and puts the rest back on close, disconnect, day end or load) and autocraft (plan on a copy of storage, the host starts/cancels/sets rules); linked chests aren't in a farmhand's checkout yet. Fixed 2026-12-04: a farmhand's Craft page sometimes had no ingredients until opened again (a late return from the last close emptied the new checkout, and the page could open before the checkout synced). **MP4 done**: each player's buildings are their own networks; Ports of different players on one outdoor cable join them unless a player made a Port private with the Network Wrench (then all of that player's buildings on the cable stay to themselves); a cabin leads a group without the farmhouse. **Farmhand Terminals take any item (0.7.1, 2026-12-05):** flavoured jams and wines, enchanted tools, rings and linked chests' other items show on an online farmhand's Terminal and store/take through the host via two synced handoff boxes per farmhand (`mp-terminal`); Machine Links also run about a second after a machine is placed or a Link is added or changed, so a new chain fills at once (`machine-chain`). **MP5/MP6 done**: split-screen players can craft at Terminals at the same time (each page takes only that player's recipe ingredients); manual checks in `docs/testing/mp.md`. **Not yet self-tested in game:** `deploy\selftest.bat -Only mp-progression,mp-disks,mp-craft,disks,disk-upgrade,autocraft,quest,playthrough`.

## Final review (2026-11-28)

Fixed: machines restart after a Link collects (Crystalarium, Solar Panel, Mushroom Box, tappers, Bee House honey recalculated), full storage leaves output in the machine instead of risking it, Machine Links can run the Processor Press, hovering a disk recipe no longer moves the old disk's contents, picked-up racks/generators/Cores holding state don't stack, the host rebuilds networks when a farmhand changes a block (and peers are told at once), Ports re-check buildings when one is built or moved, outdoor blocks joined by a Port now use the farmhouse's power, the T6 gate (Qi's Walnut Room = 100 Golden Walnuts) can be met, Maru's low-power letter, and the "reach all buildings early" option now works (off by default; in GMCM). In-game checks: `docs/testing/review-fixes.md`.

Decided 2026-11-28: wire connects on the block's tile or next to it, Terminal reach is own building until Ports, 1 Coal = 20 power (4x from 2026-11-30), Shipping Links also go on the main Shipping Bin, two Cores stop a network, keep-in-stock runs overnight, autocraft sets ingredients aside. Still open: the other "Proposed" rules in `docs/decisions.md`. Autocraft now sets ingredients aside when a job starts. Known limits: online farmhands' Terminal crafting doesn't use linked chests yet; whole/flavoured items stay in linked chests; category ingredients aren't planned; Nexus mod ID for UpdateKeys.

## Art status (2026-11-27)

All 38 files in `docs/art-asset-list.md` are final Maru purple-and-oak exports in `artwork/exports/` (no placeholders left), including the two animated data-signal overlays (#37, #38). Wired in: item and machine sprites, state frames, wire/cable plus powered data signal (`AnimateDataCables` config), Link and Power Feed overlays on the objects they're attached to, Network View markers (Core, Terminal, Storage Rack full, linked machines), the Terminal's green screen frame and tab icons, meters, settings icons. `mod-icon.png` and `nexus-banner.png` are for the Nexus page only.
