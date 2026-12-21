# 聚落世代 · Village Generations

在《前往中世纪》里安排婚配，见证孩子出生、长大，再从家谱里找到下一代。也可以单独给村民换上更有区别的发型、脸型和衣服。

Build a family across generations in Going Medieval. Arrange marriages, raise children and follow their descendants, or give your settlers a new look without changing the simulation.

![父母与两个孩子的游戏内造型 / Parents and children in game](docs/images/family.png)

## 下载 / Downloads

**Windows x64 · Unity Mono · [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip)**
1.2.24g 实机测试，1.2.13 编译检查。 / Tested in game on 1.2.24g. Compile check only on 1.2.13.

| 下载 / Package | 功能 / Features | 启用 / Activation |
| --- | --- | --- |
| [聚落世代 · Village Generations 0.5.3](https://github.com/TimmyRay997/village-generations/releases/download/v0.5.3/VillageGenerations-0.5.3.zip) | 婚配、生育、成长、家谱、童装与孕装 / Marriage, birth, family trees and outfits | 进档前选 **Turn ON**。童装与孕装另行勾选。 / Enable before loading. Outfits are opt-in. |
| [村民外观 · Village Looks 0.1.0](https://github.com/TimmyRay997/village-generations/releases/download/v0.5.3/VillageLooks-0.1.0.zip) | 脸型、发型、胡须与成人体型 / Faces, hair, beards and adult builds | 可单装，默认生效。 / Works on its own, enabled by default. |

**想让孩子长得像父母，两个都装并启用家庭玩法。** 有双亲记录的孩子从父母各继承五项外貌特征。默认沿用低多边形留白脸，不画眼睛。
**For family resemblance, install both and enable Village Generations.** Children with two known parents inherit five traits from each. Faces keep the game's unpainted style by default.

[安装步骤 / Installation](docs/install.md) · [本地 Agent 排障 / Agent guide](docs/install-agent.md) · [下载页 / Release](https://github.com/TimmyRay997/village-generations/releases/latest) · [升级与迁移 / Migration](docs/migration.md)

首次安装需核对 BepInEx 入口。更新前退出游戏并备份存档、配置和家庭数据。合并安装包的 `BepInEx` 文件夹，每种插件仅保留一份。
Check the BepInEx entry point on first install. Close the game and back up your saves, settings and family records before upgrading. Merge the packaged `BepInEx` folder and keep one DLL per plugin.

## 从出生到成年 / Growing up

![同一角色在 1、6、12、16、18 岁的造型 / The same settler at 1, 6, 12, 16 and 18](docs/images/growing-up.png)

上图是同一位村民在 1、6、12、16 和 18 岁的样子。新生儿头 12 个游戏日需要照护，随后到满 2 岁前按 30% 工速工作。2–9 岁工速 50%，10–15 岁恢复正常。[照护期说明](docs/infant-care-12d.md)

The same settler at ages 1, 6, 12, 16 and 18. Newborns need care for the first 12 game days. Work speed then rises to 30% until age two, 50% at ages 2–9 and full speed at 10–15. [Infant care](docs/infant-care-12d.md)

## 外观与孕装 / Appearance and maternity wear

![三种成人体型 / Three adult build ranges](docs/images/builds.png)

打开 **Ctrl+F8** 可选儿童体型和童装、孕装与显怀。普通孕装从孕中期开始。全孕期选项可以盖住身甲，头盔、武器和防护数值照旧。托腹动作可单独开启。[实机对比、遗传与已知限制](docs/portraits-0.5.3.md)

Use **Ctrl+F8** to enable children's outfits or maternity clothes. Maternity wear normally starts in the middle trimester. The full-term option can cover body armour visually, preserving headgear, weapons and protection. The resting hand pose is optional. [In-game examples and limitations](docs/portraits-0.5.3.md)

## 婚配和亲友关系 / Marriage and relationships

![视频插画中的村庄婚配场景 / A village wedding illustration from the trailer](docs/images/wedding.jpg)

在家庭菜单指定两名成年村民婚配，也可以离婚和复婚。婚后心情取决于双方好感，共用一间卧室也会影响心情。原版人物面板的**社交**栏会在配偶的关系行里显示 **♥ 配偶**。

Arrange marriages between adults, divorce, or remarry through the Family menu. Wedding and shared-bedroom moods depend on affection. The original character panel's **Social** tab marks a spouse on their relationship row.

远征时可以查看家庭名单和家谱。留在家里的亲友会显示最近一次记录。只有主聚落处理家庭的每日检定。母亲外出时暂缓分娩，回村后再检定。外出的村民仍占人口名额。

On expeditions, the family roster and tree show the last known details of people at home. Daily family checks run in the home settlement. An expectant mother travelling with a caravan delivers after her return. Travellers still count toward the population cap.

## 生育和成长 / Conception and childhood

聚落内存在有效婚姻时，每对符合年龄和好感等条件的夫妻每天独立进行一次受孕检定。全村没有任何有效婚姻时，每天随机抽取符合条件的未婚配对。无论检定结果如何，抽中的两人都会退出当天的抽选，直到剩余村民无法再配对或达到人口上限。孕期有战斗减益，哺乳期会影响工速和食量，也可以暂停再次受孕。出生会写入村史，父母有喜悦效果。幼儿起初需要照护，长大些干活虽慢，经验却涨得更快。

When the settlement has an active marriage, each eligible married couple rolls independently once per game day. If there are no active marriages, the mod draws eligible unmarried pairs at random. Both settlers are removed from the day's pool after each roll, regardless of the result. Draws continue until no eligible pair remains or the population cap is reached. Age and mutual affection requirements apply in both cases. Pregnancy affects combat, nursing affects work and appetite, and births appear in the village history. Young children need care at first. Older children work more slowly but gain experience faster.

已婚和未婚的默认受孕率均为每次检定**6.5%**。按一对村民连续符合条件并完成 24 次检定计算，半个游戏年内至少受孕一次的概率约为 **80%**。若孩子出生时两位父母均未婚，人物日志会提示可安排婚礼。两人后来结婚时会另记一笔亲友祝福。

Both modes default to **6.5% per roll**, equivalent to about an **80%** chance over 24 eligible rolls. If both parents are unmarried at birth, their logs suggest arranging a wedding. A later wedding between them gets its own entry.

## 家谱与年龄速度 / Family trees and aging

[家谱和夫妻卧室 / Family trees and bedrooms](docs/v0.5.0.md) · **Ctrl+F7** 婚配和家谱 / Family · **Ctrl+F8** 设置 / Settings

![惠特利故事插画 / A story illustration from Whitley](docs/images/whitley.jpg)

在家庭菜单打开家谱，查看已记录的父母、配偶、子女、子女的配偶和孙辈。点名字可切换人物，悬停显示最高技能、熟练度和职业志向。年龄可选正常、仅未成年四倍或全员四倍，季节长度照常。

Open the family tree to browse recorded parents, spouses, children, children's spouses, and grandchildren. Click a name to change focus and hover to see skills, proficiency, and aspirations. Aging can run at normal speed or at four times the rate for minors or everyone. Season length stays the same.

婚礼和惠特利两幅插画来自 B 站视频。前面的造型对比图拍自游戏内测试场景。 / The wedding and Whitley illustrations are from the Bilibili trailer. The model comparisons above are in-game captures.

## 构建 / Build

玩家无需 SDK。从源码构建需要 .NET 8 SDK、游戏和 BepInEx 5。替换示例路径。
Players can use the ZIPs directly. To build from source, install the .NET 8 SDK and point these commands to a game installation with BepInEx 5.

```powershell
$game = 'D:/Games/Going Medieval'
dotnet build src/VillageGenerations.csproj -c Release "-p:GameDirectory=$game" --configfile tools/NuGet.Config -o artifacts/family
dotnet build src-looks/VillageLooks.csproj -c Release "-p:GameDirectory=$game" --configfile tools/NuGet.Config -o artifacts/looks
dotnet run --project tools/test-looks/LineageTests.csproj -c Release
```

[第三方组件 / Third-party notices](THIRD_PARTY_NOTICES.md)
