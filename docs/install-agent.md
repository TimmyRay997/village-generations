# v0.5.3 安装排障 / Troubleshooting

[安装包和步骤 / Downloads and setup](install.md) · [家庭数据迁移 / Migration](migration.md) · [入口和诊断 / Startup](startup-0.4.0.md)

## 交给本地 Agent / Prompt for a local assistant

> 帮我安装或排查《前往中世纪》的模组。先确认我需要家庭版 Village Generations 0.5.3、独立外观版 Village Looks 0.1.0，还是两者。请核对实际启动目录和游戏版本，关闭游戏后按本页和安装指南操作。保留其他模组和全部存档，备份原有插件、配置和家庭数据。下载 Release 里对应的安装包，核对校验值。确认加载器入口和日志，区分“插件加载”“菜单绘制”“读档启用”三个阶段。未经我同意不要动正式存档或上传日志。最后告诉我改动、备份位置和已验证的结果。

> Help me install or diagnose Village Generations 0.5.3, Village Looks 0.1.0, or both. Confirm the desired plugins and the game directory I actually use. Follow this guide with the game closed. Back up the existing plugins, settings and family data, and preserve other mods and all saves. Verify the selected release assets, loader entry and logs. Distinguish plugin startup, menu rendering and actual activation. Do not access live saves or upload logs without my permission. Report changes, backup locations and what you verified.

## 日志怎么看 / What to check

打开刚刚启动的游戏目录里的 `BepInEx/LogOutput.log`，按下列顺序检查。分享日志前遮掉个人路径。
Check a **fresh** `BepInEx/LogOutput.log` in the active game directory. Redact personal paths before sharing excerpts.

| 现象 / Symptom | 检查 / Action |
| --- | --- |
| 日志没更新 / No new log | 核实实际运行的 EXE、Windows x64 Mono、BepInEx 5、`winhttp.dll` 和 `doorstop_config.ini` 所在层级。 / Check the executable, loader architecture and file layout. |
| 日志有 BepInEx，版本不对或没有插件 / Wrong version or missing plugin | 在 `BepInEx/plugins` 递归检查重复 DLL 和多套安装目录。核对 `Loading [Village Generations 0.5.3]` 或 `Loading [Village Looks 0.1.0]`。 / Look for duplicates, nested installs, errors and the correct versions. |
| 加载成功，却没有家庭按钮 / Loaded, no family button | `Chainloader startup complete` 仅代表加载器完成。检查 `Patching [Assembly-CSharp]`。如果是 `UnityEngine.CoreModule`，退出后按[入口说明](startup-0.4.0.md)核对配置。 / Check the entry point, then inspect `BepInEx/config/VillageGenerations-diagnostics.txt` for menu and settlement state. |
| 主菜单开关为 OFF / Family simulation off | 读档前选 `Turn ON`。无法操作菜单时，首次生成配置后退出游戏，在 `BepInEx/config/local.villagegenerations.goingmedieval.cfg` 已有的 `[General]` 里设置 `AutoEnable = true` 和 `HideControls = false`，重启。 / To opt into automatic activation, edit the existing keys while closed and restart. This affects subsequent loads, including other saves. |
| 进档后家庭无效 / No family state | 在经授权的独立副本中核对 `Settlement loaded with Village Generations ON` 和已有家庭的 `Family state loaded`。看到 `Family state unavailable` 先保留原文件。 / On an authorized isolated copy, check activation and family records separately. Keep the originals if a conflict is reported. |
| 只有美化版，没有按钮 / Looks alone, no button | 正常。查 `Village Looks ready` 和读档后的 `Village Looks applied`。配置在 `BepInEx/config/local.villagelooks.goingmedieval.cfg`。 / No standalone UI is expected. Check both log entries and the generated config. |
| 看不到童装或孕装 / No child or maternity clothes | `Ctrl+F8` 勾选相应功能。普通孕装从孕中期开始，身甲会遮盖便服。 / Enable the outfit settings. Check the stage of pregnancy and armour. See [appearance options](portraits-0.5.3.md). |

## 备份和隔离 / Backup and isolation

家庭版附带可选的 PowerShell 7 备份工具。游戏关闭时在解压目录运行。目标文件夹需已存在，并位于游戏和玩家目录之外。该脚本校验存档、索引、家庭目录和家庭插件配置，输出 `verified.csv`。另外备份游戏目录的 `BepInEx/config` 和旧插件，保留加载器及外观设置。

The family ZIP includes an optional PowerShell 7 backup script. Run it with the game closed and an existing destination outside the profile and game folders. It checks saves, the index, family directories and family settings against `verified.csv`. Separately copy the existing plugins and full `BepInEx/config` for the loader and appearance settings.

```powershell
.\tools\Backup-VillageProfile.ps1 -ProfileDirectory "$env:USERPROFILE/AppData/LocalLow/Foxy Voxel/Going Medieval" -GameDirectory "D:/Games/Going Medieval" -BackupDirectory "E:/Backups"
```

游戏会按聚落内部名称轮换自动档。改名副本或在同一 `VillageSaves` 下另建目录仍可能覆盖最老的原档。安装排障先看菜单和日志。需要读档测试时，使用独立系统用户或已核验的独立存档根目录，确认索引、家庭文件和共享备份也隔离，前后核对原文件校验值。

The game rotates autosaves by internal village name. Renaming a copy under the same `VillageSaves` can still evict an original autosave. Diagnose startup from the main menu and logs first. Use a separate OS user or verified separate save root for play tests, including a separate index, family directory and shared backups. Compare original hashes afterward.
