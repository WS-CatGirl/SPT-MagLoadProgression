# Mag Load Progression

适用于 SPT 5.0.0（EFT 1.3.5.1.48982 离线版）的独立**纯服务端**模组：调整“弹匣训练（Mag Drills）”精英技能下，往弹匣里逐发装弹时冷却缩减的速度。

当前版本 `0.3.0`，目标 `SPT ~5.0.0`。它是一个服务端 DLL，不需要、也不包含 BepInEx 客户端插件。服务端接口与离线构建已针对 SPT 5.0.0 更新；客户端已改为 IL2CPP，游戏内行为仍待实机验证。

> **发布方式：仅提供源码。** 本仓库不提供 GitHub Release、预编译 DLL、压缩包或自动安装脚本；请按下文“构建”和“安装”自行生成并手动部署。`bin\Release\` 只是本地构建输出目录，不是发布页上的 Release 资产。

**兼容性与验证状态（2026-12-25 更新）**：SPT 5.0.0 的客户端已改为 IL2CPP，无法像 4.1.6 那样通过反编译 `Assembly-CSharp.dll` 静态复核逐发公式、40% 下限和“仅精英”条件。本版本的结论来自 SPT 5.0.0 服务端接口检查与离线构建/测试；**尚未启动服务端或进行实机验证**。旧版 0.2.0 的 SVM 2.2.3.0 共存审查针对 4.1.6 环境，当前 5.0.0 环境未安装 SVM；交付前只读复查发现 `user\mods` 中已有并行安装的 NoMagDebuff 0.3.0，它不写入 `LoadTimeSpeedProgress`，详见下文“共存与覆盖审查”。

## 功能范围

- 修改 SPT 内存中的 `GlobalTable.Configuration.LoadTimeSpeedProgress`，从而改变客户端每装一发后冷却的递减幅度。
- **全局生效**：所有弹匣、所有角色。它不是按武器、弹匣或角色分别配置的。
- **仅弹匣训练精英（满级）的逐发加速阶段生效**：客户端只在 `MagDrillsLoadProgression` 为真时执行递减；非精英角色看不到变化。
- 受客户端硬编码的 **40% 冷却下限**限制。本模组无法突破这个下限，也无法让非精英生效。
- 第一发的基础冷却、卸弹、技能其它数值、弹匣模板和其它 `globals` 字段均不修改；弹匣 Debuff 由其它模组（例如 NoMagDebuff）负责。
- 不直接编辑 `SPT_Data/database/globals.json`。重启服务端后，内存中的值会重新从磁盘 `globals.json` 和其他模组逻辑开始计算。

## 工作原理

SPT 5.0.0 服务端仍将内存里的 `GlobalTable` 作为 `globals` 直接序列化返回；下面的客户端公式和下限来自 SPT 4.1.6 / EFT 0.16.9.5 的静态核查，在 SPT 5.0.0 的 IL2CPP 客户端上尚待实机复核。

记 `p = LoadTimeSpeedProgress`，`S` 为第一发的冷却时间（由 `BaseLoadTime`、`MagDrillsLoadSpeed`、弹匣的 `LoadUnloadModifier` 等算出的 `single`）。精英角色的逐发过程是：

```text
第 1 发冷却 = S
此后每装完一发：
  下一发冷却 = clamp(当前冷却 - S × p / 100, 0.4 × S, 10)
