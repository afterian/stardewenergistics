# Multiplayer: in-game checks

What `docs/multiplayer-plan.md` MP1–MP5 changed. The automatic part first (PC, game closed):
`deploy\selftest.bat -Only mp-progression,mp-disks,mp-craft,mp-terminal,machine-chain,disks,disk-upgrade,autocraft,terminal,quest,playthrough`.

Then with two players. Easiest first: **host on the PC, farmhand on Deck 1** (Co-op → Host on the PC, the Deck joins
with the PC's invite code or LAN). Both need the same build (the Deck updates on launch). Give the farmhand a cabin.
Test mode on in the mod settings makes the materials quick (F7 / both sticks).

| # | Who | Do this | Expect |
| --- | --- | --- | --- |
| 1 | Farmhand | New farmhand, talk to Maru once, sleep | Maru's letter arrives for the **farmhand** the next morning with the T1 recipes; the farmhand can craft a Processor Press at the game's crafting menu |
| 2 | Farmhand | Host already at T3+; farmhand presses 5 Copper Processors, reaches Mines 20, 2 hearts with Maru, sleeps | Farmhand gets the T2 letter (their own progress counts, not the host's) |
| 3 | Farmhand | Build storage (Core, Storage Rack, Terminal, power) **in the cabin**, sleep | It counts toward the farmhand's T3 letter; the host's list doesn't change |
| 4 | Farmhand | Put a disk into the cabin's Storage Rack | The message shows the disk's real kinds/items (asked from the host) |
| 5 | Farmhand | Terminal → Craft; craft something from stored materials; close | Crafted; leftovers back in storage; nothing duplicated or lost (check the Terminal) |
| 6 | Farmhand | Terminal → Craft, then quit the game while the page is open; host checks the Terminal | Everything taken out for crafting is back in storage |
| 7 | Farmhand | Crafting Rack in the cabin: Terminal → Autocraft, plan and start a job; cancel another | Same as for the host: the job runs, the cancel returns its items |
| 8 | Farmhand | Craft an Iron Disk from a used Copper Disk, put it back in a rack | Same items, Iron limits (bigger) |
| 9 | Farmhand | Fill a disk completely | The "full" marker shows on the farmhand's screen too (within 10 game minutes) |
| 10 | Both | Each puts a Network Port outside their own building (farmhouse, cabin) on one cable | Each Terminal now shows both players' storage |
| 11 | Farmhand | Network Wrench on the cabin's Port | "Port is now private"; the Terminals split back to each player's own storage. Wrench again joins them |
| 12 | Host | Wrench the farmhand's Port | "This Port belongs to …" is **not** shown for the host: the host may change any Port |
| 13 | Farmhand | Wrench the host's Port | "This Port belongs to <host>'s building…", nothing changes |
| 14 | Farmhand | Wireless Terminal on the farm | Opens the farmhand's **own** cabin network (if it has one) |

Then **two Decks online** (same checks 1, 5, 10, 11), and **split-screen on the PC**:

| # | Do this | Expect |
| --- | --- | --- |
| 15 | Both screens open a Terminal on the same network and press Craft at the same time | Both crafting pages show their own recipes' ingredients; each can craft; closing both puts everything back |
| 16 | Split-screen player 2 talks to Maru, sleeps | Player 2 gets their own T1 letter |

Online farmhand, any item type (0.7.1):

| # | Who | Do this | Expect |
| --- | --- | --- | --- |
| 17 | Farmhand | At a Terminal, store a Jelly, a Wine, a ring and an enchanted tool | Each leaves the backpack and shows as a row (with its flavour) a moment later; no "only the host" message |
| 18 | Farmhand | Take each of them back | Each lands in the backpack within a second, identical (flavour, enchantments) |
| 19 | Farmhand | Fill the disks' kinds, then store a new kind of whole item | "Your disks hold as many kinds…", and the item comes back to the backpack |
| 20 | Host | Put a Machine Link on one Preserves Jar in a row of jars, set it up with fruit in storage | Within a second or two every jar in the row fills; finished jam goes into storage and shows on the **farmhand's** Terminal too |
| 21 | Either | Place one more jar touching the row | It fills within a second or two, without breaking and re-placing anything |

Report anything odd with the SMAPI log (https://smapi.io/log) from **both** players.
