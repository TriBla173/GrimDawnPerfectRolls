# Security and implementation notes

Grim Dawn Perfect Rolls is an unsigned runtime patcher. Its complete implementation is contained in `Program.cs`.

## Why security software may inspect the executable

The application modifies a small, fixed set of addresses in the running Grim Dawn process. This requires Windows process-memory APIs that are also used by debuggers, modding tools, accessibility tools, and malicious software.

The application imports:

- `OpenProcess`
- `ReadProcessMemory`
- `VirtualProtectEx`
- `WriteProcessMemory`
- `FlushInstructionCache`
- `CloseHandle`

It does not use `CreateRemoteThread`, DLL injection, process hollowing, a kernel driver, persistence, privilege escalation, or security-software modification.

## Version verification

Before the game starts, the application calculates the SHA-256 hash of the installed x64 `Game.dll`. Only this supported hash is accepted:

```text
8967338EC716115BECF377A9C7911461BD6B7083C617D608EB69F583BDEF1FE9
```

Before writing any memory, every target address is compared with the expected original bytes. If any address differs, no patch is applied. If a write or post-write verification fails, previously applied changes are restored on a best-effort basis.

## Process scope

The application searches only for a process named `Grim Dawn` containing a module named `Game.dll`. It then applies the fixed patch table defined by `CreatePatches`.

It does not:

- replace or modify `Game.dll` on disk;
- directly edit character or stash files;
- download or upload files;
- make network requests;
- collect telemetry or personal data;
- create scheduled tasks, services, startup entries, or registry persistence;
- disable or modify antivirus software or the Windows firewall.

The launcher invokes the registered Steam URI for AppID `219990` when starting the game. Steam itself may use the network; the launcher does not implement networking.

All process-memory modifications disappear when Grim Dawn exits.

## Self-test

Run:

```powershell
GrimDawnPerfectRolls.exe --self-test
```

The self-test applies and verifies all patches against a private temporary memory mapping in the launcher process. It does not attach to Grim Dawn.

## Reporting a security issue

Please open a GitHub issue with enough information to reproduce the concern. Do not include passwords, authentication tokens, private save files, or other sensitive data.
