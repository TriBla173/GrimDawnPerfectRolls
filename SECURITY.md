# Security and implementation notes

Grim Dawn Perfect Rolls is an unsigned runtime patcher. Its complete implementation is contained in `Program.cs`.

## Why security software may inspect the executable

The application locates and modifies a small, fixed set of game instructions and function pointers in the running Grim Dawn process. This requires Windows process-memory APIs that are also used by debuggers, modding tools, accessibility tools, and malicious software.

The application imports:

- `OpenProcess`
- `ReadProcessMemory`
- `VirtualProtectEx`
- `WriteProcessMemory`
- `FlushInstructionCache`
- `CloseHandle`

It does not use `CreateRemoteThread`, DLL injection, process hollowing, a kernel driver, persistence, privilege escalation, or security-software modification.

## Signature verification

The application does not use a fixed DLL hash allowlist or fixed patch addresses. It parses the loaded PE image directly from the game process and scans executable and read-only sections for strict byte signatures.

Every signature has an exact expected match count. Cooldown pointer tables are also validated against independently located handler functions and executable section boundaries. Ambiguous, missing, partially patched, or structurally inconsistent results are rejected before any write occurs.

Before writing any memory, every target address is compared with the expected original bytes. If any address differs, no patch is applied. If a write or post-write verification fails, previously applied changes are restored on a best-effort basis.

## Process scope

The application continuously searches only for a process named `Grim Dawn` containing a module named `Game.dll`. When found, it builds a temporary 12-entry patch table from the validated signature results. After that process exits, monitoring resumes for the next game process.

It does not:

- discover or validate the game installation path;
- read Steam or GOG registry entries;
- launch Steam, GOG Galaxy, or Grim Dawn;
- replace or modify `Game.dll` on disk;
- directly edit character or stash files;
- download or upload files;
- make network requests;
- collect telemetry or personal data;
- create scheduled tasks, services, startup entries, or registry persistence;
- disable or modify antivirus software or the Windows firewall.

All process-memory modifications disappear when Grim Dawn exits. The monitor itself remains open until the user closes it or presses `Ctrl+C`.

## Reporting a security issue

Please open a GitHub issue with enough information to reproduce the concern. Do not include passwords, authentication tokens, private save files, or other sensitive data.
