# Village Generations 0.3.16

A family and population mod for **Going Medieval v1.2.13**, Windows x64, Unity Mono, using **BepInEx 5**.

[家谱和年龄速度开发预览 / Family tree and aging preview](docs/family-tree-preview.md)

## Features

- **Natural conception.** Once per game day, the mod can draw an eligible pair and roll their conception chance. The defaults are 2% for spouses and 2.5% for unmarried pairs. Both must have at least 80 mutual affection by default. Default ages are 16–45 for mothers and 16–60 for fathers. The configurable minimum has a floor of 14. Gestation and population cap default to 30 days and 30 settlers.
- **Pregnancy.** Adjustable weight gain, reduced combat effectiveness that worsens later in the pregnancy, and experimental visible pregnancy on summer clothes from the second trimester onward. Pregnancy and appearance recover from saved state. Heavy armour and other outfits do not use the summer-clothes prototype.
- **Nursing and appetite.** The default-on conception pause applies while a mother has a living child under two in the settlement. The setting can be turned off in the mod menu. During this period her work speed is multiplied by 0.8 and her hunger drain by 1.1. Children under two have half the usual hunger drain. The menu switch affects conception eligibility.
- **Birth and family.** Newborns start at age one, inherit the mother's surname and may inherit skin and hair colour. New parent–child relationships start at a minimum of 50 affection in both directions. Married parents gain +20 mutual affection when their shared child is born. Births appear in personal logs and the village history, with an on-screen announcement. Parents get +12 birth joy; nearby family members can receive comfort and relatives can grieve a death or banishment.
- **Marriage.** Designate spouses, hold a small in-menu ceremony, divorce or remarry. Wedding moods and shared-bedroom moods depend on affection. An exclusively shared couple's bedroom can satisfy supported private-bedroom requirements. Divorce has its own sadness effect, removed when the same pair remarries.
- **Child development.** Work is blocked during the first two quarters. Work speed is then 30% until age two, 50% from ages 2–9, and returns to normal at age 10. Ages 2–9 earn 8× and ages 10–15 earn 4× XP from the same amount of eligible work. Construction's timed XP uses 4× in both bands. The game's XP rules, including daily limits, still apply. Repeated practice can unlock the first passion tier. Children under 16 have reduced ranged and melee accuracy; their visual scale grows with age, and facial hair is suppressed before 15.
- **In-game controls and save support.** Choose whether to enable the mod for your next settlement from the main menu. Adjust core settings from the in-game controls. Per-save family and pregnancy state is stored in the BepInEx configuration directory. Appearance updates on load and once per game day.

Nursing uses the game's hunger drain and work speed attributes. It does not add a feeding animation or require another settler to carry food to the child. The pregnancy mesh uses the existing summer clothing, and the marriage ceremony uses menus and logs. A formal wedding event and universal child protection are outside this build.

## Install

1. Install BepInEx 5 for Windows x64 Unity Mono.
2. Extract the mod ZIP into the folder containing `Going Medieval.exe`. The plugin should be at `BepInEx/plugins/VillageGenerations/VillageGenerations.dll`.
3. Start the game, open **Village Generations** on the main menu, and turn **Next settlement** on before loading or starting a settlement. Default is off.

When backing up or moving a modded save, keep the game's save files and the matching state under `BepInEx/config/VillageGenerations/`. The mod keys its state using the full save path.

## Build from source

Use the .NET SDK and your local game and BepInEx installations.

```powershell
dotnet build src/VillageGenerations.csproj -c Release -p:GameManagedDirectory="D:/Games/Going Medieval/Going Medieval_Data/Managed" -p:BepInExCoreDirectory="D:/Games/Going Medieval/BepInEx/core"
```

The packaged plugin uses game assemblies from the local installation and does not redistribute them. See `THIRD_PARTY_NOTICES.md` for component information.
