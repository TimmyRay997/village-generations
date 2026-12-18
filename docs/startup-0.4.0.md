# 聚落世代 0.4.0 启动排查

## Windows 首次安装

在含有 `Going Medieval.exe` 的目录安装 BepInEx 5.4.23.6 x64，再将测试包里的 `BepInEx` 文件夹合并到该目录。测试包不含加载器。退出游戏，在解压后的测试包根目录打开 PowerShell，替换游戏路径后运行以下命令。

```powershell
.\tools\Set-GoingMedievalEntry.ps1 -GameDirectory "E:\games\Going Medieval v1.2.24g"
```

首次启动前也可以运行。脚本会在缺少 BepInEx.cfg 时创建入口配置，已有默认配置则先备份再修改。入口会影响所有插件，遇到其他自定义入口请先核对兼容性。

## 无按钮时如何启用

第一次启动后，打开游戏目录下的 `BepInEx/config/local.villagegenerations.goingmedieval.cfg`。退出游戏后编辑已有的 `[General]` 段，保存并重启游戏。

```ini
[General]
AutoEnable = true
HideControls = false
```

`AutoEnable` 默认关闭。设为 true 后，读档和新建聚落时默认启用模组。主菜单的 **Next settlement** 可手动更改本次选择。已有的 `Enabled` 是旧设置，不能代替 `AutoEnable`。

`HideControls` 仅用于排查。设为 true 可关闭模组界面，测试无按钮时是否仍能进入聚落并恢复家庭数据。

进入聚落后查看 `BepInEx/config/VillageGenerations-diagnostics.txt`。记录包含版本、补丁注册、菜单绘制、启用来源和家庭数据统计。按钮执行过绘制仍可能被遮挡。若该文件没有生成，检查同一次启动的 `BepInEx/LogOutput.log` 中的插件版本和错误信息。

## 进档后仍显示“尚未读档”

在 1.2.13 和 1.2.24g（游戏内显示 1.2.24）上，BepInEx 5.4.23.6 的默认入口可能显示插件已加载，但主菜单没有按钮，或进档后收不到回调。这时仅开启 AutoEnable 仍可能无效。检查日志是否包含 `Patching [UnityEngine.CoreModule]`。如果是，退出游戏，运行上面的脚本，或备份 `BepInEx/config/BepInEx.cfg` 后在已有的配置段里手动调整三项。

```ini
[Preloader.Entrypoint]
Assembly = Assembly-CSharp.dll
Type = MainMenuView
Method = Start
```

这三项会影响同一游戏内全部 BepInEx 插件的加载时机。已有其他自定义入口时先检查兼容性。项目中的 `tools/Set-GoingMedievalEntry.ps1 -GameDirectory "游戏目录"` 可备份并修改默认入口，检测到其他自定义值时会停止。恢复时退出游戏并用备份还原 BepInEx.cfg。

重启后进入主菜单，再加载测试副本。检查日志中的 `Patching [Assembly-CSharp]`、`Settlement loaded with Village Generations ON` 和 `Family state loaded`。可用诊断文件中的村民人数及家庭记录数核对读档结果。
