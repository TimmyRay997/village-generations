# 新生儿照护期调整 · 12 天

自 0.5.3 起，照护期按 12 个游戏日计算。无需修改设置。

| 阶段 | 相对角色自身的工作速度 | 派工 |
|---|---:|---|
| 出生当天至满 12 天前 | 0% | 不接受自动或强制派工 |
| 满 12 天至未满 2 岁 | 30% | 按原版规则接活 |
| 2 至 9 岁 | 50% | 沿用原有学徒奖励 |
| 10 至 15 岁 | 100% | 沿用原有学徒奖励 |

按游戏日期计算，出生当天记为第 0 天。第 33 天出生，第 45 天解除限制。季节长度和加速成长倍率不会再把这 12 天成倍放大或缩小。若已满 2 岁，则优先按实际年龄结算。

读入有出生日期的旧档后，过长的照护期按出生日期缩短，不从读档当天重新计时。仅保留旧截止日的记录沿用旧版两个季度的算法推算生日。已经结束或更短的照护期不会延长。缺少日期时不会把读档日当成生日。本版会尝试用原版首次生成时间补齐两项都缺失的记录。建议另存新槽验证。

妈妈的哺乳效果、哺乳期避孕开关、孩子的食量、学徒经验和热情规则均保持原样。

## Infant care · 12 game days

Village Generations 0.5.3 uses a 12-day care period without any configuration changes.

The birth date counts as day zero. A child born on day 33 cannot take jobs through day 44. On day 45, regular job assignment resumes at 30% of that child's base work speed until age two. Work speed remains 50% at ages 2–9 and 100% at ages 10–15. Nursing, food consumption and skill rewards stay the same.

Older, longer care periods are shortened relative to the original birth date. Loading does not restart the clock or lengthen shorter periods. If only a legacy deadline is available, the old two-season offset is used to infer the birth date. This version can also recover missing dates from a reliable first-spawn time. Save to a fresh slot to keep the previous state.
