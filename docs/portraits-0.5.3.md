# 聚落世代与村民外观 · Village Generations 0.5.3 + Village Looks 0.1.0

两个模组都是独立的 BepInEx 插件，可以分别安装、更新或移除。安装时只复制需要的包，不安装开发工具。本次版本在 Windows x64 的《前往中世纪》1.2.24g 和 BepInEx 5.4.23.6 上做过实机测试。1.2.13 只做了 API 编译检查。

[下载安装 / Installation](install.md) · [排障 / Troubleshooting](install-agent.md)

| 使用方式 | 游戏里的变化 | 设置 |
| --- | --- | --- |
| [Village Generations 0.5.3](VillageGenerations-0.5.3-install.txt) | 家庭玩法、孩子身高、童装、显怀与托腹 | 主菜单选择是否开启本局。外观选项默认关闭 |
| [Village Looks 0.1.0](VillageLooks-0.1.0-install.txt) | 留白的低多边形脸型，发型和胡须，过渡学徒装、成年体型和衣服 | 单装默认开启。使用独立配置文件 |
| 同时安装、启用家庭玩法 | 根据真实家谱组合外貌，孕装按母亲体型选尺寸 | 家庭设置页多出人物外观选项，仍使用两个配置文件 |

若只要外观，单装 Village Looks 即可。加载器单独安装。保留现有家庭数据，每种 DLL 在 `BepInEx/plugins` 下只留一份。主菜单看不到家庭按钮时可参考分包说明，用 `AutoEnable` 配置开启家庭玩法。外观模组没有单独的主菜单按钮。

## 家谱怎样影响外貌

![双亲和孩子 / Parents and children](images/family.png)

每个没有亲子记录的村民，按地图种子和人物编号获得固定的基础特征。子女从双亲各取五项。十项包括脸宽、下颌、眼形与太阳穴、眉弓、鼻梁、下半脸、瞳色、体格、肩宽和颊形。默认只用几何起伏表现脸部，保留原版留白。瞳色随特征计算，默认不显示。只有手动打开 `PaintedFaces` 才会出现眼睛、眉毛和唇线。

- 有记录的祖辈同样参与计算。亲属离村后，只要家谱保留了原有编号和关系，仍然可以追溯。
- 只知道一位家长时，另一半取自孩子自身的基础特征。家庭模组关闭或缺失时，所有人独立生成。重新启用原有家谱会恢复原来的遗传结果。
- 肤色、发色继承沿用家庭模组的出生流程。外观模组读取人物现有的颜色，不给既有人物改种族、宗教、发色、体重或工作属性。发型沿用原有类别，不把父母的发式直接复制给孩子。
- 体格分为三档，档内仍有差别。肩宽单独计算。18 岁起，便服表现出体型差异。16 至 17 岁保留中性的学徒便服。童装跟随家庭模组记录，未成年人的工作、战斗和成长规则不由外观模组改变。

![不同成人体型 / Adult builds](images/builds.png)

## 穿衣与动作

![两位村民从孕早期到晚期，最后一列展示托腹 / Pregnancy stages and resting hand gesture](images/maternity.png)

普通夏装和冬装受支持。戴头部装备时保留原版头部，身甲优先于普通便服。外来模组的未知发型保持原样，贴合度未经保证。儿童穿上身甲或头部装备会回退到原来的服装显示。

孕装默认在孕中期开始显示，常规模式只用于未穿身甲的普通夏装或冬装。开启全孕期选项时，早期用平腹围裙，随后两阶段向前、向下增加体积。身甲仍在物品栏，防护值和耐久不变。头盔、武器、盾牌保留原版显示。合装时，外观模组先让出身体，家族衣服接管身体渲染，面部保持独立。卸下孕装或更换装备会释放临时网格。

开启托腹选项后，孕中晚期站立和慢走时，左手可以轻托腹部。只调整新衣服使用的三个附加关节。跑步、进食、工作、睡觉、征召及未识别动作保持游戏动画。大幅奔跑、弯腰和部分携带物仍可能让裙摆、手或腰包轻微相交。这两个模组只替换聚落中的实时模型，不替换角色编辑器、列表头像或家谱图片。

![同一角色成长到成年 / The same settler growing up](images/growing-up.png)

## 构建与验证

开发时可用 .NET 8 SDK，玩家无需安装 SDK。分别构建两个项目，在下面的示例中将游戏路径替换为本机安装位置。

```powershell
$game = 'D:/Games/Going Medieval'
$core = "$game/BepInEx/core"
$managed = "$game/Going Medieval_Data/Managed"
dotnet build src/VillageGenerations.csproj -c Release "-p:BepInExCoreDirectory=$core" "-p:GameManagedDirectory=$managed" --configfile tools/NuGet.Config -o artifacts/family
dotnet build src-looks/VillageLooks.csproj -c Release "-p:BepInExCoreDirectory=$core" "-p:GameManagedDirectory=$managed" --configfile tools/NuGet.Config -o artifacts/looks
dotnet run --project tools/test-looks/LineageTests.csproj
```

两个项目不引用对方的程序集。可选对接使用已有游戏类型和 .NET 委托，包含双亲查询、孕装尺码、身体显示权和设置页。外观模组在读档、人物加入、年龄改变、装备变化或配置切换时重建需要的部分，分批处理村民。不会每帧扫描聚落。启用托腹后，只有可见的对应衣服才会运行姿势计算。

## English

This release contains two separately installable BepInEx 5 plugins for Going Medieval. [Village Generations](VillageGenerations-0.5.3-install.txt) owns family records, children's outfits and maternity wear. [Village Looks](VillageLooks-0.1.0-install.txt) is an independent appearance mod with unpainted faces by default, fitted hairstyles, beards, apprentice tunics and several adult builds. Painted eyes, brows and lips are optional and off by default.

When both are active, each child with two known parents draws five features from each, with no new save data. Apparel also follows the mother's build. Equipping armour normally restores the game's body. The optional maternity override leaves gameplay equipment and armour stats intact. The optional hand pose affects the dress rig only. Large steps, tools and bags may still clip. Live settlement models only. Tested in a redirected copy on 1.2.24g, with a compile check against 1.2.13.


## 兼容性和性能 / Compatibility and performance

在隔离副本中分别运行两个模组，也让二者一起运行。测试了新生儿读档后的外貌、换装和关闭功能后的外观恢复。图中角色使用测试相机摆位。首次启用时可能有短暂停顿。1.2.24g 测试中，游戏正常速度、固定镜头、同屏 30 人时，关闭和打开全部外观的平均帧耗分别为 31.47 与 31.73 毫秒，超出 50 毫秒的帧从 4/1146 增到 13/1137。结果仅供参考。其他改动相同模型的插件可能冲突。

Each plugin ran independently and both ran together in an isolated game copy. Checks included a newborn's appearance after reloading, equipment changes and restoring native visuals. Screenshots use staged in-game views. In a fixed-camera test with 30 visible settlers at normal speed, mean frame time changed from 31.47 to 31.73 ms with all appearance options on. Frames above 50 ms rose from 4/1,146 to 13/1,137. This single 1280 × 800 batch-mode sample cannot predict performance on other systems. Expect a possible pause on first activation. Other mods replacing the same models may conflict.
