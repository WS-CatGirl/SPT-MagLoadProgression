# Mag Load Progression

A standalone, **server-only** mod for SPT 4.1.6 (EFT 0.16.9.5 offline): it tunes how quickly the next round's cooldown decreases while loading magazines with the elite **Mag Drills** skill.

Version `0.1.0`, targeting `SPT ~4.1.0`. It is a single server DLL; no BepInEx client plugin is required or shipped.

> **Distribution: source only.** This repository does not provide a GitHub Release, a prebuilt DLL, an archive, or an installer. Build it locally using [Build](#build) and install it manually as described in [Install](#install). `bin\Release\` is only a local build-output folder, not a release artifact.

**SVM compatibility (rechecked 2026-12-17):** With the currently installed SVM 2.2.3.0 and its `Normal` preset, SVM neither changes nor overwrites `LoadTimeSpeedProgress`, so it does not interfere with this mod's setting. See [Coexistence and overwrite audit](#coexistence-and-overwrite-audit) below. This was a read-only static audit; no server was started and no in-game test was performed.

## Scope

- Sets the in-memory `GlobalTable.Configuration.LoadTimeSpeedProgress` field. The SPT server sends that globals config to the client.
- **Global effect:** all magazines and all characters. There is no per-weapon, per-magazine or per-character setting.
- **Only the elite Mag Drills per-round bonus is affected:** the client applies the decrement only when `MagDrillsLoadProgression` is true. Non-elite characters see no change.
- The client's hard-coded **40% cooldown floor** still applies. This mod cannot go below it or make non-elite characters benefit.
- The first-round base cooldown, unloading, other skill stats, item templates and every other `globals` field are left untouched. Magazine debuffs remain the responsibility of other mods (for example NoMagDebuff).
- `SPT_Data/database/globals.json` is never edited on disk. After a server restart, the effective value starts again from the on-disk globals plus whatever other server mods do.

## How the client uses the value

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

The mod reads `config.json` in its own directory once at startup:

```json
{
  "enabled": true,
  "loadTimeSpeedProgress": 5,
  "guardEnabled": false,
  "writeReport": true
}
```

| Key | Default | Meaning |
| --- | --- | --- |
| `enabled` | `true` | When `false`, the mod does not change the field or write a report; the startup log still records the current value. |
| `loadTimeSpeedProgress` | `5` | Per-round decrement in `[0, 60]`. The original game value is `1`; this mod defaults to the user-selected medium tier, `5`. |
| `guardEnabled` | `false` | Optional runtime guard. When enabled, it checks the field on server update ticks, re-applies the target if another mod changed it, and logs drift. Off by default. |
| `writeReport` | `true` | When enabled and applying, writes `report.json` next to the DLL with startup `before` / `after` values and status. |

### Validation

- `loadTimeSpeedProgress` must be a finite JSON number in `[0, 60]` inclusive. Decimal values are allowed.
- An invalid field (wrong type, out of range, non-finite/non-numeric) falls back to that field's default and produces a `config` warning. Unknown keys are warned about and ignored. Unparseable JSON makes every setting fall back to defaults.
- Values above `60` do nothing extra in the client, but this mod treats them as invalid: they fall back to `5` with a warning instead of being silently accepted.
- The mod never rewrites `config.json`; edit it by hand and restart the server.

### Tier reference

| `p` | Decrement per round, as % of `S` | Decrements to the 40% floor | First round at 0.4×S | 30-round cooldown time saved |
| --- | --- | --- | --- | --- |
| `0` | 0% | never | — | 0% |
| `1` (game default) | 1% | 60 | about round 61 | 14.5% |
| `2` | 2% | 30 | about round 31 | 29.0% |
| `5` (this mod's default) | 5% | 12 | about round 13 | 47.0% |
| `10` | 10% | 6 | about round 7 | 53.0% |
| `60` (upper bound) | 60% | 1 | round 2 | 58.0% |

The last column estimates cooldown-timer savings relative to `p = 0`. With the default `p = 5`, a 30-round magazine reaches the floor after 12 rounds and each later round waits `0.4 × S`. Use `2` or `1` for a gentler change.

## Build

.NET 10 SDK is required. If `SptDir` is not supplied, `MagLoadProgression.csproj` points at `E:\Escape From Takov\SPT_Runtime`; override it on other installations:

```powershell
dotnet build MagLoadProgression.csproj -c Release -p:SptDir="E:/Escape From Takov/SPT_Runtime"
```

Output goes to `bin\Release\` and includes `MagLoadProgression.dll`, `package.json`, `config.json`, the README files and LICENSE. SPT assemblies are referenced with `Private=false`, so they are not copied into the output.

## Install

This project has **no prebuilt Release** and **no automatic installer**. Build it yourself as shown above, then install the files manually. `bin\Release\` is a local build-output directory, not a GitHub Release asset.

1. Stop the SPT server before replacing files.
2. From the repository root, run the `dotnet build ...` command above and confirm that `bin\Release\MagLoadProgression.dll`, `package.json`, and `config.json` exist.
3. Create this directory (the path below is the default local `SPT_Runtime` path; substitute your own SPT server path if different):

   ```text
   E:\Escape From Takov\SPT_Runtime\user\mods\MagLoadProgression\
   ```

4. Copy these **required files** from `bin\Release\` into the new directory and keep them side by side:

   - `MagLoadProgression.dll`
   - `package.json`
   - `config.json`

   `README.md`, `README.en.md`, `LICENSE`, and `MagLoadProgression.pdb` are optional and are not needed at runtime. Do not copy the SPT server DLLs from the `SPT_Runtime` root, and do not install anything under `BepInEx\plugins`.
5. To change the tier, edit `config.json` inside the mod directory before starting the server (the recommended initial setting is the default `loadTimeSpeedProgress: 5`). The mod reads its config once at startup; hot reload is not supported.
6. Start the SPT server and check for the `[MagLoadProgression]` startup line with `original=... -> new=...`. Then **enter a new raid** so the client fetches globals again.

The installed directory should contain at least:

```text
MagLoadProgression\
├─ MagLoadProgression.dll
├─ package.json
└─ config.json
```

To update, stop the server, replace the DLL (and any other files required by the new build), keep your own `config.json`, then restart the server and enter a new raid. This delivery did not auto-install the mod, start the server, or perform any Git commit or push.

## Logs and report

On a successful startup read/write, the log shows the original value, the new value and the tier summary. For example, changing the game-default `1` to `5`:

```text
[MagLoadProgression] GlobalTable.Configuration.LoadTimeSpeedProgress original=1 -> new=5 (applied); per-round decrement 5% of the first-round single-shot cooldown; 40% client floor after about 12 decrements (from about round 13, then it stops decreasing); elite Mag Drills only; applies to all magazines and characters; guardEnabled=false. Restart the server and start a new raid to load this value.
[MagLoadProgression] Coexistence: mods that only change other globals fields (for example BaseLoadTime or BaseUnloadTime) do not overwrite LoadTimeSpeedProgress; a mod that writes LoadTimeSpeedProgress after this mod can override it (last writer wins). With guardEnabled=true, later drift is re-applied on an update tick; inspect this log, report.json and search other mods for LoadTimeSpeedProgress.
```

If the original value is already `5`, the status is `unchanged`. If another mod changed the field away from the configured target, startup records `before` / `after` and applies the configured value. If the value read back right after assignment differs, a `mismatch` warning notes that another mod or setter hook may have overwritten it.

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

On 2026-12-17, the currently installed files on this machine were audited again in read-only mode (current DLL, preset, and on-disk globals; the server was not started):

- **Server Value Modifier (SVM) 2.2.3.0, DLL SHA-256 `7A142971404A4D84A20D855837EBED1E1E07921B05BA714C9F49B47BE7CFCADB`:** `Loader\loader.json` currently selects `Normal`; its `Normal.json` has `Items.EnableItems=true`, `AmmoLoadSpeed=1`, and `AmmoUnLoadSpeed=1`, and contains no `LoadTimeSpeedProgress` key. A fresh IL member-reference scan across all 96 SVM types found **0** references to `LoadTimeSpeedProgress`. `SVM.OnLoadAsync` reads `Items.EnableItems`, and in this section `Sections.Items.ItemsSection()` only performs `BaseUnloadTime *= AmmoUnLoadSpeed` and `BaseLoadTime *= AmmoLoadSpeed`. SVM changes memory only and does not write `globals.json`.
- Rescanning **119 DLLs** under `SPT_Runtime\user\mods` and `BepInEx\plugins` (both ASCII and UTF-16 string matching) found **0** DLLs referencing `LoadTimeSpeedProgress`. There is currently no same-field competitor.
- **Impact on this mod:** the current SVM neither overwrites `LoadTimeSpeedProgress` nor cancels this mod's `p`. SVM's `EnableItems=true` only triggers its base-time and other item handling; with `Normal`, both multipliers are 1 and `BaseLoadTime` / `BaseUnloadTime` are unchanged.
- **Other SVM presets with non-1 multipliers:** `AmmoLoadSpeed ≠ 1` scales `BaseLoadTime`, which scales `S`, the per-round decrement `S×p/100`, and the absolute 40% floor `0.4×S` together. This **stacks** with, rather than overwrites, this mod's `p`. The on-disk `globals.json` currently has `BaseLoadTime=0.85`, `BaseUnloadTime=0.3`, and `LoadTimeSpeedProgress=1`.
- Mods that change other globals fields have no field-level conflict with `LoadTimeSpeedProgress`. NoMagDebuff edits the magazine template's `LoadUnloadModifier`, not this field.

### If a same-field competitor appears later

- The risk is last-writer-wins. This mod applies once during its own `OnLoad` and has no guard by default; a later writer can replace its value. Set `guardEnabled=true` so the next update restores the configured value and logs a warning, or adjust/remove the conflicting mod.
- How to check: inspect this mod's startup `original` / `new` log, any `mismatch` or guard `drift detected` warnings, and `report.json`. Search the other mod's DLL or source for `LoadTimeSpeedProgress`, and check whether it writes during `OnLoad` before/after this mod or continuously in `OnUpdate`.

The coexistence conclusions above come from read-only static inspection of the currently installed DLLs, presets, and `globals.json` (`Items.EnableItems=true` was confirmed in the selected `Normal` preset). This work did not start a server, install the mod, or run an in-game SVM coexistence test; the statement that SVM does not override the field is a code-level conclusion, not a runtime measurement. If SVM or another mod is updated and starts writing `LoadTimeSpeedProgress`, repeat the checks above and consider enabling the optional guard.

## Limitations

- A server-only mod can only change the globals value sent by the server. If another client plugin forces or caches `GlobalConfiguration.LoadTimeSpeedProgress` locally, this mod does not change it; use the server log and `report.json` to verify the server side.
- The 40% floor, elite-only gate and unloading are client logic. Raising or removing the floor or affecting non-elite characters would require a separately designed and explicitly authorized client Harmony patch; it is not included in this version.
- Magazine debuffs are out of scope. `BaseLoadTime`, `BaseUnloadTime`, `MagDrillsLoadSpeed`, `MagDrillsUnloadSpeed`, the magazine template `LoadUnloadModifier` and every other globals field are not modified by this mod.
- Target is SPT `~4.1.0` / EFT 0.16.9.5. Re-check the client formula and server field signatures after updating EFT or SPT.

## Rollback / uninstall

1. Set `enabled` to `false` in `config.json` and restart the server, or remove the `user\mods\MagLoadProgression\` directory.
2. Restart the server and start a new raid so the client fetches globals again. Editing the config without restarting has no effect.
3. This mod never changes `globals.json` on disk, so after removal the server starts from the on-disk value again (other mods still apply their own settings). Optionally delete the generated `report.json` in the mod directory.

## License

[MIT](LICENSE) © 2026 白丝小猫娘 <whitesocks_crs@outlook.com>
