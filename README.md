# 聚落世代 · Village Generations

给《前往中世纪》加上婚配、自然受孕、育儿和家谱，让聚落里的一家人能过上好几代。适配 **《前往中世纪》1.2.13 / 1.2.24g · Windows x64 · Unity Mono · BepInEx 5**。

A Going Medieval mod for marriage, natural conception, childhood, and family trees. Supports **Going Medieval 1.2.13 / 1.2.24g on Windows x64 (Unity Mono) with BepInEx 5**.

- **给 Agent｜For local agents** → [安装与排障手册 / Agent installation and troubleshooting](docs/install-agent.md)
- **给玩家｜For players** → [图文安装步骤 / Installation guide](docs/install.md) · [下载 / Download](https://github.com/TimmyRay997/village-generations/releases/latest)

## 婚配和亲友关系 / Marriage and relationships

![视频插画中的村庄婚配场景 / A village wedding illustration from the trailer](docs/images/wedding.jpg)

在家庭菜单指定两名成年村民婚配，也可以离婚和复婚。婚后心情取决于双方好感，共用一间卧室也会影响心情。原版人物面板的**社交**栏会在配偶的关系行里显示 **♥ 配偶**。

Arrange marriages between adults, divorce, or remarry through the Family menu. Wedding and shared-bedroom moods depend on affection. The original character panel's **Social** tab marks a spouse on their relationship row.

## 生育和成长 / Conception and childhood

聚落内存在有效婚姻时，每对符合年龄和好感等条件的夫妻每天独立进行一次受孕检定。全村没有任何有效婚姻时，每天随机抽取符合条件的未婚配对。无论检定结果如何，抽中的两人都会退出当天的抽选，直到剩余村民无法再配对或达到人口上限。孕期有战斗减益，哺乳期会影响工速和食量，也可以暂停再次受孕。出生会写入村史，父母有喜悦效果。幼儿起初需要照护，长大些干活虽慢，经验却涨得更快。

When the settlement has an active marriage, each eligible married couple rolls independently once per game day. If there are no active marriages, the mod draws eligible unmarried pairs at random. Both settlers are removed from the day's pool after each roll, regardless of the result. Draws continue until no eligible pair remains or the population cap is reached. Age and mutual affection requirements apply in both cases. Pregnancy affects combat, nursing affects work and appetite, and births appear in the village history. Young children need care at first. Older children work more slowly but gain experience faster.

已婚和未婚的默认受孕率均为每次检定**6.5%**。按一对村民连续符合条件并完成 24 次检定计算，半个游戏年内至少受孕一次的概率约为 **80%**。若孩子出生时两位父母均未婚，人物日志会提示可安排婚礼。两人后来结婚时会另记一笔亲友祝福。

Both modes default to **6.5% per roll**, equivalent to about an **80%** chance over 24 eligible rolls. If both parents are unmarried at birth, their logs suggest arranging a wedding. A later wedding between them gets its own entry.

## 家谱与年龄速度 / Family trees and aging

![惠特利故事插画 / A story illustration from Whitley](docs/images/whitley.jpg)

在家庭菜单打开家谱，查看已记录的父母、配偶、子女、子女的配偶和孙辈。点名字可切换人物，悬停显示最高技能、熟练度和职业志向。年龄可选正常、仅未成年四倍或全员四倍，季节长度照常。

Open the family tree to browse recorded parents, spouses, children, children's spouses, and grandchildren. Click a name to change focus and hover to see skills, proficiency, and aspirations. Aging can run at normal speed or at four times the rate for minors or everyone. Season length stays the same.

以上图片来自 B 站视频的剧情插画。 / Images are story illustrations from the Bilibili trailer.

## v0.4.1 家庭数据迁移 / Family migration

[迁移指南 / Migration guide](docs/migration.md) · [启动排障 / Startup diagnostics](docs/startup-0.4.0.md)

同一存档换游戏安装目录后可以自动恢复缺失的家庭数据。旧版首次迁移请先看指南。已在 1.2.24g 用独立副本验证旧版导入，并在隔离测试中核对共享恢复和冲突保护。

Missing family data can be restored across installations. See the guide for the first import from older builds. Legacy import was tested in game on 1.2.24g. Shared recovery and conflict protection were checked separately with isolated files.

## v0.3.17 验证情况 / Earlier verification

原版社交栏配偶标记已在惠特利独立副本验证，离婚后会消失。家谱和四倍年龄已编译，家谱交互、跨年和存读档仍待实测。

The spouse marker and its removal after divorce were verified in a copy of the Whitley save. The family tree and accelerated aging compile. In-game tree navigation, year rollover, and save/reload behavior remain unverified.

## 从源码构建 / Build from source

```powershell
dotnet build src/VillageGenerations.csproj -c Release -p:GameManagedDirectory="D:/Games/Going Medieval/Going Medieval_Data/Managed" -p:BepInExCoreDirectory="D:/Games/Going Medieval/BepInEx/core"
```

[第三方组件 / Third-party notices](THIRD_PARTY_NOTICES.md)
