# 家庭数据迁移 / Family migration · 0.4.1

启用模组后，读入已有家庭数据或成功保存时，会在游戏安装目录外建立副本。下次换游戏安装目录，先安装模组并启用，再读同一存档。当前安装已有家庭文件时始终优先使用。缺失时才按存档完整路径与内容的 SHA-256 匹配恢复。迁移不会替换已有记录，正常的游戏存档操作仍会更新当前安装的家庭数据。

- 本地记录位于游戏目录的 `BepInEx/config/VillageGenerations/`。
- 共享备份位于 `%USERPROFILE%/AppData/LocalLow/Foxy Voxel/Going Medieval/VillageGenerations/Backups/`。每个不同版本的存档可能新增一个小型 JSON 文件，不自动清理。转移电脑前请一并备份存档和家庭文件。改名、移动存档或更改 Windows 用户路径后不会自动匹配。
- 从 0.4.0 或更早版本升级时，建议先在旧目录安装新版，开启模组并读取要迁移的档，确认日志出现 `Family backup created`。也可以在新安装首次启动后退出游戏，在 `BepInEx/config/local.villagegenerations.goingmedieval.cfg` 的已有配置段填写旧版游戏目录，重启并启用后逐个读档。旧版只有路径标识，请确认存档槽没有被复用，迁移完成后清空此项。不要把示例路径原样照抄。

```ini
[Migration]
PreviousGameDirectory = D:/Games/Going Medieval Old
```

在 `BepInEx/LogOutput.log` 中查找 `Family migrated from` 与 `Family state loaded`。若出现 `Family state unavailable`，先退出并备份，再检查旧目录、权限、JSON 和版本。请勿用空文件替换旧数据。

## English

With the mod enabled, loading existing family data or saving creates a shared copy outside the game installation. Install and enable the mod in the new installation and load the same save. Existing local files take priority. Recovery only fills missing files when both the full save path and the SHA-256 of the save contents match. Ordinary game saves still update local family state.

Back up both folders listed above. Shared backups can accumulate one JSON file per revision. Moving or renaming saves or changing Windows profile paths prevents automatic matching.

For 0.4.0 and older, upgrade the old installation first and load each desired save with the mod enabled. Alternatively, after the first launch, close the game and set the existing `[Migration]` entry shown above in `BepInEx/config/local.villagegenerations.goingmedieval.cfg` to the old game root. Legacy files identify saves by path only. Verify the slot was not reused, enable the mod, load each desired save and clear the setting afterward. Check `BepInEx/LogOutput.log` for `Family migrated from` and `Family state loaded`. On errors, preserve your files and check access, paths and format before saving.
