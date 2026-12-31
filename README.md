# 艾泽拉斯幸存者 · 局内助手 V1.1.A（Alpha 测试版）

> **Alpha 测试版**：仅供本地单人测试使用，非正式发布版本；不支持合作模式。

## Alpha 版本说明（中文）
本次 Alpha 对**界面提示做了重大更新**：
- 状态栏下方新增失效提示：「如助手失效，请在进入对局后升级选择技能卡时重新定位。」
- 功能改为一行一项、启动时默认全部关闭；勾选开关后预设锁定变灰，取消勾选即停止写入。
- 首次启动按系统区域自动匹配语言（简体中文 / 繁體中文 / English / Português (BR) / Polski / 日本語），右上角可手动切换。
- 启动时检测 .NET Framework 4.8，缺失或版本过低会提示安装或修复。
- 技能冷却预设改为 -20% / -40% / -60% / -80% / MAX（无冷却）。

## Alpha notes (English)
This Alpha brings **major UI and in-app notice updates**:
- Added a hint below the status line: "If the assistant stops working, re-locate during level-up skill card selection."
- One feature per row; all switches default to OFF. Enabling a switch locks its preset dropdown, and disabling stops writing immediately.
- First launch matches your system locale (zh-CN / zh-TW / en / pt-BR / pl / ja); switch anytime from the top-right language menu.
- Startup checks for .NET Framework 4.8 and prompts to install or repair it if missing.
- Cooldown presets: -20% / -40% / -60% / -80% / MAX (no cooldown).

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
