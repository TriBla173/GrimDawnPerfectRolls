# Grim Dawn Perfect Rolls — Runtime Monitor

Source code and reproducible build instructions for the Nexus Mods security review are available in this repository.

- [Build instructions](BUILDING.md)
- [Security and implementation notes](SECURITY.md)

## English

### Installation and use

1. Extract `GrimDawnPerfectRolls.exe` and `README-PerfectRolls.md` to any folder.
2. Run `GrimDawnPerfectRolls.exe` and leave its console window open.
3. Start Grim Dawn normally through Steam, GOG Galaxy, a desktop shortcut, or the game executable.
4. The monitor automatically detects the x64 game process and applies Perfect Rolls.

The monitor does not need to be placed in the Grim Dawn installation folder. It does not search for the game installation or launch the game. It remains open after Grim Dawn exits and automatically patches each new game process until you close the monitor window or press `Ctrl+C`.

### What it does

The monitor analyzes `Game.dll` after it has been loaded into the x64 game process. It locates every patch point with strict byte signatures and changes only the current process memory. It does not replace `Game.dll`, directly edit save files, or make network requests. All memory changes disappear when the game exits.

It forces maximum rolls for character, damage, defense, and skill attributes, including damage conversion percentages, global cooldown reduction, and skill-specific cooldown reduction.

### Compatibility and safety

- Windows x64 builds only.
- The process-based design is storefront-independent and is intended to support Steam, GOG, and other legitimate x64 releases.
- Minor updates that only move unchanged game code are supported automatically; no fixed DLL hash, installation path, or patch address is required.
- If an update changes the relevant game logic, the monitor fails safely before any memory is changed.
- If you start the monitor after a character has already loaded, return to the main menu and reload the character.
- The monitor is unsigned and writes to game memory, so security software may flag it. Review the included hash and source before allowing it; do not disable security software globally.
- Multiplayer use is not recommended because generated or saved item data may differ between players.

The program accepts no command-line arguments. Close its window or press `Ctrl+C` to stop monitoring.

---

## 中文

### 安装与使用

1. 将 `GrimDawnPerfectRolls.exe` 和 `README-PerfectRolls.md` 解压到任意文件夹。
2. 运行 `GrimDawnPerfectRolls.exe`，并保持命令行窗口开启。
3. 通过 Steam、GOG Galaxy、桌面快捷方式或游戏程序正常启动《恐怖黎明》。
4. 监控器会自动识别 x64 游戏进程并应用 Perfect Rolls。

监控器无需放入《恐怖黎明》安装目录。它不会检测游戏安装路径，也不会替你启动游戏。游戏退出后，监控器仍会保持运行；每次检测到新的游戏进程时都会自动应用补丁，直至你关闭监控器窗口或按下 `Ctrl+C`。

### 功能说明

监控器会在 x64 游戏进程加载 `Game.dll` 后进行分析，通过严格且唯一的机器码特征自动定位全部补丁点，并且只修改当前游戏进程的内存。它不会替换 `Game.dll`、不会直接修改存档，也不会主动发起网络请求。退出游戏后，所有内存修改都会自动消失。

补丁会让角色、伤害、防御和技能属性始终取最大值，包括伤害转化百分比、全局技能冷却缩减以及指定技能冷却缩减。

### 兼容性与安全

- 仅支持 Windows x64 版本。
- 基于进程的设计不依赖商店，目标是兼容 Steam、GOG 及其他正版 x64 发行版。
- 仅移动原有代码的小型更新可自动兼容；程序不依赖固定 DLL 哈希、安装路径或补丁地址。
- 如果更新改变了相关游戏逻辑，监控器会在修改任何内存前安全失败。
- 如果角色已经载入后才启动监控器，请返回主菜单并重新载入角色。
- 监控器未进行数字签名，并且会写入游戏进程内存，因此安全软件可能报警。建议核对哈希和源代码后再放行，不要全局关闭安全软件。
- 不建议在多人游戏中使用，因为生成或保存的物品数据可能与其他玩家不同。

程序不接受命令行参数。关闭窗口或按下 `Ctrl+C` 即可停止监控。
