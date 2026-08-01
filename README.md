# Grim Dawn Perfect Rolls — Runtime Patch

Source code and reproducible build instructions for the Nexus Mods security review are available in this repository.

- [Build instructions](BUILDING.md)
- [Security and implementation notes](SECURITY.md)

## English

### Installation

1. Open the Grim Dawn installation folder in Steam:
   **Library → Grim Dawn → Properties → Installed Files → Browse**.
2. Extract these two files directly into the game installation folder:
   - `GrimDawnPerfectRolls.exe`
   - `README-PerfectRolls.md`
3. Run `GrimDawnPerfectRolls.exe` instead of launching the game directly.
4. Keep the launcher open while playing. It monitors Steam process handoffs and closes after the game exits.

The expected layout is:

```text
Grim Dawn\
├─ GrimDawnPerfectRolls.exe
├─ README-PerfectRolls.md
└─ x64\
   ├─ Grim Dawn.exe
   └─ Game.dll
```

### What it does

The launcher verifies the official x64 `Game.dll`, starts Steam AppID `219990`, and changes only the current game process memory. It does not replace `Game.dll`, directly edit save files, or make network requests. All memory changes disappear when the game exits.

It forces maximum rolls for character, damage, defense, and skill attributes, including damage conversion percentages, global cooldown reduction, and skill-specific cooldown reduction.

### Compatibility and safety

- Steam x64 build only.
- Supported game version: `1.3.0.4`.
- Supported `Game.dll` SHA256:
  `692E95458FFFF086489727B385796EF8831296A9F04E8B28F9E75A7C0DE1B807`
- Unknown or updated game versions are rejected before any memory is changed.
- If attaching after a character has already loaded, return to the main menu and reload the character.
- The launcher is unsigned and writes to game memory, so security software may flag it. Review the included hash/source before allowing it; do not disable security software globally.
- Multiplayer use is not recommended because generated or saved item data may differ between players.

Command-line verification:

```text
GrimDawnPerfectRolls.exe --check
GrimDawnPerfectRolls.exe --self-test
```

---

## 中文

### 安装方法

1. 在 Steam 中打开恐怖黎明安装目录：
   **库 → Grim Dawn → 属性 → 已安装文件 → 浏览**。
2. 将以下两个文件直接解压到游戏根目录：
   - `GrimDawnPerfectRolls.exe`
   - `README-PerfectRolls.md`
3. 以后运行 `GrimDawnPerfectRolls.exe` 启动游戏，不要直接从 Steam 启动。
4. 游玩期间请保持启动器开启。它会监控 Steam 更换游戏进程，并在游戏退出后自动关闭。

目录结构应为：

```text
Grim Dawn\
├─ GrimDawnPerfectRolls.exe
├─ README-PerfectRolls.md
└─ x64\
   ├─ Grim Dawn.exe
   └─ Game.dll
```

### 功能说明

启动器会先校验官方 x64 `Game.dll`，再通过 Steam AppID `219990` 启动游戏，并且只修改当前游戏进程的内存。它不会替换 `Game.dll`、不会直接修改存档，也不会主动发起网络请求。退出游戏后，所有内存修改自动消失。

补丁会让角色、伤害、防御和技能属性始终取最大值，包括伤害转化百分比、全局技能冷却缩减以及指定技能冷却缩减。

### 兼容性与安全

- 仅支持 Steam x64 版。
- 支持的游戏版本：`1.3.0.4`。
- 支持的 `Game.dll` SHA256：
  `692E95458FFFF086489727B385796EF8831296A9F04E8B28F9E75A7C0DE1B807`
- 遇到未知版本或游戏更新后的 DLL 时，会在修改内存前拒绝运行。
- 如果在角色已经载入后附加补丁，请返回主菜单并重新载入角色。
- 启动器未进行数字签名，并且会写入游戏进程内存，因此安全软件可能报警。建议核对哈希或源码后再放行，不要全局关闭安全软件。
- 不建议在多人游戏中使用，因为生成或保存的物品数据可能与其他玩家不同。
