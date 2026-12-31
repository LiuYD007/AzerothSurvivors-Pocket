# 艾泽拉斯幸存者 · 局内助手 V1.1.A（Alpha 测试版）

> **Alpha 测试版**：仅供本地单人测试使用，非正式发布版本；不支持合作模式。

## Alpha 版本说明（中文）
相比上一版新增多项重大更新：
- 新增 **10 亿血量**
- 新增 **幸运值修改**（100% / 1000% / 10000%）
- 新增 **伤害倍率修改**（百倍 / 万倍 / 亿倍 / 万亿倍）
- 新增 **冷却缩减**（-20% / -40% / -60% / -80% / MAX 无冷却）
- 原有金币、重抽、放逐改为**无限**（40 亿金币、99 次重抽、99 次放逐）

## Alpha notes (English)
Major feature update compared with the previous version:
- Added **1B HP**
- Added **luck modification** (100% / 1000% / 10000%)
- Added **damage multiplier** (100x / 10Kx / 100Mx / 1Tx)
- Added **cooldown reduction** (-20% / -40% / -60% / -80% / MAX no cooldown)
- Gold, rerolls and banishes are now **unlimited** (4B gold, 99 rerolls, 99 banishes)

## 环境与用法 / Requirements & usage
- Windows 10 / 11，需 .NET Framework 4.8；游戏：Azeroth Survivors 0.148.0（Windows x64）
- Windows 10 / 11 with .NET Framework 4.8; game: Azeroth Survivors 0.148.0 (Windows x64)
- 启动游戏进入一局，助手自动定位角色；选好预设后勾选「开启」持续写入，关闭即停止。
- Launch the game and enter a run; the assistant locates the player automatically. Pick a preset and tick its switch to enable; untick to stop.

## 功能 / Features
| 功能 / Feature | 预设 / 固定值 (Preset / Fixed) |
|---|---|
| 无限金币 / Infinite gold | 40 亿 / 4B |
| 无限重抽 / Infinite rerolls | 99 |
| 无限放逐 / Infinite banishes | 99 |
| HP 10 亿 / 1B HP | 固定 10 亿 / Fixed 1B |
| 幸运预设 / Luck | 100% / 1000% / 10000% |
| 伤害倍率 / Damage | 百倍 / 万倍 / 亿倍 / 万亿倍 (100x / 10Kx / 100Mx / 1Tx) |
| 技能冷却 / Cooldown | -20% / -40% / -60% / -80% / MAX |

> 开启 HP / 幸运 / 伤害 / 冷却会让对应属性持续被覆盖，相关装备加成暂时失效；关闭即恢复。
> Enabling HP / Luck / Damage / Cooldown keeps overriding that stat, so related gear bonuses pause until the switch is turned off.

## 编译 / Build
```
dotnet build AzerothPocket_V1.1.A.csproj -c Release
```
产物 / Output：`publish\AzerothPocket_V1.1.A.exe`
