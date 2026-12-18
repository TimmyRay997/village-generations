# 安装指南 / Installation

1. 退出游戏。本包面向《前往中世纪》1.2.13 / 1.2.24g、Windows x64、Unity Mono。下载 [聚落世代正式安装包](https://github.com/TimmyRay997/village-generations/releases/latest)。在 Assets 里选 `VillageGenerations-0.4.1.zip`。
2. 如果还没有 BepInEx，下载 [BepInEx 5.4.23.6 Windows x64](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip)。把它解压到含 `Going Medieval.exe` 的文件夹。解压后 `winhttp.dll` 和 `BepInEx` 应和游戏 EXE 同级。
3. 把模组 ZIP 解压到同一个目录。插件应位于 `BepInEx/plugins/VillageGenerations/VillageGenerations.dll`。升级前备份旧 DLL、游戏存档和 `BepInEx/config/VillageGenerations/`。
4. 游戏关闭时从安装包根目录运行 `.\tools\Set-GoingMedievalEntry.ps1 -GameDirectory "游戏目录"`，替换为实际路径。见[启动排障](startup-0.4.0.md)和[家庭迁移](migration.md)。升级时先确认旧版数据来源。
5. 启动游戏，在主菜单打开 **Village Generations**，把 **Next settlement** 切到 **ON** 后再进档。玩家无需安装 .NET SDK。

如果主菜单没有按钮，先检查是否生成最新的 `BepInEx/LogOutput.log`，以及其中有没有 `Loading [Village Generations 0.4.1]`。也可以把[排障指南](install-agent.md)交给你本地的 Agent。分享日志前可遮掉个人路径。

## English

1. Close the game. This release targets Going Medieval 1.2.13 / 1.2.24g, Windows x64, Unity Mono. Under [GitHub Release Assets](https://github.com/TimmyRay997/village-generations/releases/latest), download `VillageGenerations-0.4.1.zip`.
2. If needed, extract [BepInEx 5.4.23.6 for Windows x64](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip) beside `Going Medieval.exe`. Check that `winhttp.dll` and `BepInEx` are at that level.
3. Extract the mod ZIP to the same directory. Check for `BepInEx/plugins/VillageGenerations/VillageGenerations.dll`. Before upgrading, back up your previous DLL, saves, and `BepInEx/config/VillageGenerations/`.
4. With the game closed, run `.\tools\Set-GoingMedievalEntry.ps1 -GameDirectory "D:/Games/Going Medieval"` from the package root using your actual path. See [startup](startup-0.4.0.md) and [migration](migration.md) before upgrading.
5. Start the game, open **Village Generations** in the main menu, and turn **Next settlement** on before loading or starting a settlement. The .NET SDK is only needed to build from source.

If the button is missing, check for a fresh `BepInEx/LogOutput.log` containing `Loading [Village Generations 0.4.1]`. You can give the [agent guide](install-agent.md) to a local assistant for troubleshooting.
