# Multiplayer plan

Status: **Implemented (2026-11-30), MP1–MP6**, not yet tested in game (see `docs/testing/mp.md`). Left for later: linked chests in a farmhand's crafting checkout, whole items on farmhand Terminals, Uplink sharing per owner, Network View lock marker, the split-screen and two-process play-tester spikes. Asked for by the user: "make the mod work
fully in multiplayer. Each person and cabin has separate networks, but they should be able to be connected
together on the farm outdoor level. I was not able to craft because I was not the host."

This replaces the old line "Multiplayer: host-authoritative, one shared farm network" in
`docs/design-plan.md` §6 and `docs/decisions.md` once the user approves it. The host stays the authority for all
network logic; what changes is **who owns a network** and **how networks of different players join**.

The user decided both open choices on 2026-11-30:

- **D1, progression: each player earns their own** (§5.2 is the plan; §5.1 is kept for the record). Done in MP1.
- **D2, joining other players' networks: connecting by cable shares, each Port can be set private.**

---

## 1. Why the farmhand couldn't craft

There are two separate causes. Either one blocks a non-host player.

### 1a. Recipes are only learned by the player who earns them (likely the one hit)

- Mod recipes come only from Maru's tier letters (`ContentInjector.AddMail`, `%item craftingRecipe ... %%`).
- `ProgressionService.OnDayStarted` checks the gates against **the local player's own** stats (`Snapshot(Game1.player)`):
  talked to Maru, Maru's hearts, mine depth, Copper Processors crafted (a per-player stat), Iridium Bar in the backpack.
- So a farmhand who hasn't talked to Maru, or hasn't got 2 hearts with her and pressed 5 processors themselves,
  never gets the T1/T2 letters and knows none of the mod's recipes, even when the host is at T6.
- Worse, T3+ also need `TiersBuilt` (farm-wide, recorded by the host), so a farmhand can be stuck between both rules.
- Test mode's "unlock all recipes" works for farmhands, but test mode is off by default.

### 1b. An online farmhand's Terminal has no Craft or Autocraft

- `TerminalController.Open` gives online farmhands `TerminalNet.Remote`, whose `CanCraft` is `false`, so
  `TerminalMenu` hides both buttons. `CraftingService.Start` also refuses with `auto.hostOnly`.