```

因此：

- 每装一发，下一发冷却减少“第一发冷却 `S` 的 `p%`”；不是对当前冷却乘 `(1 - p%)`。
- 冷却最低只能到 `0.4 × S`。需要的递减次数约为 `ceil(60 / p)`；从大约第 `ceil(60 / p) + 1` 发开始，冷却停在 `0.4 × S`。
- `p = 0` 表示关闭逐发加速，冷却保持为 `S`；`p > 60` 在客户端不会带来额外效果。
- 卸弹状态机传入的精英标志固定为 `false`，所以该字段不影响卸弹。
- 客户端在进入战局时从服务端获取 globals。修改配置或安装模组后，需要**重启服务端并重新开局**；当前不支持热重载。

以上是冷却计时公式。实际装填还涉及动画等耗时，下表的“冷却计时约省”只统计这些逐发等待时间，不等于实测的总装填秒数。

## 配置

### 文件、注释与加载顺序

模组启动时只读一次配置，在 DLL 同目录按以下顺序查找：

1. `config.jsonc`（首选，新版默认附带）。它是 UTF-8 JSONC：支持 `//` 行注释、`/* ... */` 块注释和尾随逗号；文件里已经为每个字段写好中英文注释。
2. `config.json`（旧版兼容回退）。只有目录里没有 `config.jsonc` 时才读取它，方便旧安装保留原有配置。

如果两份文件同时存在，模组**只读取 `config.jsonc` 并忽略 `config.json`**，同时记录一条 `config` 警告：`both config.jsonc and config.json exist; using config.jsonc and ignoring config.json`。如果两份都找不到、或首选文件无法读取，则使用内置默认值（`loadTimeSpeedProgress = 1.5`）并警告。配置不会自动写回，也没有热重载；修改后要重启服务端并重新开局。

> **从 0.1.x 升级**：原来保留的 `config.json` 可以继续用；想使用带注释的新格式时，把它重命名或另存为 `config.jsonc` 再补充注释即可。若两份同时保留，请记住以 `config.jsonc` 为准。

新版附带的 [config.jsonc](config.jsonc) 内容如下（注释与文件一致）：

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

### 字段说明

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `enabled` | 布尔 | `true` | 总开关。`false` 时不改 `LoadTimeSpeedProgress`，即使 `guardEnabled=true` 也不会重应用，并且不写 `report.json`；启动日志仍会记录当前原值。 |
| `loadTimeSpeedProgress` | 数字 | `1.5` | 每装一发，下一发冷却减少“第一发冷却 `S`”的百分比；有效范围 `[0, 60]`，小数也允许。`0` 表示关闭逐发加速（字段写成 `0`）；游戏原版值是 `1`；本模组默认是 `1.5`（每发递减 1.5%）。 |
| `guardEnabled` | 布尔 | `false` | 可选运行时守护。设为 `true` 后，每个服务端更新周期检查字段，发现被改离目标值就重新写回并记录日志；重复漂移警告最多每 60 秒一条。它是自愈，不是锁。 |
| `writeReport` | 布尔 | `true` | 启用并开始应用时，在同目录写入 `report.json`，记录 `before` / `after`、状态和生效配置。`enabled=false`、本项为 `false` 时不写；守护重写不会更新报告。 |

### 校验规则

- `loadTimeSpeedProgress` 必须是有限 JSON 数字且在 `[0, 60]`（含端点）；`NaN`、无穷大、字符串、布尔值、`null`、`> 60` 等都会回退为默认值 `1.5` 并在日志记录 `config` 警告。
- 某个字段无效时，**仅该字段**回退到自己的默认值；其它合法字段仍会生效。未知键警告后忽略。
- JSONC 中允许 `//`、`/* ... */` 注释和尾随逗号。如果整个文件不是合法 JSON/JSONC、根不是对象，或者文件读取失败，则所有设置回退到默认值（进度为 `1.5`）并记录警告。
- 模组不会改写配置文件；手动编辑 `config.jsonc`（或回退使用的 `config.json`）后重启服务端。旧报告不会被自动删除。

### 档位参考

| `p` | 每发减少 `S` 的比例 | 递减多少次到 40% 下限 | 从第几发开始按 0.4×S 等待 | 30 发弹匣冷却计时约省 |
| --- | --- | --- | --- | --- |
| `0` | 0% | 不触发 | — | 0% |
| `1`（游戏原版） | 1% | 60 次 | 约第 61 发 | 14.5% |
| `1.5`（本模组默认） | 1.5% | 40 次 | 约第 41 发 | 21.8% |
| `2` | 2% | 30 次 | 约第 31 发 | 29.0% |
| `3` | 3% | 20 次 | 约第 21 发 | 39.0% |
| `5` | 5% | 12 次 | 约第 13 发 | 47.0% |
| `10` | 10% | 6 次 | 约第 7 发 | 53.0% |
| `60`（范围上限） | 60% | 1 次 | 第 2 发 | 58.0% |

