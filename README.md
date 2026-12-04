# 聚落世代 · Village Generations

给《前往中世纪》加上婚配、自然受孕、育儿和家谱，让聚落里的一家人能过上好几代。适配 **《前往中世纪》1.2.13 · Windows x64 · Unity Mono · BepInEx 5**。

A Going Medieval mod for marriage, natural conception, childhood, and family trees. Supports **Going Medieval 1.2.13 on Windows x64 (Unity Mono) with BepInEx 5**.

- **给 Agent｜For local agents** → [安装与排障手册 / Agent installation and troubleshooting](docs/install-agent.md)
- **给玩家｜For players** → [图文安装步骤 / Installation guide](docs/install.md) · [下载 / Download](https://github.com/TimmyRay997/village-generations/releases/latest)

## 婚配和亲友关系 / Marriage and relationships

![视频插画中的村庄婚配场景 / A village wedding illustration from the trailer](docs/images/wedding.jpg)

在家庭菜单指定两名成年村民婚配，也可以离婚和复婚。婚后心情取决于双方好感，共用一间卧室也会影响心情。原版人物面板的**社交**栏会在配偶的关系行里显示 **♥ 配偶**。

Arrange marriages between adults, divorce, or remarry through the Family menu. Wedding and shared-bedroom moods depend on affection. The original character panel's **Social** tab marks a spouse on their relationship row.

## 生育和成长 / Conception and childhood

已婚、未婚村民都可能自然受孕，由双方好感、年龄和其他条件决定资格。每天最多抽中一对，再按对应的已婚或未婚概率判定是否受孕。孕期有战斗减益，哺乳期会影响工速和食量，也可以暂停再次受孕。出生会写入村史，父母有喜悦效果。幼儿起初需要照护，长大些干活虽慢，经验却涨得更快。

Both married and unmarried settlers can conceive if they meet the age and mutual affection requirements. Once per game day, at most one eligible pair is drawn before applying the corresponding chance. Pregnancy affects combat, nursing affects work and appetite, and births appear in the village history. Young children need care at first. Older children work more slowly but gain experience faster.

## 家谱与年龄速度 / Family trees and aging

![惠特利故事插画 / A story illustration from Whitley](docs/images/whitley.jpg)

在家庭菜单打开家谱，查看已记录的父母、配偶、子女、子女的配偶和孙辈。点名字可切换人物，悬停显示最高技能、熟练度和职业志向。年龄可选正常、仅未成年四倍或全员四倍，季节长度照常。

Open the family tree to browse recorded parents, spouses, children, children's spouses, and grandchildren. Click a name to change focus and hover to see skills, proficiency, and aspirations. Aging can run at normal speed or at four times the rate for minors or everyone. Season length stays the same.

以上图片来自 B 站视频的剧情插画。 / Images are story illustrations from the Bilibili trailer.

## v0.3.17 验证情况 / Verification

原版社交栏配偶标记已在惠特利独立副本验证，离婚后会消失。家谱和四倍年龄已编译，家谱交互、跨年和存读档仍待实测。

The spouse marker and its removal after divorce were verified in a copy of the Whitley save. The family tree and accelerated aging compile. In-game tree navigation, year rollover, and save/reload behavior remain unverified.

## 从源码构建 / Build from source

```powershell
dotnet build src/VillageGenerations.csproj -c Release -p:GameManagedDirectory="D:/Games/Going Medieval/Going Medieval_Data/Managed" -p:BepInExCoreDirectory="D:/Games/Going Medieval/BepInEx/core"
```

[第三方组件 / Third-party notices](THIRD_PARTY_NOTICES.md)
