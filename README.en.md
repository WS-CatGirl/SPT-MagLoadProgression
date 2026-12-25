# Mag Load Progression

A standalone, **server-only** mod for SPT 5.0.0 (EFT 1.3.5.1.48982 offline): it tunes how quickly the next round's cooldown decreases while loading magazines with the elite **Mag Drills** skill.

Version `0.3.0`, targeting `SPT ~5.0.0`. It is a single server DLL; no BepInEx client plugin is required or shipped. Server APIs and the offline build have been updated for SPT 5.0.0; the client now uses IL2CPP, so in-game behavior still requires runtime verification.

> **Distribution: source only.** This repository does not provide a GitHub Release, a prebuilt DLL, an archive, or an installer. Build it locally using [Build](#build) and install it manually as described in [Install](#install). `bin\Release\` is only a local build-output folder, not a release artifact.

**Compatibility and verification status (updated 2026-12-25):** The SPT 5.0.0 client now uses IL2CPP, so the old static route of decompiling `Assembly-CSharp.dll` to verify the per-round formula, 40% floor, and elite-only gate is unavailable. This version is based on an SPT 5.0.0 server API check plus an offline build and tests; **neither the server nor an in-game test has been run yet**. The older 0.2.0 SVM 2.2.3.0 coexistence audit was for the 4.1.6 setup. The current 5.0.0 setup has no SVM installed; a final read-only check found that a separately installed NoMagDebuff 0.3.0 was now present under `user\mods` and does not write `LoadTimeSpeedProgress`; see [Coexistence and overwrite audit](#coexistence-and-overwrite-audit).

## Scope

- Sets the in-memory `GlobalTable.Configuration.LoadTimeSpeedProgress` field. The SPT server sends that globals config to the client.
- **Global effect:** all magazines and all characters. There is no per-weapon, per-magazine or per-character setting.
- **Only the elite Mag Drills per-round bonus is affected:** the client applies the decrement only when `MagDrillsLoadProgression` is true. Non-elite characters see no change.
- The client's hard-coded **40% cooldown floor** still applies. This mod cannot go below it or make non-elite characters benefit.
- The first-round base cooldown, unloading, other skill stats, item templates and every other `globals` field are left untouched. Magazine debuffs remain the responsibility of other mods (for example NoMagDebuff).
- `SPT_Data/database/globals.json` is never edited on disk. After a server restart, the effective value starts again from the on-disk globals plus whatever other server mods do.

## How the client uses the value

The SPT 5.0.0 server still serializes the in-memory `GlobalTable` directly as the `globals` response. The client formula and floor below come from the SPT 4.1.6 / EFT 0.16.9.5 static audit and still need runtime verification on the SPT 5.0.0 IL2CPP client.

Let `p = LoadTimeSpeedProgress`, and let `S` be the first round's cooldown (`single`, derived from `BaseLoadTime`, `MagDrillsLoadSpeed`, the magazine's `LoadUnloadModifier`, and so on). For an elite character:

```text
round 1 cooldown = S
after each loaded round:
  next cooldown = clamp(current cooldown - S * p / 100, 0.4 * S, 10)
```

Therefore:

- Each loaded round lowers the next cooldown by `p%` of the **first-round value `S`**, not by `p%` of the current cooldown.
- The cooldown stops at `0.4 * S`. It takes about `ceil(60 / p)` decrements to get there; from roughly round `ceil(60 / p) + 1` it stays at `0.4 * S`.
- `p = 0` disables the per-round acceleration (cooldown stays at `S`). Values above `60` give no further benefit in the client.
- The unload state machine always passes `elite: false`, so unloading is unaffected by this field.
- The client fetches globals when entering a raid. After changing the config or installing the mod, **restart the server and start a new raid**. Hot reload is not supported.

These are cooldown timers only. Actual loading also includes animation time and other costs; the percentages below are not measured end-to-end loading times.

## Configuration

### Files, comments, and load order

The mod reads configuration once at startup, looking next to the DLL in this order:

1. `config.jsonc` (preferred; shipped by default). It is UTF-8 JSONC: `//` line comments, `/* ... */` block comments, and trailing commas are accepted. The file already contains bilingual comments for every field.
2. `config.json` (legacy fallback). Only read when `config.jsonc` is absent, so older installations can keep their existing settings.

If both files exist, the mod **reads only `config.jsonc` and ignores `config.json`**, and logs this `config` warning: `both config.jsonc and config.json exist; using config.jsonc and ignoring config.json`. If neither file exists or the preferred file cannot be read, built-in defaults apply (`loadTimeSpeedProgress = 1.5`) with a warning. The config is never rewritten and there is no hot reload: restart the server and start a new raid after editing.

> **Upgrading from 0.1.x:** an existing `config.json` keeps working. To use the commented format, rename/save it as `config.jsonc` and add comments. If both files exist, the `.jsonc` file wins.

The bundled [config.jsonc](config.jsonc) is shown below (comments match the file):

```jsonc
// Mag Load Progression 配置 / Configuration — SPT 5.0.0 / EFT 1.3.5.1.48982
// 启动时读取一次；修改后请重启服务端并重新开局。本文件支持注释与尾逗号。
// Read once at startup. Restart the server and start a new raid after editing. Comments and trailing commas are allowed.
{
  // 总开关；false = 不修改 LoadTimeSpeedProgress，也不写 report.json。
  // Master switch; false = leave LoadTimeSpeedProgress untouched and write no report.
  "enabled": true,

  // 每装一发，下一发冷却减少首发的单发冷却 S 的百分比；有效范围 0~60，可填小数。
  // 0 = 关闭逐发加速；1 = 游戏原版；默认 1.5（每发递减 1.5%，约 40 次后触及 40% 下限，从约第 41 发起）。
  // 非法值或 >60 会回退为 1.5 并记录警告。仅对弹匣训练精英生效，且受客户端 40% 下限限制。
  // Per-round decrement as a percentage of the first-round cooldown S; valid range 0-60, decimals allowed.
  // 0 = no per-round acceleration; 1 = original game value; default 1.5 (about 40 decrements to the 40% floor, from about round 41).
  // Invalid values or values >60 fall back to 1.5 with a warning. Elite Mag Drills only; the client's 40% floor still applies.
  "loadTimeSpeedProgress": 1.5,

  // 运行时守护；true = 每个更新周期检查字段，被其它模组改动时重新写回目标值并记录日志。
  // 这是自愈，不是锁；重复漂移警告最多每 60 秒记录一次。默认关闭。
  // Runtime guard; true = check the field on update ticks and re-apply the target if another mod changed it.
  // Self-healing, not a lock; repeat drift warnings are limited to one every 60 seconds. Off by default.
  "guardEnabled": false,

  // 是否在启动应用时写入同目录的 report.json（before/after/status 等）；守护重写不会更新报告。
  // 默认开启。enabled=false 或本项 false 时不写报告。
  // Write report.json next to the DLL on startup apply (before/after/status, etc.); guard re-applies do not rewrite it.
  // Default true. No report is written when enabled=false or this option is false.
  "writeReport": true
}
```

### Fields

| Key | Type | Default | Meaning |
| --- | --- | --- | --- |
| `enabled` | boolean | `true` | Master switch. When `false`, the mod does not change `LoadTimeSpeedProgress`, does not re-apply even if `guardEnabled=true`, and writes no `report.json`; the startup log still records the current value. |
| `loadTimeSpeedProgress` | number | `1.5` | Per-round decrement as a percentage of the first-round cooldown `S`; valid range `[0, 60]`, decimals allowed. `0` disables per-round acceleration (the field is written as `0`); the original game value is `1`; this mod defaults to `1.5` (a 1.5% decrement per round). |
| `guardEnabled` | boolean | `false` | Optional runtime guard. When `true`, each server update tick checks the field and writes the target back with a log entry if it drifted; repeat drift warnings are limited to one every 60 seconds. This is self-healing, not a lock. |
| `writeReport` | boolean | `true` | When enabled and applying, writes `report.json` next to the DLL with startup `before` / `after`, status, and effective config. No report is written when `enabled=false` or this option is `false`; guard re-applies do not update the report. |

### Validation

- `loadTimeSpeedProgress` must be a finite JSON number in `[0, 60]` inclusive; `NaN`, infinity, strings, booleans, `null`, values above `60`, and similar invalid inputs fall back to the default `1.5` with a `config` warning in the log.
- When one field is invalid, **only that field** falls back to its default; other valid fields still apply. Unknown keys are warned about and ignored.
- JSONC accepts `//` and `/* ... */` comments and trailing commas. If the whole file is not valid JSON/JSONC, its root is not an object, or the file cannot be read, every setting falls back to its default (progress `1.5`) with a warning.
- The mod never rewrites its config file; edit `config.jsonc` (or the fallback `config.json`) by hand and restart the server. Old reports are not deleted automatically.

### Tier reference

| `p` | Decrement per round, as % of `S` | Decrements to the 40% floor | First round at 0.4×S | 30-round cooldown time saved |
| --- | --- | --- | --- | --- |
| `0` | 0% | never | — | 0% |
| `1` (game default) | 1% | 60 | about round 61 | 14.5% |
| `1.5` (this mod's default) | 1.5% | 40 | about round 41 | 21.8% |
| `2` | 2% | 30 | about round 31 | 29.0% |
| `3` | 3% | 20 | about round 21 | 39.0% |
| `5` | 5% | 12 | about round 13 | 47.0% |
| `10` | 10% | 6 | about round 7 | 53.0% |
| `60` (upper bound) | 60% | 1 | round 2 | 58.0% |

The last column estimates cooldown-timer savings relative to `p = 0`. With the default `p = 1.5`, a 30-round magazine reaches the floor after 40 rounds and each later round (from round 41) waits `0.4 × S`. Use `1` for a value closer to the game default; `0` disables per-round acceleration entirely.

## Build

.NET 10 SDK is required. If `SptDir` is not supplied, `MagLoadProgression.csproj` points at `E:\Escape From Takov\SPT_Runtime`; override it on other installations:

```powershell
dotnet build MagLoadProgression.csproj -c Release -p:SptDir="E:/Escape From Takov/SPT_Runtime"
```

Output goes to `bin\Release\` and includes `MagLoadProgression.dll`, `package.json`, `config.jsonc`, the README files and LICENSE. SPT assemblies are referenced with `Private=false`, so they are not copied into the output.

## Install

This project has **no prebuilt Release** and **no automatic installer**. Build it yourself as shown above, then install the files manually. `bin\Release\` is a local build-output directory, not a GitHub Release asset.

1. Stop the SPT server before replacing files.
2. From the repository root, run the `dotnet build ...` command above and confirm that `bin\Release\MagLoadProgression.dll`, `package.json`, and `config.jsonc` exist.
3. Create this directory (the path below is the default local `SPT_Runtime` path; substitute your own SPT server path if different):

   ```text
   E:\Escape From Takov\SPT_Runtime\user\mods\MagLoadProgression\
   ```

   In a fresh SPT 5.0.0 installation, `SPT_Runtime\user` may not exist yet; create the directory above manually (the server also creates `user\mods` at startup).

4. Copy these **required files** from `bin\Release\` into the new directory and keep them side by side:

   - `MagLoadProgression.dll`
   - `package.json`
   - `config.jsonc`

   `README.md`, `README.en.md`, `LICENSE`, and `MagLoadProgression.pdb` are optional and are not needed at runtime. A legacy `config.json` is only a compatibility fallback and is no longer shipped by the build; it is read only when `config.jsonc` is absent. Do not copy the SPT server DLLs from the `SPT_Runtime` root, and do not install anything under `BepInEx\plugins`.
5. To change the tier, edit `config.jsonc` inside the mod directory (it already contains comments; the default is `loadTimeSpeedProgress: 1.5`). If the directory only contains a legacy `config.json`, that file is still read; when both exist, `config.jsonc` wins. The mod reads its config once at startup; hot reload is not supported.
6. Start the SPT server and check for the `[MagLoadProgression]` startup line with `original=... -> new=...`. Then **enter a new raid** so the client fetches globals again.

The installed directory should contain at least:

```text
MagLoadProgression\
├─ MagLoadProgression.dll
├─ package.json
└─ config.jsonc
```

To update, stop the server, replace `MagLoadProgression.dll` (and other files required by the new version), and keep your own `config.jsonc`. When upgrading from 0.1.x with only a legacy `config.json`, it keeps working as long as you do not add the new `config.jsonc`; if both files are present, the new `config.jsonc` wins, so merge your old settings into `config.jsonc` (or rename your old file and use it instead) if you want to keep those values. Then restart the server and start a new raid. This project has no automatic installer or server launcher.

## Logs and report

On a successful startup read/write, the log shows the original value, the new value and the tier summary. For example, changing the game-default `1` to the default `1.5`:

```text
[MagLoadProgression] GlobalTable.Configuration.LoadTimeSpeedProgress original=1 -> new=1.5 (applied); per-round decrement 1.5% of the first-round single-shot cooldown; 40% client floor after about 40 decrements (from about round 41, then it stops decreasing); elite Mag Drills only; applies to all magazines and characters; guardEnabled=false. Restart the server and start a new raid to load this value.
[MagLoadProgression] Coexistence: mods that only change other globals fields (for example BaseLoadTime or BaseUnloadTime) do not overwrite LoadTimeSpeedProgress; a mod that writes LoadTimeSpeedProgress after this mod can override it (last writer wins). With guardEnabled=true, later drift is re-applied on an update tick; inspect this log, report.json and search other mods for LoadTimeSpeedProgress.
```

If the original value is already `1.5`, the status is `unchanged`. If another mod changed the field away from the configured target, startup records `before` / `after` and applies the configured value. If the value read back right after assignment differs, a `mismatch` warning notes that another mod or setter hook may have overwritten it.

With `writeReport=true`, `report.json` is written next to the DLL. Main fields:

| Field | Content |
| --- | --- |
| `generatedAt` / `mod` / `field` | Generation time, mod name, modified field |
| `config` / `configWarnings` | Effective settings and validation warnings |
| `before` / `after` | Value before applying and value read back after applying |
| `changed` | Whether `before` and `after` differ |
| `status` / `error` | `status` is `applied`, `unchanged`, `mismatch`, or `failed`; `error` explains a mismatch/failure and is `null` on success |

`report.json` is a runtime artifact and is ignored by `.gitignore`. No report is written while `enabled=false`. Guard re-applies are logged only; they do not repeatedly rewrite the report. Old reports are not deleted automatically.

## Optional runtime guard

With the default `guardEnabled=false`, the mod writes the field once during `OnLoad`. If another mod writes the same field after this mod, this mod's value can be overwritten.

With `guardEnabled=true`:

- Every `OnUpdate` tick reads the current value; if it differs from the target, the mod writes the target again and reads it back.
- The first drift logs a `guard: ... drift detected` warning immediately. Later drift warnings are throttled to at most one every 60 seconds and include the number of suppressed repeat logs.
- Repeated write/readback failures are also logged at most once every 60 seconds.
- This is **self-healing, not a lock**: it can restore the value between another mod's updates, but it cannot stop that mod writing again and does not guarantee which value wins last. Enable it only when you have a same-field conflict or explicitly want this behavior.

## Coexistence and overwrite audit

The current SPT 5.0.0 environment was checked in read-only mode on 2026-12-24 and again on 2026-12-25 (the server was not started):

- `SPT_Runtime\user` did not exist during the initial check. A final read-only check found a separately installed **NoMagDebuff 0.3.0** under `user\mods` (DLL SHA-256 `99950390AAA5EBB72892226C092D6F62A375B65BE6D9BD68CA58A68D7D83C5AC`); SVM and other server mods are not installed. NoMagDebuff's DLL contains no `LoadTimeSpeedProgress` field reference; per its documentation it only clears the magazine template's `LoadUnloadModifier` / `CheckTimeModifier` and negative magazine ergonomics, and does not write globals. There is currently no known same-field competitor. The on-disk `globals.json` has `BaseLoadTime=0.85`, `BaseUnloadTime=0.3`, and `LoadTimeSpeedProgress=1`.
- **History (old environment only):** the 0.2.0 documentation recorded an SPT 4.1.6 audit of SVM 2.2.3.0 on this machine: its `Normal` preset had `Items.EnableItems=true`, `AmmoLoadSpeed=1`, and `AmmoUnLoadSpeed=1`; SVM changed only `BaseLoadTime` / `BaseUnloadTime` and did not reference `LoadTimeSpeedProgress`. That audit applied to the old 4.1.6 setup; SVM is not installed in the current SPT 5.0.0 setup and was not re-tested.
- General rules: mods that only change other globals fields (for example `BaseLoadTime` or `BaseUnloadTime`) do not overwrite `LoadTimeSpeedProgress`. Scaling `BaseLoadTime` also scales the first-round cooldown `S`, the per-round decrement `S×p/100`, and the absolute 40% floor `0.4×S`; that is a stacking effect, not an overwrite.
- If a mod later writes `LoadTimeSpeedProgress` in `OnLoad` or `OnUpdate`, the last writer can win. This mod applies once in `OnLoad` and defaults to `guardEnabled=false`. Setting `guardEnabled=true` restores the configured value on later update ticks and logs a warning, but it cannot stop the other mod from writing again.

### If a same-field competitor appears later

- The risk is last-writer-wins. This mod applies once during its own `OnLoad` and has no guard by default; a later writer can replace its value. Set `guardEnabled=true` so the next update restores the configured value and logs a warning, or adjust/remove the conflicting mod.
- How to check: inspect this mod's startup `original` / `new` log, any `mismatch` or guard `drift detected` warnings, and `report.json`. Search the other mod's DLL or source for `LoadTimeSpeedProgress`, and check whether it writes during `OnLoad` before/after this mod or continuously in `OnUpdate`.

The checks above are read-only static checks of the current SPT 5.0.0 environment; no server was started, no mod was installed, and no coexistence scenario was tested at runtime. The field-level compatibility conclusion for NoMagDebuff on 5.0.0 comes from inspecting its DLL and documentation, not from a runtime test. If you install SVM or another mod later, re-check it as described above instead of relying on the old 4.1.6 findings.

## Limitations

- A server-only mod can only change the globals value sent by the server. If another client plugin forces or caches `GlobalConfiguration.LoadTimeSpeedProgress` locally, this mod does not change it; use the server log and `report.json` to verify the server side.
- The 40% floor, elite-only gate and unloading are client logic. Raising or removing the floor or affecting non-elite characters would require a separately designed and explicitly authorized client Harmony patch; it is not included in this version.
- Magazine debuffs are out of scope. `BaseLoadTime`, `BaseUnloadTime`, `MagDrillsLoadSpeed`, `MagDrillsUnloadSpeed`, the magazine template `LoadUnloadModifier` and every other globals field are not modified by this mod.
- Target is SPT `~5.0.0` / EFT 1.3.5.1.48982. Because SPT 5.0.0 uses IL2CPP, the client formula, 40% floor, and elite-only gate can no longer be checked through the old `Assembly-CSharp.dll` decompilation route. Rely on in-game testing and report any behavior changes.

## Rollback / uninstall

1. Set `enabled` to `false` in the active `config.jsonc` (or the legacy `config.json` fallback) and restart the server, or remove the `user\mods\MagLoadProgression\` directory.
2. Restart the server and start a new raid so the client fetches globals again. Editing the config without restarting has no effect.
3. This mod never changes `globals.json` on disk, so after removal the server starts from the on-disk value again (other mods still apply their own settings). Optionally delete the generated `report.json` in the mod directory.

## License

[MIT](LICENSE) © 2026 WS-CatGirl (路边一只萝莉控芙芙)