“30 发弹匣约省”是相对于 `p = 0` 的逐发冷却总和估算；默认 `p = 1.5` 时，装完前 40 发进入下限，从第 41 发开始每发都按 0.4×S 等待。若想更接近游戏原版可以改成 `1`；完全关闭逐发加速则设为 `0`。

## 构建

需要 .NET 10 SDK。`MagLoadProgression.csproj` 的 `SptDir` 默认指向 `E:\Escape From Takov\SPT_Runtime`；在其它位置可显式覆盖：

```powershell
dotnet build MagLoadProgression.csproj -c Release -p:SptDir="E:/Escape From Takov/SPT_Runtime"
```

输出位于 `bin\Release\`，包含 `MagLoadProgression.dll`、`package.json`、`config.jsonc`、README 与 LICENSE。项目只引用 SPT 程序集并设置 `Private=false`，不会把服务端 DLL 复制到输出目录。

## 安装

本项目**不提供 Release 成品**，也**不提供自动安装器**：请先按上一节自行构建，再手动复制文件。`bin\Release\` 是本地构建目录，不是 GitHub Release。

1. 关闭 SPT 服务端（不要带着旧进程替换 DLL）。
2. 在仓库根目录执行上面的 `dotnet build ...` 命令，确认 `bin\Release\MagLoadProgression.dll`、`package.json`、`config.jsonc` 已生成。
3. 创建目录（下面是本机默认 `SPT_Runtime` 路径；换用你实际的 SPT 服务端目录）：

   ```text
   E:\Escape From Takov\SPT_Runtime\user\mods\MagLoadProgression\
   ```

   SPT 5.0.0 的全新环境中 `SPT_Runtime\user` 可能尚未创建；手动创建上述目录即可，服务端启动时也会创建 `user\mods`。

4. 将以下**必需文件**从 `bin\Release\` 复制到该目录，并确保它们同级：

   - `MagLoadProgression.dll`
   - `package.json`
   - `config.jsonc`

   `README.md`、`README.en.md`、`LICENSE` 和 `MagLoadProgression.pdb` 可选，不影响运行。旧版的 `config.json` 只是兼容回退文件，新构建不再附带；只有在没有 `config.jsonc` 时才会读取。不要把 `SPT_Runtime` 根目录的 SPT DLL 一起复制；也不需要在 `BepInEx\plugins` 安装任何文件。
5. 如需调档，编辑模组目录里的 `config.jsonc`（文件内已有注释；默认 `loadTimeSpeedProgress: 1.5`）。若目录里只有旧版 `config.json`，则继续读取它；两者同时存在时以 `config.jsonc` 为准。模组启动时只读一次配置，不存在热重载。
6. 启动 SPT 服务端，确认日志出现 `[MagLoadProgression]` 的 `original=... -> new=...` 行；随后**重新进入战局**让客户端重新获取 globals。

安装后的目录应至少类似：

```text
MagLoadProgression\
├─ MagLoadProgression.dll
├─ package.json
└─ config.jsonc
```

更新版本时，先停服务端，用新构建的 `MagLoadProgression.dll`（以及新版要求时的其它文件）替换，保留自己的 `config.jsonc`。从 0.1.x 升级时，如果旧安装只有 `config.json`，不放入新版 `config.jsonc` 就仍会按回退规则读取；若同时放入两份，则新版 `config.jsonc` 生效，想沿用旧值请先把旧文件里的设置合并到 `config.jsonc`（或改用它）。随后启动服务端并重新开局。本项目不包含自动安装或启动脚本。

## 日志与报告

启用并成功读写时，启动日志会同时给出原值、新值、档位说明和守护状态，例如 `p` 从游戏原版的 `1` 调到默认的 `1.5`：

```text
[MagLoadProgression] GlobalTable.Configuration.LoadTimeSpeedProgress original=1 -> new=1.5 (applied); per-round decrement 1.5% of the first-round single-shot cooldown; 40% client floor after about 40 decrements (from about round 41, then it stops decreasing); elite Mag Drills only; applies to all magazines and characters; guardEnabled=false. Restart the server and start a new raid to load this value.
[MagLoadProgression] Coexistence: mods that only change other globals fields (for example BaseLoadTime or BaseUnloadTime) do not overwrite LoadTimeSpeedProgress; a mod that writes LoadTimeSpeedProgress after this mod can override it (last writer wins). With guardEnabled=true, later drift is re-applied on an update tick; inspect this log, report.json and search other mods for LoadTimeSpeedProgress.
```

若原值已经是 `1.5`，状态为 `unchanged`；若其它模组已把字段改离目标值，启动时会记录 `before` / `after` 并应用为配置值；若赋值后立即回读不一致，会记录 `mismatch` 警告，提醒可能有其它模组或 setter 钩子覆盖。

`writeReport=true` 时，`report.json` 写在 DLL 同目录，主要字段：

| 字段 | 内容 |
| --- | --- |
| `generatedAt` / `mod` / `field` | 生成时间、模组名、被修改的字段 |
| `config` / `configWarnings` | 生效配置与配置校验警告 |
| `before` / `after` | 应用前值与应用后回读值 |
| `changed` | `before` 与 `after` 是否不同 |
| `status` / `error` | `status` 为 `applied`、`unchanged`、`mismatch` 或 `failed`；`error` 是回读不一致或失败说明，正常时为 `null` |

`report.json` 是运行期产物，已在 `.gitignore` 中忽略。`enabled=false` 时不写报告；守护每次重新应用只写日志，不反复重写报告。旧报告不会被自动删除。

## 可选运行时守护

默认 `guardEnabled=false`：模组只在 `OnLoad` 时写一次字段。如果以后有别的模组在本模组之后写入同一个字段，本模组的值可能被覆盖。

把 `guardEnabled` 设为 `true` 后：

- 每个 `OnUpdate` 周期读取一次当前值；只要与配置目标不等，就重新写入并回读。
- 首次发现漂移立即记录 `guard: ... drift detected` 警告；之后重复漂移的警告最多每 60 秒记录一次，并附带被抑制的条数，避免刷日志。
- 若持续写入失败或回读仍不一致，错误日志也按 60 秒节流。
- 这是**自愈**，不是锁：可以覆盖另一个模组两次更新之间的值，但无法阻止对方再次修改，也不保证最终胜出。只有当确有同字段竞争或你明确需要时再开启。

## 共存与覆盖审查

2026-12-24 至 2026-12-25 对当前 SPT 5.0.0 环境做了只读核查（未启动服务端）：

- 初始只读核查时 `SPT_Runtime\user` 尚不存在；交付前再次只读复查发现 `user\mods` 中已有另行安装的 **NoMagDebuff 0.3.0**（DLL SHA-256 `99950390AAA5EBB72892226C092D6F62A375B65BE6D9BD68CA58A68D7D83C5AC`），未安装 SVM 或其它服务端模组。NoMagDebuff 的 DLL 不含 `LoadTimeSpeedProgress` 字段引用；按其说明，它只清弹匣模板的 `LoadUnloadModifier` / `CheckTimeModifier` 与弹匣负人机工效，不写入 globals，因此当前没有已知的同字段竞争者。磁盘 `globals.json` 为 `BaseLoadTime=0.85`、`BaseUnloadTime=0.3`、`LoadTimeSpeedProgress=1`。
- **历史记录（仅适用于旧环境）：** 0.2.0 文档曾记录 SPT 4.1.6 + 本机 SVM 2.2.3.0 的只读审查结果：`Normal` 预设的 `Items.EnableItems=true`、`AmmoLoadSpeed=1`、`AmmoUnLoadSpeed=1`，SVM 只修改 `BaseLoadTime` / `BaseUnloadTime`，不引用 `LoadTimeSpeedProgress`。该审查针对旧 4.1.6 环境，当前 SPT 5.0.0 环境没有安装 SVM，未重新实测。
- 通用规则：只修改其它 globals 字段（例如 `BaseLoadTime`、`BaseUnloadTime`）的模组不会覆盖 `LoadTimeSpeedProgress`。其中缩放 `BaseLoadTime` 会同时缩放第一发冷却 `S`、每发递减量 `S×p/100` 与 40% 下限的绝对值 `0.4×S`，这属于叠加效果，不是覆盖。
- 如果以后有模组在 `OnLoad` 或 `OnUpdate` 中写入 `LoadTimeSpeedProgress`，后写入者可能覆盖先写入者；本模组只在 `OnLoad` 时应用一次，默认 `guardEnabled=false`。把 `guardEnabled` 设为 `true` 可在后续更新周期自愈并记录警告，但不能阻止对方再次写入。

### 如果将来发现同字段模组

- 风险是“后写入者覆盖先写入者”。本模组只在自身 `OnLoad` 时检查原值并应用配置，默认不加守护；如果对方随后写入，对方的值可能覆盖本模组。可以把 `guardEnabled` 设为 `true` 让本模组在下一次更新时自愈并打印警告，或调整/移除冲突模组。
- 检查方法：查看服务端启动日志中本模组的 `original` / `new`、是否出现 `mismatch` 或守护 `drift detected` 警告以及 `report.json`；在冲突模组的 DLL 或源码中搜索 `LoadTimeSpeedProgress`，查看其是在 `OnLoad` 的前后写入还是 `OnUpdate` 持续写入。

以上是对当前 SPT 5.0.0 环境的只读静态检查；没有启动服务端、安装模组或实测任何共存场景。NoMagDebuff 在 5.0.0 下与本模组的字段级兼容结论来自 DLL/文档检查，不是运行时实测。若之后安装 SVM 或其它模组，请按上一节重新检查，不要直接沿用旧 4.1.6 环境的结论。

## 限制

- 纯服务端只改“客户端从服务端拿到的 globals 值”。若客户端侧有其它插件在本地强制设置或缓存 `GlobalConfiguration.LoadTimeSpeedProgress`，本模组不会修改它；请用本模组的启动日志和 `report.json` 判断服务端值。
- 无法突破 40% 下限、无法让非精英生效、无法改变卸弹；这些是客户端逻辑。若要突破限制，需要另行设计并明确授权客户端 Harmony 补丁，本版本不包含。
- 不处理弹匣 Debuff，也不修改 `BaseLoadTime`、`BaseUnloadTime`、`MagDrillsLoadSpeed`、`MagDrillsUnloadSpeed`、弹匣模板 `LoadUnloadModifier` 或任何其它 globals 字段。
- 目标为 SPT `~5.0.0` / 客户端 EFT 1.3.5.1.48982。SPT 5.0.0 改用 IL2CPP 后无法用旧的 `Assembly-CSharp.dll` 反编译方式复核客户端公式、40% 下限或精英条件；请以实机测试为准，若发现行为变化请反馈。

## 回滚 / 卸载

1. 把当前生效的 `config.jsonc`（或旧版回退用的 `config.json`）里的 `enabled` 改为 `false` 后重启服务端，或者直接移除 `user\mods\MagLoadProgression\` 目录。
2. 重启服务端并重新进入战局，让客户端重新获取 globals。只改配置而不重启不会生效。
3. 本模组没有改过磁盘 `globals.json`，所以移除后服务端会回到磁盘中的值（其它模组的叠加仍按它们自己的配置生效）。可选删除模组目录中生成的 `report.json`。

## 许可

[MIT](LICENSE) © 2026 WS-CatGirl（路边一只萝莉控芙芙）
