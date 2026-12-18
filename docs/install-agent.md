# 聚落世代 v0.4.1 安装与排障 / Install and troubleshoot

## 中文

1. 本安装包适配 Windows x64、Unity Mono 版《前往中世纪》1.2.13 / 1.2.24g。[下载模组安装包](https://github.com/TimmyRay997/village-generations/releases/download/v0.4.1/VillageGenerations-0.4.1.zip)。
2. 退出游戏。下载 [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) 的 `BepInEx_win_x64_5.4.23.6.zip`，解压到含 `Going Medieval.exe` 的文件夹。解压后 `winhttp.dll` 和 `BepInEx` 应和游戏 EXE 同级。
3. 把模组 ZIP 也解压到同一个游戏目录。确认插件在 `BepInEx/plugins/VillageGenerations/VillageGenerations.dll`。
4. 游戏关闭时从安装包根目录运行 `.\tools\Set-GoingMedievalEntry.ps1 -GameDirectory "游戏目录"`，替换为实际路径。见[启动排障](startup-0.4.0.md)和[家庭迁移](migration.md)。升级时先确认旧版数据来源。
5. 启动游戏。在主菜单点 **Village Generations**，把 **Next settlement** 切到 **ON**，再读档或新开档。

### 可以直接复制给本地 Agent

> 请帮我安装或排查《前往中世纪》的 Village Generations v0.4.1。我会给你游戏安装路径。先确认游戏已退出、定位实际运行的 Going Medieval.exe、确认游戏是 Windows x64 / Unity Mono 的 1.2.13 / 1.2.24g。按本页下载正式安装包和 BepInEx 5，不要把 GitHub 自动生成的 Source code ZIP 当成安装包。如果已有模组文件，先备份 DLL 和 BepInEx/config/VillageGenerations/。请保留所有存档和其他模组，先不要用我的正式档验证。安装后检查新生成的 BepInEx/LogOutput.log，确认出现 BepInEx 启动和 Loading [Village Generations 0.4.1]。如果日志没生成，检查 exe 同目录的 winhttp.dll 和 doorstop_config.ini、BepInEx 版本和解压层级。如果日志有 BepInEx 却没加载插件，检查 DLL 路径和日志错误。如果模组已加载但没有生效，检查主菜单 Next settlement 是否在读档前启用。最后告诉我你发现的原因、改了哪些文件，以及你实际验证到了哪一步。玩家不需要安装 .NET SDK。

如果要发日志求助，先遮掉个人路径或其他敏感信息。

## English

1. Use Going Medieval 1.2.13 / 1.2.24g for Windows x64 (Unity Mono). [Download the mod ZIP](https://github.com/TimmyRay997/village-generations/releases/download/v0.4.1/VillageGenerations-0.4.1.zip).
2. Exit the game. Extract the [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) Windows x64 ZIP beside `Going Medieval.exe`. Check that `winhttp.dll` and the `BepInEx` directory are beside the executable.
3. Extract the mod ZIP to the same directory. Check for `BepInEx/plugins/VillageGenerations/VillageGenerations.dll`.
4. With the game closed, run `.\tools\Set-GoingMedievalEntry.ps1 -GameDirectory "D:/Games/Going Medieval"` from the package root using your actual path. See [startup](startup-0.4.0.md) and [migration](migration.md) before upgrading.
5. Start the game, open **Village Generations** in the main menu, and turn **Next settlement** on before loading or starting a settlement.

> Local agent prompt: Help me install or troubleshoot Village Generations v0.4.1 using these instructions. Confirm the executable path and game version, back up any existing plugin DLL and its state in BepInEx/config/VillageGenerations/, and preserve saves and other mods. Verify the main-menu button and a fresh BepInEx/LogOutput.log showing Loading [Village Generations 0.4.1]. If needed, check the loader files, archive layout, and Next settlement toggle in that order. Use a separate test save and report what changed and what you verified. Players do not need the .NET SDK.