- Reason: crafting from the Terminal pulls every stored item into a temporary inventory
  (`NetworkStorage.ExtractToTemp`). Only the host holds disk contents (`SaveCoordinator.Load` leaves a remote
  farmhand's `DiskStore` empty), so a farmhand has nothing to pull from.
- Split-screen farmhands share the host's memory and are not affected by 1b.

Neither fix is a one-liner, so nothing has been changed yet. 1a is small (MP1 below, about half a day with its
play test); 1b is part of MP3.

---

## 2. Goals and rules

1. **Every player can do everything** the host can: learn recipes, craft at the game's crafting menu and at a
   Terminal, autocraft, set Links, insert and remove disks, see whole items, use the Wireless Terminal.
2. **Separate networks per player.** Each player's buildings hold that player's networks: the host's farmhouse,
   each farmhand's cabin, and every shed, barn or other building owned by whoever built it.
3. **Joining happens outdoors on the Farm.** Network Ports and outdoor cable on the Farm (and Island Uplinks)
   are the only way networks join. Two players' networks join when the same outdoor cable reaches both
   players' Ports.
4. **Host authority.** The host runs every rule that changes state (storage, power, jobs, Links). Farmhands ask
   by message and the host answers. Never trust a farmhand's copy of storage.
5. **Works the same in split-screen and online.** Same rules, only the transport differs (shared memory vs messages).
6. **No lost items.** Any item taken out of storage for a farmhand is either in their backpack or back in storage
   after a disconnect, a crash, a day end or a save.

Non-goals: locks or passwords on Terminals (vanilla lets anyone open anyone's chest; we match that), per-player
copies of the same building, and syncing with players who don't have the mod (they see vanilla objects only; the
existing version check warns).

---

## 3. Ownership

### 3.1 Who owns a network

Worked out on the host when the location's graph is built (`NetworkManager.For`), stored on `LocationNetworks`,
not in the save (it's derived):

| Where the network is | Owner |
| --- | --- |
| FarmHouse | the host (`Game1.MasterPlayer`) |
| A cabin's interior | the cabin's farmhand (`Cabin.owner`; spike: 1.6 `Cabin.OwnerId` / `farmhandReference`) |
| Any other building interior (shed, barn, coop, big shed, slime hutch...) | `Building.owner` (the player who ordered it from Robin); if 0 or unknown, the player who placed its Computer Core (`Object.owner`); else the host |
| Greenhouse, Cellar | the host (vanilla shares them; owner only matters for progression credit) |
| Outdoors on the Farm | **no owner**: outdoor networks have no Core and act as a conduit between Ports |
| Ginger Island farm | no owner (conduit through Island Uplinks), same as outdoors |

- When a cabin's farmhand is deleted (the host removes the cabin or the "farmhand" slot), its networks fall to the host.
- When a building is moved (1.6 allows moving cabins), ownership follows the building; Ports re-check as today.
- An offline farmhand's networks **keep running** on the host (Machine Links, jobs, power). Their cabin is a normal
  location to the host, the same as today.

### 3.2 Owner in Core

`Core/Graph/LinkGroups.cs`: `LinkNode` gains `long? Owner` (null = conduit). `IsHome` is replaced by "is the
owner's home" (farmhouse for the host, cabin for a farmhand), so each player's home network can lead a group of
their own networks the way the farmhouse does today.

---

## 4. Joining networks on the Farm

Today (`NetworkManager.Links`): a Port on outdoor wire beside a building joins that building's network to the
outdoor network; every network reachable that way forms one `LinkGroup` with shared storage, and outdoor blocks use
the group's primary network's power. Island Uplinks join every Uplinked network. "Terminals reach all buildings
early" joins every building to the farmhouse.

### 4.1 New rules

1. **Own networks join as today.** A player's Ports on one outdoor cable join all their buildings.
2. **Other players' networks join through the same cable** (D2 recommended): if the outdoor cable reaches Ports of
   two or more owners, their groups merge into one **shared group**. Everyone in it sees and uses all its storage,
   autocraft and Links, exactly like one player's group.
3. **Private Port.** Each Port gets a setting, "Share with other players" (on by default), changeable only by the
   building's owner (or the host). A Port with sharing off still joins its owner's own networks on that cable, but
   never another player's: the outdoor cable splits into one group per owner at that Port. The Port shows a small
   lock marker in Network View and its hover text says why it didn't join.
   - D2 alternative (both must say yes): the default becomes off, and two owners' networks join only when both have
     a sharing Port on the cable. Same code, different default.
4. **Island Uplinks** join Uplinked networks per owner, and across owners only if each side's Uplink allows
   sharing (same setting as the Port).
5. **"Terminals reach all buildings early"** (config, off by default) joins each player's buildings to **that
   player's** home network only, never across players.
6. **Two Cores rule** stays per network (one building). A shared group has several Cores, one per building, as today.

### 4.2 Primary network, power and jobs in a shared group

- **Primary** (holds outdoor power and is `Home()` for Core-less networks): the host's home network if it's in the
  group, else the earliest-joined owner's home network, else the first network by ID (stable across loads).
- **Power stays per building** (unchanged). Outdoor blocks in a shared group draw from the primary; a later option
  can charge each outdoor block to the player who placed it (`Object.owner`). Proposed default: primary, because it
  is simple and predictable; noted in Network View hover.
- **Autocraft jobs** stay on the Core of the network whose Terminal started them. Any member's Crafting Rack works
  on any job in the group (as now).
- **Keep-in-stock** rules stay on their Advanced Crafting Rack; they see the whole shared group.
- **Splitting**: when a cable or Port is removed, the group splits. Items stay where they physically are (disks are
  in racks, chests are chests). A running job whose ingredients were set aside keeps them on its Core; if its Core's
  group can no longer finish, the job waits (as it does when power runs out).

### 4.3 Core changes

`LinkGroups` takes owners and a `Shares(portNodeId)` lookup. New xUnit tests in `LinkGroupsTests`:
own networks join; two owners join through a sharing cable; a private Port keeps its owner out of the other's group;
the primary is the host's home, else the earliest owner's home; a removed cable splits groups; Uplinks per owner;
reach-early only within an owner.

---

## 5. Progression in multiplayer (D1)

### 5.1 Not chosen: shared unlocks

- The host evaluates the gates **once for the farm**: each requirement is met if **any** player meets it
  (hearts with Maru, mine depth, processors crafted, Iridium Bar, Prismatic Shard). `TiersBuilt` stays farm-wide.
- The host writes the unlocked tiers to farm modData (`afterian.StardewEnergistics/TiersUnlocked`).
- **Each client** (host, every farmhand, every split-screen player) adds the letter for every unlocked tier to its
  **own** mailbox on `DayStarted`, and also when it joins (a late joiner gets all letters the next morning, or at
  once through `mailForTomorrow` the first night). Mailboxes stay owned by their player; the host never writes to a
  farmhand's `Farmer`.
- Recipes therefore arrive the normal way, from the letter. Nothing else changes for single player.
- The journal's goals stay per player (each player ticks their own); its "Maru's conditions" box shows the farm's
  progress and who met each requirement.

### 5.2 Chosen (D1): each player earns their own (MP1, done)

- Gates are checked per player against their own stats (as now), but `TiersBuilt` becomes per owner: a tier counts
  as built when **that player's** networks (or a shared group they're in) have it.
- Fixes the stuck case in 1a (T3+ no longer wait on the host's networks), but a new farmhand still starts at T1 and
  must meet Maru on their own.

### 5.3 Migration

Existing saves: farm-wide `TiersBuilt` is kept. With shared unlocks, every tier any player has a letter for counts as
unlocked, so no one loses anything; farmhands catch up on the next morning.

---

## 6. Online farmhands: feature parity

Online farmhands don't share memory with the host. The game syncs objects, their `modData`, buildings, global
inventories and farmers; **it does not sync the mod's own stores** (`DiskStore`, the wire layer, `NetworkManager`'s
caches). Wire is already synced (`WireSync`). The rest follows two patterns:

- **State the farmhand only needs to look at** goes into something the game already syncs: object or farm `modData`
  (small flags) or a global inventory (items). No new replica code to keep in step.
- **Anything that changes state** is a request message to the host, with a reply. Requests are idempotent where
  possible, carry the request ID, and the host re-checks everything (network active, powered, item present).

### 6.1 Audit of farmhand actions

| Action | Today on an online farmhand | Plan |
| --- | --- | --- |
| Learn mod recipes | only from own letters (1a) | MP1 (§5) |
| Craft mod items at the game's crafting menu | works once recipes are known | play test |
| Terminal: take / store plain items | works (`TermTake` / `TermPut`) | keep |
| Terminal: whole items (tools, rings, flavoured) | works (2026-12-05): rows from the host, real items through the farmhand's two handoff boxes (`ToHost_<id>`, `ToPlayer_<id>`); linked chests' other items too | done (`mp-terminal`) |
| Terminal: Craft | hidden (1b) | MP3: crafting checkout (§6.2) |
| Terminal: Autocraft and keep-in-stock | hidden, `auto.hostOnly` | MP3: autocraft over messages (§6.3) |
| Terminal status (power, disks, kinds) | from host | keep |
| Insert a disk into a Storage Rack | rack slots go through modData; the disk's contents exist only on the host | MP2: request `DiskInsert`; host assigns the disk ID (no Guid made on the farmhand) and writes the rack |
| Remove a disk | item rebuilt from the farmhand's empty store, so its tooltip shows it empty | MP2: request `DiskRemove`; host builds the item, farmhand receives it; disk tooltips read a summary the host keeps in the item's modData |
| Craft a bigger disk from a smaller one | `DiskUpgradePatch` upgrades the farmhand's empty copy; host never hears | MP2: patch sends `DiskUpgrade(oldId, newTier)`; host upgrades; keep the ID on the item |
| Break a rack / Core with disks or jobs | `BlockDrops` is host-only; the farmhand's tool breaks it | MP2: play test that a farmhand breaking a rack drops the same as the host; fix if the host's drop handler doesn't see it |
| Link settings (Machine, Shipping, Chest) | modData edits, synced; host rebuilds on `Invalidate` | play test; settings menu shows live data from host |
| "Storage full" markers, Network View | `OverlayRenderer` full-disk check is host-only | MP2: host writes a `Full` flag to each Storage Rack's modData when it changes |
| Wireless Terminal | goes through the same Terminal backends | play test with the remote backend from outdoors and from a friend's cabin |
| Linked chests in a location the farmhand hasn't loaded | host reads them; farmhand never needs them | keep host-side; checkout (§6.2) moves their items too |
| Power Feed, Machine Links, Shipping Links, Power | host only, state in modData | keep; play test a farmhand's cabin network runs while the farmhand is offline |
| Journal goals | per player; network facts from farm modData | per owner where §5 says so |

### 6.2 Crafting checkout (Terminal Craft for online farmhands)

The local flow pulls storage into a temporary inventory, opens the game's `CraftingPage` on it, then puts back what
is left. The online flow does the same through a **global inventory**, which the game already syncs to every
player (it's what Junimo Chests use):

1. Farmhand presses Craft → `CraftOpen(location, tile)`.
2. Host checks the network (active, powered), locks the farmhand's checkout inventory
   `afterian.StardewEnergistics_Craft_<playerId>` with the game's global-inventory mutex, and moves into it **only
   ingredients of recipes that player knows** (the host has every `Farmer`), capped at about 300 stacks so the sync
   stays small. Items from linked chests come too.
3. Host replies `CraftReady` with how many stacks it put in. The farmhand waits until its synced copy of the
   checkout has them (the reply can arrive before the game syncs the items, or the first time the inventory
   itself; up to 3 seconds), then opens `CraftingPage` with that inventory as its only container.
   Crafting uses up ingredients from it; the game syncs the change to the host.
4. Close → `CraftClose`. Half a second later (so the last crafts have synced) the host returns what's left to
   storage (leftovers that don't fit go into the farmhand's backpack by a `Give` reply, then on the ground at their
   feet as a last resort). Opening again before then cancels that late return (it used to empty the new checkout
   while the page was open: "items aren't there, but trying again works"; fixed 2026-12-04, `CheckoutReturns`).
5. **Safety net on the host:** returns every checkout inventory to storage on `PeerDisconnected`, on `DayEnding`
   (before save), on `SaveLoaded` (anything left from a crash), and if a checkout is older than one in-game day.

Disks as ingredients (disk upgrade recipes) are left out of the checkout, matching `RecipeSource`.

### 6.3 Autocraft over messages

`AutocraftBackend` is a set of synchronous delegates today. Change it to callbacks (like `ITerminalBackend`) so the
same `AutocraftMenu` serves both:

| Request | Host does | Reply |
| --- | --- | --- |
| `AutoCraftable` | `crafting.Book(advanced).Outputs` (only recipes some player knows; under D1-alternative, the asking player) | list of item keys |
| `AutoPlan(key, n)` | `crafting.Plan` | steps, missing items, can-run |
| `AutoStart(key, n)` | `crafting.Start` (drop the host-only check) | null or reason |
| `AutoJobs` / `AutoCancel(id)` | `JobsOf` / `Cancel` | job list / ok |
| `AutoStock` / `AutoSetStock(key, n)` | `StockRulesOf` / `SetStockRule` | rules / reason |

Jobs and rules already live in object modData, so the job list can also be read straight from the Core's modData on
the farmhand; the request is the fallback when the Core's location isn't loaded there.

### 6.4 Message protocol

- One place for all types: `Multiplayer/Messages.cs` (type names + DTOs), with the host router and the farmhand's
  pending-request table split out of `TerminalNet` so wire, terminal, disk, craft and autocraft share them.
- Every request carries a request ID; a farmhand times out after 5 seconds with a "Host didn't answer" message and
  frees the menu.
- The host ignores requests from players whose mod version differs (the version check already warns both sides).
- Message size: S7 spike (the Terminal snapshot) measured per request; a network with thousands of kinds sends rows
  in pages of 500.

---

## 7. Split-screen

Split-screen players run in the host's process: shared memory, but SMAPI raises every event **once per screen**, and
`Game1.player` differs per screen.

- **Host-only loops** (Machine Links, autocraft, power, shipping, feeds, progression record) already check
  `Context.IsMainPlayer`; keep them that way and add a test that each runs once per tick with two screens.
- **Per-player state** must be `PerScreen<T>`. Audit: `CraftingService.pendingStockMessage` and its cached recipe
  books (the book must include the screen's player's recipes under D1-alternative), `TerminalNet.pending` and
  `nextRequest`, `GuideService` flags, `WireInput` and `BlockInteraction` cursors and held state, `TestMenu`.
  `DiskUpgradePatch` already uses `PerScreen`.
- **Menus**: two Terminals open on the same network at once (host and split-screen farmhand). The local Craft flow
  pulls all of storage into one screen's temp inventory, so the other screen sees empty storage. Fix: the local
  flow uses the same checkout as §6.2 (one checkout per player, only that player's recipe ingredients), so both can
  craft at once.
- **Ownership**: a split-screen farmhand has a cabin like an online one; §3 applies unchanged.
- **Save/load**: `SaveCoordinator` already skips split-screen farmhands; `Clear` runs only on screen 0. Keep.

---

## 8. Saving

- The host saves everything, as now: the wire layer and disk contents in the mod's save data, block settings and
  jobs in object modData, per-player progress in each `Farmer`'s modData (the game saves farmhands' farmers in the
  host's save).
- **New data**: `TiersUnlocked` (farm modData), each Port's `Share` setting (object modData), each Storage Rack's
  `Full` flag and disk summaries (object/item modData). Owners are derived, not saved.
- **Before every save** (host `DayEnding`/`Saving`): empty every checkout inventory back to storage; drop pending
  request tables on every client.
- **Farmhand leaves mid-action**: `PeerDisconnected` returns their checkout; pending host replies to them are dropped.
- **Save migration** (`SaveMigrator`): no change to `SaveModel` is needed; modData additions default sensibly
  (Ports share, tiers unlocked from letters already sent). Version 0.7.0.

---

## 9. Testing

### 9.1 Core (xUnit, CI)

- `LinkGroupsTests`: the ownership and sharing rules in §4.3.
- `GateEvaluator` with a farm snapshot built from several players (§5.1) or one player (§5.2).
- **Protocol tests**: move the request/reply logic that doesn't need the game (request IDs, timeouts, paging,
  checkout bookkeeping, "return on disconnect") into `Core/Multiplayer/`, and test it with an in-memory loopback
  between a fake host and two fake farmhands: no item is lost or duplicated when a farmhand disconnects at every
  step of a checkout.

### 9.2 In-game play-tester

Every new behaviour gets a scenario and a `PlayTestCoverage` entry (CI enforces).

- **`mp-ownership`** (single process): builds networks in the farmhouse, a cabin and a shed owned by a fake
  farmhand ID; checks owners, joining on the Farm, a private Port, the primary and power.
- **`mp-progression`** (single process): with an extra `Farmer` added to the farm, checks the letters and recipes
  arrive for both under §5.
- **`mp-splitscreen`** (spike S-MP1): starts a second local screen from code (`GameRunner.instance.AddGameInstance`),
  then drives both screens: each crafts at a Terminal at the same time, each uses the Wireless Terminal, both see the
  same storage, host-only loops run once. If a second screen can't be started without a second controller, this
  scenario is skipped with a reason and covered by the manual check.
- **`mp-online` two-process run** (spike S-MP2): `deploy\selftest-mp.bat` starts two SMAPI instances on the PC with
  separate Mods folders: one hosts a copy of the test save with a cabin and opens it to LAN, the other joins by
  IP `127.0.0.1` as the farmhand and runs the farmhand scenario (recipes, Terminal take/store, whole items, craft
  checkout, autocraft, disk insert/remove/upgrade, Link settings, disconnect in the middle of a checkout). The two
  write one combined report. If Steam won't allow two instances, fall back to the manual Deck check below.
- **`playthrough`** gains an optional farmhand who joins at T3 and must have every letter by the next morning
  (single process, extra `Farmer`).

### 9.3 Manual check (`docs/testing/mp.md`, new)

Short steps for the user: host on the PC, join from Deck 1; then two Decks online; then split-screen on the PC.
Each: farmhand crafts a mod item at the crafting menu and at a Terminal; builds a cabin network; joins it to the
host's on the Farm with a Port; sets one Port private and sees the split; leaves mid-craft and checks nothing is lost.

---

## 10. Work order

Each step is one PR with its play tests, merged when green.

| Step | What | Size | Needs |
| --- | --- | --- | --- |
| **MP1** | Progression fix (§5.2): tiers built per owner, gates read the player's own list, old farm-wide list shared out once; `mp-progression` | S | done |
| **MP2** | Farmhand disk actions (§6.1 disk rows): a disk read at a bigger tier upgrades on the host, rack `Full` flags, "disk inserted" counts from the host, a slow-host warning; `mp-disks` | M | done |
| **MP3** | Crafting checkout (§6.2) and autocraft over messages (§6.3) for online farmhands; `mp-craft`. Left for later: linked chests in the checkout, whole items on farmhand Terminals, split-screen checkout (MP5) | L | done |
| **MP4** | Ownership and joining (§3, §4): owners, `FarmLinks` lanes per owner on each cable, private Ports (Network Wrench), cabin leads a group without the farmhouse, reach-early per owner's home, Wireless Terminal opens your own home; Core `FarmLinksTests`, playthrough wrench check. Not yet: Uplink sharing per owner, a lock marker in Network View | M | done |
| **MP5** | Split-screen audit (§7): host-only loops already guarded, per-screen state already `PerScreen`; the local Terminal crafting page now takes only the player's recipe ingredients, so two screens can craft at once. `mp-splitscreen` (S-MP1) left for later: manual check in `docs/testing/mp.md` | S | done |
| **MP6** | `docs/testing/mp.md` (manual checks), decisions and handoff updated, version 0.7.0. Two-process online play-tester (S-MP2) left for later | M | done |

MP1 alone fixes "I couldn't craft" at the game's crafting menu. MP3 fixes the Terminal's Craft button.

### Spikes

- **S-MP1**: can the self-test add a split-screen player from code and feed it synthetic input?
- **S-MP2**: can two SMAPI instances run on one PC (Steam) and join over LAN by IP, unattended?
- **S-MP3**: the 1.6 fields for a cabin's owner and `Building.owner` for buildings ordered by a farmhand.
- **S-MP4**: global-inventory mutex behaviour when a farmhand disconnects while holding it.

## 11. Docs to update when this lands

- `docs/design-plan.md` §6 "Persistence and multiplayer": replace "one shared farm network for all players".
- `docs/decisions.md`: D1 and D2 as the user decides them, plus the Proposed rules here.
- `docs/HANDOFF.md`: remove "online farmhands can't craft or autocraft" from known limits as each step lands.
