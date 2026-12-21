# 安装指南 / Installation

**《前往中世纪》Windows x64 · Unity Mono · BepInEx 5.4.23.6**
在游戏 1.2.24g 实测。1.2.13 仅编译验证。玩家无需安装 .NET SDK。

| 想要的功能 / Features | 下载 / Download |
| --- | --- |
| 婚配、生育、家谱、童装与孕装 / Family simulation and outfits | [VillageGenerations-0.5.3.zip](https://github.com/TimmyRay997/village-generations/releases/download/v0.5.3/VillageGenerations-0.5.3.zip) |
| 头型、发型、胡须与成人体型 / Standalone appearance mod | [VillageLooks-0.1.0.zip](https://github.com/TimmyRay997/village-generations/releases/download/v0.5.3/VillageLooks-0.1.0.zip) |
| 孩子继承双亲的脸型和体格 / Family resemblance | 两个都装并启用家庭玩法 / Install both and enable the family simulation |

## 中文

1. **先退出游戏并备份。** 保存旧版 DLL、游戏目录下的 `BepInEx/config` 和整个 `%USERPROFILE%/AppData/LocalLow/Foxy Voxel/Going Medieval` 玩家目录。尤其保留存档索引、家庭 JSON 和共享备份。跨目录升级请看[迁移指南](migration.md)。
2. 找到**实际运行的** `Going Medieval.exe`。尚未安装加载器时，把 [BepInEx 5.4.23.6 Windows x64](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip) 解压到该目录。确认 `winhttp.dll`、`doorstop_config.ini` 和 `BepInEx` 与 EXE 同级。
3. 把选好的安装包先解压到临时目录。将其中的 `BepInEx` 文件夹合并进游戏目录。每种插件只保留一份，旧版 DLL 请备份到 `plugins` 外。GitHub 自动提供的 `Source code` 仅供开发。
4. **首次安装检查加载入口。** 在任一已解压的安装包根目录打开 PowerShell，将下面的游戏路径替换为实际路径。两个包都装也只需配置一次。若原本已经是 `MainMenuView.Start`，跳过这一步。

```powershell
.\tools\Set-GoingMedievalEntry.ps1 -GameDirectory "D:\Games\Going Medieval"
```

脚本会创建缺失的入口配置，或备份并修改默认配置。已有自定义入口时会停止。加载入口影响同目录下所有 BepInEx 插件，遇到其他自定义值请先确认兼容性。若系统限制脚本运行，可按[手动配置步骤](startup-0.4.0.md)核对下面三项。

```ini
[Preloader.Entrypoint]
Assembly = Assembly-CSharp.dll
Type = MainMenuView
Method = Start
```

5. **进入游戏。** 家庭版在主菜单点 **Village Generations → Turn ON**，看到 **Next settlement: ON** 后再进档。`Ctrl+F7` 打开婚配和家谱，`Ctrl+F8` 打开设置。童装、孕装与托腹需要手动勾选。单装外观版默认读档生效，没有独立按钮，默认不画眼睛。
6. **升级后先另存新槽。** 看到家庭记录恢复提示时请保留旧档和备份。遇到数据冲突先停止覆盖旧档。[安装排障和 Agent 说明](install-agent.md)包含日志检查方法。

## English

1. Exit the game. Back up your previous plugins, `BepInEx/config` and the entire player folder shown above, including the save index and shared family files. See [migration](migration.md) if you are changing installations.
2. Use the directory containing the copy of `Going Medieval.exe` you actually launch. If needed, extract [BepInEx 5.4.23.6 Windows x64](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip) beside the EXE. Check for `winhttp.dll`, `doorstop_config.ini` and the `BepInEx` directory at that level.
3. Extract each selected ZIP to a temporary directory, then merge its `BepInEx` folder into the game directory. Keep one DLL per mod. Store old versions outside `plugins`. Players can skip the SDK and GitHub's automatic source archives.
4. With the game closed, verify the loader entry above. If needed, run the PowerShell command shown above from either extracted package, using the actual game path. Run it once per installation. It backs up default settings before changing them and stops on custom values. This affects every BepInEx plugin in that game. You can also back up `BepInEx/config/BepInEx.cfg` and edit its existing section by hand.
5. For **Village Generations**, choose **Turn ON** before loading. Use **Ctrl+F7** for family and **Ctrl+F8** for settings. Children's outfits, maternity wear and the resting hand pose are opt-in. **Village Looks** works on load with no standalone menu. Painted facial features default to off. Some in-game labels are in Chinese.
6. Save to a fresh slot after upgrading. Preserve backups if recovery reports a conflict. See [troubleshooting](install-agent.md). Tested in game on 1.2.24g. The 1.2.13 check was compile-only.

## 安装路径 / Installed files

```text
Going Medieval.exe
BepInEx/
  core/BepInEx.dll
  plugins/VillageGenerations/VillageGenerations.dll
  plugins/VillageLooks/VillageLooks.dll
```

只装一个模组时只需要对应的那一行。卸载时退出游戏，移出对应的 DLL。停用家庭玩法后，已有村民和原版日志仍会保留，新保存的进度不会更新家庭记录。
For a single mod, keep just its corresponding plugin. To uninstall, close the game and move that DLL outside `plugins`. Disabling the family simulation leaves existing settlers and native journal entries in place. Saves made while disabled will not update the family records.

[家谱与卧室 / Family trees and bedrooms](v0.5.0.md) · [外观 / Appearance](portraits-0.5.3.md) · [存档迁移 / Migration](migration.md)
